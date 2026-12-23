using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class ValidatorConfiguration
    {
        internal static bool Supports(Attribute attribute) =>
            attribute is ConditionAttribute or OnValueChangedAttribute or DropdownAttribute or
                SliderAttribute or MinMaxSliderAttribute or AssetDropdownAttribute or EnumToggleButtonsAttribute or
                SceneAttribute or TagAttribute or LayerAttribute or AnimatorParameterAttribute or
                MaterialPropertyAttribute or PropertyTextAreaAttribute or InfoBoxAttribute or
                TypeFilterAttribute or ButtonAttribute or InlineButtonAttribute or CollectionDrawerAttribute;

        internal static void Check(ValidationContext context, Attribute attribute, Action<string> problem)
        {
            Type owner = context.Owner.GetType();
            Type type = context.ValueType;
            string name = attribute.GetType().Name.Replace("Attribute", "");
            void Error(string message) => problem($"[{name}] {message}");

            Type Source(string member, Type expected = null)
            {
                MemberInfo source = MemberCache.Resolve(owner, member);
                if (source == null)
                {
                    Error($"cannot read '{member}' on {owner.Name}.");
                    return null;
                }
                Type actual = MemberCache.TypeOf(source);
                if (expected != null && !expected.IsAssignableFrom(actual) && !actual.IsAssignableFrom(expected) &&
                    Nullable.GetUnderlyingType(actual) != expected)
                {
                    Error($"'{member}' must provide {expected.Name}.");
                    return null;
                }
                return actual;
            }

            void Limit(string member, float fallback)
            {
                if (string.IsNullOrEmpty(member))
                {
                    if (float.IsNaN(fallback) || float.IsInfinity(fallback))
                        Error("the limits must be finite.");
                    return;
                }
                Type limit = Source(member);
                if (limit != null && !SpecialField.CanProvideLimit(limit))
                    Error($"'{member}' must provide a numeric limit, found {limit.Name}.");
            }

            void Action(MethodInfo method)
            {
                string problem = ActionAwaiter.Unsupported(method) ?? ActionArguments.Unsupported(method);
                if (problem != null) Error(problem);
            }

            switch (attribute)
            {
                case DropdownAttribute dropdown:
                    var values = Source(dropdown.Values, typeof(IEnumerable));
                    if (values == typeof(string))
                        Error($"'{dropdown.Values}' must provide a sequence of values, not a string.");
                    else if (values != null && !CompatibleOptions(values, ElementType(type)))
                        Error($"'{dropdown.Values}' must provide choices of type {ElementType(type).Name}.");
                    break;
                case AssetDropdownAttribute:
                    if (!typeof(Object).IsAssignableFrom(ElementType(type)))
                        Error("expects Unity object references.");
                    break;
                case SliderAttribute slider:
                    if (type != typeof(float) && type != typeof(int))
                        Error("expects int or float.");
                    Limit(slider.MinMember, slider.Min);
                    Limit(slider.MaxMember, slider.Max);
                    if (string.IsNullOrEmpty(slider.MinMember) && string.IsNullOrEmpty(slider.MaxMember) &&
                        slider.Min > slider.Max)
                        Error("minimum exceeds maximum.");
                    break;
                case MinMaxSliderAttribute range:
                    if (type != typeof(Vector2) && type != typeof(Vector2Int))
                        Error("expects Vector2 or Vector2Int.");
                    if (!(range.Min < range.Max) || float.IsInfinity(range.Min) || float.IsInfinity(range.Max) ||
                        type == typeof(Vector2Int) &&
                        Mathf.CeilToInt(range.Min) > Mathf.FloorToInt(range.Max))
                        Error("the limits must increase and include a valid value.");
                    break;
                case EnumToggleButtonsAttribute when !type.IsEnum:
                    Error("expects an enum.");
                    break;
                case MaterialPropertyAttribute material:
                    Source(material.Material, typeof(Material));
                    if (type != typeof(string) && type != typeof(int))
                        Error("expects a name or a property ID.");
                    break;
                case AnimatorParameterAttribute animator:
#if UNISPECT_ANIMATION
                    var provider = Source(animator.Animator);
                    if (provider != null &&
                        !provider.IsAssignableFrom(typeof(Animator)) && !typeof(Animator).IsAssignableFrom(provider) &&
                        !provider.IsAssignableFrom(typeof(RuntimeAnimatorController)) &&
                        !typeof(RuntimeAnimatorController).IsAssignableFrom(provider))
                        Error($"'{animator.Animator}' must provide an Animator or RuntimeAnimatorController.");
#else
                    Error("requires the Animation module.");
#endif
                    if (type != typeof(string) && type != typeof(int))
                        Error("expects a name or a parameter hash.");
                    break;
                case SceneAttribute when type != typeof(string) && type != typeof(int) && type != typeof(SceneAsset):
                    Error("expects a string, build index or SceneAsset.");
                    break;
                case LayerAttribute when type != typeof(string) && type != typeof(int):
                    Error("expects a string or layer index.");
                    break;
                case TagAttribute or PropertyTextAreaAttribute when type != typeof(string):
                    Error("expects a string.");
                    break;
                case InfoBoxAttribute info when !string.IsNullOrEmpty(info.VisibleIf):
                    Source(info.VisibleIf, typeof(bool));
                    break;
                case TypeFilterAttribute filter:
                    Source(filter.Method, typeof(IEnumerable<Type>));
                    break;
                case ButtonAttribute when context.Member is MethodInfo method:
                    Action(method);
                    break;
                case InlineButtonAttribute inline:
                    MethodInfo selected = ActionView.InlineMethod(owner, inline.Method);
                    if (selected == null)
                        Error($"cannot resolve '{inline.Method}' on {owner.Name}.");
                    else
                        Action(selected);
                    break;
                case CollectionDrawerAttribute collection:
                    if (collection.PageSize is < 1 or > 500)
                        Error("page size must be between 1 and 500.");
                    if (collection is DictionaryDrawerSettingsAttribute dictionary)
                    {
                        if (!MemberNode.IsDictionary(type)) Error("expects a dictionary.");
                        if (dictionary.KeyWidth is < 0.1f or > 0.9f)
                            Error("key width must be between 0.1 and 0.9.");
                    }
                    else if (!MemberNode.IsList(type))
                        Error("expects an array or list.");
                    else if (collection is TableListAttribute { Columns: { Length: > 0 } } table)
                    {
                        var item = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                        var members = MemberCache.Members(item);
                        foreach (string column in table.Columns)
                            if (!members.Any(m => m.Name == column && !MemberCache.IsStatic(m)))
                                Error($"cannot find column '{column}' on {item.Name}.");
                    }
                    break;
            }
        }

        private static Type ElementType(Type type) => type.IsArray ? type.GetElementType() :
            MemberNode.IsList(type) ? type.GetGenericArguments()[0] : type;

        // Не вызываем пользовательский код при проверке сигнатуры источника.
        // Для нетипизированных списков конкретное значение проверяет сам контрол.
        private static bool CompatibleOptions(Type source, Type field)
        {
            var sequences = source.GetInterfaces().Prepend(source).Where(t =>
                t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>)).Take(2).ToArray();
            if (sequences.Length != 1) return true;
            Type item = sequences[0].GetGenericArguments()[0];
            if (item.IsGenericType && item.GetGenericTypeDefinition() == typeof(DropdownItem<>))
                item = item.GetGenericArguments()[0];
            else if (typeof(IDropdownItem).IsAssignableFrom(item))
                return true;
            field = Nullable.GetUnderlyingType(field) ?? field;
            item = Nullable.GetUnderlyingType(item) ?? item;
            // Например, объект может одновременно реализовать IAbility и наследовать ScriptableObject.
            return !item.IsSealed || field.IsAssignableFrom(item);
        }
    }
}
