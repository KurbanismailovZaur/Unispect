using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Unispect.Editor
{
    internal sealed partial class FieldValidation
    {
        internal static Type ElementType(Type type)
        {
            if (type.IsArray)
                return type.GetElementType();
            if (!typeof(IList).IsAssignableFrom(type) && !typeof(IDictionary).IsAssignableFrom(type))
                return null;
            foreach (Type contract in type.GetInterfaces())
            {
                if (!contract.IsGenericType)
                    continue;
                Type definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(IList<>) || definition == typeof(IDictionary<,>))
                    return contract.GetGenericArguments().Last();
            }
            return typeof(object);
        }

        private bool SupportsRequired(ValidationAttribute rule)
        {
            if (!Type.IsValueType || Nullable.GetUnderlyingType(Type) != null)
                return true;
            Problem($"[{RuleName(rule)}] requires a nullable value or a reference.");
            return false;
        }

        private void Required(RequiredAttribute rule)
        {
            if (!SupportsRequired(rule))
                return;

            MethodInfo method = null;
            if (rule.FixAction != null)
            {
                method = ValidationPlan.Method(OwnerType, rule.FixAction, Type, t =>
                    t == typeof(void) || Type.IsAssignableFrom(t) && ValidationPlan.CanWrite(_context.Member));
                if (method == null)
                    Problem($"[Required] '{rule.FixAction}' must take zero arguments or one {Type.Name} " +
                        $"and return void or {Type.Name}.");
            }

            if (!Missing(Value))
                return;

            Action fix = null;
            if (method != null)
            {
                fix = () =>
                {
                    object result = ValidationPlan.Invoke(method, _context);
                    if (method.ReturnType != typeof(void))
                        MemberCache.Write(_context.Member, _context.Owner, result);
                };
            }

            Invalid(rule, "A value is required.", fix: fix, label: rule.FixLabel ?? method?.Name);
        }

        private void RequiredGet(RequiredGetAttribute rule)
        {
            if (!SupportsRequired(rule))
                return;
            if (!ValidationPlan.CanWrite(_context.Member))
            {
                Problem("[RequiredGet] expects a writable instance field or property.");
                return;
            }

            bool empty = Missing(Value) || Value is ICollection { Count: 0 };
            if (rule.Source != null)
            {
                MemberInfo source = MemberCache.Resolve(OwnerType, rule.Source);
                if (source == null || !Type.IsAssignableFrom(MemberCache.TypeOf(source)))
                {
                    Problem($"[RequiredGet] '{rule.Source}' must return {Type.Name}.");
                    return;
                }
                if (!empty)
                    return;
                if (!MemberCache.TryRead(_context.Owner, rule.Source, out object candidate, out string error))
                {
                    Problem($"[RequiredGet] {error}");
                    return;
                }
                string detail = candidate switch
                {
                    string text => text.Length <= 40 ? text : text.Substring(0, 40) + "…",
                    Component item when item => item.name,
                    ICollection entries => $"{entries.Count} items",
                    _ => null
                };
                Offer(rule, candidate, detail == null ? $"Use {source.Name}" : $"Use {source.Name} → {detail}");
                return;
            }

            Type element = ElementType(Type);
            Type componentType = element ?? Type;
            if (_context.Target is not Component host || !typeof(Component).IsAssignableFrom(componentType) ||
                element != null && !(Type.IsArray && Type.GetArrayRank() == 1 ||
                    Type.IsGenericType && Type.GetGenericTypeDefinition() == typeof(List<>)))
            {
                Problem("[RequiredGet] expects a component, array or List<T> on a component, or a named source.");
                return;
            }
            if (!rule.IncludeSelf && !rule.InChildren && !rule.InParents)
            {
                Problem("[RequiredGet] select at least one search location.");
                return;
            }
            if (!empty)
                return;

            var found = new List<Component>();
            var seen = new HashSet<EntityId>();
            void Collect(Component[] components)
            {
                foreach (Component item in components)
                {
                    _token.ThrowIfCancellationRequested();
                    if (!item || !rule.IncludeSelf && item.gameObject == host.gameObject ||
                        !seen.Add(item.GetEntityId()))
                        continue;
                    found.Add(item);
                }
            }

            if (rule.IncludeSelf)
                Collect(host.GetComponents(componentType));
            if (rule.InChildren)
                Collect(host.GetComponentsInChildren(componentType, rule.IncludeInactive));
            if (rule.InParents)
                Collect(host.GetComponentsInParent(componentType, rule.IncludeInactive));

            object value = null;
            if (found.Count > 0)
            {
                if (element == null)
                    value = found[0];
                else if (Type.IsArray)
                {
                    Array array = Array.CreateInstance(element, found.Count);
                    for (int i = 0; i < found.Count; i++)
                        array.SetValue(found[i], i);
                    value = array;
                }
                else
                {
                    var list = (IList)Activator.CreateInstance(Type);
                    foreach (Component component in found)
                        list.Add(component);
                    value = list;
                }
            }

            Offer(rule, value, element == null && value is Component chosen ? $"Assign {componentType.Name} on {chosen.name}" :
                $"Assign {found.Count} components");
        }

        private void Offer(RequiredGetAttribute rule, object candidate, string label)
        {
            if (Missing(candidate) || candidate is ICollection { Count: 0 })
            {
                Invalid(rule, "A value is required. No matching source was found.");
                return;
            }

            Invalid(rule, "A value is required.", fix: () =>
                MemberCache.Write(_context.Member, _context.Owner, candidate), label: label);
        }
    }
}
