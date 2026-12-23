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
            _search.RegisterValueChangedCallback(evt => session.Search(evt.newValue));
            bar.Add(_search);
            if (session.Targets.Length > 1)
                bar.Add(Theme.Label($"{session.Targets.Length} objects", "usp-muted"));
            Add(bar);
            session.AddIssues(null, this);
            _fields = InspectorRenderer.Children(session, null, false);
            Add(_fields);

            _empty = Theme.Label("No matching fields", "usp-empty");
            _empty.style.display = DisplayStyle.None;
            Add(_empty);
            if (_fields.childCount < 4 && !session.Decorated)
                bar.style.display = DisplayStyle.None;
            session.Navigated += Navigate;
            session.SearchChanged += () => schedule.Execute(UpdateEmpty);
            RegisterCallback<AttachToPanelEvent>(OnAttach);
            RegisterCallback<DetachFromPanelEvent>(OnDetach);
            this.TrackSerializedObjectValue(source, _ => session.TrackExternalChange());
        }

        private void OnAttach(AttachToPanelEvent evt)
        {
            if (evt.target != this) return;
            Session.Attach();
        }

        private void OnDetach(DetachFromPanelEvent evt)
        {
            if (evt.target == this) Session.Detach();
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
