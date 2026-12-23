using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Выполнение принадлежит действию на объектах, а не дереву UI. Перестройка и второй
    // инспектор не должны разрешить повторный запуск уже выполняющегося метода.
    // Состояние и подписчики принадлежат панелям. Reset запрашивает отмену до смены режима.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed partial class ActionInvocation
    {
        private sealed class ProgressSlot : IProgress<float>
        {
            private float _value;

            internal float Value => Volatile.Read(ref _value);

            // Задача может сообщать долю выполнения из рабочего потока.
            public void Report(float value)
            {
                if (!float.IsNaN(value))
                    Volatile.Write(ref _value, Math.Clamp(value, 0f, 1f));
            }
        }

        private static readonly List<ActionInvocation> _active = new();

        internal static event Action<ActionInvocation> changed;

        private readonly Object[] _targets;
        private readonly object[] _owners;
        private readonly bool[] _invoked;
        private readonly MethodInfo _method;
        private readonly string _parent;
        private readonly double _started;
        private readonly CancellationTokenSource _cancellation;
        private readonly ProgressSlot[] _progress;
        private Task _completion;

        internal bool IsRunning => _active.Contains(this);
        internal string Name => ObjectNames.NicifyVariableName(_method.Name);
        internal static bool AnyRunning => _active.Count != 0;
        internal static IEnumerable<ActionInvocation> CancellableFor(Object[] targets) =>
            _active.Where(job => job.CanCancel && job._targets.Any(t => Array.IndexOf(targets, t) >= 0));
        internal bool CanCancel => IsRunning && _cancellation != null && !_cancellation.IsCancellationRequested;
        internal bool Stopping => IsRunning && _cancellation?.IsCancellationRequested == true;
        internal double Elapsed => EditorApplication.timeSinceStartup - _started;
        internal bool HasProgress => _progress != null;
        internal float Fraction => _progress?.Average(slot => slot.Value) ?? 0;
        internal bool Cancelled { get; private set; }
        internal bool LogIfUnseen { get; set; }
        internal Exception Error { get; private set; }

        static ActionInvocation()
        {
            EditorApplication.quitting += Reset;
            EditorApplication.playModeStateChanged += OnPlayModeStateChangedEventHandler;
        }

        private ActionInvocation(MemberNode node, MethodInfo method)
        {
            _targets = node.Targets;
            _owners = new object[node.Count];
            _invoked = new bool[node.Count];
            _method = method;
            _parent = Parent(node.Path);
            _started = EditorApplication.timeSinceStartup;
            if (method.GetParameters().Any(p => p.ParameterType == typeof(CancellationToken)))
                _cancellation = new CancellationTokenSource();
            if (method.GetParameters().Any(p => p.ParameterType == typeof(IProgress<float>)))
                _progress = Enumerable.Range(0, method.IsStatic ? 1 : node.Count).Select(_ => new ProgressSlot()).ToArray();
        }

        private static string Parent(string path)
        {
            int dot = path.LastIndexOf('.');
            return dot < 0 ? string.Empty : path.Substring(0, dot);
        }

        private static void OnPlayModeStateChangedEventHandler(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
                Reset();
        }

        internal static ActionInvocation Find(MemberNode node, MethodInfo method) =>
            _active.Find(job => job.Matches(node, method));

        internal static MemberNode ActionNode(MemberNode node, MethodInfo method) =>
            node.Member == method ? node : node.Parent?.Child(method) ?? node.Session.Root(method);

        internal static bool Allowed(MemberNode node, MemberNode action)
        {
            if (!node.Session.Alive || !Conditions.Evaluate(action).Enabled) return false;
            for (var current = node; current != null; current = current.Parent)
                if (current != action && !Conditions.Evaluate(current).Enabled) return false;
            return true;
        }

        internal static ActionInvocation Start(MemberNode node, MethodInfo method, object[] arguments, string title)
        {
            ActionInvocation existing = Find(node, method);
            if (existing != null)
                return existing;

            var job = new ActionInvocation(node, method);
            _active.Add(job);
            var pending = new List<Task>();
            try
            {
                if (!Allowed(node, ActionNode(node, method)))
                    throw new InvalidOperationException("The target is no longer editable.");
                if (ActionAwaiter.Unsupported(method) is string problem)
                    throw new InvalidOperationException(problem);

                ParameterInfo[] parameters = method.GetParameters();
                object[] values = (object[])arguments.Clone();
                for (int i = 0; i < parameters.Length; i++)
                    if (parameters[i].ParameterType == typeof(CancellationToken))
                        values[i] = job._cancellation.Token;

                node.Change(index =>
                {
                    if (job.Error != null || job.Stopping || method.IsStatic && index != 0)
                        return;
                    try
                    {
                        object owner = method.IsStatic ? null : node.Owner(index);
                        if (!method.IsStatic && owner != null && !owner.GetType().IsValueType)
                        {
                            if (Array.Exists(job._owners, previous => ReferenceEquals(previous, owner)))
                            {
                                job._progress?[index].Report(1f);
                                return;
                            }
                            job._owners[index] = owner;
                        }
                        object[] inputs = values;
                        if (job.HasProgress || values.Any(value => value is Array))
                            inputs = values.Select((value, i) => parameters[i].ParameterType == typeof(IProgress<float>)
                                ? job._progress[index] : value is Array array ? array.Clone() : value).ToArray();
                        object result = method.Invoke(owner, inputs);
                        Task task = ActionAwaiter.Observe(method.ReturnType, result);
                        if (task.IsCompleted && !task.IsCompletedSuccessfully)
                            task.GetAwaiter().GetResult();
                        if (job.HasProgress)
                        {
                            var slot = job._progress[index];
                            _ = task.ContinueWith(_ => slot.Report(1f), CancellationToken.None,
                                TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default);
                        }
                        pending.Add(task);
                        if (owner != null)
                            node.CommitOwner(index, owner);
                        job._invoked[index] = true;
                    }
                    catch (Exception error)
                    {
                        // Синхронный сбой должен дойти до транзакции MemberNode.Change,
                        // чтобы откатить также уже обработанные объекты.
                        if (pending.All(t => t.IsCompleted)) throw;
                        job.Error = ActionAwaiter.Unwrap(error);
                        job.Cancel();
                        pending.Add(Task.FromException(job.Error));
                    }
                }, title, index => job._invoked[index]);
            }
            catch (Exception error)
            {
                pending.Add(Task.FromException(ActionAwaiter.Unwrap(error)));
            }

            job._completion = Task.WhenAll(pending);
            if (job._completion.IsCompleted)
                job.Finish(false);
            else
            {
                EditorApplication.update -= Poll;
                EditorApplication.update += Poll;
                changed?.Invoke(job);
            }
            return job;
        }

        internal static void Poll()
        {
            for (int index = _active.Count - 1; index >= 0; index--)
            {
                ActionInvocation job = _active[index];
                if (job._completion?.IsCompleted == true)
                    job.Finish(true);
            }
            if (_active.Count == 0)
                EditorApplication.update -= Poll;
        }

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        internal static void Reset()
        {
            EditorApplication.update -= Poll;
            foreach (ActionInvocation job in _active.ToArray())
            {
                job.Cancel();
                job.Cancelled = true;
                // Позднее исключение остановленного действия уже не относится к новому режиму.
                job._completion?.ContinueWith(t => { _ = t.Exception; },
                    CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                job.Release();
            }
        }

        private void Finish(bool asynchronous)
        {
            try
            {
                if (_completion.IsFaulted)
                {
                    AggregateException aggregate = _completion.Exception.Flatten();
                    Error = aggregate.InnerExceptions.Count == 1 ? aggregate.InnerExceptions[0] : aggregate;
                }
                Cancelled = _completion.IsCanceled || Error is OperationCanceledException;
                if (asynchronous && !_method.IsStatic)
                {
                    for (int i = 0; i < _targets.Length; i++)
                    {
                        Object target = _targets[i];
                        if (target == null || !_invoked[i])
                            continue;
                        MemberNode.RecordTarget(target);
                    }
                }
            }
            catch (Exception error)
            {
                Error ??= error;
            }
            finally
            {
                Release();
            }
        }

        private void Release()
        {
            _active.Remove(this);
            _cancellation?.Dispose();
            changed?.Invoke(this);
            if (LogIfUnseen && !Cancelled && Error != null)
                UnityEngine.Debug.LogException(Error);
        }

        internal bool Matches(MemberNode node, MethodInfo method)
        {
            if (_method != method) return false;
            if (method.IsStatic) return true;
            if (!node.Session.Alive) return false;
            if (method.DeclaringType?.IsValueType == true)
                return _parent == Parent(node.Path) && _targets.Any(target => Array.IndexOf(node.Targets, target) >= 0);
            for (int i = 0; i < node.Count; i++)
            {
                try
                {
                    var owner = node.Owner(i);
                    if (owner != null && Array.Exists(_owners, o => ReferenceEquals(owner, o))) return true;
                }
                catch (Exception)
                {
                    // Строка могла исчезнуть до очередного обновления привязанной таблицы.
                }
            }
            return false;
        }

        internal void Cancel()
        {
            if (!CanCancel)
                return;
            try
            {
                _cancellation.Cancel();
            }
            catch (Exception error)
            {
                Error = error;
            }
        }
    }
}
