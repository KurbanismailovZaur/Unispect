using System;
using System.Diagnostics;

namespace Unispect
{
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public abstract class ValidationAttribute : Attribute
    {
        public string Message { get; set; }
        public ValidationSeverity Severity { get; set; } = ValidationSeverity.Error;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class RequiredAttribute : ValidationAttribute
    {
        public string FixAction { get; set; }
        public string FixLabel { get; set; }

        public RequiredAttribute(string message = null) => Message = message;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class RequiredGetAttribute : ValidationAttribute
    {
        public string Source { get; }
        public bool IncludeSelf { get; set; } = true;
        public bool InChildren { get; set; }
        public bool InParents { get; set; }
        public bool IncludeInactive { get; set; }

        public RequiredGetAttribute(string source = null) => Source = source;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true)]
    public sealed class ValidateInputAttribute : ValidationAttribute
    {
        public string Method { get; }

        public ValidateInputAttribute(string method, string message = null)
        {
            Method = method;
            Message = message;
        }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class UniqueAttribute : ValidationAttribute
    {
        public string Member { get; }

        public UniqueAttribute(string member = null) => Member = member;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class NotEmptyAttribute : ValidationAttribute { }

    [Conditional("UNITY_EDITOR")]
    public sealed class MinCountAttribute : ValidationAttribute
    {
        public int Count { get; }
        public MinCountAttribute(int count) => Count = count;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class MaxCountAttribute : ValidationAttribute
    {
        public int Count { get; }
        public MaxCountAttribute(int count) => Count = count;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class PathExistsAttribute : ValidationAttribute { }

    [Conditional("UNITY_EDITOR")]
    public sealed class AssetsOnlyAttribute : ValidationAttribute { }

    [Conditional("UNITY_EDITOR")]
    public sealed class SceneObjectsOnlyAttribute : ValidationAttribute { }
}
