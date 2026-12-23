using UnityEditor;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed partial class ValidatorWindow
    {
        private sealed class Row : VisualElement
        {
            private readonly ValidatorWindow _window;
            private readonly Toggle _check;
            private readonly Label _severity;
            private readonly Label _title;
            private readonly Label _detail;
            private readonly Label _location;
            private readonly Button _fix;
            private ValidationIssue _issue;

            internal Row(ValidatorWindow window)
            {
                _window = window;
                Theme.Row(this);
                AddToClassList("usp-result");
                _check = AddToggle(this, "", false, value =>
                {
                    if (value)
                        _window._selected.Add(_issue);
                    else
                        _window._selected.Remove(_issue);
                    _window.UpdateSelection();
                });

                var body = new VisualElement();
                body.style.minWidth = 0;
                body.style.flexGrow = 1;
                body.style.flexShrink = 1;
                Add(body);
                var headline = new VisualElement();
                Theme.Row(headline);
                body.Add(headline);
                _severity = Line(headline);
                _severity.AddToClassList("usp-severity");
                _title = Line(headline);
                _title.AddToClassList("usp-section");
                _detail = Line(body);
                _location = Line(body);
                _location.AddToClassList("usp-muted");

                var buttons = new VisualElement();
                buttons.style.flexShrink = 0;
                Add(buttons);
                AddButton(buttons, "Open", () => Reveal(_issue));
                _fix = AddButton(buttons, "Fix", () => _window.Preview(new[] { _issue }));
                body.RegisterCallback<ClickEvent>(e =>
                {
                    if (e.clickCount == 2)
                        Reveal(_issue);
                });
                this.AddManipulator(new ContextualMenuManipulator(menu =>
                {
                    menu.menu.AppendAction("Reveal object", _ => Reveal(_issue));
                    if (!_window._preview && WarningException.Supports(_issue))
                        menu.menu.AppendAction("Ignore this warning in project", _ =>
                            IgnoredWarnings.instance.Ignore(_issue));
                    if (!_window._preview && !string.IsNullOrEmpty(_issue.AssetPath))
                        menu.menu.AppendAction("Exclude file", _ => _window._skipField.value =
                            string.IsNullOrWhiteSpace(_window._skip) ? _issue.AssetPath :
                            _window._skip + ";" + _issue.AssetPath);
                }));
            }

            private static Label Line(VisualElement parent)
            {
                var label = new Label { enableRichText = false };
                label.style.whiteSpace = WhiteSpace.NoWrap;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                parent.Add(label);
                return label;
            }

            internal void Bind(ValidationIssue issue)
            {
                _issue = issue;
                bool preview = _window._preview;
                ShowElement(_check, preview);
                _check.SetValueWithoutNotify(_window._selected.Contains(issue));
                ShowElement(_fix, !preview && issue.CanFix);
                _fix.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
                _fix.tooltip = issue.FixLabel ?? "";
                _severity.text = preview ? "Fix" : issue.Severity.ToString();
                EnableInClassList("usp-invalid", !preview && issue.Severity == ValidationSeverity.Error);
                EnableInClassList("usp-warn", !preview && issue.Severity == ValidationSeverity.Warning);
                _title.text = preview ? issue.FixLabel : issue.Message;
                _detail.text = string.IsNullOrEmpty(issue.Path) ? issue.ObjectPath : $"{issue.ObjectPath}   ·   {issue.Path}";
                _location.text = preview ? issue.Message : string.IsNullOrEmpty(issue.AssetPath) ?
                    issue.Rule : $"{issue.Rule}   ·   {issue.AssetPath}";
                tooltip = $"{issue.Message}\n{issue.ObjectType}   {issue.Path}\n{issue.AssetPath}\n{issue.Rule}";
            }
        }
    }
}
