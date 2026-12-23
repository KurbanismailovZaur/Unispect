using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class Conditions
    {
        internal static string Configuration(Type owner, ConditionAttribute rule)
        {
            if (rule.PlayMode.HasValue) return null;
            var source = MemberCache.Resolve(owner, rule.Condition);
            if (source == null) return $"cannot read '{rule.Condition}' on {owner?.Name ?? "null"}.";
            var type = MemberCache.TypeOf(source);
            var nullable = Nullable.GetUnderlyingType(type);
            if (rule.Value == null)
                return type.IsValueType && nullable == null
                    ? $"'{rule.Condition}' is {type.Name} and cannot be null." : null;
            return (nullable ?? type).IsInstanceOfType(rule.Value) ? null :
                $"'{rule.Condition}' is {type.Name} and cannot be compared to {rule.Value.GetType().Name}.";
        }

        internal readonly struct State
        {
            internal bool Visible { get; }
            internal bool Enabled { get; }
            internal string Reason { get; }
            internal State(bool visible, bool enabled, string reason = null)
            {
                Visible = visible;
                Enabled = enabled;
                Reason = reason;
            }
        }

        // Меню выбора может пережить изменение доступности поля, родителя или группы.
        internal static bool CanEdit(MemberNode node)
        {
            if (!node.Session.Alive || !node.CanWrite || node.SerializedObject.hasModifiedProperties)
                return false;
            for (var current = node; current != null; current = current.Parent)
            {
                if (!Evaluate(current).Enabled) return false;
                if (current.GroupToggles == null) continue;
                foreach (var toggle in current.GroupToggles)
                    if (!Evaluate(toggle, false).Enabled || toggle.IsMixed || toggle.Read(0) is not true)
                        return false;
            }
            return true;
        }

        internal static State Evaluate(MemberNode node, bool requireWritable = true)
        {
            var conditions = MemberCache.Annotations(node.Member);
            bool writable = !requireWritable || node.CanWrite;
            if (conditions.Length == 0) return new State(true, writable);
            int visible = 0;
            int enabled = 0;
            for (int i = 0; i < node.Count; i++)
            {
                bool show = true;
                bool edit = true;
                foreach (var attribute in conditions)
                {
                    if (attribute is not ConditionAttribute condition) continue;
                    bool match;
                    if (condition.PlayMode.HasValue) match = condition.PlayMode.Value == Application.isPlaying;
                    else
                    {
                        var owner = node.Owner(i);
                        var problem = Configuration(owner?.GetType(), condition);
                        if (problem != null) return new State(true, false, problem);
                        if (!MemberCache.TryRead(owner, condition.Condition, out var value, out string error))
                            return new State(true, false, error);
                        if (value is UnityEngine.Object target && !target) value = null;
                        match = Equals(value, condition.Value);
                    }

                    if (condition.Inverse) match = !match;
                    if (condition.Hide) show &= match;
                    else edit &= match;
                }
                if (show) ++visible;
                if (show && edit) ++enabled;
            }

            string reason = node.Count > 1 && visible > 0 && enabled < node.Count
                ? $"Unavailable for {node.Count - enabled} of {node.Count} selected objects." : null;
            return new State(visible > 0, enabled == node.Count && writable, reason);
        }

        internal static void Bind(MemberNode node, VisualElement row, VisualElement body)
        {
            var session = node.Session;
            Label reason = null;
            State previous = default;
            bool first = true;
            bool conditional = node.Get<ConditionAttribute>() != null;
            bool action = node.Member is MethodInfo || node.Get<InlineButtonAttribute>() != null;
            bool cell = node.Parent?.IsElement == true || node.Parent != null &&
                        MemberNode.IsDictionary(node.Parent.ValueType);
            void Sync()
            {
                var state = conditional ? Evaluate(node) : new State(true, node.CanWrite);
                if (action && (body.ClassListContains("usp-active-action") ||
                    body.Q<VisualElement>(className: "usp-active-action") != null))
                    state = new State(true, true);
                var visible = session.IsRevealed(node.Path) || state.Visible &&
                              (cell || session.Query == "" || session.Matches(node));
                if (first || previous.Visible != visible)
                    row.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (first || state.Enabled != previous.Enabled) body.SetEnabled(state.Enabled);
                if (!string.IsNullOrEmpty(state.Reason))
                {
                    if (reason == null)
                    {
                        reason = Theme.Label("", "usp-title-note");
                        row.Add(reason);
                    }
                    reason.text = state.Reason;
                    reason.style.display = DisplayStyle.Flex;
                }
                else if (reason != null) reason.style.display = DisplayStyle.None;
                previous = new State(visible, state.Enabled);
                first = false;
            }
            session.BindRefresh(row, Sync);
        }
    }
}
