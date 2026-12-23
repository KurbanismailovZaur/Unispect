using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Unispect.Editor
{
    // Размеры и индексы одинаковы для всех операций до следующего Refresh.
    // Unity хранит строки словаря с ошибочными ключами только в SerializedProperty.
    internal sealed class CollectionModel
    {
        private readonly Dictionary<int, string> _ignored = new();
        private readonly IList[] _lists;
        private DictionaryEntry[] _entries;
        private IDictionary _dictionary;

        internal MemberNode Node { get; }
        internal CollectionDrawerAttribute Options { get; }
        internal Type KeyType { get; }
        internal Type ItemType { get; }
        internal int Count { get; private set; }
        internal int MaxCount { get; private set; }
        internal bool IsMap => KeyType != null;
        internal bool NativeMap { get; private set; }
        internal bool MultipleMaps => IsMap && Node.Count > 1;
        internal bool Editable => Node.CanEditChildren && !MultipleMaps;
        internal bool CanAdd => Editable && !Options.HideAddButton;
        internal bool CanRemove => Editable && !Options.HideRemoveButton;
        internal bool CanReorder => Editable && Options.Draggable && (!IsMap || NativeMap);
        internal IDictionary Dictionary => _dictionary;

        internal CollectionModel(MemberNode node)
        {
            Node = node;
            var type = node.ValueType;
            var map = Generic(type, typeof(IDictionary<,>));
            if (map != null || typeof(IDictionary).IsAssignableFrom(type))
            {
                var arguments = map?.GetGenericArguments();
                KeyType = arguments?[0] ?? typeof(object);
                ItemType = arguments?[1] ?? typeof(object);
                Options = node.Get<DictionaryDrawerSettingsAttribute>() ?? new DictionaryDrawerSettingsAttribute();
            }
            else
            {
                if (type.IsArray && type.GetArrayRank() != 1)
                    throw new NotSupportedException("Only one-dimensional arrays are supported.");
                ItemType = type.IsArray ? type.GetElementType() :
                    Generic(type, typeof(IList<>))?.GetGenericArguments()[0] ?? typeof(object);
                _lists = new IList[node.Count];
                Options = (CollectionDrawerAttribute)node.Get<TableListAttribute>() ??
                    node.Get<ListDrawerSettingsAttribute>() ?? new ListDrawerSettingsAttribute();
            }
            Refresh();
        }

        private static Type Generic(Type type, Type definition) =>
            type.IsGenericType && type.GetGenericTypeDefinition() == definition ? type :
            type.GetInterfaces().FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == definition);

        private void RefreshMap()
        {
            _ignored.Clear();
            _entries = null;
            _dictionary = null;
            using var property = Node.Property;
            NativeMap = property != null && property.isArray;
            if (NativeMap)
            {
                Count = MaxCount = property.arraySize;
                if (MultipleMaps)
                    return;
                var ignored = property.GetDictionaryIgnoredEntries();
                foreach (var index in ignored.duplicateEntryIndices ?? Array.Empty<int>())
                    _ignored[index] = "Duplicate key. Unity ignores this entry.";
                foreach (var index in ignored.nullKeyEntryIndices ?? Array.Empty<int>())
                    _ignored[index] = "Null key. Unity ignores this entry.";
            }
            else
            {
                _dictionary = (IDictionary)Node.Read(0);
                Count = MaxCount = _dictionary?.Count ?? 0;
            }
        }

        private DictionaryEntry ReflectedEntry(int index)
        {
            if (_entries == null)
            {
                _entries = new DictionaryEntry[Count];
                var i = 0;
                foreach (DictionaryEntry pair in _dictionary)
                    _entries[i++] = pair;
            }
            return _entries[index];
        }

        internal void Refresh()
        {
            if (IsMap)
            {
                RefreshMap();
                if (Count >= 250) Node.Session.HasLargeCollection = true;
                return;
            }

            Count = int.MaxValue;
            MaxCount = 0;
            for (var i = 0; i < _lists.Length; i++)
            {
                _lists[i] = (IList)Node.Read(i);
                var count = _lists[i]?.Count ?? 0;
                Count = Math.Min(Count, count);
                MaxCount = Math.Max(MaxCount, count);
            }
            if (MaxCount >= 250) Node.Session.HasLargeCollection = true;
        }

        internal IList List(int target) => _lists[target];

        internal string Path(int index) => $"{Node.Path}.Array.data[{index}]";

        internal string Ignored(int index) => _ignored.TryGetValue(index, out var error) ? error : null;

        internal bool HasError(int index) => _ignored.ContainsKey(index) || Node.Session.HasErrors(Path(index));

        internal object Read(int target, int index, bool key = false)
        {
            if (!IsMap)
                return _lists[target][index];

            if (!NativeMap)
            {
                var entry = ReflectedEntry(index);
                return key ? entry.Key : entry.Value;
            }

            using var property = Node.Property;
            using var row = property.GetArrayElementAtIndex(index);
            using var part = row.FindPropertyRelative(key ? "key" : "value");
            return NativeEntry.Read(part, key ? KeyType : ItemType);
        }
    }
}
