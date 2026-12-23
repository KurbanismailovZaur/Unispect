using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal static partial class CollectionView
    {
        private const string Styles = "Packages/com.codomaster.unispect/Editor/Collections/Collection.uss";
        private static StyleSheet _sheet;

        internal static VisualElement Create(MemberNode node)
        {
            try
            {
                var panel = new CollectionPanel(new CollectionModel(node));
                if (!_sheet)
                    _sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Styles);
                if (_sheet)
                    panel.Root.styleSheets.Add(_sheet);
                return panel.Root;
            }
            catch (Exception exception)
            {
                return new HelpBox(exception.GetBaseException().Message, HelpBoxMessageType.Error);
            }
        }

        internal static T Class<T>(this T element, string name) where T : VisualElement
        {
            element.AddToClassList(name);
            return element;
        }

        internal static void Show(this VisualElement element, bool visible) =>
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        internal static Button Action(string text, string tooltip, Action clicked) =>
            new Button(clicked) { text = text, tooltip = tooltip };
    }

    internal sealed class CollectionPanel
    {
        internal const int CompactLimit = 5;

        private readonly VisualElement _body = new();
        private readonly HelpBox _error = new(string.Empty, HelpBoxMessageType.Error);
        private readonly CollectionToolbar _toolbar;
        private readonly CollectionGrid _grid;
        private readonly CollectionEdits _edits;
        private string _reveal;
        private string _global;
        private bool _delayed;
        private bool _rebuild;

        internal VisualElement Root { get; } = new VisualElement { name = "unispect-collection" }.Class("usp-card");
        internal CollectionModel Model { get; }
        internal CollectionProjection View { get; }
        internal CollectionSelection Selection { get; } = new();
        internal bool Expanded { get; set; }
        internal bool ShowFilters { get; set; }
        internal bool FiltersVisible => ShowFilters || Model.Count > CompactLimit || View.OnlyErrors ||
                                        !string.IsNullOrEmpty(View.Query);
        internal bool HasSelection => Selection.Rows.Count > 0;
        internal bool CanPaste => CollectionRows.Clipboard?.CanPaste(Model) == true;

        internal CollectionPanel(CollectionModel model)
        {
            Model = model;
            View = new CollectionProjection(model);
            _edits = new CollectionEdits(model);
            Expanded = Model.Options.AlwaysExpanded || Model.Options.Expanded;
            ShowFilters = Model.Options.ShowOnlyInvalid;

            _toolbar = new CollectionToolbar(this);
            _grid = new CollectionGrid(this);
            Root.Add(_toolbar.Header);
            Root.Add(_error);
            Root.Add(_body);
            _error.Show(false);
            _body.Add(_toolbar.Filters);
            _body.Add(_toolbar.Actions);
            _body.Add(_grid.Root);
            _body.Add(_toolbar.Footer);

            if (model.MultipleMaps)
            {
                Root.Add(new HelpBox("Inspect one object at a time to edit dictionaries safely.",
                    HelpBoxMessageType.Info));
                Expanded = false;
                _toolbar.Header.SetEnabled(false);
            }

            Root.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                if (evt.target != Root)
                    return;
                CollectionRows.ClipboardChanged += OnClipboardChanged;
                model.Node.Session.Navigated += Navigate;
                OnClipboardChanged();
            });
            Root.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                if (evt.target != Root)
                    return;
                CollectionRows.ClipboardChanged -= OnClipboardChanged;
                model.Node.Session.Navigated -= Navigate;
            });
            _grid.Root.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (_delayed)
                    Root.schedule.Execute(OnRefresh);
            });
            model.Node.Session.BindRefresh(Root, OnRefresh);
        }

        private void OnClipboardChanged() => _toolbar.RefreshSelection();

        private void Navigate(string path)
        {
            var index = CollectionProjection.RevealIndex(Model.Node.Path, path);
            if (index < 0 || index >= Model.Count || Expanded && View.Visible.Contains(index))
                return;
            Expanded = true;
            View.Reset();
            Selection.Clear();
            Render(index);
        }

        private void Error(Exception exception)
        {
            _error.text = exception.GetBaseException().Message;
            _error.Show(true);
        }

        private void OnRefresh()
        {
            try
            {
                var session = Model.Node.Session;
                var count = Model.Count;
                Model.Refresh();
                if (!string.IsNullOrEmpty(session.Query) && !Model.MultipleMaps) session.MatchingRows(Model);
                var changed = count != Model.Count || _global != session.Query;
                if (_global != session.Query)
                {
                    View.Page = 0;
                    if (!string.IsNullOrEmpty(session.Query) && session.Matches(Model.Node))
                        Expanded = true;
                }
                _global = session.Query;
                if (changed)
                    Selection.Clear();

                var reveal = -1;
                if (_reveal != session.RevealPath)
                {
                    _reveal = session.RevealPath;
                    reveal = CollectionProjection.RevealIndex(Model.Node.Path, _reveal);
                    if (session.IsRevealed(Model.Node.Path))
                        Expanded = true;
                    if (reveal >= 0)
                    {
                        View.Reset();
                        Selection.Clear();
                    }
                }

                // Пока пользователь печатает, фильтр или сортировка не должны
                // вынимать из панели редактируемое поле вместе с фокусом.
                _delayed = !changed && reveal < 0 && _grid.HasFocus && Expanded;
                if (_delayed)
                    _grid.RefreshStatus();
                else
                    Render(reveal);
            }
            catch (Exception exception)
            {
                Error(exception);
            }
        }

        private void Edit(Action action)
        {
            _error.Show(false);
            try
            {
                var count = Model.Count;
                Model.Refresh();
                if (count != Model.Count)
                {
                    Selection.Clear();
                    throw new InvalidOperationException("The collection changed. Select the rows again.");
                }
                action();
            }
            catch (Exception exception)
            {
                Error(exception);
            }
            Render();
        }

        private void Changed(int first, int count = 0)
        {
            Selection.Clear();
            if (count > 0)
                Selection.Rows.UnionWith(Enumerable.Range(first, count));
            View.Reset();
            View.Page = Math.Max(0, first) / View.PageSize;
            _rebuild = true;
        }

        internal void Render(int show = -1, bool refresh = true)
        {
            try
            {
                _body.Show(Expanded && !Model.MultipleMaps);
                if (Expanded && !Model.MultipleMaps)
                {
                    if (refresh)
                        View.Refresh();
                    if (refresh && HasSelection && View.Count < Model.Count)
                        Selection.Rows.IntersectWith(View.Range(0, View.Count));
                    if (show >= 0 && show < Model.Count)
                        View.Show(show);
                    _grid.Display(_rebuild);
                }
                else
                    _grid.Clear();
                _rebuild = false;
                _toolbar.Refresh();
            }
            catch (Exception exception)
            {
                Error(exception);
            }
        }

        internal void Filter(string query, bool errors)
        {
            View.Query = query ?? string.Empty;
            View.OnlyErrors = errors;
            View.Page = 0;
            Selection.Clear();
            Render();
        }

        internal void Select()
        {
            _toolbar.RefreshSelection();
            _grid.RefreshSelection();
        }

        internal void Add(object key = null) => Edit(() =>
        {
            var first = Model.Count;
            _edits.Add(key);
            Changed(first);
        });

        internal void Resize(int size) => Edit(() =>
        {
            _edits.Resize(size);
            Changed(Model.Count - 1);
        });

        internal void Copy() => Edit(() => CollectionRows.Clipboard = _edits.Copy(Selection.Rows));

        internal void Paste() => Edit(() =>
        {
            Expanded = true;
            var first = Model.Count;
            _edits.Paste(CollectionRows.Clipboard);
            Changed(first, Model.Count == Model.MaxCount ? CollectionRows.Clipboard.Count : 0);
        });

        internal void Duplicate() => Edit(() =>
        {
            var first = _edits.Duplicate(Selection.Rows);
            Changed(first, Selection.Rows.Count);
        });

        internal void Remove() => Edit(() =>
        {
            var first = Selection.Rows.Min();
            _edits.Remove(Selection.Rows);
            Changed(Math.Min(first, Model.Count - 1));
        });

        internal void Move(int before) => Edit(() =>
        {
            var first = _edits.Move(Selection.Rows, before);
            Changed(first, Selection.Rows.Count);
        });

        internal void Shortcut(KeyDownEvent evt)
        {
            if (evt.actionKey && evt.keyCode == KeyCode.A)
            {
                Selection.Rows.UnionWith(View.Range(0, View.Count));
                Select();
            }
            else if (evt.actionKey && evt.keyCode == KeyCode.C && HasSelection)
                Copy();
            else if (evt.actionKey && evt.keyCode == KeyCode.V && CanPaste)
                Paste();
            else if (evt.actionKey && evt.keyCode == KeyCode.D && HasSelection && Model.CanAdd)
                Duplicate();
            else if (evt.keyCode == KeyCode.Delete && HasSelection && Model.CanRemove)
                Remove();
            else
                return;
            evt.StopPropagation();
        }
    }
}
