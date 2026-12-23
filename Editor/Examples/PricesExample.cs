using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class PricesExample : ScriptableObject
    {
        [SerializeField, DictionaryDrawerSettings(KeyLabel = "SKU", ValueLabel = "Credits", KeyWidth = .55f)]
        public Dictionary<string, int> prices = new()
        {
            {"bronze", 30}, {"silver", 60}, {"gold", 120}
        };

        [ShowInInspector, DictionaryDrawerSettings(Expanded = false)]
        public Dictionary<string, int> SessionValues { get; set; } =
            new(StringComparer.OrdinalIgnoreCase) {{"Coin", 5}, {"Token", 10}};
    }
}
