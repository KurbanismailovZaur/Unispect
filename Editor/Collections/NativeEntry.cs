using System;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class NativeEntry
    {
        internal static object Read(SerializedProperty property, Type type)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    return property.objectReferenceValue;
                case SerializedPropertyType.ManagedReference:
                    return property.managedReferenceValue;
                case SerializedPropertyType.Enum when type.IsEnum:
                    return Enum.ToObject(type, property.longValue);
                default:
                    return property.boxedValue;
            }
        }

        internal static void Write(SerializedProperty property, object value)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    property.objectReferenceValue = (Object)value;
                    break;
                case SerializedPropertyType.ManagedReference:
                    property.managedReferenceValue = value;
                    break;
                case SerializedPropertyType.Enum:
                    property.longValue = Convert.ToInt64(value);
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = (string)value ?? string.Empty;
                    break;
                default:
                    property.boxedValue = value;
                    break;
            }
        }
    }
}
