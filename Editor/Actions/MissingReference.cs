using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Unispect.Editor
{
    internal sealed class MissingReference
    {
        internal long Id { get; }
        internal string ClassName { get; }
        internal string Namespace { get; }
        internal string Assembly { get; }
        internal string Data { get; }
        internal bool Linked { get; }
        internal string Title => string.IsNullOrEmpty(Namespace) ? ClassName : $"{Namespace}.{ClassName}";
        internal string Migration => "[UnityEngine.Scripting.APIUpdating.MovedFrom(true, " +
            $"sourceNamespace: {Quote(Namespace)}, sourceAssembly: {Quote(Assembly)}, sourceClassName: {Quote(ClassName)})]";

        internal MissingReference(long id, string className, string space, string assembly, string data, bool linked)
        {
            Id = id;
            ClassName = className;
            Namespace = space;
            Assembly = assembly;
            Data = data;
            Linked = linked;
        }

        private static string Quote(string text) => "\"" +
            (text ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";

        internal static MissingReference[] Find(MemberNode node, int index)
        {
            var target = node.Targets[index];
            if (target == null || !SerializationUtility.HasManagedReferencesWithMissingTypes(target))
                return Array.Empty<MissingReference>();
            using var serialized = new SerializedObject(target);
            using SerializedProperty property = serialized.FindProperty(node.Path);
            if (property?.propertyType != SerializedPropertyType.ManagedReference)
                return Array.Empty<MissingReference>();

            // В Unity 6.7 даже у потерянной ссылки id поля может быть -2 (как у null).
            // Тогда показываем записи всего объекта, но не связываем их с полем автоматически.
            long id = property.managedReferenceId;
            return SerializationUtility.GetManagedReferencesWithMissingTypes(target)
                .Where(item => id < 0 || item.referenceId == id)
                .Select(item => new MissingReference(item.referenceId, item.className, item.namespaceName,
                    item.assemblyName, item.serializedData, id == item.referenceId)).ToArray();
        }

        internal bool SameAs(MissingReference other) =>
            other != null && Id == other.Id && ClassName == other.ClassName && Namespace == other.Namespace &&
            Assembly == other.Assembly && Data == other.Data && Linked == other.Linked;

        internal void CompleteRecovery(MemberNode node)
        {
            // После записи объекта Unity иногда продолжает возвращать уже заменённую
            // запись. Удаляем только выбранный ID, если в графе не осталось других
            // пустых ссылок, которым могут принадлежать эти данные.
            var target = node.Targets[0];
            if (!target || !SerializationUtility.HasManagedReferencesWithMissingTypes(target)) return;
            using var source = new SerializedObject(target);
            using var field = source.GetIterator();
            bool descend = true;
            bool written = false;
            var ids = new HashSet<long>();
            while (field.Next(descend))
            {
                descend = field.propertyType == SerializedPropertyType.Generic;
                if (field.propertyType != SerializedPropertyType.ManagedReference) continue;
                long id = field.managedReferenceId;
                if (id < 0 || id == Id) return;
                if (field.propertyPath == node.Path) written = true;
                descend = ids.Add(id);
            }
            if (written && SerializationUtility.GetManagedReferencesWithMissingTypes(target)
                .Any(m => m.referenceId == Id && m.serializedData == Data))
                SerializationUtility.ClearManagedReferenceWithMissingType(target, Id);
        }
    }
}
