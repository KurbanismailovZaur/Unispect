using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class TypeChoice
    {
        private readonly string _search;

        internal Type Type { get; }
        internal string Name { get; }
        internal string Category { get; }
        internal string Caption { get; }
        internal string Details { get; }

        internal TypeChoice(Type type)
        {
            Type = type;
            if (type == null)
            {
                Name = "None";
                Caption = Category = "Clear reference";
                Details = "null";
            }
            else
            {
                string path = type.GetCustomAttribute<TypeMenuAttribute>(false)?.Path?.Trim(' ', '/');
                int split = path?.LastIndexOf('/') ?? -1;
                Name = string.IsNullOrEmpty(path) ? ObjectNames.NicifyVariableName(type.Name) : path.Substring(split + 1);
                string assembly = type.Assembly.GetName().Name;
                Category = split < 0 ? type.Namespace ?? assembly : path.Substring(0, split);
                Caption = string.IsNullOrEmpty(path) ? Category : $"{Category}  ·  {type.Name}";
                Details = $"{type.FullName}, {assembly}";
            }
            _search = $"{Category}/{Name} {Details}";
        }

        internal bool Matches(string[] terms)
        {
            foreach (string term in terms)
                if (_search.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            return true;
        }
    }

    // Состав типов меняется при перезагрузке кода.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static partial class ReferenceTypes
    {
        private static readonly Dictionary<(Type, bool), TypeChoice[]> _defaults = new();

        private static TypeChoice[] Choices(IEnumerable<Type> types, Type declared, bool managed) =>
            types.Where(type => IsValid(type, declared, managed)).Distinct()
                .Select(type => new TypeChoice(type))
                .OrderBy(item => item.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Details, StringComparer.Ordinal)
                .ToArray();

        internal static bool IsValid(Type type, Type declared, bool managed)
        {
            if (type == null || !type.IsClass || type.IsAbstract || type.ContainsGenericParameters ||
                type == typeof(object) || type == typeof(string) || !declared.IsAssignableFrom(type) ||
                typeof(Object).IsAssignableFrom(type) || typeof(Delegate).IsAssignableFrom(type) ||
                typeof(IList).IsAssignableFrom(type) || typeof(IDictionary).IsAssignableFrom(type) ||
                type.Assembly == typeof(object).Assembly)
                return false;
            if (managed && (!type.IsSerializable || type.IsGenericType))
                return false;
            return type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null) != null;
        }

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Clear() => _defaults.Clear();

        internal static TypeChoice[] Available(MemberNode node)
        {
            Type declared = node.ValueType;
            bool managed = node.IsManaged;
            TypeFilterAttribute filter = node.Get<TypeFilterAttribute>();
            if (filter == null)
            {
                if (!_defaults.TryGetValue((declared, managed), out TypeChoice[] cached))
                {
                    IEnumerable<Type> candidates = declared.IsSealed
                        ? new[] { declared }
                        : TypeCache.GetTypesDerivedFrom(declared).Append(declared);
                    _defaults[(declared, managed)] = cached = Choices(candidates, declared, managed);
                }
                return cached;
            }

            // Фильтр зависит от состояния владельца, поэтому повторно вычисляем его и перед записью.
            HashSet<Type> result = null;
            for (int i = 0; i < node.Count; i++)
            {
                if (!MemberCache.TryRead(node.Owner(i), filter.Method, out object value, out string error))
                    throw new InvalidOperationException($"Type filter '{filter.Method}' failed. {error}");
                if (!(value is IEnumerable<Type> types))
                    throw new InvalidOperationException($"'{filter.Method}' must return IEnumerable<Type>.");
                if (result == null)
                    result = new HashSet<Type>(types);
                else
                    result.IntersectWith(types);
            }
            return Choices(result ?? Enumerable.Empty<Type>(), declared, managed);
        }
    }
}
