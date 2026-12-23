using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class Decorations
    {
        private sealed class Control : BaseField<string>
        {
            public Control(string caption, VisualElement content) : base(caption, content)
            {
                AddToClassList(alignedFieldUssClassName);
                content.style.flexGrow = 1;
                content.style.minWidth = 0;
                labelElement.tooltip = caption;
            }
        }

        internal static VisualElement WithLabel(string label, VisualElement control)
        {
            if (string.IsNullOrEmpty(label)) return control;
            return new Control(label, control);
        }

        internal static VisualElement Apply(MemberNode node, VisualElement field, VisualElement row, bool compact)
        {
            var session = node.Session;
            if (node.Get<TitleAttribute>() is { } title)
            {
                var heading = Theme.Label(node.Resolve(title.Text), "usp-title");
                row.Add(heading);
                if (title.Text?.StartsWith("$") == true)
                    session.BindRefresh(heading, () => heading.text = node.Resolve(title.Text));
                if (!string.IsNullOrEmpty(title.Subtitle))
                    row.Add(Theme.Label(node.Resolve(title.Subtitle), "usp-title-note"));
            }

            foreach (var box in MemberCache.Annotations(node.Member).OfType<InfoBoxAttribute>())
            {
                var message = new HelpBox(node.Resolve(box.Message), box.Level switch
                {
                    MessageLevel.Warning => HelpBoxMessageType.Warning,
                    MessageLevel.Error => HelpBoxMessageType.Error,
                    _ => HelpBoxMessageType.Info
                });
                row.Add(message);
                session.BindRefresh(message, () =>
                {
                    message.text = node.Resolve(box.Message);
                    bool show = string.IsNullOrEmpty(box.VisibleIf);
                    for (int i = 0; i < node.Count && !show; ++i)
                    {
                        if (!MemberCache.TryRead(node.Owner(i), box.VisibleIf, out var value, out var error))
                        {
                            message.text = error;
                            message.messageType = HelpBoxMessageType.Error;
                            show = true;
                        }
                        else show = value is true;
                    }
                    message.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                });
            }

            if (node.Get<IndentAttribute>() is { } indent) row.style.marginLeft = 14 * Math.Max(0, indent.Level);
            if (node.Get<PropertySpaceAttribute>() is { } space)
            {
                row.style.marginTop = Math.Max(0, space.Before);
                row.style.marginBottom = Math.Max(0, space.After);
            }

            var tooltip = node.Get<PropertyTooltipAttribute>()?.Tooltip ?? node.Get<TooltipAttribute>()?.tooltip;
            if (!string.IsNullOrEmpty(tooltip))
            {
                row.tooltip = node.Resolve(tooltip);
                if (tooltip.StartsWith("$")) session.BindRefresh(row, () => row.tooltip = node.Resolve(tooltip));
            }
            if (node.Get<GUIColorAttribute>() is { } color)
            {
                session.BindRefresh(row, () =>
                {
                    Color value;
                    if (color.Color?.StartsWith("$") == true &&
                        MemberCache.TryRead(node.Owner(0), color.Color, out var c, out _) && c is Color actual)
                        value = actual;
                    else if (!ColorUtility.TryParseHtmlString(node.Resolve(color.Color), out value)) return;
                    row.style.borderLeftColor = value;
                    row.style.borderLeftWidth = 3;
                    value.a *= .16f;
                    row.style.backgroundColor = value;
                });
            }

            if (node.Get<LabelWidthAttribute>() is { } width && !compact)
            {
                var target = field;
                target.RegisterCallback<AttachToPanelEvent>(evt =>
                {
                    if (evt.target != target) return;
                    target.schedule.Execute(() =>
                    {
                        var label = target.Q<Label>(className: "unity-base-field__label") ??
                                    target.Q<Label>(className: "usp-control-label");
                        if (label == null) return;
                        var size = new Length(width.Width);
                        label.style.minWidth = size;
                        label.style.width = size;
                        label.style.maxWidth = size;
                    });
                });
            }

            if (node.Get<UnitAttribute>() is { } unit)
            {
                var container = new VisualElement();
                Theme.Row(container);
                field.style.flexGrow = 1;
                field.style.minWidth = 0;
                container.Add(field);
                container.Add(Theme.Label(unit.Text, "usp-chip"));
                field = container;
            }

            if (node.Get<PreviewObjectAttribute>() is { } preview)
                field = ObjectPreview.Wrap(node, field, preview.Height);
            if (node.Get<PreviewMeshAttribute>() is { } mesh)
                field = MeshPreview.Wrap(node, field, mesh);
            if (node.Get<InlineEditorAttribute>() is { } inline)
                field = InlineObject.Wrap(node, field, inline);
            return field;
        }
    }
}
