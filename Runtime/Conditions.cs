using System;
using System.Diagnostics;

namespace Unispect
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method,
        AllowMultiple = true)]
    public abstract class ConditionAttribute : Attribute
    {
        public string Condition { get; }
        public object Value { get; }
        public bool Hide { get; }
        public bool Inverse { get; }
        public bool? PlayMode { get; }

        protected ConditionAttribute(string condition, object value, bool hide, bool inverse)
        {
            Condition = condition;
            Value = value;
            Hide = hide;
            Inverse = inverse;
        }

        protected ConditionAttribute(bool playMode, bool hide, bool inverse)
        {
            PlayMode = playMode;
            Hide = hide;
            Inverse = inverse;
        }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class ShowIfAttribute : ConditionAttribute
    {
        public ShowIfAttribute(string condition) : this(condition, true) { }
        public ShowIfAttribute(string condition, object value) : base(condition, value, true, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class ShowInPlayModeAttribute : ConditionAttribute
    {
        public ShowInPlayModeAttribute() : base(true, true, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class ShowInEditModeAttribute : ConditionAttribute
    {
        public ShowInEditModeAttribute() : base(false, true, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class HideIfAttribute : ConditionAttribute
    {
        public HideIfAttribute(string condition) : this(condition, true) { }
        public HideIfAttribute(string condition, object value) : base(condition, value, true, true) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class HideInPlayModeAttribute : ConditionAttribute
    {
        public HideInPlayModeAttribute() : base(true, true, true) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class HideInEditModeAttribute : ConditionAttribute
    {
        public HideInEditModeAttribute() : base(false, true, true) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class EnableIfAttribute : ConditionAttribute
    {
        public EnableIfAttribute(string condition) : this(condition, true) { }
        public EnableIfAttribute(string condition, object value) : base(condition, value, false, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class EnableInPlayModeAttribute : ConditionAttribute
    {
        public EnableInPlayModeAttribute() : base(true, false, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class EnableInEditModeAttribute : ConditionAttribute
    {
        public EnableInEditModeAttribute() : base(false, false, false) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DisableIfAttribute : ConditionAttribute
    {
        public DisableIfAttribute(string condition) : this(condition, true) { }
        public DisableIfAttribute(string condition, object value) : base(condition, value, false, true) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DisableInPlayModeAttribute : ConditionAttribute
    {
        public DisableInPlayModeAttribute() : base(true, false, true) { }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DisableInEditModeAttribute : ConditionAttribute
    {
        public DisableInEditModeAttribute() : base(false, false, true) { }
    }
}
