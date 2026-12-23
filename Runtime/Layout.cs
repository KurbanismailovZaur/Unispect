using System;
using System.Diagnostics;

namespace Unispect
{
    public enum GroupLayout { Box, Foldout, Horizontal, Vertical, Tabs, Toggle }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public abstract class DeclareGroupAttribute : Attribute
    {
        public string Name { get; }
        public string Title { get; set; }
        public GroupLayout Layout { get; }
        public bool Expanded { get; set; }
        public string Toggle { get; set; }

        protected DeclareGroupAttribute(string name, GroupLayout layout)
        {
            Name = name;
            Layout = layout;
        }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareBoxGroupAttribute : DeclareGroupAttribute
    {
        public DeclareBoxGroupAttribute(string name) : base(name, GroupLayout.Box) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareFoldoutGroupAttribute : DeclareGroupAttribute
    {
        public DeclareFoldoutGroupAttribute(string name) : base(name, GroupLayout.Foldout) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareHorizontalGroupAttribute : DeclareGroupAttribute
    {
        public DeclareHorizontalGroupAttribute(string name) : base(name, GroupLayout.Horizontal) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareVerticalGroupAttribute : DeclareGroupAttribute
    {
        public DeclareVerticalGroupAttribute(string name) : base(name, GroupLayout.Vertical) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareTabGroupAttribute : DeclareGroupAttribute
    {
        public DeclareTabGroupAttribute(string name) : base(name, GroupLayout.Tabs) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DeclareToggleGroupAttribute : DeclareGroupAttribute
    {
        public DeclareToggleGroupAttribute(string name, string toggle = null) : base(name, GroupLayout.Toggle) => Toggle = toggle;
    }

    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    [Conditional("UNITY_EDITOR")]
    public class GroupAttribute : Attribute
    {
        public string Name { get; }
        public GroupLayout Layout { get; set; }
        public string Tab { get; set; }
        public bool Expanded { get; set; }
        public GroupAttribute(string name) => Name = name;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class BoxGroupAttribute : GroupAttribute
    {
        public BoxGroupAttribute(string name) : base(name) => Layout = GroupLayout.Box;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class FoldoutGroupAttribute : GroupAttribute
    {
        public FoldoutGroupAttribute(string name) : base(name) => Layout = GroupLayout.Foldout;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class HorizontalGroupAttribute : GroupAttribute
    {
        public HorizontalGroupAttribute(string name) : base(name) => Layout = GroupLayout.Horizontal;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class VerticalGroupAttribute : GroupAttribute
    {
        public VerticalGroupAttribute(string name) : base(name) => Layout = GroupLayout.Vertical;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class TabGroupAttribute : GroupAttribute
    {
        public TabGroupAttribute(string name, string tab) : base(name)
        {
            Layout = GroupLayout.Tabs;
            Tab = tab;
        }
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public class GroupNextAttribute : Attribute
    {
        public string Name { get; }
        public GroupNextAttribute(string name = null) => Name = name;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class UnGroupNextAttribute : GroupNextAttribute { }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class TabAttribute : Attribute
    {
        public string Name { get; }
        public TabAttribute(string name) => Name = name;
    }
}
