using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class MeshPreview
    {
        private readonly MemberNode _node;
        private readonly PreviewMeshAttribute _settings;
        private readonly Image _view;
        private readonly Label _message;
        private PreviewRenderUtility _preview;
        private Material _material;
        private Vector2 _angle = new(18, -28);
        private float _zoom = 1;
        private bool _queued;

        internal static VisualElement Wrap(MemberNode node, VisualElement field, PreviewMeshAttribute settings)
        {
            var root = new VisualElement();
            root.Add(field);
            var view = new MeshPreview(node, settings);
            root.Add(view._view);
            root.Add(view._message);
            return root;
        }

        private MeshPreview(MemberNode node, PreviewMeshAttribute settings)
        {
            _node = node;
            _settings = settings;
            _message = Theme.Label("", "usp-muted");
            _view = new Image {scaleMode = ScaleMode.ScaleToFit, tooltip = "Drag to rotate. Scroll to zoom. Double-click to reset."};
            _view.AddToClassList("usp-thumb");
            _view.style.height = Mathf.Clamp(settings.Height, 40, 600);
            _view.RegisterCallback<GeometryChangedEvent>(_ => Queue());
            _view.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                if (evt.clickCount > 1)
                {
                    _angle = new Vector2(18, -28);
                    _zoom = 1;
                    Queue();
                }
                _view.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            _view.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!_view.HasPointerCapture(evt.pointerId)) return;
                _angle.x = Mathf.Clamp(_angle.x - evt.deltaPosition.y, -89, 89);
                _angle.y += evt.deltaPosition.x;
                Queue();
            });
            _view.RegisterCallback<PointerUpEvent>(evt => _view.ReleasePointer(evt.pointerId));
            _view.RegisterCallback<WheelEvent>(evt =>
            {
                _zoom = Mathf.Clamp(_zoom + evt.delta.y * .04f, .32f, 4f);
                Queue();
                evt.StopPropagation();
            });
            _view.RegisterCallback<AttachToPanelEvent>(_ => Queue());
            _view.RegisterCallback<DetachFromPanelEvent>(_ => Release());
            node.Session.BindRefresh(_view, Queue);
        }

        private void Release()
        {
            _view.image = null;
            _preview?.Cleanup();
            _preview = null;
            if (_material) UnityEngine.Object.DestroyImmediate(_material);
            _material = null;
            _queued = false;
        }

        private void Queue()
        {
            if (!_node.Session.Alive) return;
            var available = !_node.IsMixed && _node.Read(0) is Mesh mesh && mesh;
            _view.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            if (!available) { Release(); return; }
            if (_queued || _view.panel == null) return;
            _queued = true;
            _view.schedule.Execute(Render);
        }

        private void Render()
        {
            _queued = false;
            if (_view.panel == null || !_node.Session.Alive || _node.Read(0) is not Mesh mesh || !mesh ||
                !(_view.contentRect.width > 2) || !(_view.contentRect.height > 2)) return;
            try
            {
                _preview ??= new PreviewRenderUtility();
                var camera = _preview.camera;
                camera.clearFlags = CameraClearFlags.Color;
                camera.backgroundColor = EditorGUIUtility.isProSkin ?
                    new Color(.17f, .18f, .2f) : new Color(.68f, .7f, .73f);
                camera.orthographic = true;
                var radius = Mathf.Max(.0001f, mesh.bounds.extents.magnitude);
                camera.orthographicSize = radius * 1.08f * _zoom *
                    Mathf.Max(1f, _view.contentRect.height / _view.contentRect.width);
                camera.nearClipPlane = radius * .02f;
                camera.farClipPlane = radius * 10f;
                camera.transform.position = new Vector3(0, 0, -radius * 4f);
                _preview.lights[0].transform.rotation = Quaternion.Euler(38, -40, 0);
                _preview.lights[0].intensity = 1.15f;
                _preview.lights[1].transform.rotation = Quaternion.Euler(-24, 145, 0);
                _preview.lights[1].intensity = .75f;
                var rotation = Quaternion.Euler(_angle.x, _angle.y, 0);
                Material material = null;
                if (!string.IsNullOrEmpty(_settings.Material) &&
                    MemberCache.TryRead(_node.Owner(0), _settings.Material, out var asset, out _))
                    material = asset as Material;
                if (!material)
                {
                    if (!_material)
                    {
                        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                        if (!shader) throw new InvalidOperationException("Set a material to preview this mesh.");
                        _material = new Material(shader) {hideFlags = HideFlags.HideAndDontSave};
                    }
                    material = _material;
                }

                _preview.BeginPreview(new Rect(0, 0, _view.contentRect.width, _view.contentRect.height), GUIStyle.none);
                try
                {
                    for (int i = 0; i < mesh.subMeshCount; ++i)
                        _preview.DrawMesh(mesh, -(rotation * mesh.bounds.center), rotation, material, i);
                    _preview.Render(true);
                }
                finally { _view.image = _preview.EndPreview(); }
                _message.text = "";
            }
            catch (Exception ex)
            {
                Release();
                _message.text = ex.GetBaseException().Message;
            }
        }
    }
}
