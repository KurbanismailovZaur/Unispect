using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed partial class ValidatorWindow
    {
        private VisualElement _toolbar;
        private VisualElement _filters;
        private VisualElement _actions;
        private VisualElement _confirm;
        private Foldout _options;
        private VisualElement _ignored;
        private ScrollView _entries;
        private EnumField _scopeField;
        private ToolbarSearchField _search;
        private TextField _rootField;
        private TextField _skipField;
        private Toggle _errors;
        private Toggle _warnings;
        private Toggle _info;
        private Toggle _fixable;
        private ListView _list;
        private Label _empty;
        private Label _message;
        private HelpBox _notice;
        private HelpBox _feedback;
        private IVisualElementScheduledItem _dismiss;
        private ProgressBar _progress;
        private Button _apply;
        private Button _previewButton;
        private Button _exportButton;
        private Button _cancel;

        private static VisualElement Bar(VisualElement parent)
        {
            var bar = new VisualElement();
            bar.AddToClassList("usp-bar");
            parent.Add(bar);
            return bar;
        }

        private static Button AddButton(VisualElement parent, string text, Action action, bool accent = false)
        {
            var button = new Button(action) { text = text };
            button.AddToClassList("usp-validator-button");
            if (accent)
                button.AddToClassList("usp-accent");
            parent.Add(button);
            return button;
        }

        private static Toggle AddToggle(VisualElement parent, string text, bool initial, Action<bool> changed)
        {
            var toggle = new Toggle { text = text, value = initial };
            toggle.RegisterValueChangedCallback(e => changed(e.newValue));
            parent.Add(toggle);
            return toggle;
        }

        private static void ShowElement(VisualElement element, bool show) =>
            element.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        internal void CreateGUI()
        {
            _ready = false;
            VisualElement root = rootVisualElement;
            root.Clear();
            Theme.Apply(root);
            root.AddToClassList("usp-validator");
            _toolbar = Bar(root);
            _toolbar.Add(Theme.Label("Scope", "usp-section"));
            _scopeField = new EnumField(_scope) { tooltip = "Choose what to validate" };
            _scopeField.style.flexGrow = 1;
            _scopeField.style.minWidth = 100;
            _scopeField.RegisterValueChangedCallback(e =>
            {
                _scope = (ValidationScope)e.newValue;
                SettingsChanged();
            });
            _toolbar.Add(_scopeField);
            AddToggle(_toolbar, "Live", _live, value =>
            {
                _live = value;
                if (value)
                    Queue(true);
                else
                {
                    _full = false;
                    _changed.Clear();
                }
            }).tooltip = "Recheck edited objects while this window is open";
            AddButton(_toolbar, "Scan", () => StartScan(), true).AddToClassList("usp-scan");
            Options(root);

            _progress = new ProgressBar();
            _progress.style.flexGrow = 1;
            var progressRow = Bar(root);
            progressRow.Add(_progress);
            _cancel = AddButton(progressRow, "Cancel", () => _cancellation?.Cancel());

            _filters = Bar(root);
            _filters.AddToClassList("usp-filters");
            _search = new ToolbarSearchField { tooltip = "Find a message, path, object, type or rule", placeholderText = "Filter results" };
            _search.style.flexGrow = 1;
            _search.style.flexBasis = 180;
            _search.style.minWidth = 120;
            _search.RegisterValueChangedCallback(_ => Refresh());
            _filters.Add(_search);
            _fixable = AddToggle(_filters, "Fixable", false, _ => Refresh());
            VisualElement filters = new VisualElement();
            Theme.Row(filters);
            filters.style.flexWrap = Wrap.Wrap;
            _filters.Add(filters);
            _errors = AddToggle(filters, "Errors", true, _ => Refresh());
            _warnings = AddToggle(filters, "Warnings", true, _ => Refresh());
            _info = AddToggle(filters, "Info", true, _ => Refresh());

            _message = new Label();
            _message.AddToClassList("usp-report");
            _message.AddToClassList("usp-section");
            _message.style.whiteSpace = WhiteSpace.Normal;
            root.Add(_message);

            _list = new ListView(_visible, 72, () => new Row(this),
                (element, index) => ((Row)element).Bind(_visible[index]))
            {
                selectionType = SelectionType.None,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            _list.style.flexGrow = 1;
            _list.style.minHeight = 72;
            root.Add(_list);
            _empty = new Label();
            _empty.style.unityTextAlign = TextAnchor.MiddleCenter;
            _empty.style.whiteSpace = WhiteSpace.Normal;
            _empty.style.flexGrow = 1;
            _empty.AddToClassList("usp-muted");
            root.Add(_empty);
            _notice = new HelpBox("", HelpBoxMessageType.Info);
            root.Add(_notice);
            _feedback = new HelpBox("", HelpBoxMessageType.Info);
            ShowElement(_feedback, false);
            root.Add(_feedback);

            _actions = Bar(root);
            _previewButton = AddButton(_actions, "Preview fixes", () => Preview(_visible), true);
            _exportButton = AddButton(_actions, "Export JSON", Export);
            _exportButton.tooltip = "Export the whole report, including filtered results";
            _confirm = Bar(root);
            _apply = AddButton(_confirm, "Apply", Apply, true);
            AddButton(_confirm, "Cancel", () =>
            {
                _preview = false;
                _selected.Clear();
                Refresh();
            });

            _ready = true;
            Refresh();
            if (_live && _report == null && _scan == null)
                Queue(true);
        }

        private void Options(VisualElement root)
        {
            _options = new Foldout { text = "Paths & exclusions", value = false };
            _options.AddToClassList("usp-options");
            root.Add(_options);
            _rootField = new TextField("Root") { value = _root, isDelayed = true };
            _rootField.RegisterValueChangedCallback(e =>
            {
                _root = string.IsNullOrWhiteSpace(e.newValue) ? "Assets" :
                    e.newValue.Trim().Replace('\\', '/').TrimEnd('/');
                _rootField.SetValueWithoutNotify(_root);
                SettingsChanged();
            });
            _rootField.tooltip = "File or folder under Assets";
            _options.Add(_rootField);
            _skipField = new TextField("Exclude") { value = _skip, isDelayed = true };
            _skipField.RegisterValueChangedCallback(e =>
            {
                _skip = e.newValue;
                SettingsChanged();
            });
            _skipField.tooltip = "Separate paths with a semicolon, e.g. Assets/Vendor;Assets/Example.unity";
            _options.Add(_skipField);
            AddToggle(_options, "Hierarchy markers", _markers, value =>
            {
                _markers = value;
                ValidationHierarchy.Show(value ? _report : null);
            });
            _ignored = Theme.Box("usp-ignored");
            _ignored.Add(Theme.Label("Ignored warnings in this project", "usp-section"));
            _entries = new ScrollView(ScrollViewMode.Vertical);
            _entries.style.maxHeight = 126;
            _ignored.Add(_entries);
            _options.Add(_ignored);
            PopulateIgnored();
            _options.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == _options) FitWindow();
            });
        }

        private void PopulateIgnored()
        {
            _entries.Clear();
            foreach (var item in IgnoredWarnings.instance.Entries)
            {
                var row = Theme.Box("usp-ignored-item");
                Theme.Row(row);
                var caption = new Label($"{item.Label}   ·   {item.Description}") { enableRichText = false };
                caption.tooltip = caption.text;
                caption.style.flexGrow = 1;
                caption.style.overflow = Overflow.Hidden;
                caption.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(caption);
                AddButton(row, "Restore", () => IgnoredWarnings.instance.Restore(item));
                _entries.Add(row);
            }
            int count = IgnoredWarnings.instance.Entries.Count;
            _options.text = "Paths & exclusions" + (count > 0 ? $"   ·   {count} ignored" : "");
            ShowElement(_ignored, count > 0);
            FitWindow();
        }

        private void FitWindow()
        {
            int options = !_preview && _options.value ? 80 + Math.Min(130, IgnoredWarnings.instance.Entries.Count * 32) : 0;
            minSize = new Vector2(320, 320 + options);
        }

        private void Refresh()
        {
            if (!_ready)
                return;
            bool busy = _scan != null;
            bool hasResults = _report != null;
            if (!_preview)
            {
                _visible.Clear();
                if (hasResults)
                    _visible.AddRange(_report.Issues.Where(Matches));
            }

            ShowElement(_toolbar, !_preview);
            ShowElement(_options, !_preview);
            FitWindow();
            _options.SetEnabled(!busy);
            _toolbar.SetEnabled(!busy);
            _rootField.SetEnabled(!InScene);
            ShowElement(_cancel.parent, busy);
            ShowElement(_filters, !_preview);
            ShowElement(_actions, !_preview);
            ShowElement(_confirm, _preview);
            ShowElement(_notice, _preview);
            ShowElement(_list, _visible.Count > 0);
            ShowElement(_empty, _visible.Count == 0);
            _list.SetEnabled(!busy);
            _exportButton.SetEnabled(!busy && hasResults);
            _previewButton.SetEnabled(!busy && _visible.Any(i => i.CanFix) &&
                !EditorApplication.isPlayingOrWillChangePlaymode);
            _empty.text = busy ? "Checking objects…" : !hasResults ? "Choose a scope and select Scan." :
                _report.Issues.Count == 0 ? "No issues found." : "No results match the filters.";
            _errors.text = $"Errors {_report?.Errors ?? 0}";
            _warnings.text = $"Warnings {_report?.Warnings ?? 0}";
            _info.text = $"Info {_report?.Info ?? 0}";
            _message.text = hasResults ?
                $"{_report.Status}   ·   {_report.Objects} checked   ·   {_visible.Count} shown" : "Validator";
            _message.EnableInClassList("usp-danger", !_preview && _report?.Status is ValidationStatus.Invalid or ValidationStatus.Failed);
            if (_preview)
            {
                _message.text = $"Review fixes   ·   {_visible.Count} available";
                _notice.text = "Only checked fixes will run. Closed scenes open additively. " +
                    "Undo covers serialized changes on each target. Save changes manually.";
                UpdateSelection();
            }
            _list.RefreshItems();
        }

        private bool Matches(ValidationIssue issue)
        {
            if (_fixable.value && !issue.CanFix ||
                issue.Severity == ValidationSeverity.Error && !_errors.value ||
                issue.Severity == ValidationSeverity.Warning && !_warnings.value ||
                issue.Severity == ValidationSeverity.Info && !_info.value)
                return false;
            string query = _search.value?.Trim();
            return string.IsNullOrEmpty(query) || new[] { issue.AssetPath, issue.ObjectType,
                issue.ObjectPath, issue.Message, issue.Path, issue.Rule }.Any(s =>
                    s?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void UpdateSelection()
        {
            _apply.text = $"Apply {_selected.Count}";
            _apply.SetEnabled(_selected.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
        }

        private void Notify(string message)
        {
            _dismiss?.Pause();
            _feedback.text = message;
            ShowElement(_feedback, true);
            _dismiss = _feedback.schedule.Execute(() => ShowElement(_feedback, false)).StartingIn(6000);
        }

        private void Export()
        {
            string path = EditorUtility.SaveFilePanel("Export validation report", "", "Unispect", "json");
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                File.WriteAllText(path, _report.ToJson(), new UTF8Encoding(false));
                Notify("Report exported.");
            }
            catch (Exception exception)
            {
                Notify(exception.Message);
            }
        }
    }
}
