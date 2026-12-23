using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Здесь только метаданные типов, сбрасываемые при выгрузке кода.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static partial class InspectorRenderer
    {
        private static readonly Dictionary<Type, bool> Decorated = new();

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Reset() => Decorated.Clear();

        internal static bool HasAttributes(Type type)
        {
            if (Decorated.TryGetValue(type, out bool cached)) return cached;
            return Decorated[type] = Inspect(type, new HashSet<Type>());
        }

        private static bool Inspect(Type type, HashSet<Type> seen)
        {
            if (type == null || !seen.Add(type) || type == typeof(string) || type.IsPrimitive ||
                type.IsEnum || type.Namespace?.StartsWith("UnityEngine", StringComparison.Ordinal) == true)
                return false;
            if (type.IsDefined(typeof(DrawWithUnispectAttribute), true)) return true;
            foreach (var member in MemberCache.Members(type))
            {
                if (MemberCache.Annotations(member).Any(attr => attr.GetType().Assembly == typeof(ShowInInspectorAttribute).Assembly ||
                    attr is SerializeReference or ValidationAttribute))
                    return true;
                var field = MemberCache.TypeOf(member);
                if (MemberNode.IsDictionary(field)) return true;
                if (MemberNode.IsList(field)) field = field.IsArray ? field.GetElementType() : field.GetGenericArguments()[0];
                if (!typeof(Object).IsAssignableFrom(field) && Inspect(field, seen)) return true;
            }
            return false;
        }

        internal static VisualElement Children(InspectorSession session, MemberNode parent, bool inline)
        {
            var owner = parent == null ? session.Targets[0] : parent.Read(0);
            if (owner == null) return new VisualElement();
            int depth = 0;
            for (var ancestor = parent?.Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                if (++depth > 32 || ReferenceEquals(owner, ancestor.Read(0)))
                    return Theme.Label($"Reference to {ancestor.Path}", "usp-muted");
            }
            var type = owner.GetType();
            var nodes = new List<MemberNode>();
            var serialized = parent == null || parent.Property != null;
            foreach (var member in MemberCache.Members(type))
            {
                var node = parent?.Child(member) ?? session.Root(member);
                if (serialized && member is FieldInfo && node.Property == null &&
                    node.Get<ShowInInspectorAttribute>() == null) continue;
                nodes.Add(node);
            }

            return InspectorGroups.Build(session, type, parent, nodes, inline);
        }

        internal static VisualElement Draw(MemberNode node, bool compact)
        {
            var row = Theme.Box("usp-field");
            row.name = "usp:" + node.Path;
            row.EnableInClassList("usp-compact", compact);
            try
            {
                var chain = node.Get<ShowDrawerChainAttribute>() != null ? new List<string>() : null;
                var body = Extensions.Draw(node, () => Field(node, compact), chain);
                if (chain != null) row.Add(Theme.Label(string.Join(" → ", chain), "usp-muted"));
                if (node.Get<InlineButtonAttribute>() != null) body = ActionView.Inline(node, body);
                body = Decorations.Apply(node, body, row, compact);
                row.Add(body);
                Conditions.Bind(node, row, body);
            }
            catch (Exception ex)
            {
                row.Add(new HelpBox($"{node.Path}: {ex.GetBaseException().Message}", HelpBoxMessageType.Error));
            }
            node.Session.AddIssues(node, row);
            return row;
        }

        private static VisualElement Field(MemberNode node, bool compact)
        {
            if (node.Member is MethodInfo) return ActionView.Create(node);
            var property = node.Property;
            string label = compact ? "" : node.Label;
            var type = node.ValueType;
            bool native = property != null && (node.Get<DrawWithUnityAttribute>() != null ||
                type.IsDefined(typeof(DrawWithUnityAttribute), true) ||
                node.Session.Targets[0].GetType().IsDefined(typeof(DrawWithUnityAttribute), true));
            if (native) return Native(node, property, label);

            if (node.Get<DisplayAsStringAttribute>() != null)
            {
                var text = Theme.Label("", "usp-value");
                node.Session.BindRefresh(text, () => text.text = node.IsMixed ? "—" : node.Read(0)?.ToString() ?? "None");
                return Decorations.WithLabel(label, text);
            }

            if (MemberNode.IsList(type) || MemberNode.IsDictionary(type))
            {
                if (node.Parent != null)
                {
                    for (int i = 0; i < node.Count; i++)
                    {
                        object collection = node.Read(i);
                        int depth = 0;
                        for (var parent = node.Parent; parent != null; parent = parent.Parent)
                        {
                            if (++depth > 32 || collection != null && ReferenceEquals(collection, parent.Read(i)))
                                return Theme.Label($"Reference to {parent.Path}", "usp-muted");
                        }
                    }
                }
                if (property != null && node.Get<CollectionDrawerAttribute>() == null &&
                    (!node.Session.Decorated || node.Get<DictionaryDisplayAttribute>() != null))
                    return Native(node, property, label);
                return CollectionView.Create(node);
            }

            if (node.IsManaged) return ReferenceView.Create(node);
            if (ChoiceField.TryCreate(node, label, out var choice)) return choice;
            if (SpecialField.TryCreate(node, label, out var special)) return special;

            if (property != null)
            {
                if (property.propertyType == SerializedPropertyType.Generic && !typeof(Object).IsAssignableFrom(type) &&
                    (node.Get<InlinePropertyAttribute>() != null || node.Get<DrawWithUnispectAttribute>() != null ||
                     HasAttributes(type)))
                    return Composite(node);
                return Native(node, property, label);
            }

            var field = ValueField.Create(type, label, node.Read(0), v => node.Set(_ => v, "Edit " + node.Label), node.IsMixed);
            if (field != null)
            {
                ValueField.Track(node, field);
                return field;
            }
            if (!type.IsValueType) return ReferenceView.Create(node);
            return Composite(node);
        }

        private static VisualElement Native(MemberNode node, SerializedProperty property, string label)
        {
            var field = new PropertyField(property, label) {name = "usp-native:" + node.Path};
            if (node.Get<LabelTextAttribute>()?.Text?.StartsWith("$") == true && label != "")
                node.Session.BindRefresh(field, () => field.label = node.Label);
            if (node.HasCallbacks())
                new PropertyWatch(node, property).Connect(field);
            else
                field.RegisterCallback<SerializedPropertyChangeEvent>(evt =>
                {
                    if (evt.changedProperty != null) node.Session.Refresh(node.Path);
                });
            return field;
        }

        private static VisualElement Composite(MemberNode node)
        {
            bool inline = node.Get<InlinePropertyAttribute>() != null;
            if (inline)
            {
                var content = Decorations.WithLabel(node.Label, node.Session.Children(node, true));
                float width = node.Get<InlinePropertyAttribute>().LabelWidth;
                if (width > 0 && content.Q<Label>(className: "unity-base-field__label") is { } label)
                    label.style.width = width;
                return content;
            }
            var foldout = new Foldout {text = node.Label};
            var key = "Unispect.Composite." + node.Session.Targets[0].GetType().FullName + "." + node.Path;
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout) return;
                node.Session.EndReveal();
                SessionState.SetBool(key, evt.newValue);
                if (evt.newValue) Populate();
            });

            void Populate()
            {
                if (foldout.childCount > 0) return;
                var contents = node.Session.Children(node);
                foldout.Add(contents);
                if (foldout.panel != null) contents.Bind(node.SerializedObject);
            }
            node.Session.BindRefresh(foldout, () =>
            {
                bool open = node.Session.IsRevealed(node.Path) ||
                            node.Session.Query.Length > 0 && node.Session.Matches(node) ||
                            SessionState.GetBool(key, false);
                foldout.SetValueWithoutNotify(open);
                if (open) Populate();
            });
            return foldout;
        }
    }
}
