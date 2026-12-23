using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Буфер сбрасывается при входе в Play Mode и выгрузке кода. JSON не сохраняет ссылки и графы
    // SerializeReference, а системный clipboard не различает цели мультивыбора.
    internal sealed partial class CollectionRows
    {
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        private static CollectionRows _clipboard;

        private readonly Object[] _owners;
        private readonly DictionaryEntry[][] _rows;
        private readonly Type _key;
        private readonly Type _value;
        private readonly bool _managed;
        private readonly bool _polymorphic;

        internal static CollectionRows Clipboard
        {
            get => _clipboard;
            set
            {
                _clipboard = value;
                ClipboardChanged?.Invoke();
            }
        }

        // Подписка ограничена временем жизни панели.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static event Action ClipboardChanged;

        internal int Count => _rows[0].Length;

        internal CollectionRows(CollectionModel model, IReadOnlyList<int> indices)
        {
            _owners = model.Node.Targets.Take(model.Node.Count).ToArray();
            _key = model.KeyType;
            _value = model.ItemType;
            _managed = model.Node.Get<UnityEngine.SerializeReference>() != null;
            _rows = new DictionaryEntry[model.Node.Count][];
            for (var i = 0; i < _rows.Length; i++)
            {
                var values = new CollectionValues();
                var rows = _rows[i] = new DictionaryEntry[indices.Count];
                for (var j = 0; j < indices.Count; j++)
                {
                    var index = indices[j];
                    var key = model.IsMap ? values.Copy(model.Read(i, index, true)) : null;
                    rows[j] = new DictionaryEntry(key, values.Copy(model.Read(i, index)));
                    if (!_value.IsValueType && _value != typeof(string) && !typeof(Object).IsAssignableFrom(_value) &&
                        rows[j].Value?.GetType() != _value)
                        _polymorphic = true;
                }
            }
        }

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Clear()
        {
            _clipboard = null;
            ClipboardChanged = null;
        }

        private int Owner(Object owner) => _owners.Length == 1 ? 0 : Array.IndexOf(_owners, owner);

        internal bool CompatibleStorage(CollectionModel model)
        {
            if (model.Node.Get<UnityEngine.SerializeReference>() != null) return true;
            if (_managed) return false;
            if (!_polymorphic) return true;
            using var property = model.Node.Property;
            return property == null;
        }

        internal bool CanPaste(CollectionModel model)
        {
            if (!model.CanAdd || model.KeyType != _key || model.ItemType != _value || Count == 0 ||
                !CompatibleStorage(model))
                return false;
            for (var i = 0; i < model.Node.Count; i++)
                if (Owner(model.Node.Targets[i]) < 0)
                    return false;
            return true;
        }

        internal DictionaryEntry[] Materialize(CollectionModel model, int target)
        {
            var owner = Owner(model.Node.Targets[target]);
            if (owner < 0)
                throw new InvalidOperationException("This target has no rows in the clipboard.");

            var values = new CollectionValues();
            var result = new DictionaryEntry[Count];
            for (var i = 0; i < result.Length; i++)
            {
                var pair = _rows[owner][i];
                result[i] = new DictionaryEntry(values.Copy(pair.Key), values.Copy(pair.Value));
            }
            return result;
        }
    }
}
