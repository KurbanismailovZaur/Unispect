using System;
using System.Diagnostics;

namespace Unispect
{
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class HideReferencePickerAttribute : Attribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class TypeFilterAttribute : Attribute
    {
        public string Method { get; }

        public TypeFilterAttribute(string method) => Method = method;
    }

    /// <summary>Путь в списке типов. Последний сегмент задаёт подпись варианта.</summary>
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class TypeMenuAttribute : Attribute
    {
        public string Path { get; }

        public TypeMenuAttribute(string path) => Path = path;
    }
}
