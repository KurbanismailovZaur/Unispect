using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Unispect.Editor
{
    // Запись привязана к конкретному результату. Смена текста или серьёзности
    // правила снова делает проблему видимой. Переименование файла не влияет на GUID.
    [Serializable]
    internal sealed class WarningException
    {
        [SerializeField] private string _id;
        [SerializeField] private string _type;
        [SerializeField] private string _path;
        [SerializeField] private string _rule;
        [SerializeField] private int _order;
        [SerializeField] private string _message;
        [SerializeField] private string _label;

        internal string Label => _label;
        internal string Description => $"{_rule} · {_message}";

        internal static bool Supports(ValidationIssue issue) =>
            issue?.Severity == ValidationSeverity.Warning && !string.IsNullOrEmpty(issue.GlobalId);

        internal WarningException(ValidationIssue issue)
        {
            if (!Supports(issue))
                throw new ArgumentException("Only a warning on a saved object can be ignored.", nameof(issue));
            _id = issue.GlobalId;
            _type = issue.ObjectType;
            _path = issue.Path ?? "";
            _rule = issue.Rule;
            _order = issue.Order;
            _message = issue.Message;
            _label = string.IsNullOrEmpty(issue.Path) ? issue.ObjectPath : $"{issue.ObjectPath} · {issue.Path}";
        }

        internal bool Matches(ValidationIssue issue) =>
            Supports(issue) && _id == issue.GlobalId && _type == issue.ObjectType &&
            _path == (issue.Path ?? "") && _rule == issue.Rule && _order == issue.Order && _message == issue.Message;
    }

    [FilePath("ProjectSettings/UnispectWarnings.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class IgnoredWarnings : ScriptableSingleton<IgnoredWarnings>
    {
        [SerializeField] private List<WarningException> _entries = new();

        internal event Action Changed;
        internal IReadOnlyList<WarningException> Entries => _entries;

        internal static bool Contains(ValidationIssue issue) =>
            WarningException.Supports(issue) && instance._entries.Any(item => item.Matches(issue));

        internal void Ignore(ValidationIssue issue)
        {
            if (!WarningException.Supports(issue) || Contains(issue)) return;
            _entries.Add(new WarningException(issue));
            SaveAndRefresh();
        }

        internal void Restore(WarningException entry)
        {
            if (_entries.Remove(entry))
                SaveAndRefresh();
        }

        private void SaveAndRefresh()
        {
            Save(true);
            Changed?.Invoke();
        }
    }
}
