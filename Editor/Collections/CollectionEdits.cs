using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Unispect.Editor
{
    internal sealed class CollectionEdits
    {
        private readonly CollectionModel _model;

        internal CollectionEdits(CollectionModel model) => _model = model;

        private int[] Checked(IEnumerable<int> indices)
        {
            var rows = indices.Distinct().OrderBy(i => i).ToArray();
            if (rows.Length == 0 || rows[0] < 0 || rows[^1] >= _model.Count)
                throw new InvalidOperationException("The selected rows are no longer available.");
            return rows;
        }

        // Не присваиваем arraySize сразу нескольким целям. Unity может заполнить
        // отличающиеся строки значениями первой цели. Сначала готовим все результаты.
        private void EditLists(string action, Action<int, List<object>> edit)
        {
            var node = _model.Node;
            var results = new IList[node.Count];
            for (var i = 0; i < node.Count; i++)
            {
                var old = _model.List(i);
                var rows = new List<object>(old?.Count ?? 0);
                if (old != null)
                    foreach (var item in old)
                        rows.Add(item);

                edit(i, rows);
                var type = old?.GetType() ?? node.ValueType;
                var copy = results[i] = CollectionValues.NewList(type, _model.ItemType, rows.Count);
                for (var j = 0; j < rows.Count; j++)
                {
                    if (type.IsArray)
                        copy[j] = rows[j];
                    else
                        copy.Add(rows[j]);
                }
            }

            if (!node.Set(i => results[i], action))
                throw new InvalidOperationException("The list is no longer editable.");
            _model.Refresh();
        }

        private void EditNativeMap(string action, Action<SerializedProperty> edit)
        {
            var node = _model.Node;
            var serialized = node.SerializedObject;
            if (!Conditions.CanEdit(node))
                throw new InvalidOperationException("The dictionary is no longer editable.");
            using var property = node.Property;
            if (property == null || !property.isArray || property.arraySize != _model.Count)
                throw new InvalidOperationException("The dictionary changed. Select the rows again.");

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            try
            {
                Undo.RegisterCompleteObjectUndo(node.Targets, action);
                edit(property);
                Undo.SetCurrentGroupName(action);
                serialized.ApplyModifiedProperties();
                serialized.Update();
                node.NotifyChanged();
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                serialized.Update();
                node.Session.Refresh();
                _model.Refresh();
                throw;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }

            _model.Refresh();
        }

        private void EditReflectedMap(string action, HashSet<int> remove, DictionaryEntry[] append)
        {
            var old = _model.Dictionary;
            var copy = CollectionValues.NewMap(old?.GetType() ?? _model.Node.ValueType,
                _model.KeyType, _model.ItemType, old);
            if (old != null)
            {
                var index = 0;
                foreach (DictionaryEntry pair in old)
                {
                    if (remove == null || !remove.Contains(index))
                        copy.Add(pair.Key, pair.Value);
                    index++;
                }
            }
            var keys = new MapKeys(_model.KeyType, copy, false);
            foreach (var row in append)
                copy.Add(keys.Next(row.Key), row.Value);

            if (!_model.Node.Set(_ => copy, action))
                throw new InvalidOperationException("The dictionary is no longer editable.");
            _model.Refresh();
        }

        private void AppendNative(SerializedProperty property, DictionaryEntry[] rows)
        {
            var original = _model.Node.Read(0) as IDictionary;
            var used = CollectionValues.NewMap(_model.Node.ValueType, _model.KeyType, _model.ItemType, original);
            object marker = _model.ItemType.IsValueType ? Activator.CreateInstance(_model.ItemType) : null;
            for (var i = 0; i < property.arraySize; i++)
            {
                using var item = property.GetArrayElementAtIndex(i);
                using var key = item.FindPropertyRelative("key");
                var value = NativeEntry.Read(key, _model.KeyType);
                if (value != null)
                    used[value] = marker;
            }

            var keys = new MapKeys(_model.KeyType, used, true);
            var position = property.arraySize;
            property.arraySize += rows.Length;
            foreach (var row in rows)
            {
                using var item = property.GetArrayElementAtIndex(position++);
                using var key = item.FindPropertyRelative("key");
                using var value = item.FindPropertyRelative("value");
                var next = keys.Next(row.Key);
                if (next != null)
                    used[next] = marker;
                NativeEntry.Write(key, next);
                NativeEntry.Write(value, row.Value);
            }
        }

        private void Insert(string action, int count, int? before, CollectionRows source, object key)
        {
            if (!_model.CanAdd || count <= 0)
                throw new InvalidOperationException("Adding rows is disabled.");

            if (_model.IsMap)
            {
                var rows = source?.Materialize(_model, 0) ?? Enumerable.Range(0, count)
                    .Select(_ => new DictionaryEntry(key, CollectionValues.Default(_model.ItemType))).ToArray();
                if (_model.NativeMap)
                    EditNativeMap(action, property => AppendNative(property, rows));
                else
                    EditReflectedMap(action, null, rows);
                return;
            }

            EditLists(action, (target, list) =>
            {
                var rows = source?.Materialize(_model, target);
                var items = new object[count];
                for (var i = 0; i < count; i++)
                    items[i] = rows == null ? CollectionValues.Default(_model.ItemType) : rows[i].Value;
                list.InsertRange(before ?? list.Count, items);
            });
        }

        internal void Resize(int size)
        {
            if (size < 0)
                throw new ArgumentOutOfRangeException(nameof(size), "Size cannot be negative.");
            if (size > _model.Count)
                Insert("Resize collection", size - _model.Count, _model.Count, null, null);
            else if (size < _model.Count)
                Remove(Enumerable.Range(size, _model.Count - size));
        }

        internal void Add(object key = null) => Insert("Add row", 1, null, null, key);

        internal CollectionRows Copy(IEnumerable<int> indices) => new(_model, Checked(indices));

        internal void Paste(CollectionRows rows)
        {
            if (rows != null && !rows.CompatibleStorage(_model))
                throw new InvalidOperationException("Paste into another SerializeReference collection to preserve derived types and shared data.");
            if (rows == null || !rows.CanPaste(_model))
                throw new InvalidOperationException("Copy compatible rows for the selected objects first.");
            Insert("Paste rows", rows.Count, null, rows, null);
        }

        internal int Duplicate(IEnumerable<int> indices)
        {
            var rows = Checked(indices);
            var first = _model.IsMap ? _model.Count : rows[^1] + 1;
            Insert("Duplicate rows", rows.Length, first, new CollectionRows(_model, rows), null);
            return first;
        }

        internal void Remove(IEnumerable<int> indices)
        {
            if (!_model.CanRemove)
                throw new InvalidOperationException("Removing rows is disabled.");
            var rows = Checked(indices);
            if (_model.NativeMap)
            {
                EditNativeMap("Remove rows", property =>
                {
                    for (var i = rows.Length - 1; i >= 0; i--)
                        property.DeleteArrayElementAtIndex(rows[i]);
                });
                return;
            }

            var removed = new HashSet<int>(rows);
            if (_model.IsMap)
                EditReflectedMap("Remove rows", removed, Array.Empty<DictionaryEntry>());
            else
                EditLists("Remove rows", (_, list) =>
                {
                    var i = 0;
                    list.RemoveAll(_ => removed.Contains(i++));
                });
        }

        // before — зазор перед строкой, Count обозначает конец общей части.
        internal int Move(IEnumerable<int> indices, int before)
        {
            if (!_model.CanReorder || before < 0 || before > _model.Count)
                throw new InvalidOperationException("These rows cannot be moved.");

            var rows = Checked(indices);
            var left = rows.Count(i => i < before);
            var first = before - left;
            if (rows[0] == first && rows[^1] == first + rows.Length - 1)
                return first;
            if (_model.NativeMap)
                EditNativeMap("Move rows", property =>
                {
                    // Сначала перемещаем строки к зазору слева в обратном порядке,
                    // затем справа в прямом. Остальные исходные индексы ещё актуальны.
                    for (var i = left - 1; i >= 0; i--)
                        if (rows[i] != first + i && !property.MoveArrayElement(rows[i], first + i))
                            throw new InvalidOperationException("Unity could not move this dictionary entry.");
                    for (var i = left; i < rows.Length; i++)
                        if (rows[i] != first + i && !property.MoveArrayElement(rows[i], first + i))
                            throw new InvalidOperationException("Unity could not move this dictionary entry.");
                });
            else
                EditLists("Move rows", (_, list) =>
                {
                    var moved = rows.Select(i => list[i]).ToArray();
                    var selected = new HashSet<int>(rows);
                    var index = 0;
                    list.RemoveAll(_ => selected.Contains(index++));
                    list.InsertRange(first, moved);
                });
            return first;
        }
    }
}
