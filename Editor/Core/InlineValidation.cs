using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using UnityEditor;

namespace Unispect.Editor
{
    internal sealed class InlineValidation
    {
        private sealed class Entry
        {
            internal string Target;
            internal ValidationIssue Issue;
        }

        private readonly InspectorSession _session;
        private readonly Dictionary<string, List<Entry>> _byPath = new();
        private readonly HashSet<string> _errors = new();

        internal InlineValidation(InspectorSession session) => _session = session;

        internal void Update(string changedPath)
        {
            _byPath.Clear();
            _errors.Clear();
            foreach (var target in _session.Targets)
            {
                if (!target) continue;
                foreach (var issue in ValidationBridge.Check(target, changedPath))
                {
                    string path = ValidationBridge.PathOf(issue) ?? "";
                    if (!_byPath.TryGetValue(path, out var messages)) _byPath.Add(path, messages = new List<Entry>());
                    messages.Add(new Entry {Target = target.name, Issue = issue});
                    if (!ValidationBridge.IsError(issue)) continue;
                    while (true)
                    {
                        _errors.Add(path);
                        int dot = path.LastIndexOf('.');
                        if (dot < 0) break;
                        path = path.Substring(0, dot);
                    }
                }
            }
        }

        internal bool HasErrors(string path) => _errors.Contains(path);

        internal void Add(MemberNode node, VisualElement host)
        {
            string path = node?.Path ?? "";
            var container = new VisualElement {name = "usp-messages", pickingMode = PickingMode.Ignore};
            host.Add(container);
            List<Entry> previous = null;
            _session.BindRefresh(container, () =>
            {
                _byPath.TryGetValue(path, out var messages);
                if (ReferenceEquals(messages, previous)) return;
                previous = messages;
                container.Clear();
                if (messages == null) return;
                foreach (var entry in messages)
                {
                    var issue = entry.Issue;
                    var text = ValidationBridge.MessageOf(issue);
                    if (_session.Targets.Length > 1) text = entry.Target + " · " + text;
                    var box = new HelpBox(text,
                        issue.Severity switch
                        {
                            ValidationSeverity.Error => HelpBoxMessageType.Error,
                            ValidationSeverity.Info => HelpBoxMessageType.Info,
                            _ => HelpBoxMessageType.Warning
                        });
                    box.AddToClassList("usp-issue");
                    container.Add(box);
                    if (WarningException.Supports(issue))
                        box.AddManipulator(new ContextualMenuManipulator(menu =>
                            menu.menu.AppendAction("Ignore this warning in project", _ =>
                                IgnoredWarnings.instance.Ignore(issue))));
                    if (!ValidationBridge.CanFix(issue)) continue;
                    var fix = new Button(() =>
                    {
                        if (!_session.Alive || EditorApplication.isPlayingOrWillChangePlaymode ||
                            _session.SerializedObject.hasModifiedProperties || node != null && !Conditions.CanEdit(node))
                        {
                            box.text = text + "\nFinish pending edits and check field access before applying this fix.";
                            return;
                        }
                        ValidationBridge.Fix(issue);
                        if (_session.Alive && !_session.SerializedObject.hasModifiedProperties)
                        {
                            _session.SerializedObject.Update();
                            _session.Refresh();
                        }
                    }) {text = issue.FixLabel ?? "Fix"};
                    fix.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
                    box.Add(fix);
                }
            });
        }
    }
}
