using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class CollectionGrid
    {
        private readonly VisualElement _header = new VisualElement().Class("usp-c-heading");
        private readonly Toggle _check = new() { name = "collection-select-page", tooltip = "Select this page" };
        private readonly VisualElement _titles = new VisualElement().Class("usp-c-titles");
        private readonly VisualElement _rows = new();
        private readonly Label _empty = new Label().Class("usp-muted").Class("usp-pad");
        private readonly List<CollectionRow> _visible = new();
        private readonly CollectionColumn[] _columns;
        private readonly CollectionPanel _panel;
        private readonly float _stackAt;
        private bool _stack;
        private CollectionRow _destination;

        private CollectionProjection View => _panel.View;
        private HashSet<int> Selection => _panel.Selection.Rows;
        internal VisualElement Root { get; } = new();
        internal bool HasFocus =>
            Root.panel?.focusController?.focusedElement is VisualElement current && _rows.Contains(current);

        internal CollectionGrid(CollectionPanel panel)
        {
            _panel = panel;
            _columns = CollectionColumn.Build(panel.Model);
            _stackAt = _columns.Sum(column => Math.Max(64f, column.Width * .8f)) +
                       (panel.Model.Options.ShowIndex ? 70 : 46);
            Root.Add(_header);
            Root.Add(_rows);
            Root.Add(_empty);
            var gutter = new VisualElement().Class("usp-c-gutter");
            if (!panel.Model.Options.ShowIndex)
                gutter.style.width = 38;
            _header.Add(gutter);
            _check.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue)
                    Selection.UnionWith(View.Visible);
                else
                    Selection.ExceptWith(View.Visible);
                panel.Select();
            });
            _check.RegisterCallback<KeyDownEvent>(panel.Shortcut);
            gutter.Add(_check);
            if (panel.Model.Options.ShowIndex)
                gutter.Add(new Label("#").Class("usp-muted"));
            _header.Add(_titles);
            foreach (var column in _columns)
            {
                TextElement title;
                if (column.CanSort)
                    title = CollectionView.Action(column.Title,
                        $"Sort by {column.Title} · ascending, descending, source order", () =>
                        {
                            View.Sort(column);
                            _panel.Render();
                        });
                else
                    title = new Label(column.Title) { tooltip = column.Title };
                _titles.Add(title.Class("usp-c-title"));
            }
            Root.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var stack = _columns.Length > 1 && evt.newRect.width < _stackAt;
                if (_stack == stack)
                    return;
                _stack = stack;
                Layout();
            });
            Layout();
        }

        private void Layout()
        {
            _titles.EnableInClassList("usp-c-wrap", _stack);
            for (var i = 0; i < _columns.Length; i++)
            {
                _titles[i].style.flexGrow = _stack ? 1f : _columns[i].Width;
                _titles[i].style.flexBasis = _stack ? new StyleLength(StyleKeyword.Auto) : new StyleLength(0f);
            }
            foreach (var row in _visible)
                row.Layout(_stack);
        }

        internal void Display(bool rebuild)
        {
            _empty.Show(View.Count == 0);
            _empty.text = _panel.Model.Count > 0 ? "No matching rows" :
                _panel.Model.MaxCount > 0 ? "No shared rows" : "No rows";
            _header.Show(View.Count > 0 && (_panel.Model.Options is not ListDrawerSettingsAttribute ||
                                            _panel.FiltersVisible));
            for (var i = 0; i < _columns.Length; i++)
            {
                var suffix = _columns[i] != View.SortBy ? "" : View.Descending ? " ↓" : " ↑";
                ((TextElement)_titles[i]).text = _columns[i].Title + suffix;
            }

            if (rebuild || !_visible.Select(row => row.Index).SequenceEqual(View.Visible))
            {
                Clear();
                foreach (var index in View.Visible)
                {
                    var row = new CollectionRow(_panel, this, index, _columns);
                    _visible.Add(row);
                    _rows.Add(row.Root);
                    row.Layout(_stack);
                }
            }

            RefreshStatus();
            RefreshSelection();
        }

        internal void RefreshStatus()
        {
            foreach (var row in _visible)
                row.Refresh();
        }

        internal void RefreshSelection()
        {
            var selected = 0;
            foreach (var row in _visible)
            {
                var active = Selection.Contains(row.Index);
                if (active)
                    selected++;
                row.SetSelected(active);
            }
            _check.SetValueWithoutNotify(selected > 0 && selected == _visible.Count);
            _check.showMixedValue = selected > 0 && selected < _visible.Count;
        }

        internal void Clear()
        {
            EndDrag();
            _visible.Clear();
            if (_rows.panel != null && _rows.childCount > 0)
                _rows.Unbind();
            _rows.Clear();
        }

        internal int Drag(float y)
        {
            EndDrag();
            if (_visible.Count == 0)
                return -1;

            var target = _visible.FirstOrDefault(row => y < row.Root.worldBound.center.y);
            _destination = target ?? _visible[^1];
            _destination.Root.AddToClassList(target == null ? "usp-c-drop-after" : "usp-c-drop-before");
            return target?.Index ?? _destination.Index + 1;
        }

        internal void EndDrag()
        {
            if (_destination == null)
                return;
            _destination.Root.RemoveFromClassList("usp-c-drop-before");
            _destination.Root.RemoveFromClassList("usp-c-drop-after");
            _destination = null;
        }
    }
}
