using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class ValidationFixes
    {
        private static string RowPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int end = path.LastIndexOf("].", StringComparison.Ordinal);
            return end < 0 ? null : path.Substring(0, end + 1);
        }

        // Переносим версию строки на соседнее исправление только если
        // изменилось само исправленное поле, а остальная часть строки совпала.
        private static string Neighbours(Object target, string rowPath, string path, out string stamp)
        {
            stamp = null;
            if (!target || rowPath == null) return null;
            using var source = new SerializedObject(target);
            using var row = source.FindProperty(rowPath);
            if (row == null) return null;
            stamp = row.contentHash.ToString();
            int depth = row.depth;
            var data = new StringBuilder();
            bool found = false, descend = true;
            while (row.Next(descend) && row.depth > depth)
            {
                string item = row.propertyPath;
                descend = path.StartsWith(item + ".", StringComparison.Ordinal);
                if (descend) continue;
                if (item == path) found = true;
                else data.Append(item).Append('=').Append(row.contentHash).Append('|');
            }
            return found ? data.ToString() : null;
        }

        private static bool ApplyOne(ValidationIssue issue,
            Dictionary<(EntityId, string, string), string> updated, out string error)
        {
            try
            {
                var target = issue.Location.Resolve(false);
                var row = RowPath(issue.Path);
                if (!target || row == null || issue.Stamp == null)
                    return UnispectValidator.TryFix(issue, out error);
                var key = (target.GetEntityId(), row, issue.Stamp);
                if (!updated.TryGetValue(key, out string expected)) expected = issue.Stamp;
                string before = Neighbours(target, row, issue.Path, out _);
                if (!UnispectValidator.TryFix(issue, expected, out error)) return false;
                if (before != null && before == Neighbours(target, row, issue.Path, out string stamp))
                    updated[key] = stamp;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.GetBaseException().Message;
                return false;
            }
        }

        internal static int Apply(IEnumerable<ValidationIssue> issues, out string message)
        {
            var ready = new List<ValidationIssue>();
            var failures = new List<string>();
            foreach (ValidationIssue issue in issues.Where(i => i.CanFix).Distinct())
            {
                try
                {
                    if (issue.Location.Resolve(true))
                        ready.Add(issue);
                    else
                        failures.Add($"Reopen and scan {issue.ObjectPath}.");
                }
                catch (Exception exception)
                {
                    failures.Add(exception.GetBaseException().Message);
                }
            }

            int count = 0;
            if (ready.Count != 0)
            {
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                try
                {
                    var updated = new Dictionary<(EntityId, string, string), string>();
                    foreach (ValidationIssue issue in ready)
                    {
                        if (ApplyOne(issue, updated, out string error))
                            count++;
                        else
                            failures.Add($"{issue.ObjectPath}  {issue.Path}  {error}");
                    }
                }
                finally
                {
                    Undo.CollapseUndoOperations(group);
                    Undo.SetCurrentGroupName("Unispect • Fix validation results");
                    Undo.IncrementCurrentGroup();
                }
            }

            message = $"Applied {count}.";
            if (failures.Count > 0)
                message += $" Skipped {failures.Count}.\n" + string.Join("\n", failures.Take(3));
            return count;
        }
    }
}
