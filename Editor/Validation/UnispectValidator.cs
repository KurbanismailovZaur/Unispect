using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    [InitializeOnLoad]
    // Reset вызывается явно при смене режима и выгрузке кода, ClearResults также при Undo.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class UnispectValidator
    {
        private static ConditionalWeakTable<Object, Dictionary<MemberInfo, ValidationWalker.Branch>> _cache = new();

        static UnispectValidator()
        {
            EditorApplication.playModeStateChanged += _ => Reset();
            AssemblyReloadEvents.beforeAssemblyReload += Reset;
            Undo.undoRedoPerformed += ClearResults;
        }

        private static void ClearResults() => _cache = new();

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        internal static void Reset()
        {
            ClearResults();
            ValidationPlan.Clear();
        }

        /// <summary>Проверяет объект. Если изменилась одна ветвь, передайте её путь для частичного обновления.</summary>
        public static IReadOnlyList<ValidationIssue> Check(Object target, string changedPath = null)
        {
            if (!target)
                throw new ArgumentNullException(nameof(target));
            using var walker = new ValidationWalker(target, CancellationToken.None);
            return walker.Run(_cache.GetOrCreateValue(target), changedPath);
        }

        /// <summary>Проверяет актуальность, применяет одно исправление с Undo и повторяет проверку.</summary>
        public static bool TryFix(ValidationIssue issue, out string error) =>
            TryFix(issue, issue?.Stamp, out error);

        internal static bool TryFix(ValidationIssue issue, string expectedStamp, out string error)
        {
            error = null;
            if (issue?.CanFix != true)
            {
                error = "This result has no fix.";
                return false;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                error = "Fixes are available in Edit Mode after compilation.";
                return false;
            }

            try
            {
                Object target = issue.Location.Resolve(false);
                if (!target)
                {
                    error = "Open the target and scan again.";
                    return false;
                }

                if (!Writable(target, issue, out error))
                    return false;
                Action action;
                using (var walker = new ValidationWalker(target, CancellationToken.None, true))
                {
                    ValidationIssue current = walker.Run().FirstOrDefault(issue.Matches);
                    if (current == null || current.Stamp != expectedStamp)
                    {
                        error = "The value or validation result changed. Scan again.";
                        return false;
                    }
                    action = walker.ActionFor(current);
                }

                Apply(target, issue, action);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        private static bool Writable(Object target, ValidationIssue issue, out string error)
        {
            error = null;
            if (target.GetType().FullName != issue.ObjectType ||
                !string.IsNullOrEmpty(issue.GlobalId) &&
                GlobalObjectId.GetGlobalObjectIdSlow(target).ToString() != issue.GlobalId)
            {
                error = "The object changed. Scan again.";
                return false;
            }
            if ((target.hideFlags & HideFlags.NotEditable) != 0 ||
                ValidationLocation.GetGameObject(target) && PrefabUtility.IsPartOfImmutablePrefab(target) ||
                !string.IsNullOrEmpty(issue.AssetPath) && !AssetDatabase.IsOpenForEdit(issue.AssetPath))
            {
                error = "The target is read-only.";
                return false;
            }
            return true;
        }

        private static void Apply(Object target, ValidationIssue issue, Action action)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            string title = "Unispect • " + issue.FixLabel;
            Undo.SetCurrentGroupName(title);
            try
            {
                Undo.RegisterCompleteObjectUndo(target, title);
                action();
                if (!target)
                    throw new InvalidOperationException("The fix removed its target.");
                if (ValidationLocation.GetGameObject(target) && PrefabUtility.IsPartOfPrefabInstance(target))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                EditorUtility.SetDirty(target);
                GameObject gameObject = ValidationLocation.GetGameObject(target);
                if (gameObject && !EditorUtility.IsPersistent(target))
                    EditorSceneManager.MarkSceneDirty(gameObject.scene);

                if (Check(target).Any(i => i.Path == issue.Path && i.Rule == issue.Rule &&
                    i.Order == issue.Order))
                    throw new InvalidOperationException("The fix did not resolve this result.");
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                _cache.Remove(target);
                throw;
            }
            finally
            {
                Undo.IncrementCurrentGroup();
            }
        }
    }

    internal static class ValidationBridge
    {
        internal static IReadOnlyList<ValidationIssue> Check(Object target, string changedPath = null) =>
            UnispectValidator.Check(target, changedPath);

        internal static string PathOf(ValidationIssue issue) => issue.Path;
        internal static string MessageOf(ValidationIssue issue) => issue.Message;
        internal static bool IsError(ValidationIssue issue) => issue.Severity == ValidationSeverity.Error;
        internal static bool CanFix(ValidationIssue issue) => issue.CanFix;

        internal static void Fix(ValidationIssue issue)
        {
            if (!UnispectValidator.TryFix(issue, out string error))
                Debug.LogWarning("Unispect. " + error, issue.Target);
        }
    }
}
