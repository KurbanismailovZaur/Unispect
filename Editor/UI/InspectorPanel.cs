using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class InspectorPanel : VisualElement
    {
        private readonly ToolbarSearchField _search;
        private readonly VisualElement _fields;
        private readonly Label _empty;
        private readonly VisualElement _pending = new() { name = "usp-pending" };

        internal InspectorSession Session { get; }

        internal InspectorPanel(InspectorSession session)
        {
            Session = session;
            name = "unispect";
            Theme.Apply(this);
            var source = session.SerializedObject;
            var target = session.Targets[0];
            var type = target.GetType();
            var script = source.FindProperty("m_Script");
            if (script != null && !type.IsDefined(typeof(HideMonoScriptAttribute), true))
            {
                var field = new PropertyField(script);
                field.SetEnabled(false);
                Add(field);
            }

            var bar = Theme.Box("usp-search");
            _search = new ToolbarSearchField
            {
                name = "usp-search", tooltip = "Search names, groups and values", placeholderText = "Search inspector"
            };
            _search.style.flexGrow = 1;
            _search.style.minWidth = 0;
            IVisualElementScheduledItem deferred = null;
            _search.RegisterValueChangedCallback(evt =>
            {
                if (!session.HasLargeCollection || _search.panel == null || string.IsNullOrEmpty(evt.newValue))
                {
                    deferred?.Pause();
                    session.Search(evt.newValue);
                    return;
                }
                deferred ??= _search.schedule.Execute(() => session.Search(_search.value));
                deferred.ExecuteLater(130);
            });
            _search.RegisterCallback<DetachFromPanelEvent>(_ => deferred?.Pause());
            bar.Add(_search);
            if (session.Targets.Length > 1)
                bar.Add(Theme.Label($"{session.Targets.Length} objects", "usp-muted"));
            Add(bar);
            Add(_pending);
            session.AddIssues(null, this);
            _fields = InspectorRenderer.Children(session, null, false);
            Add(_fields);

            _empty = Theme.Label("No matching fields", "usp-empty");
            _empty.style.display = DisplayStyle.None;
            Add(_empty);
            if (_fields.childCount < 4 && !session.Decorated)
                bar.style.display = DisplayStyle.None;
            session.Navigated += Navigate;
            session.Refreshed += QueueActions;
            session.SearchChanged += () => schedule.Execute(UpdateEmpty);
            RegisterCallback<AttachToPanelEvent>(OnAttach);
            RegisterCallback<DetachFromPanelEvent>(OnDetach);
            this.TrackSerializedObjectValue(source, _ => session.TrackExternalChange());
        }

        private void OnAttach(AttachToPanelEvent evt)
        {
            if (evt.target != this) return;
            Session.Attach();
            ActionInvocation.changed += OnAction;
            QueueActions();
        }

        private void OnDetach(DetachFromPanelEvent evt)
        {
            if (evt.target != this) return;
            ActionInvocation.changed -= OnAction;
            Session.Detach();
        }

        private void OnAction(ActionInvocation _) => QueueActions();

        private void QueueActions()
        {
            if (ActionInvocation.AnyRunning || _pending.childCount != 0)
                schedule.Execute(ShowPending);
        }

        // Условие на родительской группе может скрыть или заблокировать всё
        // поддерево во время работы метода. Отмену оставляем доступной над полями.
        internal void ShowPending()
        {
            _pending.Clear();
            if (!Session.Alive || !ActionInvocation.AnyRunning) return;
            bool Available(Button stop)
            {
                if (!stop.enabledInHierarchy) return false;
                for (VisualElement item = stop; item != null && item != this; item = item.parent)
                    if (item.style.display.value == DisplayStyle.None ||
                        item.resolvedStyle.display == DisplayStyle.None) return false;
                return true;
            }
            var buttons = _fields.Query<Button>("usp-stop").ToList();
            foreach (var job in ActionInvocation.CancellableFor(Session.Targets))
            {
                if (buttons.Any(stop => stop.userData == job && Available(stop))) continue;
                var button = new Button(() => { job.Cancel(); QueueActions(); })
                    { name = "usp-stop-hidden", text = "Stop " + job.Name };
                _pending.Add(button);
            }
        }

        private void UpdateEmpty()
        {
            bool empty = Session.Query.Length != 0 &&
                         !_fields.Children().Any(x => x.style.display.value != DisplayStyle.None);
            _empty.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Navigate(string path)
        {
            _search.SetValueWithoutNotify("");
            int tries = 0;
            void Scroll()
            {
                if (panel == null) return;
                var field = this.Q<VisualElement>("usp:" + path);
                if (field == null || field.layout.height < 1)
                {
                    if (++tries < 12) schedule.Execute(Scroll).StartingIn(40);
                    return;
                }
                field.AddToClassList("usp-revealed");
                for (var p = field.parent; p != null; p = p.parent)
                {
                    if (p is ScrollView scroll && scroll.contentContainer.Contains(field))
                        scroll.ScrollTo(field);
                }
                field.schedule.Execute(() => field.RemoveFromClassList("usp-revealed")).StartingIn(2100);
            }
            schedule.Execute(Scroll);
        }
    }
}
