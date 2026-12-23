using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    public static class UnispectInspector
    {
        // SerializedObject принадлежит вызывающему. В Editor Unity связывает дерево
        // автоматически. Из EditorWindow нужно вызвать Bind после добавления в панель.
        public static VisualElement Create(SerializedObject serializedObject)
        {
            if (serializedObject == null || !serializedObject.targetObject)
                return new HelpBox("The inspected object is missing.", HelpBoxMessageType.Warning);
            serializedObject.UpdateIfRequiredOrScript();
            return new InspectorPanel(new InspectorSession(serializedObject));
        }

        public static void Refresh(VisualElement root)
        {
            if (root is InspectorPanel panel) panel.Session.Refresh();
            else root.Query<InspectorPanel>().ForEach(child => child.Session.Refresh());
        }
    }

    public abstract class UnispectEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI() => UnispectInspector.Create(serializedObject);
    }

    [CanEditMultipleObjects]
    [CustomEditor(typeof(MonoBehaviour), true, isFallback = true)]
    internal sealed class BehaviourInspector : UnispectEditor { }

    [CanEditMultipleObjects]
    [CustomEditor(typeof(ScriptableObject), true, isFallback = true)]
    internal sealed class AssetInspector : UnispectEditor { }

    public abstract class UnispectEditorWindow : EditorWindow
    {
        private SerializedObject _source;

        public virtual void CreateGUI()
        {
            Release();
            _source = new SerializedObject(this);
            var scroll = new ScrollView();
            scroll.style.paddingLeft = scroll.style.paddingRight = 8;
            rootVisualElement.Add(scroll);
            var inspector = UnispectInspector.Create(_source);
            scroll.Add(inspector);
            inspector.Bind(_source);
        }

        protected virtual void OnDisable() => Release();

        private void Release()
        {
            if (_source == null) return;
            rootVisualElement.Unbind();
            rootVisualElement.Clear();
            _source.Dispose();
            _source = null;
        }
    }
}
