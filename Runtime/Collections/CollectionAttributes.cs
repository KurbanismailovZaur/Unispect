using System;
using System.Diagnostics;

namespace Unispect
{
    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public abstract class CollectionDrawerAttribute : Attribute
    {
        public bool Searchable { get; set; } = true;
        public bool Sortable { get; set; } = true;
        public bool ShowOnlyInvalid { get; set; }
        public bool Expanded { get; set; } = true;
        public bool AlwaysExpanded { get; set; }
        public bool Draggable { get; set; } = true;
        public bool HideAddButton { get; set; }
        public bool HideRemoveButton { get; set; }
        public bool HideSize { get; set; }
        public bool HideArraySize { get => HideSize; set => HideSize = value; }
        public bool ShowIndex { get; set; } = true;

        /// <summary>Количество строк на странице. Инспектор ограничивает его диапазоном 1–500.</summary>
        public int PageSize { get; set; } = 20;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class ListDrawerSettingsAttribute : CollectionDrawerAttribute
    {
        private bool? _showElementLabels;

        public bool ShowElementLabels
        {
            get => _showElementLabels ?? !string.IsNullOrEmpty(ElementLabel);
            set => _showElementLabels = value;
        }

        /// <summary>Имя поля или свойства для подписи. Без него выводится номер элемента.</summary>
        public string ElementLabel { get; set; }
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class TableListAttribute : CollectionDrawerAttribute
    {
        /// <summary>Имена членов в порядке колонок. Пустой список включает все доступные колонки.</summary>
        public string[] Columns { get; set; }

        public TableListAttribute(params string[] columns) => Columns = columns;
    }

    [Conditional("UNITY_EDITOR")]
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
    public sealed class TableColumnAttribute : Attribute
    {
        public string Label { get; set; }
        public bool Hidden { get; set; }
        public bool Sortable { get; set; } = true;

        /// <summary>Предпочтительная ширина в пикселях при табличном представлении.</summary>
        public int Width { get; set; } = 112;

        public TableColumnAttribute(string label = null) => Label = label;
    }

    [Conditional("UNITY_EDITOR")]
    public sealed class DictionaryDrawerSettingsAttribute : CollectionDrawerAttribute
    {
        public string KeyLabel { get; set; } = "Key";
        public string ValueLabel { get; set; } = "Value";

        /// <summary>Доля ширины строки для ключа, от 0,1 до 0,9.</summary>
        public float KeyWidth { get; set; } = 0.4f;
    }
}
