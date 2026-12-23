using System;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class CollectionRow
    {
        private readonly CollectionPanel _panel;
        private readonly CollectionColumn[] _columns;
        private readonly Toggle _check = new() { tooltip = "Select row · Shift selects a range" };
        private readonly VisualElement _gutter = new VisualElement().Class("usp-c-gutter");
        private readonly VisualElement _cells = new VisualElement().Class("usp-c-cells");
        private readonly Label _caption;
        private readonly Label _warning = new Label().Class("usp-danger").Class("usp-c-note");
        private readonly VisualElement _issues;
        private readonly VisualElement _grip = new VisualElement { focusable = true }.Class("usp-c-grip");
        private readonly CollectionGrid _grid;
        private bool _stack;
        private bool _shift;
        private bool _full;
        private bool _details;
        private Vector2 _start;
        private int _before = -1;

        private CollectionModel Model => _panel.Model;
        private CollectionSelection Selection => _panel.Selection;
        private bool Table => _columns[0].Member != null;
        internal VisualElement Root { get; } = new VisualElement().Class("usp-c-row");
        internal int Index { get; }

        internal CollectionRow(CollectionPanel panel, CollectionGrid grid, int index, CollectionColumn[] columns)
        {
            _panel = panel;
            _grid = grid;
            _columns = columns;
            Index = index;
            Root.name = $"collection-row-{index}";
            Root.EnableInClassList("usp-c-odd", index % 2 == 1);

            _gutter.Add(_check);
            _gutter.Add(_grip);
            _gutter.RegisterCallback<KeyDownEvent>(panel.Shortcut);
            _gutter.AddManipulator(new ContextualMenuManipulator(Menu));
            _check.RegisterCallback<PointerDownEvent>(evt => _shift = evt.shiftKey, TrickleDown.TrickleDown);
            _check.RegisterValueChangedCallback(evt =>
            {
                Selection.Change(panel.View, index, evt.newValue, _shift);
                _shift = false;
                panel.Select();
            });
            if (Model.Options.ShowIndex)
                _grip.Add(new Label(index.ToString()).Class("usp-c-index"));
            else
                _gutter.style.width = 38;
            var lines = new VisualElement().Class("usp-c-bars");
            for (var i = 0; i < 3; i++)
                lines.Add(new VisualElement().Class("usp-c-dash"));
            _grip.Add(lines);
            _grip.RegisterCallback<PointerDownEvent>(Begin);
            _grip.RegisterCallback<PointerMoveEvent>(Drag);
            _grip.RegisterCallback<PointerUpEvent>(End);
            _grip.RegisterCallback<PointerCaptureOutEvent>(_ => Cancel());

            var main = new VisualElement().Class("usp-c-line");
            if (Table || Model.IsMap)
                main.name = "usp:" + Model.Path(index);
            main.Add(_gutter);
            var content = new VisualElement().Class("usp-c-grow");
            if (Model.Options is ListDrawerSettingsAttribute { ShowElementLabels: true })
            {
                _caption = new Label().Class("usp-section");
                content.Add(_caption);
            }
            content.Add(_cells);
            if (Table)
            {
                _issues = new VisualElement();
                Model.Node.Session.AddIssues(Model.Node.Element(index), _issues);
                content.Add(_issues);
            }
            content.Add(_warning);
            main.Add(content);
            Root.Add(main);
        }

        private void Begin(PointerDownEvent evt)
        {
            if (evt.button != 0)
                return;
            _start = evt.position;
            _grip.Focus();
            _grip.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void EnsureSelected(bool dragging = false)
        {
            if (Selection.Rows.Contains(Index))
                return;
            Selection.Clear();
            Selection.Change(_panel.View, Index, true, false);
            if (dragging)
                _grid.RefreshSelection();
            else
                _panel.Select();
        }

        private void Drag(PointerMoveEvent evt)
        {
            if (!_grip.HasPointerCapture(evt.pointerId) || !_panel.View.CanMove)
                return;
            if (_before < 0 && ((Vector2)evt.position - _start).sqrMagnitude < 16)
                return;
            EnsureSelected(true);
            _before = _grid.Drag(evt.position.y);
            evt.StopPropagation();
        }

        private void End(PointerUpEvent evt)
        {
            if (evt.button != 0 || !_grip.HasPointerCapture(evt.pointerId))
                return;
            var before = _before;
            _grip.ReleasePointer(evt.pointerId);
            Cancel();
            if (before >= 0)
                _panel.Move(before);
            else
            {
                Selection.Change(_panel.View, Index, !Selection.Rows.Contains(Index), evt.shiftKey);
                _panel.Select();
            }
            evt.StopPropagation();
        }

        private void Cancel()
        {
            if (_before >= 0)
                _panel.Select();
            _before = -1;
            _grid.EndDrag();
        }

        private void Menu(ContextualMenuPopulateEvent evt)
        {
            EnsureSelected();
            if (Table)
                evt.menu.AppendAction(_details ? "Show columns" : "Show full row", _ =>
                {
                    _details = !_details;
                    Refresh();
                });
            evt.menu.AppendAction("Copy", _ => _panel.Copy());
            if (_panel.CanPaste)
                evt.menu.AppendAction("Paste at end", _ => _panel.Paste());
            if (Model.CanAdd)
                evt.menu.AppendAction("Duplicate", _ => _panel.Duplicate());
            if (_panel.View.CanMove)
            {
                evt.menu.AppendAction("Move to start", _ => _panel.Move(0));
                evt.menu.AppendAction("Move to end", _ => _panel.Move(Model.Count));
            }
            if (Model.CanRemove)
                evt.menu.AppendAction("Remove", _ => _panel.Remove());
            evt.StopPropagation();
        }

        private bool FullRow()
        {
            if (!Table)
                return false;
            if (_details)
                return true;
            for (var i = 0; i < Model.Node.Count; i++)
                if (Model.Read(i, Index) == null)
                    return true;

            var session = Model.Node.Session;
            var path = Model.Path(Index);
            if (!session.IsRevealed(path))
                return false;
            foreach (var column in _columns)
                if (session.IsRevealed(path + "." + column.Member.Name))
                    return false;
            return true;
        }

        private void Draw(bool full)
        {
            _full = full;
            _issues?.Show(!full);
            if (_cells.panel != null && _cells.childCount != 0)
                _cells.Unbind();
            _cells.Clear();
            var node = Model.Node;
            if (full)
                _cells.Add(node.Session.Draw(node.Element(Index)).Class("usp-c-grow"));
            else
                foreach (var column in _columns)
                {
                    var cell = new VisualElement().Class("usp-c-cell");
                    var item = column.Cell(node, Index, Model.IsMap);
                    cell.Add(new Label(column.Title).Class("usp-muted").Class("usp-c-caption"));
                    var type = item.ValueType;
                    var compact = Model.Options is not ListDrawerSettingsAttribute || type.IsPrimitive ||
                                  type.IsEnum || type == typeof(string) || type.Namespace == "UnityEngine" ||
                                  typeof(UnityEngine.Object).IsAssignableFrom(type);
                    cell.Add(node.Session.Draw(item, compact));
                    _cells.Add(cell);
                }
            Layout(_stack);
            // При перелистывании инспектор уже привязан. Новым PropertyField
            // привязка требуется отдельно, как при раскрытии вложенного объекта.
            if (_cells.panel != null)
                _cells.Bind(node.SerializedObject);
        }

        internal void Layout(bool stack)
        {
            _stack = stack;
            _cells.EnableInClassList("usp-c-stack", stack);
            if (_full)
                return;
            for (var i = 0; i < _cells.childCount; i++)
            {
                var cell = _cells[i];
                cell[0].Show(stack);
                cell.style.flexGrow = stack ? 0f : _columns[i].Width;
                cell.style.flexBasis = stack ? new StyleLength(StyleKeyword.Auto) : new StyleLength(0f);
            }
        }

        internal void Refresh()
        {
            var full = FullRow();
            if (_cells.childCount == 0 || _full != full)
                Draw(full);
            if (_caption != null)
            {
                var label = ((ListDrawerSettingsAttribute)Model.Options).ElementLabel;
                var item = Model.Read(0, Index);
                _caption.text = item != null && !string.IsNullOrEmpty(label) &&
                                MemberCache.TryRead(item, label, out var value, out _)
                    ? value?.ToString() ?? "(null)" : $"Element {Index}";
            }
            var invalid = Model.HasError(Index);
            Root.EnableInClassList("usp-c-error", invalid);
            var message = Model.Ignored(Index);
            _warning.text = message ?? string.Empty;
            _warning.Show(message != null && !Model.Node.Session.HasErrors(Model.Path(Index) + ".key"));
            _grip.EnableInClassList("usp-c-draggable", _panel.View.CanMove);
            _grip.tooltip = _panel.View.CanMove
                ? $"Row {Index} · drag to reorder, right-click for actions"
                : $"Row {Index} · right-click for actions";
        }

        internal void SetSelected(bool selected)
        {
            _check.SetValueWithoutNotify(selected);
            Root.EnableInClassList("usp-c-selected", selected);
        }
    }
}
