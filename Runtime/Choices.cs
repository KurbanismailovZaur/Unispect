using System;
using System.Diagnostics;

namespace Unispect
{
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class DropdownAttribute : Attribute
    {
        public string Values { get; }
        public bool Searchable { get; set; } = true;
        public DropdownAttribute(string values) => Values = values;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class SliderAttribute : Attribute
    {
        public float Min { get; }
        public float Max { get; }
        public string MinMember { get; set; }
        public string MaxMember { get; set; }
        public SliderAttribute(float min, float max)
        {
            Min = min;
            Max = max;
        }
        public SliderAttribute(string min, string max)
        {
            MinMember = min;
            MaxMember = max;
        }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class MinMaxSliderAttribute : Attribute
    {
        public float Min { get; }
        public float Max { get; }
        public MinMaxSliderAttribute(float min, float max)
        {
            Min = min;
            Max = max;
        }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class TagAttribute : Attribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class LayerAttribute : Attribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class SceneAttribute : Attribute
    {
        public bool BuildOnly { get; set; }
        public bool StorePath { get; set; }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class AnimatorParameterAttribute : Attribute
    {
        public string Animator { get; }
        public AnimatorParameterAttribute(string animator) => Animator = animator;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class MaterialPropertyAttribute : Attribute
    {
        public string Material { get; }
        public MaterialPropertyAttribute(string material) => Material = material;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public sealed class EnumToggleButtonsAttribute : Attribute { }
}

namespace Unispect
{
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class AssetDropdownAttribute : Attribute
    {
        public string Filter { get; }
        public string[] SearchInFolders { get; }
        public bool AllowNone { get; set; } = true;

        public AssetDropdownAttribute(string filter = null, params string[] searchInFolders)
        {
            Filter = filter;
            SearchInFolders = searchInFolders;
        }

        public virtual string GetDisplayName(UnityEngine.Object asset) => asset.name;
    }

    public interface IDropdownItem
    {
        string Text { get; }
        object Value { get; }
    }

    public readonly struct DropdownItem<T> : IDropdownItem
    {
        public string Text { get; }
        public T Value { get; }
        object IDropdownItem.Value => Value;

        public DropdownItem(string text, T value)
        {
            Text = text;
            Value = value;
        }
    }

    public sealed class DropdownList<T> : System.Collections.Generic.List<DropdownItem<T>>
    {
        public void Add(string text, T value) => Add(new DropdownItem<T>(text, value));
    }
}
