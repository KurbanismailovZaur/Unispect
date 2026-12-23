using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class CollectionSearch
    {
        private static bool Contains(string text, string query) =>
            text?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool Matches(object value, string query, List<object> ancestors)
        {
            if (value == null)
                return false;

            if (value is Object obj)
                return obj && Contains(obj.name, query);

            var type = value.GetType();
            if (value is not IList && value is not IDictionary &&
                (value is string || type.IsPrimitive || type.IsEnum ||
                 type.Assembly == typeof(Vector3).Assembly || type.Assembly == typeof(string).Assembly))
                return Contains(value.ToString(), query);

            ancestors ??= new List<object>(8);
            if (ancestors.Count >= 24 || ancestors.Exists(x => ReferenceEquals(x, value)))
                return false;
            ancestors.Add(value);
            try
            {
                return Inspect(value, query, ancestors);
            }
            finally
            {
                ancestors.RemoveAt(ancestors.Count - 1);
            }
        }

        private static bool Inspect(object value, string query, List<object> ancestors)
        {
            if (value is IList list)
            {
                foreach (var element in list)
                    if (Matches(element, query, ancestors))
                        return true;
                return false;
            }
            if (value is IDictionary map)
            {
                foreach (DictionaryEntry pair in map)
                    if (Matches(pair.Key, query, ancestors) || Matches(pair.Value, query, ancestors))
                        return true;
                return false;
            }

            foreach (var member in MemberCache.Members(value.GetType()))
            {
                if (member is MethodInfo || MemberCache.IsStatic(member))
                    continue;

                try
                {
                    if (Matches(MemberCache.Read(member, value), query, ancestors))
                        return true;
                }
                catch (Exception)
                {
                    // Ошибка геттера остаётся в поле и не должна скрывать остальные колонки.
                }
            }
            return false;
        }

        internal static bool Matches(CollectionModel model, int index, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return true;
            if (Contains(model.Ignored(index), query))
                return true;
            for (var i = 0; i < model.Node.Count; i++)
            {
                if (model.IsMap && Matches(model.Read(i, index, true), query, null))
                    return true;
                if (Matches(model.Read(i, index), query, null))
                    return true;
            }
            return false;
        }
    }
}
