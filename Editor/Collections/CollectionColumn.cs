using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class CollectionColumn
    {
        private readonly bool _key;

        internal MemberInfo Member { get; }
        internal string Title { get; }
        internal float Width { get; }
        internal bool CanSort { get; }

        private CollectionColumn(string title, float width, bool sortable, MemberInfo member = null, bool key = false)
        {
            Title = title;
            Width = width;
            CanSort = sortable;
            Member = member;
            _key = key;
        }

        internal static CollectionColumn[] Build(CollectionModel model)
        {
            var options = model.Options;
            if (options is DictionaryDrawerSettingsAttribute map)
            {
                var width = Math.Clamp(map.KeyWidth, .1f, .9f);
                return new[]
                {
                    new CollectionColumn(map.KeyLabel, width * 240, map.Sortable, key: true),
                    new CollectionColumn(map.ValueLabel, (1 - width) * 240, map.Sortable)
                };
            }

            var type = model.ItemType;
            if (options is TableListAttribute table && !type.IsPrimitive && !type.IsEnum && type != typeof(string)
                && !type.IsInterface && !type.IsAbstract && !typeof(Object).IsAssignableFrom(type))
            {
                var members = MemberCache.Members(type);
                var ordered = table.Columns?.Length > 0
                    ? table.Columns.Distinct().Select(name => members.FirstOrDefault(m => m.Name == name))
                    : (IEnumerable<MemberInfo>)members;
                var columns = new List<CollectionColumn>();
                foreach (var member in ordered)
                {
                    if (member == null || MemberCache.IsStatic(member))
                        continue;
                    var settings = MemberCache.Get<TableColumnAttribute>(member);
                    if (settings?.Hidden == true)
                        continue;
                    var title = settings?.Label ?? MemberCache.Get<LabelTextAttribute>(member)?.Text;
                    if (string.IsNullOrEmpty(title) || title.StartsWith("$", StringComparison.Ordinal))
                        title = ObjectNames.NicifyVariableName(member.Name);
                    var sort = table.Sortable && settings?.Sortable != false && member is not MethodInfo;
                    columns.Add(new CollectionColumn(title, Math.Clamp(settings?.Width ?? 112, 40, 1000), sort, member));
                }
                if (columns.Count > 0)
                    return columns.ToArray();
            }

            return new[] { new CollectionColumn("Value", 112, options.Sortable) };
        }

        internal MemberNode Cell(MemberNode parent, int index, bool map)
        {
            if (map)
                return parent.DictionaryPart(index, _key);
            var row = parent.Element(index);
            return Member == null ? row : row.Child(Member);
        }

        internal object Key(CollectionModel model, int index)
        {
            var item = model.Read(0, index, _key);
            if (Member != null && item != null)
                item = MemberCache.Read(Member, item);
            if (item is Object asset)
                return asset ? asset.name : null;
            if (Member == null && model.Options is ListDrawerSettingsAttribute list &&
                !string.IsNullOrEmpty(list.ElementLabel) && item != null &&
                MemberCache.TryRead(item, list.ElementLabel, out var label, out _))
                return label;
            return item;
        }
    }
}
