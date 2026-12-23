using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class ActionView
    {
        private const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        private static VisualElement Build(MemberNode node, MethodInfo method, string title,
            string confirmation, VisualElement field = null)
        {
            var root = new VisualElement { name = $"usp-action-{method.Name}" };
            var arguments = new ActionArguments(method);
            var row = new VisualElement();
            VisualElement fieldSlot = null;
            Theme.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            if (field != null)
            {
                fieldSlot = new VisualElement();
                fieldSlot.style.flexGrow = 1;
                fieldSlot.style.flexBasis = 145;
                fieldSlot.style.minWidth = 0;
                fieldSlot.Add(field);
                row.Add(fieldSlot);
                root.Add(row);
            }

            if (arguments.View.childCount != 0)
            {
                if (field == null)
                    root.AddToClassList("usp-card");
                arguments.View.AddToClassList("usp-pad");
                root.Add(arguments.View);
            }
            if (field == null)
                root.Add(row);

            string problem = ActionAwaiter.Unsupported(method) ?? arguments.Error;
            var run = new Button { name = "usp-run", text = title, tooltip = method.ToString() };
            run.style.minWidth = 60;
            run.style.maxWidth = Length.Percent(100);
            run.style.whiteSpace = WhiteSpace.Normal;
            run.style.height = StyleKeyword.Auto;
            run.style.minHeight = field == null ? 25 : 21;
            if (field == null)
            {
                run.style.flexGrow = 1;
                run.AddToClassList("usp-accent");
            }
            row.Add(run);
            if (problem != null)
            {
                run.SetEnabled(false);
                root.Add(new HelpBox(problem, HelpBoxMessageType.Error));
                return root;
            }

            ActionInvocation job = null;
            MemberNode action = ActionInvocation.ActionNode(node, method);
            bool confirming = false;
            var stop = new Button
            {
                name = "usp-stop", text = "Stop", tooltip = "Request cancellation"
            };
            row.Add(stop);
            var progress = new ProgressBar { name = "usp-progress", highValue = 1 };
            progress.style.display = DisplayStyle.None;
            root.Add(progress);
            stop.clicked += () => { job?.Cancel(); UpdateProgress(); };
            var warning = new VisualElement { name = "usp-confirmation" };
            warning.style.display = DisplayStyle.None;
            var feedback = new HelpBox { name = "usp-action-status" };
            feedback.style.display = DisplayStyle.None;
            var timer = run.schedule.Execute(UpdateProgress).Every(100);
            timer.Pause();
            if (!string.IsNullOrWhiteSpace(confirmation))
            {
                warning.Add(new HelpBox(confirmation, HelpBoxMessageType.Warning));
                var buttons = new VisualElement();
                Theme.Row(buttons);
                buttons.style.justifyContent = Justify.FlexEnd;
                var cancel = new Button(() => Confirm(false)) { name = "usp-dismiss", text = "Cancel" };
                var accept = new Button(Execute) { name = "usp-confirm", text = "Run" };
                accept.AddToClassList("usp-accent");
                buttons.Add(cancel);
                buttons.Add(accept);
                warning.Add(buttons);
                root.Add(warning);
                run.clicked += () => { Confirm(true); cancel.Focus(); };
                root.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Escape || warning.style.display.value == DisplayStyle.None)
                        return;
                    Confirm(false);
                    run.Focus();
                    evt.StopPropagation();
                });
            }
            else
                run.clicked += Execute;
            root.Add(feedback);
            root.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                if (evt.target != root)
                    return;
                ActionInvocation.changed -= OnInvocationChangedEventHandler;
                ActionInvocation.changed += OnInvocationChangedEventHandler;
                Show(ActionInvocation.Find(node, method));
            });
            root.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                if (evt.target != root)
                    return;
                ActionInvocation.changed -= OnInvocationChangedEventHandler;
                timer.Pause();
            });
            Show(ActionInvocation.Find(node, method));
            node.Session.BindRefresh(root, SyncAccess);
            return root;

            void Confirm(bool ask)
            {
                confirming = ask;
                SyncAccess();
                feedback.style.display = DisplayStyle.None;
            }

            void SyncAccess()
            {
                var state = Conditions.Evaluate(action);
                bool allowed = state.Enabled && ActionInvocation.Allowed(node, action);
                bool busy = job?.IsRunning == true;
                if (!allowed || busy) confirming = false;
                root.EnableInClassList("usp-active-action", busy);
                if (fieldSlot != null)
                {
                    var access = Conditions.Evaluate(node);
                    fieldSlot.style.display = access.Visible ? DisplayStyle.Flex : DisplayStyle.None;
                    fieldSlot.SetEnabled(access.Enabled);
                }
                run.style.display = state.Visible || busy ? DisplayStyle.Flex : DisplayStyle.None;
                arguments.View.style.display = state.Visible ? DisplayStyle.Flex : DisplayStyle.None;
                warning.style.display = confirming ? DisplayStyle.Flex : DisplayStyle.None;
                run.SetEnabled(allowed && !busy && !confirming);
                arguments.View.SetEnabled(allowed && !busy && !confirming);
                run.tooltip = state.Reason ?? method.ToString();
            }

            void Execute()
            {
                Confirm(false);
                if (!ActionInvocation.Allowed(node, action)) return;
                var invocation = ActionInvocation.Start(node, method, arguments.Values, title);
                invocation.LogIfUnseen = invocation.IsRunning;
                Show(invocation);
            }

            void Show(ActionInvocation invocation)
            {
                job = invocation;
                stop.userData = job;
                Confirm(false);
                bool busy = job?.IsRunning == true;
                if (busy)
                    timer.Resume();
                else
                    timer.Pause();
                UpdateProgress();
                if (job == null || !job.Cancelled && job.Error == null)
                    return;
                job.LogIfUnseen = false;
                feedback.messageType = job.Cancelled ? HelpBoxMessageType.Info : HelpBoxMessageType.Error;
                feedback.text = job.Cancelled ? "Cancelled." : job.Error.Message;
                feedback.tooltip = job.Error?.ToString();
                feedback.style.display = DisplayStyle.Flex;
            }

            void UpdateProgress()
            {
                run.text = job?.Stopping == true ? "Stopping…" :
                    job?.IsRunning == true ? $"Running… {job.Elapsed:0.0}s" : title;
                stop.style.display = job?.CanCancel == true ? DisplayStyle.Flex : DisplayStyle.None;
                bool measured = job?.IsRunning == true && job.HasProgress;
                progress.style.display = measured ? DisplayStyle.Flex : DisplayStyle.None;
                if (measured)
                {
                    progress.value = job.Fraction;
                    progress.title = $"{Mathf.RoundToInt(progress.value * 100)}%";
                }
            }

            void OnInvocationChangedEventHandler(ActionInvocation invocation)
            {
                if (job != invocation && !invocation.Matches(node, method))
                    return;
                Show(ActionInvocation.Find(node, method) ?? invocation);
                node.Session.Refresh();
            }
        }

        internal static MethodInfo InlineMethod(Type owner, string name)
        {
            for (Type type = owner; type != null; type = type.BaseType)
            {
                MethodInfo[] matches = type.GetMethods(Methods).Where(m => m.Name == name).ToArray();
                if (matches.Length == 1)
                    return matches[0];
                if (matches.Length > 1)
                {
                    MethodInfo[] simple = matches.Where(m => m.GetParameters().Length == 0 &&
                        !m.ContainsGenericParameters).ToArray();
                    return simple.Length == 1 ? simple[0] : null;
                }
            }
            return null;
        }

        internal static VisualElement Create(MemberNode node)
        {
            var method = (MethodInfo)node.Member;
            ButtonAttribute attribute = node.Get<ButtonAttribute>();
            string label = node.Resolve(attribute?.Name, node.Label);
            if (string.IsNullOrWhiteSpace(label))
                label = ObjectNames.NicifyVariableName(method.Name);
            return Build(node, method, label, node.Resolve(attribute?.Confirm, attribute?.Confirm));
        }

        internal static VisualElement Inline(MemberNode node, VisualElement field)
        {
            InlineButtonAttribute attribute = node.Get<InlineButtonAttribute>();
            MethodInfo method = InlineMethod(node.Owner(0)?.GetType() ?? node.Member.DeclaringType, attribute.Method);
            if (method == null)
            {
                var wrapper = new VisualElement();
                wrapper.Add(field);
                wrapper.Add(new HelpBox($"Method '{attribute.Method}' is missing or ambiguous.", HelpBoxMessageType.Error));
                return wrapper;
            }
            ButtonAttribute action = method.GetCustomAttribute<ButtonAttribute>(true);
            string label = node.Resolve(attribute.Name ?? action?.Name, ObjectNames.NicifyVariableName(method.Name));
            string confirm = attribute.Confirm ?? action?.Confirm;
            return Build(node, method, label, node.Resolve(confirm, confirm), field);
        }
    }
}
