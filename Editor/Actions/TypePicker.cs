using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class TypePicker : PopupWindowContent
    {
        private readonly MemberNode _node;
        private readonly VisualElement _opener;
        private readonly MissingReference _missing;
        private readonly bool _unresolved;
        private readonly List<TypeChoice> _visible = new();
        private readonly ToolbarSearchField _search = new() { name = "usp-type-search", placeholderText = "Search types" };
        private readonly Label _count = new();
        private readonly ListView _list = new() { name = "usp-type-options" };
        private readonly Toggle _keep = new("Keep compatible fields") { value = true, name = "usp-keep" };
        private readonly Toggle _discard = new() { name = "usp-discard" };
        private readonly Label _summary = new() { name = "usp-transfer-summary", enableRichText = false };
        private readonly Label _loss = new() { name = "usp-transfer-loss", enableRichText = false };
        private readonly Button _apply = new() { name = "usp-apply-type" };
        private TypeChoice[] _choices;
        private Type _current;
        private ReferenceChange _plan;

        internal TypePicker(MemberNode node, MissingReference missing = null, bool unresolved = false,
            VisualElement opener = null)
        {
            _node = node;
            _opener = opener;
            _missing = missing;
            _unresolved = unresolved;
        }

        private static VisualElement MakeItem()
        {
            var item = new VisualElement();
            item.style.paddingLeft = 7;
            item.style.justifyContent = Justify.Center;
            var name = new Label { enableRichText = false };
            var category = new Label { enableRichText = false };
            category.AddToClassList("usp-muted");
            category.style.fontSize = 10;
            foreach (Label text in new[] { name, category })
            {
                text.style.textOverflow = TextOverflow.Ellipsis;
                text.style.overflow = Overflow.Hidden;
                item.Add(text);
            }
            return item;
        }

        private void BindItem(VisualElement item, int index)
        {
            TypeChoice choice = _visible[index];
            ((Label)item[0]).text = choice.Name;
            ((Label)item[1]).text = choice.Caption;
            item.tooltip = choice.Details;
        }

        private void Search()
        {
            string[] words = (_search.value ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            _list.ClearSelection();
            _visible.Clear();
            _visible.AddRange(_choices.Where(choice => choice.Matches(words)));
            _list.RefreshItems();
            _count.text = _visible.Count.ToString();
            if (_visible.Count > 0)
            {
                int current = words.Length == 0 && _current != null
                    ? _visible.FindIndex(choice => choice.Type == _current)
                    : 0;
                _list.SetSelectionWithoutNotify(new[] { Math.Max(current, 0) });
                _list.ScrollToItem(_list.selectedIndex);
            }
            Preview();
        }

        private void Preview()
        {
            _plan = null;
            _apply.SetEnabled(false);
            _discard.style.display = DisplayStyle.None;
            _discard.SetValueWithoutNotify(false);
            _loss.text = "";
            if (_list.selectedIndex < 0 || _list.selectedIndex >= _visible.Count)
            {
                _summary.text = _visible.Count == 0 ? "No matching types." : "Select a type.";
                return;
            }

            try
            {
                if (!_node.Session.Alive)
                    throw new InvalidOperationException("The inspector has been closed.");
                Type type = _visible[_list.selectedIndex].Type;
                _keep.SetEnabled(type != null);
                _plan = new ReferenceChange(_node, type, _keep.value, _missing);
                _apply.text = _missing != null ? "Recover" : type == null ? "Clear" : "Apply";
                if (_plan.Unchanged)
                {
                    _summary.text = _choices.Length == 1 && type == null
                        ? "No compatible types available."
                        : "Already selected. Values are unchanged.";
                    return;
                }
                bool recover = _missing != null;
                _summary.text = _plan.Kept.Count == 0
                    ? recover ? "No compatible fields to recover." : type == null ? "Remove this reference." : "Use default values."
                    : $"{(recover ? "Recover" : "Keep")} ({_plan.Kept.Count}) · {string.Join(", ", _plan.Kept)}";
                if (_plan.Lost.Count > 0)
                    _loss.text = $"Discard ({_plan.Lost.Count}) · {string.Join(", ", _plan.Lost)}";
                if (recover && _plan.Kept.Count == 0)
                    return;
                if (_unresolved || recover && _plan.Lost.Count > 0)
                {
                    _discard.text = _unresolved ? "Replace without recovery" : "Discard unrecovered data";
                    _discard.style.display = DisplayStyle.Flex;
                }
                else
                    _apply.SetEnabled(true);
            }
            catch (Exception error)
            {
                _plan = null;
                _summary.text = "";
                _loss.text = ActionAwaiter.Unwrap(error).Message;
            }
        }

        private void Apply()
        {
            if (_plan == null || !_apply.enabledInHierarchy)
                return;
            try
            {
                if (_opener != null && (_opener.panel == null || !_opener.enabledInHierarchy))
                    throw new InvalidOperationException("The field has changed. Reopen this picker.");
                _plan.Apply(_discard.value);
                editorWindow?.Close();
            }
            catch (Exception error)
            {
                _loss.text = ActionAwaiter.Unwrap(error).Message;
                _apply.SetEnabled(false);
            }
        }

        private void OnSearchKeyDownEventHandler(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape)
                editorWindow?.Close();
            else if (_visible.Count > 0 && (evt.keyCode == KeyCode.DownArrow || evt.keyCode == KeyCode.UpArrow))
            {
                int offset = evt.keyCode == KeyCode.DownArrow ? 1 : -1;
                _list.selectedIndex = Mathf.Clamp(_list.selectedIndex + offset, 0, _visible.Count - 1);
                _list.ScrollToItem(_list.selectedIndex);
            }
            else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                _apply.Focus();
            else
                return;
            evt.StopPropagation();
        }

        public override Vector2 GetWindowSize() => new(336, 396);

        public override VisualElement CreateGUI()
        {
            var root = new VisualElement { name = "usp-type-picker" };
            Theme.Apply(root);
            root.style.flexGrow = 1;
            var header = new VisualElement();
            header.AddToClassList("usp-bar");
            _search.style.flexGrow = 1;
            _search.style.minWidth = 0;
            _search.tooltip = "Search by name, category, namespace or assembly";
            _count.AddToClassList("usp-muted");
            header.Add(_search);
            header.Add(_count);
            root.Add(header);

            var footer = new VisualElement();
            footer.AddToClassList("usp-pad");
            _current = _node.Read(0)?.GetType();
            bool hasValue = false;
            for (int i = 0; i < _node.Count; i++)
            {
                Type type = _node.Read(i)?.GetType();
                hasValue |= type != null;
                if (_current != type)
                    _current = null;
            }
            if (_missing != null)
            {
                var source = new Label($"Recover from {_missing.Title}") { tooltip = _missing.Data };
                source.AddToClassList("usp-section");
                source.style.whiteSpace = WhiteSpace.Normal;
                footer.Add(source);
            }
            else if (hasValue)
                footer.Add(_keep);
            var report = new ScrollView(ScrollViewMode.Vertical);
            report.style.maxHeight = 85;
            _summary.style.whiteSpace = _loss.style.whiteSpace = WhiteSpace.Normal;
            _loss.AddToClassList("usp-danger");
            report.Add(_summary);
            report.Add(_loss);
            footer.Add(report);
            footer.Add(_discard);
            _apply.AddToClassList("usp-accent");
            footer.Add(_apply);

            try
            {
                _choices = ReferenceTypes.Available(_node);
                if (_missing == null)
                    _choices = _choices.Append(new TypeChoice(null)).ToArray();
            }
            catch (Exception error)
            {
                root.Add(new HelpBox(ActionAwaiter.Unwrap(error).Message, HelpBoxMessageType.Error));
                return root;
            }

            _list.fixedItemHeight = 36;
            _list.selectionType = SelectionType.Single;
            _list.style.flexGrow = 1;
            _list.style.flexBasis = 0;
            _list.style.minHeight = 72;
            _list.makeItem = MakeItem;
            _list.bindItem = BindItem;
            _list.itemsSource = _visible;
            root.Add(_list);
            root.Add(footer);
            _search.RegisterValueChangedCallback(_ => Search());
            _search.RegisterCallback<KeyDownEvent>(OnSearchKeyDownEventHandler, TrickleDown.TrickleDown);
            _list.selectionChanged += _ => Preview();
            _list.itemsChosen += _ => _apply.Focus();
            _keep.RegisterValueChangedCallback(_ => Preview());
            _discard.RegisterValueChangedCallback(evt => _apply.SetEnabled(evt.newValue && _plan != null));
            _apply.clicked += Apply;
            Search();
            root.schedule.Execute(() => _search.Focus());
            return root;
        }
    }
}
