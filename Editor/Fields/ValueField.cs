using System;
using System.Collections.Generic;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class ValueField
    {
        internal static bool Supports(Type type) => type.IsEnum || typeof(Object).IsAssignableFrom(type) ||
            type == typeof(bool) || type == typeof(string) || type == typeof(char) || type == typeof(int) ||
            type == typeof(uint) || type == typeof(long) || type == typeof(ulong) || type == typeof(float) ||
            type == typeof(double) || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) ||
            type == typeof(ushort) || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4) ||
            type == typeof(Vector2Int) || type == typeof(Vector3Int) || type == typeof(Rect) ||
            type == typeof(RectInt) || type == typeof(Bounds) || type == typeof(BoundsInt) ||
            type == typeof(Hash128) || type == typeof(Quaternion) || type == typeof(Color) ||
            type == typeof(Color32) || type == typeof(LayerMask) || type == typeof(AnimationCurve) ||
            type == typeof(Gradient);

        internal static VisualElement Create(Type type, string label, object value, Action<object> changed,
            bool mixed = false)
        {
            VisualElement Make<T>(BaseField<T> field, Func<object, T> get = null, Func<T, object> set = null)
            {
                return Configure(field, value, changed, mixed, get, set);
            }

            if (type == typeof(bool)) return Make(new Toggle(label));
            if (type == typeof(string)) return Make(new TextField(label), x => x as string ?? "");
            if (type == typeof(char)) return Make(new TextField(label) {maxLength = 1},
                x => x?.ToString() ?? "", x => string.IsNullOrEmpty(x) ? '\0' : x[0]);
            if (type == typeof(int)) return Make(new IntegerField(label));
            if (type == typeof(uint)) return Make(new UnsignedIntegerField(label));
            if (type == typeof(long)) return Make(new LongField(label));
            if (type == typeof(ulong)) return Make(new UnsignedLongField(label));
            if (type == typeof(float)) return Make(new FloatField(label));
            if (type == typeof(double)) return Make(new DoubleField(label));
            if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort))
            {
                int min = type == typeof(sbyte) ? sbyte.MinValue : type == typeof(short) ? short.MinValue : 0;
                int max = type == typeof(sbyte) ? sbyte.MaxValue : type == typeof(byte) ? byte.MaxValue :
                    type == typeof(short) ? short.MaxValue : ushort.MaxValue;
                return Make(new IntegerField(label), Convert.ToInt32, x => Convert.ChangeType(Math.Clamp(x, min, max), type));
            }

            if (type.IsEnum)
            {
                var initial = (Enum)(value ?? Activator.CreateInstance(type));
                if (type.IsDefined(typeof(FlagsAttribute), true)) return Make(new EnumFlagsField(label, initial));
                return Make(new EnumField(label, initial));
            }

            if (typeof(Object).IsAssignableFrom(type)) return Make(new ObjectField(label) {objectType = type});
            if (type == typeof(Vector2)) return Make(new Vector2Field(label));
            if (type == typeof(Vector3)) return Make(new Vector3Field(label));
            if (type == typeof(Vector4)) return Make(new Vector4Field(label));
            if (type == typeof(Vector2Int)) return Make(new Vector2IntField(label));
            if (type == typeof(Vector3Int)) return Make(new Vector3IntField(label));
            if (type == typeof(Rect)) return Make(new RectField(label));
            if (type == typeof(RectInt)) return Make(new RectIntField(label));
            if (type == typeof(Bounds)) return Make(new BoundsField(label));
            if (type == typeof(BoundsInt)) return Make(new BoundsIntField(label));
            if (type == typeof(Hash128)) return Make(new Hash128Field(label));
            if (type == typeof(Quaternion)) return Make(new Vector3Field(label),
                x => x is Quaternion q ? q.eulerAngles : default, x => Quaternion.Euler(x));
            if (type == typeof(Color)) return Make(new ColorField(label));
            if (type == typeof(Color32)) return Make(new ColorField(label),
                x => x is Color32 c ? (Color)c : default, x => (Color32)x);
            if (type == typeof(LayerMask)) return Make(new LayerMaskField(label),
                x => x is LayerMask m ? m.value : 0, x => (LayerMask)x);
            if (type == typeof(AnimationCurve)) return Make(new CurveField(label));
            if (type == typeof(Gradient)) return Make(new GradientField(label));
            return null;
        }

        internal static BaseField<T> Configure<T>(BaseField<T> field, object value, Action<object> changed,
            bool mixed = false, Func<object, T> get = null, Func<T, object> set = null)
        {
            field.AddToClassList(BaseField<T>.alignedFieldUssClassName);
            field.style.minWidth = 0;
            field.style.flexGrow = 1;
            field.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != field) return;
                field.showMixedValue = false;
                changed(set == null ? evt.newValue : set(evt.newValue));
            });
            void Sync(object current, bool isMixed)
            {
                if (field.focusController?.focusedElement is VisualElement focused &&
                    (focused == field || field.Contains(focused))) return;
                field.showMixedValue = isMixed;
                if (isMixed) return;
                var next = get != null ? get(current) : current is T typed ? typed : default;
                if (!EqualityComparer<T>.Default.Equals(field.value, next)) field.SetValueWithoutNotify(next);
            }

            field.userData = (Action<object, bool>)Sync;
            Sync(value, mixed);
            return field;
        }

        internal static void Track(MemberNode node, VisualElement field)
        {
            if (field.userData is not Action<object, bool> sync) return;
            node.Session.BindRefresh(field, () => sync(node.Read(0), node.IsMixed));
        }
    }
}
