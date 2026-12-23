using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed partial class ValidationWalker : IDisposable
    {
        internal sealed class Branch
        {
            internal bool Dynamic;
            internal ValidationIssue[] Issues;
        }

        private sealed class Identity : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private readonly Object _target;
        private readonly CancellationToken _token;
        private readonly string _sourcePath;
        private readonly HashSet<object> _parents = new(new Identity());
        private readonly Dictionary<ValidationIssue, Action> _actions;
        private readonly List<ValidationIssue> _issues = new();
        private SerializedObject _serialized;
        private ValidationLocation _location;
        private bool _dynamic;
        private int _visited;

        private ValidationLocation Location => _location ??= new ValidationLocation(_target, _sourcePath);
        private SerializedObject Serialized => _serialized ??= new SerializedObject(_target);

        internal ValidationWalker(Object target, CancellationToken token, bool retainActions = false,
            string sourcePath = null)
        {
            _target = target;
            _sourcePath = sourcePath;
            _token = token;
            if (retainActions)
                _actions = new Dictionary<ValidationIssue, Action>();
        }

        private void Problem(string path, string rule, string message) =>
            _issues.Add(new ValidationIssue(Location, path, rule, ValidationResult.Error(message)));

        private void Result(string path, string rule, ValidationResult result, object value,
            Action commit, bool allowFix, int order = 0)
        {
            if (result.IsValid)
                return;
            if (result.FixAction != null && !allowFix)
                result = new ValidationResult(result.Message, result.Severity);

            string stamp = result.FixAction == null ? null : Stamp(path, value);
            var issue = new ValidationIssue(Location, path, rule, result, stamp, order);
            _issues.Add(issue);
            if (result.FixAction != null && _actions != null)
            {
                _actions.Add(issue, () =>
                {
                    result.FixAction();
                    commit?.Invoke();
                });
            }
        }

        private string Stamp(string path, object value)
        {
            // Хеш конкретной строки защищает путь от перестановки элементов.
            int item = path.LastIndexOf("]", StringComparison.Ordinal);
            string scope = item < 0 ? path : path.Substring(0, item + 1);
            using SerializedProperty property = scope.Length > 0 ? Serialized.FindProperty(scope) : null;
            if (property != null)
                return property.contentHash.ToString();
            if (value is Object obj)
                return obj ? Hash128.Compute(EditorJsonUtility.ToJson(obj)).ToString() : "null";
            if (value == null || value is string || value.GetType().IsPrimitive || value.GetType().IsEnum)
                return value?.ToString() ?? "null";
            return Hash128.Compute(JsonUtility.ToJson(value)).ToString();
        }

        private void MissingTypes()
        {
            if (_target is not (MonoBehaviour or ScriptableObject) ||
                !SerializationUtility.HasManagedReferencesWithMissingTypes(_target)) return;
            var paths = new Dictionary<long, string>();
            using var field = Serialized.GetIterator();
            bool descend = true;
            while (field.Next(descend))
            {
                _token.ThrowIfCancellationRequested();
                descend = field.propertyType == SerializedPropertyType.Generic;
                if (field.propertyType != SerializedPropertyType.ManagedReference) continue;
                long id = field.managedReferenceId;
                // Не обходим один и тот же подграф дважды, в том числе при цикле ссылок.
                descend = id >= 0 && paths.TryAdd(id, field.propertyPath);
            }
            foreach (var missing in SerializationUtility.GetManagedReferencesWithMissingTypes(_target))
            {
                string type = string.IsNullOrEmpty(missing.namespaceName) ? missing.className :
                    missing.namespaceName + "." + missing.className;
                // Иногда Unity заменяет id поля на RefIdNull. Относим такой результат
                // ко всему объекту и не угадываем, какое пустое поле ему соответствует.
                paths.TryGetValue(missing.referenceId, out string path);
                Problem(path ?? "", "ManagedReference",
                    $"Missing type {type} ({missing.assemblyName}, ID {missing.referenceId}).");
            }
        }

        private void RunExtensions()
        {
            foreach (string error in ValidationPlan.Errors)
                Problem("", "Configuration", error);
            foreach (ValidationExtension extension in ValidationPlan.Extensions)
            {
                _token.ThrowIfCancellationRequested();
                if (extension.TargetType?.IsInstanceOfType(_target) != true)
                    continue;
                try
                {
                    var context = new ValidationContext(_target, _target, null, _target, "");
                    Result("", extension.GetType().FullName, extension.Run(context, null), _target, null, true);
                }
                catch (Exception exception) when (CanReport(exception))
                {
                    Problem("", "Exception", $"{extension.GetType().Name} failed. {exception.GetBaseException().Message}");
                }
            }
        }

        private bool CanReport(Exception exception) =>
            !(exception is OperationCanceledException && _token.IsCancellationRequested);

        private void Inspect(object owner, ValidationPlan.Field field, string path, int depth,
            Action commit, bool allowFix)
        {
            _token.ThrowIfCancellationRequested();
            _dynamic |= field.Dynamic;
            try
            {
                MemberInfo member = field.Member;
                if (member is PropertyInfo property && (!property.CanRead || property.GetIndexParameters().Length != 0))
                {
                    Problem(path, "Configuration", "Validation requires a readable property without index parameters.");
                    return;
                }
                object value = member is MethodInfo ? null : MemberCache.Read(member, owner);
                int[] rows = value is IDictionary dictionary ? DictionaryRows(path, dictionary) : null;
                if (field.Attributes.Length > 0)
                {
                    var context = new ValidationContext(_target, owner, member, value, path);
                    bool canFix = allowFix && !MemberCache.IsStatic(member);
                    new FieldValidation(context, _token, (p, rule, result, order) =>
                        Result(p, rule, result, value, commit, canFix, order)).Run(field.Attributes, rows);
                }

                if (value == null || !ValidationPlan.CanDescend(value.GetType()))
                    return;
                bool boxed = value.GetType().IsValueType;
                bool writable = !MemberCache.IsStatic(member) && (!boxed || ValidationPlan.CanWrite(member));
                void Save()
                {
                    MemberCache.Write(member, owner, value);
                    commit?.Invoke();
                }
                Descend(value, path, depth, boxed ? Save : null, allowFix && writable, rows);
            }
            catch (Exception exception) when (CanReport(exception))
            {
                Problem(path, "Exception", exception.GetBaseException().Message);
            }
        }

        private void Descend(object value, string path, int depth, Action commit, bool allowFix, int[] rows = null)
        {
            _token.ThrowIfCancellationRequested();
            if (value == null || !ValidationPlan.CanDescend(value.GetType()) || !_parents.Add(value))
                return;
            try
            {
                if (depth >= 64 || ++_visited >= 100000)
                {
                    Problem(path, "Scan", "The object graph exceeds the validation limit.");
                    return;
                }
                if (value is IDictionary dictionary)
                    DictionaryValues(path, dictionary, depth, allowFix, rows ?? DictionaryRows(path, dictionary));
                else if (value is IList list)
                    ListValues(path, list, depth, allowFix);
                else
                    foreach (ValidationPlan.Field field in ValidationPlan.For(value.GetType()).Fields)
                        Inspect(value, field, path + "." + field.Member.Name, depth + 1, commit, allowFix);
            }
            finally
            {
                _parents.Remove(value);
            }
        }

        internal IReadOnlyList<ValidationIssue> Run(Dictionary<MemberInfo, Branch> branches = null,
            string changedPath = null)
        {
            _token.ThrowIfCancellationRequested();
            ValidationPlan plan = ValidationPlan.For(_target.GetType());
            MissingTypes();
            RunExtensions();
            string top = changedPath?.Split('.')[0];
            bool partial = branches != null && !string.IsNullOrEmpty(top) &&
                MemberCache.Members(_target.GetType()).Any(m => m.Name == top);
            foreach (ValidationPlan.Field field in plan.Fields)
            {
                _token.ThrowIfCancellationRequested();
                if (partial && field.Member.Name != top && branches.TryGetValue(field.Member, out Branch cached) &&
                    !cached.Dynamic)
                {
                    _issues.AddRange(cached.Issues);
                    continue;
                }
                int start = _issues.Count;
                _dynamic = false;
                Inspect(_target, field, field.Member.Name, 0, null, true);
                if (branches != null)
                {
                    branches[field.Member] = new Branch
                    {
                        Dynamic = _dynamic,
                        Issues = _issues.GetRange(start, _issues.Count - start).ToArray()
                    };
                }
            }

            // Фильтруем после чтения кэша ветвей. Отмена исключения иначе
            // не восстановит старое предупреждение при частичной проверке.
            _issues.RemoveAll(IgnoredWarnings.Contains);
            return _issues.AsReadOnly();
        }

        internal Action ActionFor(ValidationIssue issue) => _actions[issue];

        public void Dispose() => _serialized?.Dispose();
    }
}
