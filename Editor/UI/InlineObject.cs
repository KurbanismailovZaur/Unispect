using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class InlineObject
    {
        internal static VisualElement Wrap(MemberNode node, VisualElement field, InlineEditorAttribute options)
        {
            var root = new VisualElement();
            var foldout = new Foldout {text = "Details", value = options.Expanded};
            foldout.SetEnabled(node.CanEditChildren);
            root.Add(field);
            root.Add(foldout);

            SerializedObject source = null;
            InspectorSession session = null;
            Object rendered = null;

            void Clear()
            {
                foldout.Unbind();
                foldout.Clear();
                session?.Dispose();
                session = null;
                source?.Dispose();
                source = null;
                rendered = null;
            }

            void Render()
            {
                var next = node.IsMixed ? null : node.Read(0) as Object;
                bool visible = next && next is ScriptableObject or MonoBehaviour;
                foldout.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible || !foldout.value)
                {
                    if (source != null) Clear();
                    return;
                }
                if (ReferenceEquals(rendered, next)) return;
                Clear();
                rendered = next;
                if (node.Session.Context.Contains(next) || node.Session.Context.Count > 24)
                {
                    foldout.Add(Theme.Label("Already shown above", "usp-muted"));
                    return;
                }

                source = new SerializedObject(next);
                session = new InspectorSession(source, node.Session.Context);
                var panel = new InspectorPanel(session);
                foldout.Add(panel);
                panel.Bind(source);
            }

            foldout.RegisterValueChangedCallback(evt => { if (evt.target == foldout) Render(); });
            root.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                if (evt.target == root) root.schedule.Execute(Render);
            });
            root.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                if (evt.target == root) Clear();
            });
            node.Session.BindRefresh(root, () => { if (root.panel != null) Render(); });
            return options.Preview ? ObjectPreview.Wrap(node, root, 84) : root;
        }
    }

    internal static class ObjectPreview
    {
        internal static VisualElement Wrap(MemberNode node, VisualElement field, float height)
        {
            var root = new VisualElement();
            var image = new Image {scaleMode = ScaleMode.ScaleToFit};
            image.AddToClassList("usp-thumb");
            image.style.height = Mathf.Clamp(height, 18, 600);
            image.style.display = DisplayStyle.None;
            root.Add(field);
            root.Add(image);
            IVisualElementScheduledItem retry = null;
            int attempts = 0;
            void Load()
            {
                retry?.Pause();
                if (node.IsMixed || node.Read(0) is not Object obj || !obj)
                {
                    image.style.display = DisplayStyle.None;
                    image.image = null;
                    return;
                }
                image.style.display = DisplayStyle.Flex;
                var texture = obj as Texture2D ?? AssetPreview.GetAssetPreview(obj);
                image.image = texture != null ? texture : AssetPreview.GetMiniThumbnail(obj);
                if (!texture && attempts++ < 15) retry = image.schedule.Execute(Load).StartingIn(125);
            }

            node.Session.BindRefresh(image, () => { attempts = 0; Load(); });
            return root;
        }
    }
}
