using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;

namespace Unispect.Editor
{
    internal static class DictionaryAccess
    {
        internal static object Read(MemberNode node, int target, int index, bool key)
        {
            if (node.Property != null)
            {
                if (node.Count == 1) return node.Property.boxedValue;
                using var so = new SerializedObject(node.Targets[target]);
                return so.FindProperty(node.Path)?.boxedValue;
            }

            var dict = (IDictionary)node.Parent.Read(target);
            var entry = Entry(dict, index);
            return key ? entry.Key : entry.Value;
        }

        internal static bool TryWrite(MemberNode node, int target, object value)
        {
            using var so = new SerializedObject(node.Targets[target]);
            var property = so.FindProperty(node.Path);
            if (property == null) return false;
            if (property.propertyType == SerializedPropertyType.ManagedReference)
                property.managedReferenceValue = value;
            else
                property.boxedValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        internal static void WriteReflected(MemberNode node, int target, int index, bool key, object value)
        {
            var dict = (IDictionary)node.Parent.Read(target);
            var entry = Entry(dict, index);
            if (!key)
            {
                dict[entry.Key] = value;
                return;
            }

            if (value == null) throw new ArgumentNullException(nameof(value), "A dictionary key cannot be null.");
            // Сначала проверяем дубликат, включая нестандартный компаратор. Порядок
            // вставки сохраняется, даже если исходный словарь содержит удалённые слоты.
            var type = dict.GetType();
            var comparer = type.GetProperty("Comparer")?.GetValue(dict);
            var copy = comparer != null
                ? (IDictionary)Activator.CreateInstance(type, comparer)
                : (IDictionary)Activator.CreateInstance(type);
            int i = 0;
            foreach (DictionaryEntry pair in dict)
                copy.Add(i++ == index ? value : pair.Key, pair.Value);
            dict.Clear();
            foreach (DictionaryEntry pair in copy) dict.Add(pair.Key, pair.Value);
        }

        private static DictionaryEntry Entry(IDictionary dictionary, int index)
        {
            foreach (DictionaryEntry pair in dictionary)
                if (index-- == 0) return pair;
            throw new IndexOutOfRangeException();
        }
    }
}
