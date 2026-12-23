using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed partial class FieldValidation
    {
        private readonly ValidationContext _context;
        private readonly CancellationToken _token;
        private readonly Action<string, string, ValidationResult, int> _send;
        private int _ordinal;

        private object Value => _context.Value;
        private Type Type => _context.ValueType;
        private Type OwnerType => _context.Owner.GetType();

        internal FieldValidation(ValidationContext context, CancellationToken token,
            Action<string, string, ValidationResult, int> report)
        {
            _context = context;
            _token = token;
            _send = report;
        }

        private void Report(string path, string rule, ValidationResult result) =>
            _send(path, rule, result, _ordinal);

        private static bool Missing(object value) =>
            value == null || value is Object obj && !obj || value is string text && string.IsNullOrWhiteSpace(text);

        private static string RuleName(Attribute rule) => rule.GetType().Name.Replace("Attribute", "");

        private void Problem(string message) =>
            Report(_context.Path, "Configuration", ValidationResult.Error(message));

        private void Invalid(ValidationAttribute rule, string message, string path = null,
            Action fix = null, string label = null)
        {
            var result = new ValidationResult(string.IsNullOrWhiteSpace(rule.Message) ? message : rule.Message,
                rule.Severity, fix, label);
            Report(path ?? _context.Path, RuleName(rule), result);
        }

        private void Verify(ConditionAttribute rule)
        {
            if (!rule.PlayMode.HasValue && MemberCache.Resolve(OwnerType, rule.Condition) == null)
                Problem($"[{RuleName(rule)}] cannot read '{rule.Condition}' on {OwnerType.Name}.");
        }

        private void Verify(OnValueChangedAttribute rule)
        {
            if (ValidationPlan.Method(OwnerType, rule.Method, Type, t => t == typeof(void)) == null)
                Problem($"[OnValueChanged] expects void {rule.Method}() or void {rule.Method}({Type.Name}).");
        }

        private void Validate(ValidateInputAttribute rule)
        {
            MethodInfo method = ValidationPlan.Method(OwnerType, rule.Method, Type,
                t => t == typeof(bool) || t == typeof(string) || t == typeof(ValidationResult));
            if (method == null)
            {
                Problem($"[ValidateInput] '{rule.Method}' must take zero arguments or one {Type.Name} " +
                    "and return bool, string or ValidationResult.");
                return;
            }

            object result = ValidationPlan.Invoke(method, _context);
            if (result is ValidationResult detailed)
                Report(_context.Path, RuleName(rule), detailed);
            else if (result is false)
                Invalid(rule, $"'{_context.Member.Name}' failed {method.Name}.");
            else if (result is string message && !string.IsNullOrWhiteSpace(message))
                Invalid(rule, message);
        }

        private void Count(ValidationAttribute rule)
        {
            if (!typeof(ICollection).IsAssignableFrom(Type) && Type != typeof(string))
            {
                Problem($"[{RuleName(rule)}] expects a string or collection.");
                return;
            }

            int count = Value is string text ? text.Length : (Value as ICollection)?.Count ?? 0;
            switch (rule)
            {
                case MinCountAttribute { Count: < 0 }:
                case MaxCountAttribute { Count: < 0 }:
                    Problem($"[{RuleName(rule)}] count cannot be negative.");
                    break;
                case NotEmptyAttribute when count == 0 || Missing(Value):
                    Invalid(rule, "Must not be empty.");
                    break;
                case MinCountAttribute min when count < min.Count:
                    Invalid(rule, $"Expected at least {min.Count}, found {count}.");
                    break;
                case MaxCountAttribute max when count > max.Count:
                    Invalid(rule, $"Expected at most {max.Count}, found {count}.");
                    break;
            }
        }

        private void Unique(UniqueAttribute rule, int[] rows)
        {
            if (!typeof(IList).IsAssignableFrom(Type) && !typeof(IDictionary).IsAssignableFrom(Type))
            {
                Problem("[Unique] expects an array, list or dictionary.");
                return;
            }

            if (rule.Member != null)
            {
                Type element = ElementType(Type);
                if (element != null && !element.IsInterface && element != typeof(object) &&
                    MemberCache.Resolve(element, rule.Member) == null)
                {
                    Problem($"[Unique] cannot read '{rule.Member}' on {element.Name}.");
                    return;
                }
            }

            var indices = new Dictionary<object, int>((Value as ICollection)?.Count ?? 0);
            var empty = new object();
            foreach ((object item, int index) in Items(rows))
            {
                object key = item;
                if (rule.Member != null && item != null &&
                    !MemberCache.TryRead(item, rule.Member, out key, out string error))
                {
                    Problem($"[Unique] {error}");
                    return;
                }
                if (key == null || key is Object obj && !obj)
                    key = empty;
                if (indices.TryGetValue(key, out int first))
                    Invalid(rule, $"Duplicate of element {first}.", ItemPath(index));
                else
                    indices.Add(key, index);
            }
        }

        private string ItemPath(int index) =>
            $"{_context.Path}.Array.data[{index}]" + (Value is IDictionary ? ".value" : "");

        private IEnumerable<(object item, int index)> Items(int[] rows)
        {
            if (Value == null)
                yield break;
            IEnumerable values = Value is IDictionary dictionary ? dictionary.Values : (IEnumerable)Value;
            int i = 0;
            foreach (object item in values)
            {
                _token.ThrowIfCancellationRequested();
                int index = rows == null ? i : rows[i];
                yield return (item, index);
                i++;
            }
        }

        private void Scope(ValidationAttribute rule, int[] rows)
        {
            Type element = ElementType(Type);
            Type target = element ?? Type;
            if (!typeof(Object).IsAssignableFrom(target))
                Problem($"[{RuleName(rule)}] expects Unity object references.");
            else if (element == null)
                CheckScope(Value, _context.Path, rule);
            else
                foreach ((object item, int index) in Items(rows))
                    CheckScope(item, ItemPath(index), rule);
        }

        private void CheckScope(object value, string path, ValidationAttribute rule)
        {
            if (value is not Object obj || !obj)
                return;
            bool asset = EditorUtility.IsPersistent(obj);
            if (rule is AssetsOnlyAttribute && !asset)
                Invalid(rule, "Only project assets are allowed.", path);
            if (rule is SceneObjectsOnlyAttribute && (asset || !ValidationLocation.GetGameObject(obj)))
                Invalid(rule, "Only scene objects are allowed.", path);
        }

        private void PathExists(PathExistsAttribute rule)
        {
            if (Type != typeof(string))
            {
                Problem("[PathExists] expects a string path.");
                return;
            }
            string path = Value as string;
            if (!string.IsNullOrWhiteSpace(path) && !Path.IsPathRooted(path))
                path = Path.Combine(Application.dataPath, "..", path);
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) && !Directory.Exists(path))
                Invalid(rule, "The file or directory does not exist.");
        }

        internal void Run(Attribute[] attributes, int[] rows)
        {
            if (attributes.OfType<MinCountAttribute>().FirstOrDefault() is { } min &&
                attributes.OfType<MaxCountAttribute>().FirstOrDefault() is { } max && min.Count > max.Count)
                Problem("[MinCount] cannot exceed [MaxCount].");
            if (attributes.Any(a => a is AssetsOnlyAttribute) && attributes.Any(a => a is SceneObjectsOnlyAttribute))
                Problem("[AssetsOnly] and [SceneObjectsOnly] are mutually exclusive.");

            for (_ordinal = 0; _ordinal < attributes.Length; _ordinal++)
            {
                _token.ThrowIfCancellationRequested();
                Attribute attribute = attributes[_ordinal];
                try
                {
                    switch (attribute)
                    {
                        case ConditionAttribute condition: Verify(condition); break;
                        case OnValueChangedAttribute changed: Verify(changed); break;
                        case RequiredAttribute required: Required(required); break;
                        case RequiredGetAttribute get: RequiredGet(get); break;
                        case ValidateInputAttribute validate: Validate(validate); break;
                        case UniqueAttribute unique: Unique(unique, rows); break;
                        case NotEmptyAttribute or MinCountAttribute or MaxCountAttribute:
                            Count((ValidationAttribute)attribute);
                            break;
                        case PathExistsAttribute path: PathExists(path); break;
                        case AssetsOnlyAttribute or SceneObjectsOnlyAttribute:
                            Scope((ValidationAttribute)attribute, rows);
                            break;
                        default:
                            if (attribute is ValidationAttribute &&
                                !ValidationPlan.Extensions.Any(v => v.AttributeType?.IsInstanceOfType(attribute) == true))
                                Problem($"No AttributeValidator is registered for [{RuleName(attribute)}].");
                            else
                                ValidatorConfiguration.Check(_context, attribute, Problem);
                            break;
                    }
                    foreach (ValidationExtension extension in ValidationPlan.Extensions)
                    {
                        if (extension.AttributeType?.IsInstanceOfType(attribute) == true)
                            Report(_context.Path, extension.GetType().FullName, extension.Run(_context, attribute));
                    }
                }
                catch (Exception exception) when (!(exception is OperationCanceledException && _token.IsCancellationRequested))
                {
                    Report(_context.Path, "Exception",
                        ValidationResult.Error($"[{RuleName(attribute)}] {exception.GetBaseException().Message}"));
                }
            }
        }
    }
}
