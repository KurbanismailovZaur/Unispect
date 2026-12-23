using System;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static partial class InspectorNavigation
    {
        [AutoStaticsCleanup] private static Object _target;
        [AutoStaticsCleanup] private static string _path;

        // Подписка ограничена временем жизни панели.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static event Action<Object, string> Requested;

        internal static void Reveal(Object target, string path)
        {
            if (!target) return;
            EditorApplication.delayCall -= Clear;
            _target = target;
            _path = path;
            Selection.activeObject = target is UnityEngine.Component component ? component.gameObject : target;
            EditorGUIUtility.PingObject(target);
            Requested?.Invoke(target, path);
            EditorApplication.delayCall -= EnsureSelection;
            EditorApplication.delayCall += EnsureSelection;
        }

        internal static void Consume(InspectorSession session)
        {
            if (!_target || !session.Targets.Contains(_target)) return;
            session.OnReveal(_target, _path);
            Clear();
        }

        private static void EnsureSelection()
        {
            if (!_target) return;
            var selected = _target is UnityEngine.Component component ? component.gameObject : _target;
            if (Selection.activeObject != selected)
            {
                Clear();
                return;
            }
            // Смена выделения из отдельного окна может обрабатываться позже,
            // чем delayCall. Не трогаем закреплённый инспектор.
            var tracker = ActiveEditorTracker.sharedTracker;
            if (!tracker.isLocked && !tracker.activeEditors.Any(e => e && e.targets.Contains(_target)))
                tracker.ForceRebuild();
            EditorApplication.delayCall += Clear;
        }

        private static void Clear()
        {
            EditorApplication.delayCall -= Clear;
            _target = null;
            _path = null;
        }
    }
}
