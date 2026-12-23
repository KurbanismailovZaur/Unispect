using System;

namespace Unispect
{
    public enum ValidationSeverity
    {
        Error,
        Warning,
        Info
    }

    public readonly struct ValidationResult
    {
        public static ValidationResult Valid => default;

        public bool IsValid => Message == null;
        public ValidationSeverity Severity { get; }
        public string Message { get; }
        public Action FixAction { get; }
        public string FixLabel { get; }

        public ValidationResult(string message, ValidationSeverity severity = ValidationSeverity.Error,
            Action fixAction = null, string fixLabel = null)
        {
            Message = string.IsNullOrWhiteSpace(message) ? "Invalid value." : message;
            Severity = severity;
            FixAction = fixAction;
            FixLabel = fixAction == null ? null : string.IsNullOrWhiteSpace(fixLabel) ? "Fix" : fixLabel;
        }

        public static ValidationResult Error(string message) => new(message);

        public static ValidationResult Warning(string message) => new(message, ValidationSeverity.Warning);

        public static ValidationResult Info(string message) => new(message, ValidationSeverity.Info);

        public ValidationResult WithFix(Action action, string label = null) =>
            IsValid ? this : new ValidationResult(Message, Severity, action, label);

        public ValidationResult WithFix(string title, Action fixAction) => WithFix(fixAction, title);
    }
}
