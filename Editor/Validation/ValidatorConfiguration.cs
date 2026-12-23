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
                MaterialPropertyAttribute or PropertyTextAreaAttribute or InfoBoxAttribute ||
            attribute.GetType().Assembly == typeof(ShowInInspectorAttribute).Assembly &&
                attribute.GetType().Name is "TypeFilterAttribute" or "InlineButtonAttribute" or
                "ListDrawerSettingsAttribute" or "TableListAttribute" or "DictionaryDrawerSettingsAttribute";

        internal static void Check(ValidationContext context, Attribute attribute, Action<string> problem)
        {
            Type owner = context.Owner.GetType();
            Type type = context.ValueType;
            string name = attribute.GetType().Name.Replace("Attribute", "");
            void Error(string message) => problem($"[{name}] {message}");

            void Source(string member, Type expected = null)
            {
                MemberInfo source = MemberCache.Resolve(owner, member);
                if (source == null)
                {
                    Error($"cannot read '{member}' on {owner.Name}.");
                    return;
                }
                Type actual = MemberCache.TypeOf(source);
                if (expected != null && !expected.IsAssignableFrom(actual) && !actual.IsAssignableFrom(expected))
                    Error($"'{member}' must provide {expected.Name}.");
            }

            switch (attribute)
            {
                case DropdownAttribute dropdown:
                    Source(dropdown.Values, typeof(IEnumerable));
                    break;
                case AssetDropdownAttribute:
                    Type element = type.IsArray ? type.GetElementType() :
                        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ?
                            type.GetGenericArguments()[0] : type;
                    if (!typeof(Object).IsAssignableFrom(element))
                        Error("expects Unity object references.");
                    break;
                case SliderAttribute slider:
                    if (type != typeof(float) && type != typeof(int))
                        Error("expects int or float.");
                    if (!string.IsNullOrEmpty(slider.MinMember))
                        Source(slider.MinMember);
                    if (!string.IsNullOrEmpty(slider.MaxMember))
                        Source(slider.MaxMember);
                    if (slider.MinMember == null && slider.MaxMember == null && slider.Min > slider.Max)
                        Error("minimum exceeds maximum.");
                    break;
                case MinMaxSliderAttribute range:
                    if (type != typeof(Vector2) && type != typeof(Vector2Int))
                        Error("expects Vector2 or Vector2Int.");
                    if (range.Min > range.Max)
                        Error("minimum exceeds maximum.");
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
                    Source(animator.Animator);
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
                    Source(info.VisibleIf);
                    break;
                default:
                    if (attribute.GetType().Assembly != typeof(ShowInInspectorAttribute).Assembly)
                        return;
                    switch (name)
                    {
                        case "TypeFilter":
                            Source(MethodName(attribute), typeof(IEnumerable<Type>));
                            break;
                        case "InlineButton":
                            string method = MethodName(attribute);
                            if (!MemberCache.Hierarchy(owner).Any(t =>
                                t.GetMethods(MemberCache.Declared).Any(m => m.Name == method)))
                                Error($"cannot find '{method}' on {owner.Name}.");
                            break;
                        case "ListDrawerSettings" or "TableList" when !typeof(IList).IsAssignableFrom(type):
                            Error("expects an array or list.");
                            break;
                        case "DictionaryDrawerSettings" when !typeof(IDictionary).IsAssignableFrom(type):
                            Error("expects a dictionary.");
                            break;
                    }
                    break;
            }
        }

        private static string MethodName(Attribute attribute) =>
            attribute.GetType().GetProperty("Method")?.GetValue(attribute) as string;
    }
}
