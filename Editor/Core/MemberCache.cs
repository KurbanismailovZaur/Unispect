using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Кеш хранит только метаданные и открытые делегаты. Целевые объекты в нём не остаются.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static partial class MemberCache
    {
        internal const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static |
                                               BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static readonly Dictionary<Type, MemberInfo[]> MembersByType = new();
        private static readonly Dictionary<(Type, string), MemberInfo> NamedMembers = new();
        private static readonly Dictionary<MemberInfo, Func<object, object>> Readers = new();
        private static readonly Dictionary<MemberInfo, Action<object, object>> Writers = new();
        private static readonly Dictionary<MemberInfo, Attribute[]> Attributes = new();

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Clear()
        {
            MembersByType.Clear();
            NamedMembers.Clear();
            Readers.Clear();
            Writers.Clear();
            Attributes.Clear();
        }

        internal static IEnumerable<Type> Hierarchy(Type type)
        {
            for (var t = type; t != null && t != typeof(object) && t != typeof(MonoBehaviour)
                     && t != typeof(ScriptableObject) && t != typeof(UnityEditor.EditorWindow)
                     && t != typeof(Object); t = t.BaseType)
                yield return t;
        }

        internal static Attribute[] Annotations(MemberInfo member)
        {
            if (member == null) return Array.Empty<Attribute>();
            if (!Attributes.TryGetValue(member, out var result))
                Attributes[member] = result = Attribute.GetCustomAttributes(member, true);
            return result;
        }

        internal static T Get<T>(MemberInfo member) where T : Attribute
        {
            foreach (var attribute in Annotations(member))
                if (attribute is T typed) return typed;
            return null;
        }

        internal static IReadOnlyList<MemberInfo> Members(Type type)
        {
            if (MembersByType.TryGetValue(type, out var result)) return result;
            var list = new List<MemberInfo>();
            var overrides = new Dictionary<MethodInfo, int>();
            foreach (var t in Hierarchy(type).Reverse())
            {
                foreach (var member in t.GetMembers(Declared).OrderBy(m =>
                             m is FieldInfo ? 0 : m is PropertyInfo ? 1 : 2).ThenBy(m => m.MetadataToken))
                {
                    if (!Include(member)) continue;
                    var method = member is PropertyInfo property ? property.GetMethod : member as MethodInfo;
                    if (method?.IsVirtual == true)
                    {
                        var root = method.GetBaseDefinition();
                        if (overrides.TryGetValue(root, out var index))
                        {
                            list[index] = member;
                            continue;
                        }
                        overrides[root] = list.Count;
                    }
                    list.Add(member);
                }
            }

            return MembersByType[type] = list.OrderBy(m => Get<PropertyOrderAttribute>(m)?.Order ?? 0).ToArray();
        }

        private static bool Include(MemberInfo member)
        {
            if (member is MethodInfo method)
                return !method.IsSpecialName && method.IsDefined(typeof(ButtonAttribute), true);
            if (member is PropertyInfo property)
                return property.CanRead && property.GetIndexParameters().Length == 0 &&
                       Get<ShowInInspectorAttribute>(property) != null;
            if (member is not FieldInfo field) return false;
            if (field.IsDefined(typeof(ShowInInspectorAttribute), true)) return true;
            return !field.IsDefined(typeof(HideInInspector), true) && IsSerializedCandidate(field);
        }

        internal static bool IsSerializedCandidate(FieldInfo field)
        {
            if (field.IsStatic || field.IsLiteral || field.IsInitOnly || field.IsNotSerialized) return false;
            if (field.IsDefined(typeof(SerializeField), true) || field.IsDefined(typeof(SerializeReference), true))
                return true;
            if (!field.IsPublic) return false;
            var type = field.FieldType;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>)) return false;
            return !typeof(Delegate).IsAssignableFrom(type) && !type.IsPointer;
        }

        internal static Type TypeOf(MemberInfo member) => member switch
        {
            FieldInfo field => field.FieldType,
            PropertyInfo property => property.PropertyType,
            MethodInfo method => method.ReturnType,
            _ => typeof(object)
        };

        internal static bool IsStatic(MemberInfo member) => member switch
        {
            FieldInfo field => field.IsStatic,
            PropertyInfo property => property.GetMethod?.IsStatic == true,
            MethodInfo method => method.IsStatic,
            _ => false
        };

        internal static MemberInfo Resolve(Type type, string name)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            name = name.TrimStart('$');
            var key = (type, name);
            if (NamedMembers.TryGetValue(key, out var cached)) return cached;
            foreach (var t in Hierarchy(type))
            {
                foreach (var member in t.GetMember(name, Declared))
                {
                    if (member is FieldInfo ||
                        member is PropertyInfo p && p.CanRead && p.GetIndexParameters().Length == 0 ||
                        member is MethodInfo m && !m.ContainsGenericParameters && m.ReturnType != typeof(void) &&
                        m.GetParameters().Length == 0)
                        return NamedMembers[key] = member;
                }
            }
            return NamedMembers[key] = null;
        }

        internal static bool TryRead(object owner, string name, out object value, out string error)
        {
            value = null;
            try
            {
                var member = Resolve(owner?.GetType(), name);
                if (member == null)
                {
                    error = $"Expected a readable field, property or parameterless function '{name}' on {owner?.GetType().Name ?? "null"}.";
                    return false;
                }
                value = Read(member, owner);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = $"{name}: {ex.GetBaseException().Message}";
                return false;
            }
        }

        internal static object Read(MemberInfo member, object owner)
        {
            if (!Readers.TryGetValue(member, out var read))
                Readers[member] = read = CreateReader(member);
            return read(owner);
        }

        internal static void Write(MemberInfo member, object owner, object value)
        {
            if (!Writers.TryGetValue(member, out var write))
                Writers[member] = write = CreateWriter(member);
            write(owner, value);
        }

        private static Func<object, object> CreateReader(MemberInfo member)
        {
            try
            {
                var target = Expression.Parameter(typeof(object));
                var owner = IsStatic(member) ? null : Expression.Convert(target, member.DeclaringType!);
                Expression read = member is MethodInfo method
                    ? Expression.Call(owner, method)
                    : Expression.MakeMemberAccess(owner, member);
                return Expression.Lambda<Func<object, object>>(Expression.Convert(read, typeof(object)), target).Compile();
            }
            catch (Exception)
            {
                return member switch
                {
                    FieldInfo field => field.GetValue,
                    PropertyInfo prop => prop.GetValue,
                    MethodInfo method => o => method.Invoke(o, null),
                    _ => throw new ArgumentException(member.Name)
                };
            }
        }

        private static Action<object, object> CreateWriter(MemberInfo member)
        {
            // Unbox в копию структуры теряет изменение. Записываем в исходный boxed-экземпляр.
            if (member.DeclaringType?.IsValueType != true)
            {
                try
                {
                    var target = Expression.Parameter(typeof(object));
                    var input = Expression.Parameter(typeof(object));
                    var owner = IsStatic(member) ? null : Expression.Convert(target, member.DeclaringType!);
                    var assign = Expression.Assign(Expression.MakeMemberAccess(owner, member),
                        Expression.Convert(input, TypeOf(member)));
                    return Expression.Lambda<Action<object, object>>(assign, target, input).Compile();
                }
                catch (Exception)
                {
                    // Некоторые члены недоступны для компиляции выражений.
                }
            }

            if (member is FieldInfo field) return field.SetValue;
            return ((PropertyInfo)member).SetValue;
        }
    }
}
