using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Unispect.Editor
{
    public enum ValidationScope
    {
        Project,
        Selection,
        OpenScenes,
        Assets,
        Prefabs,
        Scenes,
        Changed
    }

    public enum ValidationStatus
    {
        Passed,
        Invalid,
        Cancelled,
        Failed
    }

    public sealed class ValidationOptions
    {
        public ValidationScope Scope { get; set; } = ValidationScope.Project;
        public string Root { get; set; } = "Assets";
        public string[] Exclusions { get; set; } = Array.Empty<string>();
        public string[] Paths { get; set; } = Array.Empty<string>();
        public string GlobalId { get; set; }
        public bool FailOnWarnings { get; set; }
        internal bool IgnoreDeleted { get; set; }
    }

    public sealed class ValidationReport
    {
        [Serializable]
        private sealed class Entry
        {
            public string assetPath;
            public string globalId;
            public string objectPath;
            public string objectType;
            public string path;
            public string rule;
            public string severity;
            public string message;
            public string fix;
        }

        [Serializable]
        private sealed class Report
        {
            public string status;
            public bool valid;
            public int objects;
            public int errors;
            public int warnings;
            public int info;
            public Entry[] issues;
        }

        internal IReadOnlyDictionary<string, int> Counts { get; }
        public ValidationStatus Status { get; }
        public bool Valid => Status == ValidationStatus.Passed;
        public IReadOnlyList<ValidationIssue> Issues { get; }
        public int Objects { get; }
        public int Errors { get; }
        public int Warnings { get; }
        public int Info => Issues.Count - Errors - Warnings;

        internal ValidationReport(IEnumerable<ValidationIssue> issues, int objects,
            bool failOnWarnings, bool cancelled = false, IReadOnlyDictionary<string, int> counts = null)
        {
            Issues = Array.AsReadOnly(issues.OrderBy(i => i.Severity)
                .ThenBy(i => i.AssetPath, StringComparer.Ordinal)
                .ThenBy(i => i.ObjectPath, StringComparer.Ordinal)
                .ThenBy(i => i.Path, StringComparer.Ordinal)
                .ThenBy(i => i.Rule, StringComparer.Ordinal).ToArray());
            Objects = objects;
            Counts = counts ?? new Dictionary<string, int>();
            Errors = Issues.Count(i => i.Severity == ValidationSeverity.Error);
            Warnings = Issues.Count(i => i.Severity == ValidationSeverity.Warning);
            Status = cancelled ? ValidationStatus.Cancelled :
                Issues.Any(i => i.Rule == "Scan") ? ValidationStatus.Failed :
                Errors > 0 || failOnWarnings && Warnings > 0 ? ValidationStatus.Invalid :
                ValidationStatus.Passed;
        }

        internal ValidationReport Replace(ValidationReport changes, string[] paths)
        {
            bool Changed(string path) => paths.Any(p => ValidationSources.Under(path, p));
            var counts = Counts.Where(pair => !Changed(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var pair in changes.Counts)
                counts[pair.Key] = pair.Value;
            return new ValidationReport(Issues.Where(i => !Changed(i.AssetPath)).Concat(changes.Issues),
                counts.Values.Sum(), false, counts: counts);
        }

        public object ToData() => new Report
        {
            status = Status.ToString(),
            valid = Valid,
            objects = Objects,
            errors = Errors,
            warnings = Warnings,
            info = Info,
            issues = Issues.Select(i => new Entry
            {
                assetPath = i.AssetPath,
                globalId = i.GlobalId,
                objectPath = i.ObjectPath,
                objectType = i.ObjectType,
                path = i.Path,
                rule = i.Rule,
                severity = i.Severity.ToString(),
                message = i.Message,
                fix = i.FixLabel
            }).ToArray()
        };

        public string ToJson(bool prettyPrint = true) => JsonUtility.ToJson(ToData(), prettyPrint);
    }
}
