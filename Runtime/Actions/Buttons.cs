using System;
using System.Diagnostics;

namespace Unispect
{
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ButtonAttribute : Attribute
    {
        public string Name { get; set; }
        public string Confirm { get; set; }

        public ButtonAttribute(string name = null) => Name = name;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class InlineButtonAttribute : Attribute
    {
        public string Method { get; }
        public string Name { get; set; }
        public string Confirm { get; set; }

        public InlineButtonAttribute(string method, string name = null)
        {
            Method = method;
            Name = name;
        }
    }
}
