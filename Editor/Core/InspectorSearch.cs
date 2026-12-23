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
        private readonly Dictionary<string, bool[]> _rows = new();
        private readonly Dictionary<Type, bool> _matchingNames = new();

        internal void SetGroup(string path, string[] labels)
        {
            if (Array.Exists(labels, x => !string.IsNullOrEmpty(x))) _groups[path] = string.Join(" ", labels);
        }
        private readonly Dictionary<string, bool> _matches = new();

        internal InspectorSearch(InspectorSession session) => _session = session;
        internal void Clear()
        {
            _matches.Clear();
            _rows.Clear();
            _matchingNames.Clear();
        }

        private bool Header(MemberNode node)
        {
            if (_groups.TryGetValue(node.Path, out var group) && Contains(group) ||
                Contains(node.Path) || Contains(node.Label) ||
                Contains(node.Get<GroupAttribute>()?.Name) || Contains(node.Get<TabAttribute>()?.Name) ||
                Contains(node.Get<TitleAttribute>()?.Text) || Contains(node.Get<PropertyTooltipAttribute>()?.Tooltip))
                return true;
            for (var parent = node.Parent; parent != null; parent = parent.Parent)
                if (Contains(parent.Label) || Contains(parent.Get<GroupAttribute>()?.Name)) return true;
            return false;
        }

        // Вычисляем совпадения непосредственно по значениям. На строку не создаём
        // MemberNode, путь и дерево атрибутов. null означает «показать все строки».
        internal bool[] Rows(CollectionModel model)
        {
            var node = model.Node;
            if (_session.Query.Length == 0 || model.MultipleMaps) return null;
            if (_rows.TryGetValue(node.Path, out var previous) && (previous == null || previous.Length == model.Count))
                return previous;
            if (Header(node))
            {
                _matches[node.Path] = true;
                return _rows[node.Path] = null;
            }
            var matches = new bool[model.Count];
            var ancestors = new List<object>(8);
            bool any = false;
            for (int i = 0; i < matches.Length; i++)
            {
                bool found = Contains(model.Ignored(i));
                for (int target = 0; !found && target < node.Count; target++)
                {
                    found = model.IsMap && Check(model.Read(target, i, true), ancestors) ||
                            Check(model.Read(target, i), ancestors);
                }
                matches[i] = found;
                any |= found;
            }
            _matches[node.Path] = any;
            return _rows[node.Path] = matches;
        }

        internal bool Matches(MemberNode node)
        {
            if (_session.Query.Length == 0) return true;
            if (_matches.TryGetValue(node.Path, out var cached)) return cached;
            bool match = Header(node);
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

        private bool MatchesNames(Type type)
        {
            if (_matchingNames.TryGetValue(type, out bool match)) return match;
            if (Contains(type.Name)) return _matchingNames[type] = true;
            foreach (var member in MemberCache.Members(type))
            {
                if (Contains(member.Name) || Contains(UnityEditor.ObjectNames.NicifyVariableName(member.Name)) ||
                    Contains(MemberCache.Get<GroupAttribute>(member)?.Name) ||
                    Contains(MemberCache.Get<LabelTextAttribute>(member)?.Text) ||
                    Contains(MemberCache.Get<TableColumnAttribute>(member)?.Label))
                    return _matchingNames[type] = true;
            }
            return _matchingNames[type] = false;
        }

        private bool Check(object value, List<object> ancestors)
        {
            if (value == null) return Contains("null");
            if (value is Object obj) return obj ? Contains(obj.name) : Contains("missing");
            var type = value.GetType();
            if (value is not IList && value is not IDictionary && (value is string || type.IsPrimitive ||
                type.IsEnum || type.Namespace == "UnityEngine" || type.Namespace == "System"))
                return Contains(value.ToString());
            if (ancestors.Count >= 24) return false;
            for (int i = 0; i < ancestors.Count; i++)
                if (ReferenceEquals(ancestors[i], value)) return false;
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

                if (MatchesNames(type)) return true;
                var members = MemberCache.Members(type);
                for (int i = 0; i < members.Count; i++)
                {
                    var member = members[i];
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
