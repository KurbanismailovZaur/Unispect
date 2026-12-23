using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class CollectionSubject : ScriptableObject
    {
        [Serializable]
        public struct Group
        {
            public int id;
            public List<int> numbers;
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
