using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class CollectionSubject : ScriptableObject
    {
        public sealed class MutableKey
        {
            public int id;
            public override bool Equals(object obj) => obj is MutableKey other && other.id == id;
            public override int GetHashCode() => id;
        }

        public struct OuterKey
        {
            public MutableKey part;
            [InlineEditor] public ScriptableObject details;
            public int index;
            public override bool Equals(object obj) => obj is OuterKey other &&
                Equals(part, other.part) && index == other.index;
            public override int GetHashCode() => (part?.GetHashCode() ?? 0) * 31 + index;
        }

        [ShowInInspector] public Dictionary<MutableKey, int> ClassKeys { get; set; } = new();
        [ShowInInspector] public Dictionary<OuterKey, int> StructKeys { get; set; } = new();

        [Serializable]
        public struct Group
        {
            public int id;
            public List<int> numbers;
            public string[] labels;
        }

        [Serializable]
        public struct Item
        {
            [TableColumn("Name", Width = 144)]
            public string title;

            public int price;
            [TableColumn(Hidden = true)] public Group group;
        }

        [Serializable]
        public sealed class Link
        {
            public Object asset;
            public List<int> numbers;
            [SerializeReference] public Link next;
        }

        public sealed class Recursive
        {
            [ShowInInspector, TableList] public List<Recursive> Children { get; set; } = new();
        }

        [ShowInInspector, TableList] public List<Recursive> Tree { get; set; } = new();
        [ListDrawerSettings] public List<Link> inlineLinks = new();
        [ShowInInspector] public List<Link> Temp { get; set; } = new();
        [SerializeField, OnValueChanged(nameof(FailEdit))] public Dictionary<string, int> rejected = new();
        public int edits = 0;
        private void FailEdit()
        {
            edits++;
            throw new InvalidOperationException("Declined");
        }

        [ListDrawerSettings] public int[] array = Array.Empty<int>();
        [ListDrawerSettings] public List<int> list = new();
        [ShowInInspector, NonSerialized] public int[] transient = Array.Empty<int>();
        [ListDrawerSettings(HideArraySize = true, HideAddButton = true, HideRemoveButton = true, Draggable = false)]
        public List<int> lockedSize = new();

        [ShowInInspector] public List<int> Reflected { get; set; } = new();
        [ShowInInspector] public Dictionary<string, int> ReflectedKeys { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
        [ShowInInspector] public static List<int> Shared { get; set; } = new();

        [TableList(PageSize = 2, Searchable = true, Sortable = true, ShowOnlyInvalid = false)]
        public List<Item> table = new();

        [ListDrawerSettings, SerializeReference] public List<Link> links = new();
        [SerializeField, DictionaryDrawerSettings] public Dictionary<string, int> keys = new();
        [SerializeField, DictionaryDrawerSettings] public Dictionary<Object, int> objects = new();
        [SerializeField, DictionaryDrawerSettings] public Dictionary<string, Item> items = new();
    }
}
