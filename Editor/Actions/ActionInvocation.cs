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
        private static readonly List<ActionInvocation> _active = new();

        internal static event Action<ActionInvocation> changed;

        private readonly Object[] _targets;
        private readonly MethodInfo _method;
        private readonly string _parent;
        private readonly double _started;
        private readonly CancellationTokenSource _cancellation;
        private Task _completion;

        internal bool IsRunning => _active.Contains(this);
        internal bool CanCancel => IsRunning && _cancellation != null && !_cancellation.IsCancellationRequested;
        internal bool Stopping => IsRunning && _cancellation?.IsCancellationRequested == true;
        internal double Elapsed => EditorApplication.timeSinceStartup - _started;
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
            _method = method;
            _parent = Parent(node.Path);
            _started = EditorApplication.timeSinceStartup;
            if (method.GetParameters().Any(p => p.ParameterType == typeof(CancellationToken)))
                _cancellation = new CancellationTokenSource();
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
                if (!node.Session.Alive || !node.CanWrite)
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
                    if (method.IsStatic && index != 0)
                        return;
                    try
                    {
                        object owner = method.IsStatic ? null : node.Owner(index);
                        object[] inputs = values;
                        if (values.Any(value => value is Array))
                            inputs = values.Select(value => value is Array array ? array.Clone() : value).ToArray();
                        object result = method.Invoke(owner, inputs);
                        pending.Add(ActionAwaiter.Observe(method.ReturnType, result));
                        if (owner != null)
                            node.CommitOwner(index, owner);
                    }
                    catch (Exception error)
                    {
                        pending.Add(Task.FromException(ActionAwaiter.Unwrap(error)));
                    }
                }, title);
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
                    foreach (Object target in _targets)
                    {
                        if (target == null)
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

        internal bool Matches(MemberNode node, MethodInfo method) =>
            _method == method && (method.IsStatic ||
                (_parent == Parent(node.Path) && _targets.Any(target => Array.IndexOf(node.Targets, target) >= 0)));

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
