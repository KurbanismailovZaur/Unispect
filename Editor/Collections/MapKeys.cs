using System;
using System.Collections;
using System.Globalization;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class MapKeys
    {
        private readonly Type _type;
        private readonly IDictionary _used;
        private readonly bool _allowIgnored;
        private int _nextNumber;
        private int _suffix = 2;

        internal MapKeys(Type type, IDictionary used, bool allowIgnored)
        {
            _type = type;
            _used = used;
            _allowIgnored = allowIgnored;
        }

        private bool Available(object key) =>
            key != null && !(key is Object obj && !obj) && !_used.Contains(key);

        private object Candidate(object original)
        {
            if (Available(original))
                return original;

            if (_type == typeof(string) || _type == typeof(object))
            {
                var name = original is string text && !string.IsNullOrEmpty(text) ? text + " copy" : "New key";
                if (Available(name))
                    return name;
                // Пользовательский компаратор может игнорировать любые суффиксы.
                for (int attempt = 0; attempt <= _used.Count; attempt++)
                {
                    string unique = $"{name} {_suffix++}";
                    if (Available(unique)) return unique;
                }
                throw new InvalidOperationException("The key comparer rejected all generated names. Existing rows were kept.");
            }
            if (_type == typeof(Guid))
                return Guid.NewGuid();
            if (_type == typeof(bool))
                return Available(false) ? false : true;
            if (_type.IsEnum)
            {
                foreach (var value in Enum.GetValues(_type))
                    if (Available(value))
                        return value;
            }
            else if (_type.IsPrimitive || _type == typeof(decimal))
            {
                for (var i = 0; i <= _used.Count; i++)
                {
                    try
                    {
                        var key = Convert.ChangeType(_nextNumber++, _type, CultureInfo.InvariantCulture);
                        if (Available(key))
                            return key;
                    }
                    catch (OverflowException)
                    {
                        break;
                    }
                }
            }
            return original ?? CollectionValues.Default(_type);
        }

        internal object Next(object original)
        {
            var key = Candidate(original);
            if (!Available(key) && !_allowIgnored)
                throw new InvalidOperationException($"A unique {_type.Name} key is required. Existing rows were kept.");
            return key;
        }
    }
}
