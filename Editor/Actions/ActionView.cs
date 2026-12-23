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
            Theme.Row(row);
            row.style.flexWrap = Wrap.Wrap;
            if (field != null)
            {
                field.style.flexGrow = 1;
                field.style.flexBasis = 145;
                field.style.minWidth = 0;
                row.Add(field);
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
            var stop = new Button
            {
                name = "usp-stop", text = "Stop", tooltip = "Request cancellation"
            };
            stop.clicked += () => { job?.Cancel(); UpdateProgress(); };
            row.Add(stop);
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
            return root;

            void Confirm(bool ask)
            {
                warning.style.display = ask ? DisplayStyle.Flex : DisplayStyle.None;
                arguments.View.SetEnabled(!ask);
                run.SetEnabled(!ask);
                feedback.style.display = DisplayStyle.None;
            }

            void Execute()
            {
                Confirm(false);
                var invocation = ActionInvocation.Start(node, method, arguments.Values, title);
                invocation.LogIfUnseen = invocation.IsRunning;
                Show(invocation);
            }

            void Show(ActionInvocation invocation)
            {
                job = invocation;
                Confirm(false);
                bool busy = job?.IsRunning == true;
                run.SetEnabled(!busy);
                arguments.View.SetEnabled(!busy);
                if (busy)
                    timer.Resume();
                else
                    timer.Pause();
                UpdateProgress();
                if (job == null || busy || (!job.Cancelled && job.Error == null))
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
            }

            void OnInvocationChangedEventHandler(ActionInvocation invocation)
            {
                if (!invocation.Matches(node, method))
                    return;
                Show(ActionInvocation.Find(node, method) ?? invocation);
                if (!invocation.IsRunning)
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
