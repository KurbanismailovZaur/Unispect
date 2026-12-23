using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class SpecialField
    {
        internal static bool TryCreate(MemberNode node, string label, out VisualElement field)
        {
            field = null;
            var type = node.ValueType;
            void Set(object value) => node.Set(_ => value, "Change " + node.Label);
            if (node.Get<EnumToggleButtonsAttribute>() != null && type.IsEnum)
                field = EnumButtons(node, label);
            else if (node.Get<PropertyTextAreaAttribute>() is { } area && type == typeof(string))
            {
                var text = new TextField(label) {multiline = true};
                text.style.minHeight = 18 * Math.Max(1, area.MinLines);
                text.style.maxHeight = 18 * Math.Max(area.MaxLines, Math.Max(1, area.MinLines));
                text.verticalScrollerVisibility = ScrollerVisibility.Auto;
                field = ValueField.Configure(text, node.Read(0), Set, node.IsMixed);
            }
            else if (node.Get<TagAttribute>() != null && type == typeof(string))
                field = ValueField.Configure(new TagField(label), node.Read(0), Set, node.IsMixed);
            else if (node.Get<LayerAttribute>() != null && type == typeof(int))
                field = ValueField.Configure(new LayerField(label), node.Read(0), Set, node.IsMixed);
            else if (node.Get<LayerAttribute>() != null && type == typeof(string))
                field = ValueField.Configure(new LayerField(label), node.Read(0), Set, node.IsMixed,
                    x => LayerMask.NameToLayer(x as string ?? ""), x => LayerMask.LayerToName(x));
            else if (node.Get<SliderAttribute>() is { } range)
                field = SliderField(node, label, range, Set);
            else if (node.Get<MinMaxSliderAttribute>() is { } minMax)
                field = MinMaxField(node, label, minMax);

            if (field == null) return false;
            ValueField.Track(node, field);
            return true;
        }

        private static VisualElement SliderField(MemberNode node, string label, SliderAttribute settings, Action<object> set)
        {
            float Limit(int target, string member, float fallback)
            {
                if (string.IsNullOrEmpty(member)) return fallback;
                if (!MemberCache.TryRead(node.Owner(target), member, out var value, out string error))
                    throw new ArgumentException(error);
                return Convert.ToSingle(value);
            }

            (float low, float high) Range()
            {
                float min = float.NegativeInfinity;
                float max = float.PositiveInfinity;
                for (int i = 0; i < node.Count; i++)
                {
                    min = Math.Max(min, Limit(i, settings.MinMember, settings.Min));
                    max = Math.Min(max, Limit(i, settings.MaxMember, settings.Max));
                }
                return (min, max);
            }
            var (low, high) = Range();
            if (node.ValueType == typeof(int))
            {
                var field = new SliderInt(label, Mathf.CeilToInt(low), Mathf.FloorToInt(high)) {showInputField = true};
                var container = new VisualElement();
                node.Session.BindRefresh(field, () =>
                {
                    var (min, max) = Range();
                    int lo = Mathf.CeilToInt(min), hi = Mathf.FloorToInt(max);
                    field.SetEnabled(hi >= lo);
                    if (hi < lo) return;
                    field.SetValueWithoutNotify(Mathf.Clamp((int)node.Read(0), lo, hi));
                    field.lowValue = lo;
                    field.highValue = hi;
                });
                BindSlider(field, (int)node.Read(0), x => set(x), node);
                container.Add(field);
                return container;
            }
            if (node.ValueType == typeof(float))
            {
                var field = new Slider(label, low, high) {showInputField = true};
                var container = new VisualElement();
                node.Session.BindRefresh(field, () =>
                {
                    var (min, max) = Range();
                    field.SetEnabled(max >= min);
                    if (max < min) return;
                    field.SetValueWithoutNotify(Mathf.Clamp((float)node.Read(0), min, max));
                    field.lowValue = min;
                    field.highValue = max;
                });
                BindSlider(field, (float)node.Read(0), x => set(x), node);
                container.Add(field);
                return container;
            }
            throw new ArgumentException("Slider expects int or float.");
        }

        private static void BindSlider<T>(BaseField<T> field, T value, Action<T> set, MemberNode node)
        {
            field.AddToClassList(BaseField<T>.alignedFieldUssClassName);
            field.SetValueWithoutNotify(value);
            field.RegisterValueChangedCallback(evt =>
            {
                if (evt.target == field) set(evt.newValue);
            });
            node.Session.BindRefresh(field, () =>
            {
                field.showMixedValue = node.IsMixed;
                if (!node.IsMixed) field.SetValueWithoutNotify((T)node.Read(0));
            });
        }

        private static VisualElement MinMaxField(MemberNode node, string label, MinMaxSliderAttribute settings)
        {
            bool integer = node.ValueType == typeof(Vector2Int);
            if (!integer && node.ValueType != typeof(Vector2)) throw new ArgumentException("MinMaxSlider expects Vector2 or Vector2Int.");
            if (!(settings.Max > settings.Min)) throw new ArgumentException("The upper limit must exceed the lower limit.");
            var controls = Theme.Box("usp-control");
            controls.style.flexGrow = 1;
            var min = new FloatField {isDelayed = true};
            var max = new FloatField {isDelayed = true};
            var slider = new MinMaxSlider(settings.Min, settings.Max, settings.Min, settings.Max);
            slider.style.flexGrow = 1;
            slider.style.minWidth = 35;
            min.style.width = max.style.width = 48;
            controls.Add(min);
            controls.Add(slider);
            controls.Add(max);

            void Set(Vector2 pair)
            {
                var v = new Vector2(Mathf.Clamp(pair.x, settings.Min, settings.Max),
                    Mathf.Clamp(pair.y, settings.Min, settings.Max));
                node.Set(_ => integer ? (object)Vector2Int.RoundToInt(v) : v, "Adjust " + node.Label);
            }
            min.RegisterValueChangedCallback(evt =>
                Set(new Vector2(Mathf.Min(evt.newValue, slider.maxValue), slider.maxValue)));
            max.RegisterValueChangedCallback(evt =>
                Set(new Vector2(slider.minValue, Mathf.Max(slider.minValue, evt.newValue))));
            slider.RegisterValueChangedCallback(evt => Set(evt.newValue));
            node.Session.BindRefresh(controls, () =>
            {
                var value = integer ? (Vector2)(Vector2Int)node.Read(0) : (Vector2)node.Read(0);
                min.showMixedValue = max.showMixedValue = slider.showMixedValue = node.IsMixed;
                min.SetValueWithoutNotify(value.x);
                max.SetValueWithoutNotify(value.y);
                slider.SetValueWithoutNotify(value);
            });
            return Decorations.WithLabel(label, controls);
        }

        private static VisualElement EnumButtons(MemberNode node, string label)
        {
            var bar = Theme.Box("usp-segments");
            bar.style.flexGrow = 1;
            var flags = node.ValueType.IsDefined(typeof(FlagsAttribute), false);
            var unsigned = Enum.GetUnderlyingType(node.ValueType) == typeof(ulong);
            ulong Mask(object v) => unsigned ? Convert.ToUInt64(v) : unchecked((ulong)Convert.ToInt64(v));
            foreach (var name in Enum.GetNames(node.ValueType))
            {
                var option = Enum.Parse(node.ValueType, name);
                ulong bit = Mask(option);
                bool On(object current) => !flags || bit == 0 ? Equals(current, option) : (Mask(current) & bit) == bit;
                var button = new Button(() =>
                {
                    bool remove = flags && Enumerable.Range(0, node.Count).All(i => On(node.Read(i)));
                    node.Set(i =>
                    {
                        if (!flags || bit == 0) return option;
                        ulong mask = Mask(node.Read(i));
                        return Enum.ToObject(node.ValueType, remove ? mask & ~bit : mask | bit);
                    }, "Set " + node.Label);
                }) {text = ObjectNames.NicifyVariableName(name)};
                button.AddToClassList("usp-segment");
                bar.Add(button);
                node.Session.BindRefresh(button, () =>
                {
                    bool active = Enumerable.Range(0, node.Count).All(i => On(node.Read(i)));
                    button.EnableInClassList("usp-selected", active);
                    button.tooltip = node.IsMixed ? "Mixed values" : name;
                });
            }
            return Decorations.WithLabel(label, bar);
        }
    }
}
