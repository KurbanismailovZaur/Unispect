using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class CollectionToolbar
    {
        private readonly CollectionPanel _panel;
        private readonly Foldout _fold;
        private readonly IntegerField _size = new() { name = "collection-size", isDelayed = true };
        private readonly ToolbarSearchField _search = new() { name = "collection-search", placeholderText = "Filter rows" };
        private readonly Toggle _errors = new() { name = "collection-errors", text = "Errors" };
        private readonly VisualElement _filterBar = new VisualElement { name = "collection-filters" }.Class("usp-bar");
        private readonly Label _mixed = new();
        private readonly Label _selected = new();
        private readonly ObjectField _key;
        private readonly Label _count = new();
        private readonly IntegerField _page = new() { name = "collection-page", isDelayed = true };
        private readonly Label _pages = new();
        private readonly Button _previous;
        private readonly Button _next;
        private readonly Button _add;
        private readonly Button _filter;
        private readonly Button _paste;
        private readonly Button _all;
        private IVisualElementScheduledItem _pending;

        private CollectionModel Model => _panel.Model;
        private CollectionProjection View => _panel.View;

        internal VisualElement Header { get; } = new VisualElement().Class("usp-bar").Class("usp-c-header");
        internal VisualElement Filters { get; } = new();
        internal VisualElement Actions { get; } = new VisualElement().Class("usp-bar");
        internal VisualElement Footer { get; } = new VisualElement().Class("usp-bar");

        internal CollectionToolbar(CollectionPanel panel)
        {
            _panel = panel;
            var options = Model.Options;
            var title = Model.Node.Label;
            if (options.AlwaysExpanded)
                Header.Add(new Label(title).Class("usp-section").Class("usp-c-grow"));
            else
            {
                _fold = new Foldout { text = title, value = panel.Expanded };
                _fold.RegisterValueChangedCallback(evt =>
                {
                    if (evt.target != _fold) return;
                    Model.Node.Session.EndReveal();
                    panel.Expanded = evt.newValue;
                    panel.Render();
                });
                Header.Add(_fold.Class("usp-c-grow"));
            }

            _filter = CollectionView.Action("Filter", "Show search, error filtering and sorting", () =>
            {
                panel.ShowFilters = !panel.ShowFilters;
                if (!panel.ShowFilters)
                {
                    View.Reset();
                    panel.Filter(string.Empty, false);
                }
                else
                {
                    panel.Render();
                    if (options.Searchable)
                        _search.Focus();
                }
            });
            _filter.name = "collection-filter";
            Header.Add(_filter);
            var picker = Model.IsMap && !Model.NativeMap && typeof(Object).IsAssignableFrom(Model.KeyType);
            if (!options.HideSize)
            {
                _size.tooltip = "Size of the shared prefix. Each object's extra rows are preserved.";
                _size.SetEnabled(Model.CanAdd && Model.CanRemove && !picker);
                _size.RegisterValueChangedCallback(evt => panel.Resize(evt.newValue));
                Header.Add(_size.Class("usp-c-size"));
            }

            _add = CollectionView.Action("+", "Append one row to each object", () =>
            {
                panel.Expanded = true;
                var count = Model.Count;
                panel.Add(_key?.value);
                if (Model.Count > count && _key != null)
                    _key.value = null;
            }).Class("usp-icon");
            _add.name = "collection-add";
            _paste = CollectionView.Action("Paste", "Append copied rows (Ctrl/Cmd+V)", panel.Paste);
            _paste.name = "collection-paste";
            if (Model.CanAdd)
            {
                Header.Add(_paste);
                if (picker)
                {
                    _key = new ObjectField { objectType = Model.KeyType, tooltip = "Choose a unique key" };
                    _key.RegisterValueChangedCallback(evt => _add.SetEnabled(evt.newValue));
                    _add.SetEnabled(false);
                    Header.Add(_key.Class("usp-c-grow"));
                }
                Header.Add(_add);
            }

            Filters.Add(_mixed.Class("usp-muted").Class("usp-c-note"));
            Filters.Add(_filterBar);
            if (options.Searchable)
            {
                _search.tooltip = "Search row values, object names and nested fields";
                _search.RegisterValueChangedCallback(_ =>
                {
                    if (_search.panel == null || Model.Count < 250)
                    {
                        _pending?.Pause();
                        panel.Filter(_search.value, _errors.value);
                    }
                    else
                    {
                        View.Query = _search.value ?? string.Empty;
                        _pending ??= _search.schedule.Execute(() => panel.Filter(_search.value, _errors.value));
                        _pending.ExecuteLater(130);
                    }
                });
                _filterBar.Add(_search.Class("usp-c-grow"));
            }
            _errors.tooltip = "Show only rows with validation errors or ignored dictionary keys";
            _errors.RegisterValueChangedCallback(evt => panel.Filter(_search.value, evt.newValue));
            _filterBar.Add(_errors);
            _filterBar.Add(_count.Class("usp-muted"));

            Actions.Add(_selected.Class("usp-section"));
            _all = CollectionView.Action("All", "Select every matching row across pages", () =>
            {
                panel.Selection.Rows.UnionWith(View.Range(0, View.Count));
                panel.Select();
            });
            Actions.Add(_all);
            Actions.Add(CollectionView.Action("Copy", "Copy selected rows (Ctrl/Cmd+C)", panel.Copy));
            if (Model.CanAdd)
                Actions.Add(CollectionView.Action("Duplicate", "Duplicate selected rows (Ctrl/Cmd+D)", panel.Duplicate));
            if (Model.CanRemove)
                Actions.Add(CollectionView.Action("Remove", "Remove selected rows (Delete)", panel.Remove)
                    .Class("usp-danger"));
            Actions.Add(CollectionView.Action("Clear", "Clear selection", () =>
            {
                panel.Selection.Clear();
                panel.Select();
            }));
            Actions.RegisterCallback<KeyDownEvent>(panel.Shortcut);

            _previous = CollectionView.Action("<", "Previous page", () => GoTo(View.Page - 1));
            _next = CollectionView.Action(">", "Next page", () => GoTo(View.Page + 1));
            _previous.name = "collection-previous";
            _next.name = "collection-next";
            Footer.Add(_previous.Class("usp-icon"));
            _page.RegisterValueChangedCallback(evt => GoTo(evt.newValue - 1));
            Footer.Add(_page.Class("usp-c-size"));
            Footer.Add(_pages.Class("usp-muted"));
            Footer.Add(_next.Class("usp-icon"));

            var sizes = new List<int> { 10, 20, 50, 100, View.PageSize }.Distinct().OrderBy(i => i).ToList();
            var size = new PopupField<int>(sizes, sizes.IndexOf(View.PageSize), n => $"{n} / page");
            size.RegisterValueChangedCallback(evt =>
            {
                View.SetPageSize(evt.newValue);
                panel.Render(refresh: false);
            });
            Footer.Add(size.Class("usp-c-page-size"));
        }

        private void GoTo(int page)
        {
            View.Page = Math.Clamp(page, 0, View.Pages - 1);
            _panel.Render(refresh: false);
        }

        internal void RefreshSelection()
        {
            var count = _panel.Selection.Rows.Count;
            _selected.text = $"{count} selected";
            Actions.Show(count > 0);
            _all.Show(count < View.Count && View.Pages > 1);
            _paste.Show(_panel.CanPaste);
        }

        internal void Refresh()
        {
            _fold?.SetValueWithoutNotify(_panel.Expanded);
            _filter.Show(_panel.Expanded && Model.Count > 0 && Model.Count <= CollectionPanel.CompactLimit);
            _filter.EnableInClassList("usp-accent", _panel.FiltersVisible);
            _filterBar.Show(_panel.FiltersVisible);
            _filter.tooltip = _panel.FiltersVisible
                ? "Clear filters and hide search" : "Show search, error filtering and sorting";
            _size.SetValueWithoutNotify(Model.Count);
            _size.showMixedValue = Model.Count != Model.MaxCount;
            _mixed.Show(Model.Count != Model.MaxCount);
            if (Model.Count != Model.MaxCount)
                _mixed.text = $"{Model.Count} shared rows · sizes {Model.Count}–{Model.MaxCount}. " +
                              "Extra rows are kept. Add and Paste append to each object separately.";

            _search.SetValueWithoutNotify(View.Query);
            _errors.SetValueWithoutNotify(View.OnlyErrors);
            _count.text = View.Count < Model.Count ? $"{View.Count} / {Model.Count}" :
                View.Count == 1 ? "1 row" : $"{View.Count} rows";
            _page.SetValueWithoutNotify(View.Page + 1);
            _pages.text = $"/ {View.Pages}";
            _previous.SetEnabled(View.Page > 0);
            _next.SetEnabled(View.Page + 1 < View.Pages);
            Footer.Show(View.Pages > 1 || Model.Count > 10 || View.PageSize != Math.Clamp(Model.Options.PageSize, 1, 500));
            RefreshSelection();
        }
    }
}
