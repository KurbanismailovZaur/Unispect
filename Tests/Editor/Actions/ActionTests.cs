using System;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class ActionTests
    {
        private ActionTestAsset _asset;
        private SerializedObject _serialized;
        private InspectorSession _session;

        private static MethodInfo Method(string name) => typeof(ActionTestAsset).GetMethod(name);

        [SetUp]
        public void SetUp()
        {
            _asset = ScriptableObject.CreateInstance<ActionTestAsset>();
            _serialized = new SerializedObject(_asset);
            _session = new InspectorSession(_serialized);
        }

        [TearDown]
        public void TearDown()
        {
            _asset.gate?.TrySetCanceled();
            ActionInvocation.Poll();
            _session.Dispose();
            _serialized.Dispose();
            Undo.ClearUndo(_asset);
            Object.DestroyImmediate(_asset);
        }

        [Test]
        public void ButtonUsesOptionalDefaultsAndSupportsUndo()
        {
            var method = Method(nameof(ActionTestAsset.Boost));
            var node = _session.Root(method);
            var arguments = new ActionArguments(method);
            Assert.That(arguments.Error, Is.Null);
            Assert.That(arguments.Values, Is.EqualTo(new object[] { 3, "points" }));
            var view = ActionView.Create(node);
            Assert.That(view.Q<Button>("usp-run").text, Is.EqualTo("Boost"));
            Assert.That(view.Q<IntegerField>("usp-argument-delta").value, Is.EqualTo(3));
            Assert.That(view.Q<VisualElement>("usp-confirmation").style.display.value, Is.EqualTo(DisplayStyle.None));
            var invocation = ActionInvocation.Start(node, method, arguments.Values, "Boost");
            Assert.That(invocation.Error, Is.Null);
            Assert.That(_asset.score, Is.EqualTo(3));
            Assert.That(_asset.note, Is.EqualTo("points"));
            Undo.PerformUndo();
            Assert.That(_asset.score, Is.Zero);
        }

        [Test]
        public void InlineButtonChecksTheMethodConditionsForAllTargetsAndAgainAtExecution()
        {
            var second = ScriptableObject.CreateInstance<ActionTestAsset>();
            try
            {
                second.restrict = true;
                using var source = new SerializedObject(new Object[] { _asset, second });
                using var session = new InspectorSession(source);
                var field = session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.protectedCount)));
                var view = ActionView.Inline(field, new IntegerField());
                Assert.That(view.Q<Button>("usp-run").enabledSelf, Is.False);
                var method = Method(nameof(ActionTestAsset.Restricted));
                var job = ActionInvocation.Start(field, method, Array.Empty<object>(), "Must be blocked");
                Assert.That(job.Error, Is.TypeOf<InvalidOperationException>());
                Assert.That(_asset.protectedCount, Is.Zero);
                Assert.That(second.protectedCount, Is.Zero);
            }
            finally { Object.DestroyImmediate(second); }
        }

        [Test]
        public void InlineActionDoesNotCommitPendingConditions()
        {
            var field = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.protectedCount)));
            _serialized.FindProperty(nameof(ActionTestAsset.restrict)).boolValue = true;
            var job = ActionInvocation.Start(field, Method(nameof(ActionTestAsset.Restricted)),
                Array.Empty<object>(), "Must be blocked");
            Assert.That(job.Error, Is.TypeOf<InvalidOperationException>());
            Assert.That(_asset.protectedCount, Is.Zero);
            Assert.That(_asset.restrict, Is.False);
            Assert.That(_serialized.hasModifiedProperties, Is.True);
            Assert.That(_serialized.FindProperty(nameof(ActionTestAsset.restrict)).boolValue, Is.True);
        }

        [Test]
        public void ABlockedBusyActionKeepsItsStopButtonAccessible()
        {
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                var method = Method(nameof(ActionTestAsset.Working));
                var node = _session.Root(method);
                var field = _session.Draw(node);
                window.ShowUtility();
                window.rootVisualElement.Add(field);
                var job = ActionInvocation.Start(node, method, new ActionArguments(method).Values, "Work");
                _session.Flush();
                Assert.That(_asset.restrict, Is.True);
                Assert.That(field.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(field.Q<Button>("usp-stop").enabledInHierarchy, Is.True);
                Assert.That(field.Q<Button>("usp-stop").style.display.value, Is.EqualTo(DisplayStyle.Flex));
                job.Cancel();
                ActionInvocation.Poll();
                _session.Flush();
                Assert.That(field.style.display.value, Is.EqualTo(DisplayStyle.None));
            }
            finally { window.Close(); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator StopIsAccessibleWhenTheParentDisablesWhileRunning()
        {
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                var panel = new InspectorPanel(_session);
                window.ShowUtility();
                window.rootVisualElement.Add(panel);
                var property = _session.Root(typeof(ActionTestAsset).GetProperty(nameof(ActionTestAsset.Work)));
                var method = typeof(ActionTestAsset.BackgroundTask).GetMethod(nameof(ActionTestAsset.BackgroundTask.Run));
                var job = ActionInvocation.Start(property.Child(method), method,
                    new ActionArguments(method).Values, "Work");
                for (int i = 0; i < 12 && panel.Q<Button>("usp-stop-hidden") == null; i++)
                    yield return null;
                var button = panel.Q<Button>("usp-stop-hidden");
                Assert.That(button, Is.Not.Null);
                Assert.That(button.enabledInHierarchy, Is.True);
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = button;
                    button.SendEvent(submit);
                }
                for (int i = 0; i < 12 && (job.IsRunning || panel.Q<Button>("usp-stop-hidden") != null); i++)
                    yield return null;
                Assert.That(_asset.Work.Gate.Task.IsCanceled, Is.True);
                Assert.That(job.IsRunning, Is.False);
                Assert.That(panel.Q<Button>("usp-stop-hidden"), Is.Null);
            }
            finally
            {
                _asset.Work.Gate.TrySetCanceled();
                ActionInvocation.Poll();
                window.Close();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ImmediateFailureAfterStartingAnotherOwnerSkipsRemainingOwners(bool inline)
        {
            var second = ScriptableObject.CreateInstance<ActionTestAsset>();
            var third = ScriptableObject.CreateInstance<ActionTestAsset>();
            try
            {
                second.restrict = true;
                using var source = new SerializedObject(new Object[] { _asset, second, third });
                using var session = new InspectorSession(source);
                var method = Method(nameof(ActionTestAsset.StartOrFail));
                var member = inline ? session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.request))) :
                    session.Root(method);
                var job = ActionInvocation.Start(member, method, Array.Empty<object>(), "Work");
                Assert.That(job.IsRunning, Is.True);
                Assert.That(job.Error, Is.TypeOf<InvalidOperationException>());
                Assert.That(_asset.starts, Is.EqualTo(1));
                Assert.That(third.starts, Is.Zero);
                Assert.That(_asset.touches, Is.EqualTo(inline ? 1 : 0));
                Assert.That(second.touches, Is.Zero);
                Assert.That(third.touches, Is.Zero);
            }
            finally
            {
                _asset.gate?.TrySetResult(true);
                third.gate?.TrySetResult(true);
                ActionInvocation.Poll();
                Undo.ClearUndo(second);
                Undo.ClearUndo(third);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(third);
            }
        }

        [Test]
        public void SynchronousExceptionRevertsAllSerializedTargets()
        {
            var second = ScriptableObject.CreateInstance<ActionTestAsset>();
            try
            {
                second.restrict = true;
                using var source = new SerializedObject(new Object[] { _asset, second });
                using var session = new InspectorSession(source);
                var method = Method(nameof(ActionTestAsset.UpdateOrFail));
                var job = ActionInvocation.Start(session.Root(method), method, Array.Empty<object>(), "Update");
                Assert.That(job.Error, Is.TypeOf<InvalidOperationException>());
                Assert.That(_asset.protectedCount, Is.Zero);
                Assert.That(second.protectedCount, Is.Zero);
            }
            finally
            {
                Undo.ClearUndo(second);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void TwoPathsToTheSameOwnerShareAnActionLock()
        {
            var operation = _asset.Primary = _asset.Alias = new ActionTestAsset.Operation();
            var method = typeof(ActionTestAsset.Operation).GetMethod(nameof(ActionTestAsset.Operation.Run));
            MemberNode Via(string property) => _session.Root(typeof(ActionTestAsset).GetProperty(property)).Child(method);
            try
            {
                var first = ActionInvocation.Start(Via(nameof(ActionTestAsset.Primary)), method, Array.Empty<object>(), "Run");
                var second = ActionInvocation.Start(Via(nameof(ActionTestAsset.Alias)), method, Array.Empty<object>(), "Run");
                Assert.That(second, Is.SameAs(first));
                Assert.That(operation.starts, Is.EqualTo(1));
            }
            finally
            {
                operation.Gate.TrySetResult(true);
                ActionInvocation.Poll();
            }
        }

        [Test]
        public void InlineButtonKeepsFieldAndInheritsMethodConfirmation()
        {
            var node = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.score)));
            var field = new IntegerField();
            var view = ActionView.Inline(node, field);
            Assert.That(view.Contains(field), Is.True);
            Assert.That(view.Q<Button>("usp-run").text, Is.EqualTo("Add"));
            Assert.That(view.Q<Button>("usp-confirm"), Is.Not.Null);
            Assert.That(view.Q<Button>("usp-dismiss"), Is.Not.Null);
            Assert.That(_asset.score, Is.Zero);
        }

        [Test]
        public void SupportsNullableAndParamsArguments()
        {
            var args = new ActionArguments(Method(nameof(ActionTestAsset.Accept)));
            Assert.That(args.Error, Is.Null);
            Assert.That(args.Values[0], Is.Null);
            Assert.That(args.Values[1], Is.TypeOf<float[]>());
            Assert.That((float[])args.Values[1], Is.Empty);
        }

        [Test]
        public void CommitsBoxedStructOwner()
        {
            var parent = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.counter)));
            var method = typeof(ActionTestAsset.Counter).GetMethod(nameof(ActionTestAsset.Counter.Increment));
            var invocation = ActionInvocation.Start(parent.Child(method), method, Array.Empty<object>(), "Increment");
            Assert.That(invocation.Error, Is.Null);
            Assert.That(_asset.counter.total, Is.EqualTo(1));
        }

        [Test]
        public void StaticMethodRunsOnceAcrossTargets()
        {
            var second = ScriptableObject.CreateInstance<ActionTestAsset>();
            try
            {
                using var serialized = new SerializedObject(new Object[] { _asset, second });
                using var session = new InspectorSession(serialized);
                var method = Method(nameof(ActionTestAsset.StaticRun));
                ActionTestAsset.staticRuns = 0;
                ActionInvocation.Start(session.Root(method), method, Array.Empty<object>(), "Run");
                Assert.That(ActionTestAsset.staticRuns, Is.EqualTo(1));
            }
            finally
            {
                ActionTestAsset.staticRuns = 0;
                Undo.ClearUndo(second);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void ProgressIsInjectedClampedAndSharedAcrossInspectors()
        {
            var method = Method(nameof(ActionTestAsset.ReportAsync));
            var node = _session.Root(method);
            var args = new ActionArguments(method);
            Assert.That(args.Error, Is.Null);
            Assert.That(args.View.childCount, Is.Zero);
            var job = ActionInvocation.Start(node, method, args.Values, "Report");
            Assert.That(job.HasProgress, Is.True);
            _asset.progress.Report(-1);
            Assert.That(job.Fraction, Is.Zero);
            _asset.progress.Report(0.25f);
            _asset.progress.Report(float.NaN);
            var view = ActionView.Create(node);
            Assert.That(view.Q<ProgressBar>("usp-progress").value, Is.EqualTo(0.25f));
            Assert.That(view.Q<Button>("usp-run").enabledSelf, Is.False);
            _asset.progress.Report(2f);
            Assert.That(job.Fraction, Is.EqualTo(1));
            _asset.gate.SetResult(true);
            ActionInvocation.Poll();
            Assert.That(job.IsRunning, Is.False);
        }

        [Test]
        public void SameActionIsLockedAcrossInspectorsUntilCompletion()
        {
            var method = Method(nameof(ActionTestAsset.StartAsync));
            var node = _session.Root(method);
            var args = new ActionArguments(method);
            var job = ActionInvocation.Start(node, method, args.Values, "Start");
            Assert.That(job.IsRunning, Is.True);
            using var other = new InspectorSession(_serialized);
            var duplicate = ActionInvocation.Start(other.Root(method), method, args.Values, "Again");
            Assert.That(duplicate, Is.SameAs(job));
            Assert.That(_asset.starts, Is.EqualTo(1));
            Assert.That(_asset.token.CanBeCanceled, Is.True);
            _asset.gate.SetResult(true);
            ActionInvocation.Poll();
            Assert.That(job.IsRunning, Is.False);
            Assert.That(job.Error, Is.Null);
            Assert.That(ActionInvocation.Find(node, method), Is.Null);
        }

        [Test]
        public void CancellationAndModeExitReleaseLocks()
        {
            var method = Method(nameof(ActionTestAsset.StartAsync));
            var node = _session.Root(method);
            var args = new ActionArguments(method);
            var job = ActionInvocation.Start(node, method, args.Values, "Start");
            job.Cancel();
            ActionInvocation.Poll();
            Assert.That(job.Cancelled, Is.True);
            Assert.That(job.IsRunning, Is.False);
            var again = ActionInvocation.Start(node, method, args.Values, "Again");
            ActionInvocation.Reset();
            Assert.That(again.IsRunning, Is.False);
            Assert.That(_asset.token.IsCancellationRequested, Is.True);
            Assert.That(ActionInvocation.Find(node, method), Is.Null);
        }

        [Test]
        public void FaultsExposeOriginalExceptionAndReleaseLock()
        {
            var fail = Method(nameof(ActionTestAsset.Fail));
            var sync = ActionInvocation.Start(_session.Root(fail), fail, Array.Empty<object>(), "Fail");
            Assert.That(sync.Error, Is.TypeOf<InvalidOperationException>());
            Assert.That(sync.Error.Message, Is.EqualTo("Expected error"));
            var method = Method(nameof(ActionTestAsset.StartAsync));
            var job = ActionInvocation.Start(_session.Root(method), method, new object[1], "Start");
            _asset.gate.SetException(new ArgumentException("Expected async error"));
            ActionInvocation.Poll();
            Assert.That(job.Error, Is.TypeOf<ArgumentException>());
            Assert.That(job.IsRunning, Is.False);
        }

        [Test]
        public void PatternAwaiterPropagatesFailureAndCancellation()
        {
            var source = new TaskCompletionSource<int>();
            Task pending = ActionAwaiter.Observe(typeof(ValueTask<int>), new ValueTask<int>(source.Task));
            Assert.That(pending.IsCompleted, Is.False);
            source.SetException(new InvalidOperationException("Expected failure"));
            Assert.That(pending.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
            var cancelled = new TaskCompletionSource<int>();
            cancelled.SetCanceled();
            Task stopped = ActionAwaiter.Observe(typeof(ValueTask<int>), new ValueTask<int>(cancelled.Task));
            Assert.That(stopped.IsCanceled, Is.True);
        }

        [Test]
        public void AwaitsUnityAndPatternBasedResultsExactlyOnce()
        {
            var source = new AwaitableCompletionSource<int>();
            Task pending = ActionAwaiter.Observe(typeof(Awaitable<int>), source.Awaitable);
            Assert.That(pending.IsCompleted, Is.False);
            source.SetResult(42);
            Assert.That(pending.IsCompletedSuccessfully, Is.True);
            var completed = ActionAwaiter.Observe(typeof(ValueTask<int>), new ValueTask<int>(9));
            Assert.That(completed.IsCompletedSuccessfully, Is.True);
            var invalid = ActionAwaiter.Observe(typeof(Task), null);
            Assert.That(invalid.Exception?.InnerException, Is.TypeOf<InvalidOperationException>());
        }
    }
}
