using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class CatalogExample : ScriptableObject
    {
        [Serializable]
        public class Item
        {
            [TableColumn("ID", Width = 125), NotEmpty] public string id;
            [TableColumn(Width = 70)] public int power;
            [TableColumn("Cost", Width = 74)] public int price;
            [TableColumn(Width = 65)] public bool rare;
        }

        [Unique(nameof(Item.id)), TableList(Searchable = true, Sortable = true, PageSize = 6)]
        public List<Item> catalog = new()
        {
            new Item {id = "ember", power = 36, price = 180, rare = true},
            new Item {id = "lumen", power = 14, price = 70},
            new Item {id = "moss", power = 22, price = 110},
            new Item {id = "shard", power = 40, price = 200, rare = true},
            new Item {id = "lumen", power = 25, price = 125},
            new Item {id = "pearl", power = 5, price = 25},
            new Item {id = "glacier", power = 65, price = 325, rare = true},
            new Item {id = "river", power = 18, price = 90}
        };

        [ListDrawerSettings(Expanded = false), Unique]
        public string[] tags = {"shop", "quest", "reward"};
    }
}
