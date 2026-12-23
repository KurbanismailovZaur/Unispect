using System;
using System.Reflection;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    /// <summary>Контекст одного поля, включая путь от корневого Unity-объекта.</summary>
    public readonly struct ValidationContext
    {
        public Object Target { get; }
        public object Owner { get; }
        public MemberInfo Member { get; }
        public object Value { get; }
        public string Path { get; }
        public Type ValueType => MemberCache.TypeOf(Member);

        internal ValidationContext(Object target, object owner, MemberInfo member, object value, string path)
        {
            Target = target;
            Owner = owner;
            Member = member;
            Value = value;
            Path = path;
        }
    }

    /// <summary>Для собственных проверок наследуйте AttributeValidator или ObjectValidator в сборке редактора.</summary>
    public abstract class ValidationExtension
    {
        internal abstract Type AttributeType { get; }
        internal abstract Type TargetType { get; }
        internal abstract ValidationResult Run(ValidationContext context, Attribute attribute);
    }

    /// <summary>Правило для атрибута на поле или свойстве. Редактор находит реализации через TypeCache.</summary>
    public abstract class AttributeValidator<T> : ValidationExtension where T : Attribute
    {
        internal sealed override Type AttributeType => typeof(T);
        internal sealed override Type TargetType => null;

        internal sealed override ValidationResult Run(ValidationContext context, Attribute attribute) =>
            Validate(context, (T)attribute);

        public abstract ValidationResult Validate(ValidationContext context, T attribute);
    }

    /// <summary>Проверка всего объекта, например зависимостей между несколькими полями.</summary>
    public abstract class ObjectValidator<T> : ValidationExtension where T : Object
    {
        internal sealed override Type AttributeType => null;
        internal sealed override Type TargetType => typeof(T);

        internal sealed override ValidationResult Run(ValidationContext context, Attribute attribute) =>
            Validate((T)context.Target);

        public abstract ValidationResult Validate(T target);
    }
}
