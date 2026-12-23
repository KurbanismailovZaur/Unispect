using System;
using System.Reflection;
using System.Threading;
using UnityEditor;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal sealed class ActionArguments
    {
        internal object[] Values { get; }
        internal VisualElement View { get; } = new();
        internal string Error { get; }

        internal static string Unsupported(MethodInfo method)
        {
            foreach (var parameter in method.GetParameters())
            {
                var type = parameter.ParameterType;
                if (type == typeof(CancellationToken) || type == typeof(IProgress<float>)) continue;
                if (type.IsArray && type.GetArrayRank() == 1) type = type.GetElementType();
                if (!ValueField.Supports(Nullable.GetUnderlyingType(type) ?? type))
                    return $"Cannot edit argument '{parameter.Name}' of type {parameter.ParameterType.Name}.";
            }
            return null;
        }

        internal ActionArguments(MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            Values = new object[parameters.Length];
            Error = Unsupported(method);
            if (Error != null) return;
            foreach (ParameterInfo parameter in parameters)
            {
                Type type = parameter.ParameterType;
                if (type == typeof(CancellationToken) || type == typeof(IProgress<float>))
                    continue;

                int index = parameter.Position;
                string label = ObjectNames.NicifyVariableName(parameter.Name);
                if (!type.IsByRef && !type.IsPointer && !type.ContainsGenericParameters)
                {
                    Values[index] = Default(parameter);
                    VisualElement field = type.IsArray && type.GetArrayRank() == 1
                        ? ArrayField(type.GetElementType(), label, (Array)Values[index], value => Values[index] = value)
                        : Scalar(type, label, Values[index], value => Values[index] = value);
                    if (field != null)
                    {
                        field.name = $"usp-argument-{parameter.Name}";
                        View.Add(field);
                        continue;
                    }
                }
                Error = $"Cannot edit argument '{parameter.Name}' of type {type.Name}.";
                break;
            }
        }

        private static object Default(ParameterInfo parameter)
        {
            Type type = parameter.ParameterType;
            if (parameter.HasDefaultValue && !(parameter.DefaultValue is DBNull) && parameter.DefaultValue != Missing.Value)
            {
                object value = parameter.DefaultValue;
                if (value != null && type.IsEnum && !type.IsInstanceOfType(value))
                    return Enum.ToObject(type, value);
                if (value != null || !type.IsValueType)
                    return value;
            }
            if (type.IsArray && type.GetArrayRank() == 1)
                return Array.CreateInstance(type.GetElementType(), 0);
            return type.IsValueType ? Activator.CreateInstance(type) : null;
        }

        private static VisualElement Scalar(Type type, string label, object value, Action<object> changed)
        {
            Type item = Nullable.GetUnderlyingType(type);
            if (item == null)
                return ValueField.Create(type, label, value, changed);

            object current = value ?? Activator.CreateInstance(item);
            VisualElement field = ValueField.Create(item, label, current, next => changed(current = next));
            if (field == null)
                return null;
            var row = new VisualElement();
            Theme.Row(row);
            var use = new Toggle { value = value != null, tooltip = "Set a value instead of null" };
            use.RegisterValueChangedCallback(evt =>
            {
                field.SetEnabled(evt.newValue);
                changed(evt.newValue ? current : null);
            });
            field.style.flexGrow = 1;
            field.SetEnabled(use.value);
            row.Add(use);
            row.Add(field);
            return row;
        }

        private static VisualElement ArrayField(Type item, string label, Array values, Action<Array> changed)
        {
            object initial = item.IsValueType ? Activator.CreateInstance(item) : null;
            if (Scalar(item, string.Empty, initial, _ => { }) == null)
                return null;

            var root = new VisualElement();
            root.AddToClassList("usp-card");
            var header = new VisualElement();
            header.AddToClassList("usp-bar");
            var title = new Label();
            title.style.flexGrow = 1;
            var add = new Button { text = "+", tooltip = "Add argument" };
            var remove = new Button { text = "−", tooltip = "Remove last argument" };
            add.AddToClassList("usp-icon");
            remove.AddToClassList("usp-icon");
            header.Add(title);
            header.Add(remove);
            header.Add(add);
            root.Add(header);
            var list = new VisualElement();
            add.clicked += () => Resize(true);
            remove.clicked += () => Resize(false);
            root.Add(list);
            Rebuild();
            return root;

            void Resize(bool append)
            {
                int count = values?.Length ?? 0;
                var next = Array.CreateInstance(item, count + (append ? 1 : -1));
                if (count > 0)
                    Array.Copy(values, next, Math.Min(count, next.Length));
                changed(values = next);
                Rebuild();
            }

            void Rebuild()
            {
                int count = values?.Length ?? 0;
                title.text = $"{label} ({count})";
                remove.SetEnabled(count != 0);
                list.Clear();
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    list.Add(Scalar(item, $"[{index}]", values.GetValue(index), value => values.SetValue(value, index)));
                }
            }
        }
    }
}
