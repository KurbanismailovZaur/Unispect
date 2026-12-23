using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Unispect.Editor
{
    internal static class ValidationFixes
    {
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
                    foreach (ValidationIssue issue in ready)
                    {
                        if (UnispectValidator.TryFix(issue, out string error))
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
