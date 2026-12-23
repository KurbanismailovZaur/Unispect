using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class InspectorSearch
    {
        private readonly InspectorSession _session;
        private readonly Dictionary<string, string> _groups = new();

        internal void SetGroup(string path, string[] labels)
        {
            if (Array.Exists(labels, x => !string.IsNullOrEmpty(x))) _groups[path] = string.Join(" ", labels);
        }
        private readonly Dictionary<string, bool> _matches = new();

        internal InspectorSearch(InspectorSession session) => _session = session;
        internal void Clear() => _matches.Clear();

        internal bool Matches(MemberNode node)
        {
            if (_session.Query.Length == 0) return true;
            if (_matches.TryGetValue(node.Path, out var cached)) return cached;
            bool match = _groups.TryGetValue(node.Path, out var group) && Contains(group) ||
                         Contains(node.Path) || Contains(node.Label) ||
                         Contains(node.Get<GroupAttribute>()?.Name) || Contains(node.Get<TabAttribute>()?.Name) ||
                         Contains(node.Get<TitleAttribute>()?.Text) || Contains(node.Get<PropertyTooltipAttribute>()?.Tooltip);
            for (var parent = node.Parent; !match && parent != null; parent = parent.Parent)
                match = Contains(parent.Label) || Contains(parent.Get<GroupAttribute>()?.Name);
            if (!match && node.Member is not MethodInfo)
            {
                for (int i = 0; i < node.Count && !match; ++i)
                {
                    try { match = Check(node.Read(i), new List<object>(8)); }
                    catch (Exception) { /* Ошибки геттеров показывает инспектор конкретного поля. */ }
                }
            }

            return _matches[node.Path] = match;
        }

        private bool Contains(string text) => text != null &&
            text.IndexOf(_session.Query, StringComparison.OrdinalIgnoreCase) >= 0;

        private bool Check(object value, List<object> ancestors)
        {
            if (value == null) return Contains("null");
            if (value is Object obj) return obj ? Contains(obj.name) : Contains("missing");
            var type = value.GetType();
            if (value is string || type.IsPrimitive || type.IsEnum || type.Namespace == "UnityEngine" ||
                type.Namespace == "System") return Contains(value.ToString());
            if (ancestors.Count >= 24 || ancestors.Exists(x => ReferenceEquals(x, value))) return false;
            ancestors.Add(value);
            try
            {
                if (value is IDictionary dict)
                {
                    foreach (DictionaryEntry item in dict)
                        if (Check(item.Key, ancestors) || Check(item.Value, ancestors)) return true;
                    return false;
                }

                if (value is IList list)
                {
                    foreach (var item in list)
                        if (Check(item, ancestors)) return true;
                    return false;
                }

                if (Contains(type.Name)) return true;
                foreach (var member in MemberCache.Members(type))
                {
                    if (Contains(member.Name) || Contains(UnityEditor.ObjectNames.NicifyVariableName(member.Name)) ||
                        Contains(MemberCache.Get<GroupAttribute>(member)?.Name)) return true;
                    if (member is MethodInfo) continue;
                    try { if (Check(MemberCache.Read(member, value), ancestors)) return true; }
                    catch (Exception) { /* Другие поля остаются доступны. */ }
                }

                return false;
            }
            finally
            {
                ancestors.RemoveAt(ancestors.Count - 1);
            }
        }
    }
}
