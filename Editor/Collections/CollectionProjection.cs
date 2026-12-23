using System;
using System.Collections.Generic;

namespace Unispect.Editor
{
    // Здесь хранятся только исходные индексы. Обычная страница без фильтра и
    // сортировки не требует ни перебора коллекции, ни массива её размера.
    internal sealed class CollectionProjection
    {
        private readonly CollectionModel _model;
        private int[] _order;

        internal CollectionColumn SortBy { get; private set; }
        internal bool Descending { get; private set; }
        internal bool OnlyErrors { get; set; }
        internal string Query { get; set; } = string.Empty;
        internal int Page { get; set; }
        internal int PageSize { get; private set; }
        internal int Count => _order?.Length ?? _model.Count;
        internal int Pages => Count == 0 ? 1 : (Count - 1) / PageSize + 1;
        internal bool CanMove => _model.CanReorder && _order == null && string.IsNullOrWhiteSpace(Query);
        internal int First => Page * PageSize;
        internal int Last => Math.Min(First + PageSize, Count);
        internal IEnumerable<int> Visible => Range(First, Last);

        internal CollectionProjection(CollectionModel model)
        {
            _model = model;
            OnlyErrors = model.Options.ShowOnlyInvalid;
            PageSize = Math.Clamp(model.Options.PageSize, 1, 500);
            Refresh();
        }

        private static int Compare(object left, object right)
        {
            if (ReferenceEquals(left, right))
                return 0;
            if (left == null || right == null)
                return left == null ? -1 : 1;
            if (left is IComparable comparable && left is not string && left.GetType() == right.GetType())
                return comparable.CompareTo(right);
            return StringComparer.OrdinalIgnoreCase.Compare(left.ToString(), right.ToString());
        }

        private bool MatchesSession(int index)
        {
            var node = _model.Node;
            if (!_model.IsMap)
                return node.Session.Matches(node.Element(index));
            return node.Session.Matches(node.DictionaryPart(index, true)) ||
                   node.Session.Matches(node.DictionaryPart(index, false));
        }

        internal static int RevealIndex(string collectionPath, string path)
        {
            var prefix = collectionPath + ".Array.data[";
            if (path == null || !path.StartsWith(prefix, StringComparison.Ordinal))
                return -1;
            var end = path.IndexOf(']', prefix.Length);
            if (end < 0 || (end + 1 < path.Length && path[end + 1] != '.'))
                return -1;
            var digits = path.Substring(prefix.Length, end - prefix.Length);
            return int.TryParse(digits, out var index) && index >= 0 ? index : -1;
        }

        internal void Refresh()
        {
            if (_model.MultipleMaps)
                return;
            var session = _model.Node.Session;
            var global = !string.IsNullOrEmpty(session.Query) && !session.IsRevealed(_model.Node.Path);
            var query = Query.Trim();
            _order = null;
            if (global || query.Length != 0 || OnlyErrors || SortBy != null)
            {
                var indices = new List<int>();
                for (var index = 0; index < _model.Count; index++)
                {
                    if (OnlyErrors && !_model.HasError(index))
                        continue;
                    if (global && !MatchesSession(index) && !CollectionSearch.Matches(_model, index, session.Query))
                        continue;
                    if (CollectionSearch.Matches(_model, index, query))
                        indices.Add(index);
                }
                _order = indices.ToArray();
                if (SortBy != null)
                {
                    var keys = new object[_model.Count];
                    foreach (var index in _order)
                        keys[index] = SortBy.Key(_model, index);
                    Array.Sort(_order, (a, b) =>
                    {
                        var comparison = Descending ? Compare(keys[b], keys[a]) : Compare(keys[a], keys[b]);
                        return comparison != 0 ? comparison : a.CompareTo(b);
                    });
                }
            }

            Page = Math.Clamp(Page, 0, Pages - 1);
        }

        internal void Sort(CollectionColumn column)
        {
            if (!column.CanSort)
                return;
            if (SortBy == column && Descending)
            {
                SortBy = null;
                Descending = false;
            }
            else
            {
                Descending = SortBy == column;
                SortBy = column;
            }
            Page = 0;
        }

        internal void SetPageSize(int size)
        {
            var first = First;
            PageSize = Math.Clamp(size, 1, 500);
            Page = first / PageSize;
        }

        internal void Reset()
        {
            OnlyErrors = false;
            Query = string.Empty;
            SortBy = null;
            Descending = false;
            Page = 0;
        }

        internal void Show(int index)
        {
            var position = Position(index);
            if (position >= 0)
                Page = position / PageSize;
        }

        internal int Position(int index) => _order == null ? index : Array.IndexOf(_order, index);

        internal IEnumerable<int> Range(int start, int end)
        {
            for (var i = start; i < end; i++)
                yield return _order?[i] ?? i;
        }
    }

    internal sealed class CollectionSelection
    {
        private int _anchor = -1;

        internal HashSet<int> Rows { get; } = new();

        internal void Clear()
        {
            Rows.Clear();
            _anchor = -1;
        }

        internal void Change(CollectionProjection view, int index, bool selected, bool extend)
        {
            if (extend && _anchor >= 0)
            {
                var a = view.Position(_anchor);
                var b = view.Position(index);
                if (a >= 0 && b >= 0)
                {
                    var range = view.Range(Math.Min(a, b), Math.Max(a, b) + 1);
                    if (selected)
                        Rows.UnionWith(range);
                    else
                        Rows.ExceptWith(range);
                    return;
                }
            }

            if (selected)
                Rows.Add(index);
            else
                Rows.Remove(index);
            _anchor = index;
        }
    }
}
