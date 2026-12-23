using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Serialization;

namespace Unispect.Editor
{
    // План не конструирует пользовательские типы, пока выбор не подтверждён.
    internal sealed class ReferenceTransfer
    {
        private readonly struct Slot
        {
            internal MemberInfo Member { get; }
            internal Type Type { get; }
            internal string Name => Member.Name;

            internal Slot(MemberInfo member, Type type)
            {
                Member = member;
                Type = type;
            }

            internal bool Renamed(string name) => Member.GetCustomAttributes<FormerlySerializedAsAttribute>()
                .Any(alias => alias.oldName == name);

            internal object Read(object source) => Member is FieldInfo field
                ? field.GetValue(source) : ((PropertyInfo)Member).GetValue(source);

            internal void Write(object destination, object value)
            {
                if (Member is FieldInfo field)
                    field.SetValue(destination, value);
                else
                    ((PropertyInfo)Member).SetValue(destination, value);
            }
        }

        private readonly object _source;
        private readonly Type _type;
        private readonly List<(Slot destination, object value)> _assignments = new();

        internal bool Unchanged { get; }
        internal List<string> Kept { get; } = new();
        internal List<string> Lost { get; } = new();

        internal ReferenceTransfer(object source, Type type, bool managed, bool keep,
            MissingReference missing = null)
        {
            _source = source;
            _type = type;
            Unchanged = source?.GetType() == type && missing == null;
            if (Unchanged || (source == null && missing == null))
                return;

            Slot[] fields = keep && type != null ? Slots(type, managed).ToArray() : Array.Empty<Slot>();
            if (missing != null)
            {
                foreach (var (name, text) in MissingData.Fields(missing.Data)
                             .OrderByDescending(entry => fields.Any(field => field.Name == entry.name)))
                {
                    Slot destination = Match(fields, name);
                    if (destination.Member != null && MissingData.TryRead(text, destination.Type, out object value))
                        Keep(destination, name, value);
                    else
                        Lost.Add(name);
                }
                return;
            }

            foreach (Slot slot in Slots(source.GetType(), managed)
                         .OrderByDescending(entry => fields.Any(field => field.Name == entry.Name)))
            {
                Slot destination = Match(fields, slot.Name);
                if (destination.Member == null)
                {
                    Lost.Add(slot.Name);
                    continue;
                }

                object value = slot.Read(source);
                bool sameOwner = ReferenceEquals(value, source);
                bool compatible = sameOwner ? destination.Type.IsAssignableFrom(type) :
                    value == null ? destination.Type.IsAssignableFrom(slot.Type) :
                    destination.Type.IsInstanceOfType(value);
                // Даже совпадающий List<Base> теряет производные типы, null и общие
                // ссылки при переходе из SerializeReference к сериализации по значению.
                if (managed && slot.Member.IsDefined(typeof(SerializeReference)) &&
                    !destination.Member.IsDefined(typeof(SerializeReference)))
                    compatible = false;
                // Встроенное поле Unity отбрасывает данные производного типа и не представляет циклы.
                if (managed && value != null && !(value is UnityEngine.Object) &&
                    !destination.Member.IsDefined(typeof(SerializeReference)) &&
                    (sameOwner || value.GetType() != destination.Type))
                    compatible = false;
                if (compatible)
                    Keep(destination, slot.Name, value);
                else
                    Lost.Add(slot.Name);
            }
        }

        private static IEnumerable<Slot> Slots(Type type, bool managed)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly;
            for (; type != null && type != typeof(object); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(flags))
                {
                    if (field.IsInitOnly || field.IsLiteral || managed && !MemberCache.IsSerializedCandidate(field))
                        continue;
                    if (field.IsPublic || field.IsDefined(typeof(SerializeField)) ||
                        field.IsDefined(typeof(SerializeReference)) || !managed && field.IsDefined(typeof(ShowInInspectorAttribute)))
                        yield return new Slot(field, field.FieldType);
                }

                if (managed)
                    continue;
                foreach (PropertyInfo property in type.GetProperties(flags))
                    if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 &&
                        property.IsDefined(typeof(ShowInInspectorAttribute)))
                        yield return new Slot(property, property.PropertyType);
            }
        }

        private static Slot Match(Slot[] slots, string name)
        {
            Slot direct = Array.Find(slots, slot => slot.Name == name);
            return direct.Member == null ? Array.Find(slots, slot => slot.Renamed(name)) : direct;
        }

        private void Keep(Slot destination, string name, object value)
        {
            if (_assignments.Any(entry => entry.destination.Member == destination.Member))
            {
                Lost.Add(name);
                return;
            }
            _assignments.Add((destination, value));
            Kept.Add(name == destination.Name ? name : $"{name} → {destination.Name}");
        }

        internal bool SameSource(ReferenceTransfer other) => ReferenceEquals(_source, other._source);

        internal object Create()
        {
            if (Unchanged)
                return _source;
            if (_type == null)
                return null;
            object instance = Activator.CreateInstance(_type, true);
            foreach (var (destination, value) in _assignments)
                destination.Write(instance, _source != null && ReferenceEquals(value, _source) ? instance : value);
            return instance;
        }
    }
}
