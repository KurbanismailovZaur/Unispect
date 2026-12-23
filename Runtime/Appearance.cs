using System;
using System.Diagnostics;

namespace Unispect
{
    public enum MessageLevel { Info, Warning, Error }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class TitleAttribute : Attribute
    {
        public string Text { get; }
        public string Subtitle { get; set; }
        public TitleAttribute(string text) => Text = text;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class LabelWidthAttribute : Attribute
    {
        public float Width { get; }
        public LabelWidthAttribute(float width) => Width = width;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class IndentAttribute : Attribute
    {
        public int Level { get; }
        public IndentAttribute(int level = 1) => Level = level;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class UnitAttribute : Attribute
    {
        public string Text { get; }
        public UnitAttribute(string text) => Text = text;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class PropertySpaceAttribute : Attribute
    {
        public float Before { get; }
        public float After { get; }
        public PropertySpaceAttribute(float before = 8, float after = 0)
        {
            Before = before;
            After = after;
        }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class GUIColorAttribute : Attribute
    {
        public string Color { get; }
        public GUIColorAttribute(string color) => Color = color;
        public GUIColorAttribute(float r, float g, float b, float a = 1f) =>
            Color = "#" + UnityEngine.ColorUtility.ToHtmlStringRGBA(new UnityEngine.Color(r, g, b, a));
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class DisplayAsStringAttribute : Attribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class PropertyTextAreaAttribute : Attribute
    {
        public int MinLines { get; }
        public int MaxLines { get; }
        public PropertyTextAreaAttribute(int minLines = 3, int maxLines = 8)
        {
            MinLines = minLines;
            MaxLines = maxLines;
        }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class InlineEditorAttribute : Attribute
    {
        public bool Expanded { get; set; }
        public bool Preview { get; set; }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class InlinePropertyAttribute : Attribute
    {
        public float LabelWidth { get; set; }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class PreviewObjectAttribute : Attribute
    {
        public float Height { get; }
        public PreviewObjectAttribute(float height = 88) => Height = height;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class PreviewMeshAttribute : Attribute
    {
        public float Height { get; }
        public string Material { get; set; }
        public PreviewMeshAttribute(float height = 160) => Height = height;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class ShowDrawerChainAttribute : Attribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class InfoBoxAttribute : Attribute
    {
        public string Message { get; }
        public MessageLevel Level { get; }
        public string VisibleIf { get; set; }
        public InfoBoxAttribute(string message, MessageLevel level = MessageLevel.Info)
        {
            Message = message;
            Level = level;
        }
    }
}
