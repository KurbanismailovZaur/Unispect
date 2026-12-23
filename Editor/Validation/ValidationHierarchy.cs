using System.Collections.Generic;
using System.Linq;
using Unity.Hierarchy;
using Unity.Hierarchy.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    [InitializeOnLoad]
    // При смене режима Show(null) одновременно очищает данные и обновляет Hierarchy.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static partial class ValidationHierarchy
    {
        private const string Badge = "unispect-validation-badge";
        private static readonly Dictionary<EntityId, List<ValidationIssue>> _results = new();

        static ValidationHierarchy()
        {
            HierarchyWindow.BindViewItem += Bind;
            HierarchyWindow.UnbindViewItem += Unbind;
            HierarchyWindow.PopulateContextMenu += Menu;
            EditorApplication.playModeStateChanged += _ => Show(null);
            AssemblyReloadEvents.beforeAssemblyReload += () => Show(null);
        }

        private static void Menu(HierarchyWindow window, HierarchyView view,
            HierarchyViewItem item, DropdownMenu menu)
        {
            if (item?.Handler is not HierarchyGameObjectHandler handler)
                return;
            GameObject target = handler.GetGameObject(item.Node);
            if (target)
                menu.AppendAction("Unispect/Validate hierarchy", _ => ValidatorWindow.Validate(target));
        }

        private static void Unbind(HierarchyWindow window, HierarchyView view, HierarchyViewItem item) =>
            item.RightCustomContainer?.Q<Button>(Badge)?.RemoveFromHierarchy();

        private static void Bind(HierarchyWindow window, HierarchyView view, HierarchyViewItem item)
        {
            if (_results.Count == 0 || item.Node == HierarchyNode.Null ||
                item.Handler is not HierarchyGameObjectHandler handler ||
                !_results.TryGetValue(handler.GetEntityId(item.Node), out List<ValidationIssue> issues))
                return;
            var button = new Button(() => ValidatorWindow.Reveal(issues[0]))
            {
                name = Badge,
                text = issues.Count.ToString(),
                tooltip = string.Join("\n", issues.Take(6).Select(i => $"{i.Path}  {i.Message}"))
            };
            button.style.minWidth = 19;
            button.style.height = 17;
            button.style.marginTop = 0;
            button.style.marginBottom = 0;
            button.style.color = Color.white;
            button.style.backgroundColor = issues[0].Severity == ValidationSeverity.Error ?
                new Color(0.73f, 0.18f, 0.18f) : new Color(0.64f, 0.39f, 0.05f);
            item.RightCustomContainer?.Add(button);
        }

        internal static void Show(ValidationReport report)
        {
            if (_results.Count == 0 && report == null)
                return;
            _results.Clear();
            if (report != null)
            {
                foreach (ValidationIssue issue in report.Issues)
                {
                    if (issue.Severity == ValidationSeverity.Info)
                        continue;
                    Object target = issue.Target;
                    if (!target || EditorUtility.IsPersistent(target))
                        continue;
                    GameObject gameObject = ValidationLocation.GetGameObject(target);
                    if (!gameObject)
                        continue;
                    EntityId id = gameObject.GetEntityId();
                    if (!_results.TryGetValue(id, out List<ValidationIssue> list))
                        _results.Add(id, list = new List<ValidationIssue>());
                    list.Add(issue);
                }
            }

            foreach (HierarchyWindow window in Resources.FindObjectsOfTypeAll<HierarchyWindow>())
            {
                if (window.View == null)
                    continue;
                foreach (HierarchyViewItem item in window.View.Query<HierarchyViewItem>().ToList())
                {
                    Unbind(window, window.View, item);
                    Bind(window, window.View, item);
                }
            }
        }
    }
}
