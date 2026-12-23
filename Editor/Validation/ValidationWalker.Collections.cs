using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Unispect.Editor
{
    internal sealed partial class ValidationWalker
    {
        private void ListValues(string path, IList list, int depth, bool allowFix)
        {
            Type type = list.GetType();
            Type element = type.IsArray ? type.GetElementType() :
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ?
                    type.GetGenericArguments()[0] : null;
            if (element != null && !ValidationPlan.CanDescend(element))
                return;
            if (element is { IsSealed: true } && !typeof(IList).IsAssignableFrom(element) &&
                !typeof(IDictionary).IsAssignableFrom(element) && ValidationPlan.For(element).Fields.Length == 0)
                return;
            for (int i = 0; i < list.Count && _visited < 100000; i++)
            {
                _token.ThrowIfCancellationRequested();
                object item = list[i];
                if (item == null || !ValidationPlan.CanDescend(item.GetType()))
                    continue;
                int index = i;
                bool boxed = item.GetType().IsValueType;
                Descend(item, $"{path}.Array.data[{index}]", depth + 1,
                    boxed ? () => list[index] = item : null, allowFix && (!boxed || !list.IsReadOnly));
            }
        }

        private int[] DictionaryRows(string path, IDictionary dictionary)
        {
            using SerializedProperty property = Serialized.FindProperty(path);
            if (property == null)
                return null;

            // В Unity 6.7 строки с повторными и пустыми ключами не попадают в IDictionary.
            DictionaryIgnoredEntries ignored = property.GetDictionaryIgnoredEntries();
            var skipped = new HashSet<int>();
            foreach (int index in ignored.duplicateEntryIndices ?? Array.Empty<int>())
            {
                skipped.Add(index);
                Problem($"{path}.Array.data[{index}].key", "Dictionary", "Duplicate key. Unity ignores this entry.");
            }
            foreach (int index in ignored.nullKeyEntryIndices ?? Array.Empty<int>())
            {
                skipped.Add(index);
                Problem($"{path}.Array.data[{index}].key", "Dictionary", "Null key. Unity ignores this entry.");
            }
            if (skipped.Count == 0)
                return null;

            var rows = new int[dictionary.Count];
            int row = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                while (skipped.Contains(row))
                    row++;
                rows[i] = row++;
            }
            return rows;
        }

        private void DictionaryValues(string path, IDictionary dictionary, int depth, bool allowFix, int[] rows)
        {
            int index = 0;
            foreach (DictionaryEntry pair in dictionary)
            {
                _token.ThrowIfCancellationRequested();
                if (_visited >= 100000)
                    return;
                int row = rows == null ? index : rows[index];
                string item = $"{path}.Array.data[{row}]";
                index++;
                // Менять поля ключа на месте нельзя, это может нарушить хеширование.
                Descend(pair.Key, item + ".key", depth + 1, null, false);
                object value = pair.Value;
                bool boxed = value?.GetType().IsValueType == true;
                Descend(value, item + ".value", depth + 1, boxed ? () => dictionary[pair.Key] = value : null,
                    allowFix && rows == null && (!boxed || !dictionary.IsReadOnly));
            }
        }
    }
}
