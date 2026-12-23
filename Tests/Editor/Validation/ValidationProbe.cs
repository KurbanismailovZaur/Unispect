using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unispect.Tests
{
    internal sealed class ValidationProbe : ScriptableObject
    {
        [Serializable]
        internal struct Cell
        {
            [Required(FixAction = nameof(Fill))]
            public string key;

            private void Fill() => key = "filled";
        }

        [Serializable]
        internal sealed class Link
        {
            [Required] public string label = "";
            [SerializeReference] public Link next;
        }

        [Serializable]
        internal struct Pair
        {
            [Required(FixAction = nameof(FillA))] public string first;
            [Required(FixAction = nameof(FillB))] public string second;
            public int index;
            private void FillA() => first = "A";
            private void FillB() => second = "B";
        }

        [SerializeField, HideInInspector] private List<Pair> _hidden = new();
        internal List<Pair> Hidden => _hidden;

        [Required(FixAction = nameof(ResetKey), FixLabel = "Restore default")]
        public string key = "ready";
        [RequiredGet(nameof(Source))] public string derived = "ready";
        [ValidateInput(nameof(ValidateAmount))] public int amount;
        [ValidateInput(nameof(CheckRetry))] public int retry;
        [ValidateInput(nameof(InRange), "Above the limit")] public int used;
        public int limit;
        [Unique, MinCount(1), MaxCount(3)] public List<string> ids = new() { "item" };
        [NotEmpty] public string title = "title";
        [PathExists] public string path = "Assets";
        [SerializeField] public Dictionary<string, Cell> cells = new();
        public List<Cell> rows = new();
        [SerializeReference] public Link link;
        [Positive] public int speed = 1;
        public bool incompatible;

        private static string Source => "generated";
        private void ResetKey() => key = "default";
        private bool InRange(int value) => value <= limit;

        private ValidationResult CheckRetry() => retry >= 0 ? ValidationResult.Valid :
            ValidationResult.Error($"Rejected {retry}").WithFix(() =>
            {
                if (--retry == -3)
                    throw new InvalidOperationException("Failed after writing");
            });

        private ValidationResult ValidateAmount(int value) => value >= 0 ? ValidationResult.Valid :
            ValidationResult.Warning("Negative amount").WithFix("Clear", () => amount = 0);
    }
}
