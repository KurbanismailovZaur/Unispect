using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal sealed partial class ValidationPlan
    {
        internal sealed class Field
        {
            internal MemberInfo Member { get; }
            internal Attribute[] Attributes { get; }
            internal bool Dynamic { get; }

            internal Field(MemberInfo member, Attribute[] attributes)
            {
                Member = member;
                Attributes = attributes;
                Dynamic = member is PropertyInfo || member.IsDefined(typeof(SerializeReference)) || attributes.Any(a =>
                    a is ValidateInputAttribute or RequiredGetAttribute or PathExistsAttribute ||
                    a is UniqueAttribute { Member: not null } unique &&
                        MemberCache.Resolve(FieldValidation.ElementType(MemberCache.TypeOf(member)), unique.Member)
                            is not FieldInfo { IsStatic: false } ||
                    _extensions.Any(v => v.AttributeType?.IsInstanceOfType(a) == true));
            }
        }

        private const BindingFlags Declared = MemberCache.Declared;

        private static readonly Dictionary<Type, ValidationPlan> _plans = new();
        private static readonly List<ValidationExtension> _extensions = new();
        private static readonly Dictionary<Type, bool> _customTargets = new();
        private static readonly List<string> _errors = new();
        private static bool _loaded;

        internal static IReadOnlyList<ValidationExtension> Extensions => _extensions;
        internal static IReadOnlyList<string> Errors => _errors;
        internal Field[] Fields { get; }

        internal static bool HasValidator(Type type)
        {
            if (!_loaded) LoadExtensions();
            if (!_customTargets.TryGetValue(type, out bool found))
                _customTargets[type] = found = _extensions.Any(v => v.TargetType?.IsAssignableFrom(type) == true);
            return found;
        }

        internal static IEnumerable<Type> ExtraAssetTypes()
        {
            if (!_loaded) LoadExtensions();
            return _extensions.Select(v => v.TargetType)
                .Where(t => t != null && t != typeof(Object) && t != typeof(GameObject) &&
                            !typeof(Component).IsAssignableFrom(t) && !typeof(ScriptableObject).IsAssignableFrom(t))
                .Distinct();
        }

        private ValidationPlan(Type type)
        {
            var fields = new List<Field>();
            var candidates = new HashSet<MemberInfo>(MemberCache.Members(type));

            // Учитываем и проверки на скрытых полях, не попавших в инспектор.
            for (Type parent = type; CanInspect(parent); parent = parent.BaseType)
            {
                foreach (MemberInfo member in parent.GetMembers(Declared))
                {
                    if (member is not FieldInfo && member is not PropertyInfo)
                        continue;
                    if (member is FieldInfo field && MemberCache.IsSerializedCandidate(field) &&
                        CanDescend(field.FieldType))
                    {
                        candidates.Add(member);
                        continue;
                    }
                    if (member.GetCustomAttributesData().Any(data =>
                            typeof(ValidationAttribute).IsAssignableFrom(data.AttributeType) ||
                            _extensions.Any(v => v.AttributeType?.IsAssignableFrom(data.AttributeType) == true)))
                        candidates.Add(member);
                }
            }

            foreach (MemberInfo member in candidates)
            {
                if (!CanInspect(member.DeclaringType))
                    continue;

                Attribute[] attributes = MemberCache.Annotations(member)
                    .Where(a => a is ValidationAttribute || ValidatorConfiguration.Supports(a) ||
                        _extensions.Any(v => v.AttributeType?.IsInstanceOfType(a) == true)).ToArray();
                if (attributes.Length == 0 && (member is MethodInfo ||
                    !CanDescend(MemberCache.TypeOf(member))))
                    continue;
                fields.Add(new Field(member, attributes));
            }

            Fields = fields.ToArray();
        }

        private static bool CanInspect(Type type) => type != null && type != typeof(object) &&
            type.Assembly != typeof(object).Assembly && type.Assembly != typeof(UnityEditor.Editor).Assembly &&
            type.Assembly != typeof(Object).Assembly && type != typeof(ValueType);

        private static void LoadExtensions()
        {
            _loaded = true;
            foreach (Type type in TypeCache.GetTypesDerivedFrom<ValidationExtension>()
                .Where(t => !t.IsAbstract && !t.ContainsGenericParameters)
                .OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                try
                {
                    _extensions.Add((ValidationExtension)Activator.CreateInstance(type, true));
                }
                catch (Exception exception)
                {
                    _errors.Add($"Cannot construct {type.FullName}. {exception.GetBaseException().Message}");
                }
            }
        }

        internal static ValidationPlan For(Type type)
        {
            if (!_loaded)
                LoadExtensions();
            if (!_plans.TryGetValue(type, out ValidationPlan plan))
                _plans.Add(type, plan = new ValidationPlan(type));
            return plan;
        }

        internal static void Clear()
        {
            _plans.Clear();
            _extensions.Clear();
            _customTargets.Clear();
            _errors.Clear();
            _loaded = false;
        }

        internal static bool CanDescend(Type type)
        {
            if (type == typeof(object) || typeof(System.Collections.IDictionary).IsAssignableFrom(type) ||
                typeof(System.Collections.IList).IsAssignableFrom(type))
                return true;
            return !type.IsPrimitive && !type.IsEnum && CanInspect(type) &&
                !typeof(Object).IsAssignableFrom(type) && !typeof(Delegate).IsAssignableFrom(type);
        }

        internal static bool CanWrite(MemberInfo member) => member switch
        {
            FieldInfo field => !field.IsInitOnly && !field.IsLiteral && !field.IsStatic,
            PropertyInfo property => property.SetMethod != null && !property.SetMethod.IsStatic,
            _ => false
        };

        internal static MethodInfo Method(Type type, string name, Type argument, Func<Type, bool> returns)
        {
            string key = name?.TrimStart('$');
            if (string.IsNullOrWhiteSpace(key))
                return null;

            for (; type != null; type = type.BaseType)
            {
                MethodInfo best = null;
                int score = 0;
                foreach (MethodInfo method in type.GetMethods(Declared))
                {
                    if (method.Name != key || method.ContainsGenericParameters || !returns(method.ReturnType))
                        continue;
                    ParameterInfo[] args = method.GetParameters();
                    if (args.Length > 1 || args.Length == 1 && !args[0].ParameterType.IsAssignableFrom(argument))
                        continue;
                    int current = args.Length == 0 ? 1 : args[0].ParameterType == argument ? 3 : 2;
                    if (current > score)
                    {
                        score = current;
                        best = method;
                    }
                }
                if (best != null)
                    return best;
            }
            return null;
        }

        internal static object Invoke(MethodInfo method, ValidationContext context) =>
            method.Invoke(context.Owner, method.GetParameters().Length == 0 ? null : new[] { context.Value });
    }
}
