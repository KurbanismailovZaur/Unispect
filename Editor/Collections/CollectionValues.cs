using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class CollectionValues
    {
        private sealed class Identity : IEqualityComparer<object>
        {
            public new bool Equals(object left, object right) => ReferenceEquals(left, right);
            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }

        private readonly Dictionary<object, object> _copies = new(new Identity());

        internal static object Default(Type type)
        {
            if (type == typeof(string))
                return string.Empty;
            if (type.IsValueType)
                return Activator.CreateInstance(type);
            if (type.IsArray)
                return Array.CreateInstance(type.GetElementType(), 0);
            if (type.IsAbstract || type.IsInterface || typeof(Object).IsAssignableFrom(type) ||
                type.GetConstructor(Type.EmptyTypes) == null)
                return null;
            return Activator.CreateInstance(type);
        }

        internal static IList NewList(Type type, Type itemType, int length)
        {
            if (type.IsArray)
                return Array.CreateInstance(type.GetElementType(), length);
            if (type.IsAbstract || type.IsInterface)
                type = typeof(List<>).MakeGenericType(itemType);
            var result = (IList)Activator.CreateInstance(type, true);
            if (result.IsFixedSize || result.IsReadOnly)
                throw new NotSupportedException($"{type.Name} cannot be resized.");
            return result;
        }

        internal static IDictionary NewMap(Type type, Type key, Type value, IDictionary original)
        {
            if (type.IsAbstract || type.IsInterface)
                type = typeof(Dictionary<,>).MakeGenericType(key, value);

            var property = type.GetProperty("Comparer");
            var comparer = original == null ? null : property?.GetValue(original);
            if (comparer != null)
            {
                var constructor = type.GetConstructor(new[] { property.PropertyType });
                if (constructor != null)
                    return (IDictionary)constructor.Invoke(new[] { comparer });
            }

            var result = (IDictionary)Activator.CreateInstance(type, true);
            if (comparer != null && !Equals(comparer, property.GetValue(result)))
                throw new NotSupportedException($"Cannot preserve the key comparer for {type.Name}.");
            return result;
        }

        // Отдельный граф на каждую цель. Ссылки внутри одного набора строк остаются
        // общими, включая циклы. Объекты Unity передаются по ссылке.
        internal object Copy(object source)
        {
            if (source == null || source is Object || source is string || source is Type)
                return source;

            var type = source.GetType();
            if (source is IntPtr or UIntPtr || type.IsPointer || source is Delegate)
                throw new NotSupportedException($"Cannot duplicate {type.Name} safely.");
            if (type.IsPrimitive || type.IsEnum || source is decimal or Guid or DateTime or TimeSpan)
                return source;
            if (_copies.TryGetValue(source, out var existing))
                return existing;

            if (source is AnimationCurve curve)
                return _copies[source] = new AnimationCurve(curve.keys)
                {
                    preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode
                };
            if (source is Gradient gradient)
            {
                var copy = new Gradient { mode = gradient.mode, colorSpace = gradient.colorSpace };
                copy.SetKeys(gradient.colorKeys, gradient.alphaKeys);
                return _copies[source] = copy;
            }
            if (source is IList list)
            {
                var copy = NewList(type, typeof(object), list.Count);
                _copies[source] = copy;
                for (var i = 0; i < list.Count; i++)
                {
                    if (type.IsArray)
                        copy[i] = Copy(list[i]);
                    else
                        copy.Add(Copy(list[i]));
                }
                return copy;
            }
            if (source is IDictionary map)
            {
                var copy = NewMap(type, typeof(object), typeof(object), map);
                _copies[source] = copy;
                foreach (DictionaryEntry pair in map)
                    copy.Add(Copy(pair.Key), Copy(pair.Value));
                return copy;
            }

            if (type.IsValueType && type.Assembly == typeof(Vector3).Assembly)
                return source;
            if (type.Assembly == typeof(Object).Assembly)
                throw new NotSupportedException($"Cannot duplicate {type.Name} safely.");

            var result = FormatterServices.GetUninitializedObject(type);
            _copies[source] = result;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var current = type; current != null; current = current.BaseType)
            {
                foreach (var field in current.GetFields(flags))
                {
                    if (typeof(Delegate).IsAssignableFrom(field.FieldType))
                        continue;
                    field.SetValue(result, Copy(field.GetValue(source)));
                }
            }
            return result;
        }
    }
}
