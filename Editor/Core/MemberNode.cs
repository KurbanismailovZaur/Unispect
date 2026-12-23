using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Узел описывает путь. Значения и SerializedProperty разрешаются заново, так как
    // пользователь может изменить размер массива или заменить тип между двумя событиями.
    internal sealed class MemberNode
    {
        private enum Part { Member, Item, Key, Value }

        private readonly Part _part;
        private readonly int _index;
        private readonly bool _insideDictionary;
        private readonly bool _insideReflectedKey;
        private readonly bool _canSerialize;
        private readonly string _name;

        internal MemberNode Parent { get; }
        internal InspectorSession Session { get; }
        internal MemberInfo Member { get; }
        internal string Path { get; }
        internal Type ValueType { get; }
        internal Object[] Targets => Session.Targets;
        internal int Count => Targets.Length;
        internal SerializedObject SerializedObject => Session.SerializedObject;
        internal SerializedProperty Property => _canSerialize && Session.Alive ? SerializedObject.FindProperty(Path) : null;
        internal bool CanWrite { get; }
        internal List<MemberNode> GroupToggles { get; private set; }
        internal void RequireToggle(MemberNode toggle) => (GroupToggles ??= new List<MemberNode>()).Add(toggle);
        // Ссылочный ключ нельзя менять на месте, иначе изменится его хеш до проверки дубликатов.
        // Полная замена проходит через DictionaryAccess. Это касается и ссылок внутри структур.
        internal bool CanEditChildren => CanWrite && (!_insideReflectedKey || ValueType.IsValueType);
        internal bool IsElement => _part == Part.Item;
        internal bool IsManaged => Get<SerializeReference>() != null && !IsList(ValueType) ||
                                   Property?.propertyType == SerializedPropertyType.ManagedReference;
        internal bool IsMixed
        {
            get
            {
                if (Count < 2) return false;
                var first = Read(0);
                for (int i = 1; i < Count; ++i)
                    if (!Equals(first, Read(i))) return true;
                return false;
            }
        }

        internal string Label => Get<HideLabelAttribute>() != null ? "" :
            Resolve(Get<LabelTextAttribute>()?.Text, _name);

        internal string Resolve(string expression, string fallback = "")
        {
            if (string.IsNullOrEmpty(expression)) return fallback;
            if (expression[0] != '$') return expression;
            return MemberCache.TryRead(Owner(0), expression, out var value, out _)
                ? value?.ToString() ?? fallback : fallback;
        }

        internal MemberNode(InspectorSession session, MemberInfo member, MemberNode parent = null)
        {
            Session = session;
            Parent = parent;
            Member = member;
            Path = parent == null ? member.Name : $"{parent.Path}.{member.Name}";
            ValueType = MemberCache.TypeOf(member);
            _insideDictionary = parent?._insideDictionary ?? false;
            _insideReflectedKey = parent?._insideReflectedKey ?? false;
            _canSerialize = member is FieldInfo field && !field.IsStatic && !field.IsLiteral &&
                            !field.IsNotSerialized && (parent?._canSerialize ?? true);
            _name = MemberCache.Get<InspectorNameAttribute>(member)?.displayName ??
                    ObjectNames.NicifyVariableName(member.Name);
            CanWrite = MemberCache.Get<ReadOnlyAttribute>(member) == null &&
                       (member is FieldInfo {IsInitOnly: false, IsLiteral: false} ||
                        member is PropertyInfo {CanWrite: true} || member is MethodInfo) &&
                       (parent?.CanEditChildren ?? true);
        }

        private MemberNode(MemberNode parent, int index, Part part, Type type)
        {
            Session = parent.Session;
            Parent = parent;
            _part = part;
            _index = index;
            _insideDictionary = parent._insideDictionary || part == Part.Key || part == Part.Value;
            _insideReflectedKey = parent._insideReflectedKey || part == Part.Key && parent.Property == null;
            _canSerialize = parent._canSerialize;
            Path = $"{parent.Path}.Array.data[{index}]" +
                   (part == Part.Item ? "" : part == Part.Key ? ".key" : ".value");
            ValueType = type;
            _name = part == Part.Item ? $"Element {index}" : part.ToString();
            CanWrite = parent.CanEditChildren;
        }

        internal T Get<T>() where T : Attribute
        {
            if (Member != null) return MemberCache.Get<T>(Member);
            if (_part != Part.Item) return null;
            var type = typeof(T);
            return type == typeof(SerializeReference) || type == typeof(TypeFilterAttribute) ||
                   type == typeof(HideReferencePickerAttribute) || type == typeof(InlinePropertyAttribute) ||
                   type == typeof(InlineEditorAttribute) || type == typeof(AssetDropdownAttribute) ||
                   type == typeof(DropdownAttribute) || type == typeof(PreviewObjectAttribute) ||
                   type == typeof(PreviewMeshAttribute) || type == typeof(DrawWithUnityAttribute)
                ? Parent.Get<T>() : null;
        }

        internal object Owner(int index) => Parent == null ? Targets[index] :
            Member == null ? Parent.Owner(index) : Parent.Read(index);

        internal object Read(int index)
        {
            if (_part == Part.Item) return ((IList)Parent.Read(index))[_index];
            if (_part == Part.Key || _part == Part.Value)
                return DictionaryAccess.Read(this, index, _index, _part == Part.Key);
            return Member is MethodInfo ? null : MemberCache.Read(Member, Owner(index));
        }

        internal MemberNode Child(MemberInfo member) => new(Session, member, this);

        internal MemberNode Element(int index) => new(this, index, Part.Item,
            ValueType.IsArray ? ValueType.GetElementType() : ValueType.GetGenericArguments()[0]);

        internal MemberNode DictionaryPart(int index, bool key) => new(this, index,
            key ? Part.Key : Part.Value, ValueType.GetGenericArguments()[key ? 0 : 1]);

        internal static bool IsList(Type type) => type.IsArray && type.GetArrayRank() == 1 ||
            type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

        internal static bool IsDictionary(Type type) => type.IsGenericType &&
            type.GetGenericTypeDefinition() == typeof(Dictionary<,>);

        // Открытое меню не должно применять ещё не подтверждённые правки инспектора.
        // Изменения могут затрагивать как само поле, так и источник вариантов или условие.
        internal void CheckPicker()
        {
            if (!Session.Alive) throw new InvalidOperationException("The inspector has been closed.");
            if (SerializedObject.hasModifiedProperties)
                throw new InvalidOperationException("Finish pending edits and reopen this menu.");
            SerializedObject.UpdateIfRequiredOrScript();
            if (!Conditions.CanEdit(this))
                throw new InvalidOperationException("The field is no longer editable.");
        }

        internal bool Set(Func<int, object> factory, string undoName)
        {
            if (!Conditions.CanEdit(this)) return false;
            var values = new object[Count];
            for (int i = 0; i < Count; ++i) values[i] = factory(i);
            return Change(i => Write(i, values[i]), undoName);
        }

        internal bool Change(Action<int> mutate, string undoName, Func<int, bool> changed = null)
        {
            if (!Conditions.CanEdit(this)) return false;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            Undo.RegisterCompleteObjectUndo(Targets, undoName);
            try
            {
                for (int i = 0; i < (MemberCache.IsStatic(Member) ? 1 : Count); ++i)
                    mutate(i);
                InvokeCallbacks(changed);
                for (int i = 0; i < Count; ++i)
                    if (Targets[i] && (changed == null || changed(i))) RecordTarget(Targets[i]);
                return true;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
                if (Session.Alive)
                {
                    SerializedObject.SetIsDifferentCacheDirty();
                    SerializedObject.Update();
                    Session.Refresh(RefreshPath());
                }
            }
        }

        private void Write(int index, object value)
        {
            if (_insideDictionary && _canSerialize && DictionaryAccess.TryWrite(this, index, value)) return;
            if (_part == Part.Key || _part == Part.Value)
            {
                DictionaryAccess.WriteReflected(this, index, _index, _part == Part.Key, value);
                return;
            }
            if (_part == Part.Item)
            {
                var list = (IList)Parent.Read(index);
                list[_index] = value;
                if (Parent.Member is PropertyInfo || Parent._insideDictionary) Parent.Write(index, list);
                return;
            }
            var owner = Owner(index);
            MemberCache.Write(Member, owner, value);
            CommitOwner(index, owner);
        }

        internal void CommitOwner(int index, object owner)
        {
            if (Parent != null && owner != null && (owner.GetType().IsValueType || Parent._insideDictionary))
                Parent.Write(index, owner);
        }

        internal void NotifyChanged()
        {
            if (!Session.Alive) return;
            InvokeCallbacks();
            Session.Refresh(RefreshPath());
        }

        private string RefreshPath()
        {
            if (Member is MethodInfo || HasCallbacks()) return null;
            for (var node = this; node != null; node = node.Parent)
                if (node.Member is PropertyInfo || node.Get<SerializeReference>() != null)
                    return null;
            return Path;
        }

        internal static void RecordTarget(Object target)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            EditorUtility.SetDirty(target);
        }

        internal bool HasCallbacks()
        {
            for (var node = this; node != null; node = node.Parent)
                if (MemberCache.Get<OnValueChangedAttribute>(node.Member) != null)
                    return true;
            return false;
        }

        private void InvokeCallbacks(Func<int, bool> changed = null)
        {
            for (var node = this; node != null; node = node.Parent)
            {
                foreach (var attr in MemberCache.Annotations(node.Member))
                {
                    if (attr is not OnValueChangedAttribute callback) continue;
                    for (int i = 0; i < Count; ++i)
                    {
                        if (!Targets[i] || changed != null && !changed(i)) continue;
                        var owner = node.Owner(i);
                        if (owner == null) continue;
                        var method = FindCallback(owner.GetType(), callback.Method, node.ValueType);
                        if (method == null || method.IsStatic && i > 0) continue;
                        Undo.RecordObject(Targets[i], callback.Method);
                        var args = method.GetParameters().Length == 0 ? null : new[] {node.Read(i)};
                        method.Invoke(owner, args);
                        node.CommitOwner(i, owner);
                        RecordTarget(Targets[i]);
                    }
                }
            }
        }

        private static MethodInfo FindCallback(Type type, string name, Type argument)
        {
            foreach (var owner in MemberCache.Hierarchy(type))
            {
                foreach (var method in owner.GetMethods(MemberCache.Declared))
                {
                    if (method.Name != name || method.ContainsGenericParameters || method.ReturnType != typeof(void))
                        continue;
                    var args = method.GetParameters();
                    if (args.Length == 0 || args.Length == 1 && args[0].ParameterType.IsAssignableFrom(argument))
                        return method;
                }
            }
            return null;
        }
    }
}
