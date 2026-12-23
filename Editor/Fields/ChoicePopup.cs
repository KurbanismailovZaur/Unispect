using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class ChoicePopup : PopupWindowContent
    {
        private readonly MemberNode _node;
        private readonly List<ChoiceField.Option> _options;
        private readonly float _width;
        private readonly bool _searchable;

        internal ChoicePopup(MemberNode node, List<ChoiceField.Option> options, float width, bool searchable)
        {
            _node = node;
            _options = options;
            _width = Mathf.Clamp(width, 270, 560);
            _searchable = searchable;
        }

        public override Vector2 GetWindowSize() =>
            new(_width, Mathf.Clamp(27 * _options.Count + (_searchable ? 42 : 12), 76, 385));

        public override VisualElement CreateGUI()
        {
            var root = Theme.Box("usp-pad");
            root.style.flexGrow = 1;
            Theme.Apply(root);
            var shown = new List<ChoiceField.Option>(_options);
            var list = new ListView {itemsSource = shown, fixedItemHeight = 25, selectionType = SelectionType.Single};
            list.style.flexGrow = 1;
            void Choose(int index)
            {
                if (!_node.Session.Alive || index < 0 || index >= shown.Count) return;
                var item = shown[index];
                editorWindow.Close();
                _node.Set(_ => item.Value, "Choose " + _node.Label);
            }

            list.makeItem = () =>
            {
                var label = Theme.Label("", "usp-option");
                label.enableRichText = false;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                label.RegisterCallback<ClickEvent>(_ => Choose((int)label.userData));
                return label;
            };
            var selected = _node.Read(0);
            bool mixed = _node.IsMixed;
            list.bindItem = (item, i) =>
            {
                var o = shown[i];
                item.userData = i;
                item.tooltip = o.Hint ?? o.Text;
                ((Label)item).text = o.Text;
                item.EnableInClassList("usp-selected", !mixed && Equals(o.Value, selected));
            };

            var empty = Theme.Label("No common options", "usp-empty");
            empty.style.display = shown.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var search = new ToolbarSearchField {placeholderText = "Find an option"};
            if (_searchable)
            {
                search.style.width = Length.Percent(100);
                search.style.marginBottom = 5;
                root.Add(search);
                search.RegisterValueChangedCallback(evt =>
                {
                    var words = evt.newValue.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    shown.Clear();
                    shown.AddRange(_options.Where(o => words.All(word =>
                        (o.Text + " " + o.Hint).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)));
                    list.ClearSelection();
                    list.RefreshItems();
                    empty.style.display = shown.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    if (shown.Count > 0) list.selectedIndex = 0;
                });
            }

            root.Add(empty);
            root.Add(list);
            root.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape) editorWindow.Close();
                else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                    Choose(Math.Max(list.selectedIndex, 0));
                else if ((evt.keyCode == KeyCode.DownArrow || evt.keyCode == KeyCode.UpArrow) && shown.Count > 0)
                {
                    list.selectedIndex = Mathf.Clamp(list.selectedIndex + (evt.keyCode == KeyCode.DownArrow ? 1 : -1),
                        0, shown.Count - 1);
                    list.ScrollToItem(list.selectedIndex);
                }
                else return;
                evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            root.schedule.Execute(() => { if (_searchable) search.Focus(); else list.Focus(); });
            return root;
        }
    }
}
