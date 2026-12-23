using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using PopupWindow = UnityEditor.PopupWindow;

namespace Unispect.Editor
{
    internal static class ReferenceView
    {
        private static Label Caption(string text)
        {
            var label = new Label(text) { enableRichText = false, tooltip = text };
            label.style.minWidth = 0;
            label.style.flexShrink = 1;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            return label;
        }

        private static void DrawMissing(VisualElement parent, MemberNode node, MissingReference[] missing, bool writable)
        {
            parent.Clear();
            if (missing.Length == 0)
                return;
            if (node.Count > 1)
            {
                parent.Add(new HelpBox("Some types are missing. Inspect each object separately to recover data.",
                    HelpBoxMessageType.Warning));
                return;
            }
            bool linked = missing[0].Linked;
            var foldout = new Foldout
            {
                name = "usp-missing-references",
                text = linked ? "Missing reference" : $"Missing types on this object ({missing.Length})",
                value = linked
            };
            parent.Add(foldout);
            if (!linked)
                foldout.Add(new HelpBox("Unity did not identify this field. Select the original record before recovering.",
                    HelpBoxMessageType.Warning));
            foreach (MissingReference source in missing)
            {
                var group = new VisualElement();
                group.AddToClassList("usp-pad");
                var title = Caption(source.Title);
                title.AddToClassList("usp-section");
                title.tooltip = source.Assembly + "\n" + source.Data;
                group.Add(title);
                var id = Caption($"{source.Assembly} · {source.Id}");
                id.AddToClassList("usp-muted");
                group.Add(id);
                var row = new VisualElement();
                Theme.Row(row);
                row.style.flexWrap = Wrap.Wrap;
                row.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = source.Data)
                {
                    text = "Copy data", tooltip = source.Data, name = "usp-copy-data"
                });
                row.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = source.Migration)
                {
                    text = "MovedFrom", name = "usp-copy-migration",
                    tooltip = "Copy this attribute to the replacement class and recompile.\n" + source.Migration
                });
                if (writable && !string.IsNullOrWhiteSpace(source.Data))
                {
                    var recover = new Button { text = "Recover…", name = "usp-recover" };
                    recover.AddToClassList("usp-accent");
                    recover.clicked += () => PopupWindow.Show(recover.worldBound, new TypePicker(node, source, opener: recover));
                    row.Add(recover);
                }
                group.Add(row);
                foldout.Add(group);
            }
        }

        internal static VisualElement Create(MemberNode node)
        {
            bool hidden = node.Get<HideReferencePickerAttribute>() != null;
            bool managed = node.IsManaged;
            var root = new VisualElement { name = "usp-reference" };
            root.AddToClassList("usp-card");
            var header = new VisualElement();
            header.AddToClassList("usp-bar");
            root.Add(header);
            var foldout = new Foldout
            {
                text = node.Label,
                value = node.Property?.isExpanded ?? node.Path.IndexOf('.') < 0,
                tooltip = node.Label
            };
            var label = Caption(node.Label);
            foreach (VisualElement caption in new VisualElement[] { label, foldout })
            {
                caption.style.flexGrow = string.IsNullOrEmpty(node.Label) ? 0 : 1;
                caption.style.flexBasis = string.IsNullOrEmpty(node.Label) ? 16 : 94;
                caption.style.flexShrink = 1;
                caption.style.minWidth = 0;
                caption.style.overflow = Overflow.Hidden;
                header.Add(caption);
            }

            var picker = new Button { name = "usp-reference-type", enableRichText = false };
            picker.AddToClassList("usp-menu-button");
            var current = Caption("");
            current.AddToClassList("usp-muted");
            VisualElement type = hidden ? current : picker;
            type.style.flexBasis = 112;
            type.style.flexGrow = 1;
            type.style.minWidth = 0;
            type.style.flexShrink = 1;
            type.style.overflow = Overflow.Hidden;
            type.style.textOverflow = TextOverflow.Ellipsis;
            header.Add(type);

            var warning = new VisualElement();
            root.Add(warning);
            var body = new VisualElement();
            body.AddToClassList("usp-pad");
            root.Add(body);
            var previous = new object[node.Count];
            MissingReference[] missing = Array.Empty<MissingReference>();
            bool drawable = false;
            bool built = false;
            bool initialized = false;
            bool revealed = false;
            picker.clicked += () => PopupWindow.Show(picker.worldBound,
                new TypePicker(node, unresolved: missing.Length != 0, opener: picker));
            foldout.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != foldout)
                    return;
                SerializedProperty property = node.Property;
                if (property != null)
                    property.isExpanded = evt.newValue;
                DrawBody();
            });
            node.Session.BindRefresh(root, Refresh);
            return root;

            void Refresh()
            {
                bool changed = !initialized;
                bool mixed = false;
                Type previousType = previous[0]?.GetType();
                for (int i = 0; i < node.Count; i++)
                {
                    object value = node.Read(i);
                    changed |= !ReferenceEquals(value, previous[i]);
                    previous[i] = value;
                    mixed |= value?.GetType() != previous[0]?.GetType();
                }

                bool reveal = node.Session.IsRevealed(node.Path) || !string.IsNullOrEmpty(node.Session.Query);
                if (reveal && !revealed)
                    foldout.SetValueWithoutNotify(true);
                revealed = reveal;

                var records = Array.Empty<MissingReference>();
                if (managed)
                {
                    for (int i = 0; i < node.Count && records.Length == 0; i++)
                        if (previous[i] == null)
                            records = MissingReference.Find(node, i);
                }
                if (records.Length != missing.Length ||
                    records.Length > 0 && !records.Zip(missing, (a, b) => a.SameAs(b)).All(same => same))
                {
                    missing = records;
                    DrawMissing(warning, node, missing, node.CanWrite && !hidden);
                }
                picker.SetEnabled(node.CanWrite && (node.Count == 1 || missing.Length == 0));
                if (changed)
                {
                    if (initialized && previous[0] != null && previous[0].GetType() != previousType)
                        foldout.SetValueWithoutNotify(true);
                    initialized = true;
                    drawable = !mixed && previous[0] != null;
                    if (body.panel != null && body.childCount > 0) body.Unbind();
                    body.Clear();
                    built = false;
                    foldout.style.display = drawable ? DisplayStyle.Flex : DisplayStyle.None;
                    label.style.display = !drawable && !string.IsNullOrEmpty(node.Label)
                        ? DisplayStyle.Flex : DisplayStyle.None;
                    var choice = new TypeChoice(previous[0]?.GetType());
                    string text = mixed ? "Mixed types" : choice.Name;
                    picker.text = text + "  ▾";
                    current.text = text;
                    type.tooltip = mixed ? "Type differs between selected objects." : choice.Details;
                }
                DrawBody();
            }

            void DrawBody()
            {
                bool expanded = drawable && foldout.value;
                body.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
                if (!expanded || built)
                    return;
                built = true;
                var contents = node.Session.Children(node);
                body.Add(contents);
                if (body.panel != null) contents.Bind(node.SerializedObject);
            }
        }
    }
}
