using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    // Уведомления PropertyField приходят также при Bind, повторной привязке
    // и Undo. Отделяем их от редактирования до запуска пользовательского кода.
    internal sealed class PropertyWatch
    {
        private readonly MemberNode _node;
        private uint _hash;
        private bool _mixed;

        internal PropertyWatch(MemberNode node, SerializedProperty property)
        {
            _node = node;
            Snapshot(property);
        }

        internal void Connect(PropertyField field)
        {
            field.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                if (evt.target != field) return;
                Undo.undoRedoPerformed -= Restore;
                Undo.undoRedoPerformed += Restore;
                Restore();
            });
            field.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                if (evt.target == field) Undo.undoRedoPerformed -= Restore;
            });
            field.RegisterCallback<SerializedPropertyChangeEvent>(evt =>
            {
                if (evt.changedProperty != null) Changed();
            });
        }

        private void Snapshot(SerializedProperty property)
        {
            _hash = property.contentHash;
            _mixed = property.hasMultipleDifferentValues;
        }

        internal void Restore()
        {
            if (!_node.Session.Alive || !_node.SerializedObject.targetObject) return;
            if (!_node.SerializedObject.hasModifiedProperties)
                _node.SerializedObject.UpdateIfRequiredOrScript();
            using var property = _node.Property;
            if (property != null) Snapshot(property);
        }

        internal void Changed()
        {
            if (!_node.Session.Alive) return;
            using var property = _node.Property;
            if (property == null ||
                _hash == property.contentHash && _mixed == property.hasMultipleDifferentValues) return;
            Snapshot(property);
            if (!Undo.isProcessing) _node.NotifyChanged();
        }
    }
}
