using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unispect.Tests
{
    internal abstract class InspectionParent : ScriptableObject
    {
        private bool Allowed() => true;
    }

    [HideMonoScript, DeclareFoldoutGroup("Advanced"), DeclareToggleGroup("Dash", nameof(hasDash)),
     DeclareToggleGroup("Limits", nameof(useLimits))]
    internal sealed class InspectionSubject : InspectionParent
    {
        [Serializable]
        public class Instance
        {
            public int amount;
        }

        [Serializable]
        public struct Part
        {
            public int count;
        }

        public bool available;
        public bool showDash = true;
        [Group("Dash"), ShowIf(nameof(showDash)), EnableIf(nameof(available))]
        public bool hasDash = false;
        [Group("Dash")] public int cooldown = 3;
        [Group("Limits"), ReadOnly, ShowIf(nameof(showDash))] public bool useLimits = true;
        [Group("Limits")] public int limit = 5;

        [EnableIf(nameof(available)), OnValueChanged(nameof(Observe)), ValidateInput(nameof(ValidateAmount))]
        public int amount = 1;

        [NonSerialized] public int lastAmount;
        [NonSerialized] public int calls;
        [Group("Advanced"), EnableIf("Allowed")]
        public string note = "Hidden text";
        [ShowInInspector] public Instance Optional { get; set; }
        [ShowInInspector] public int[] Buffer { get; set; } = {1, 2};
        [ShowInInspector, ReadOnly] public string State => available ? "Ready" : "Locked";
        [ShowInInspector] public Dictionary<string, int> Reflected { get; set; } =
            new(StringComparer.OrdinalIgnoreCase) {{"Pearl", 2}};
        [SerializeReference] public Instance managed;
        [SerializeField] public Dictionary<string, Part> records = new() {{"a", new Part {count = 9}}};
        public Part nested;
        public List<Part> parts = new() {new Part {count = 4}};

        public bool canChoose = true;
        [Dropdown(nameof(Possible)), EnableIf(nameof(canChoose))] public string chosen = "all";
        [Slider(0, 10)] public float weight = 3;
        [MinMaxSlider(0, 100)] public Vector2 span = new(1, 10);
        [MinMaxSlider(0, 100)] public Vector2Int counts = new(2, 20);
        [Required] public string requiredName = "ready";
        [OnValueChanged(nameof(ClearName))] public int revision = 0;
        private void ClearName() => requiredName = "";
        [ReadOnly] public string id = "alpha";
        [Button] private void Restore() => amount = 1;
        private void Observe(int value)
        {
            calls++;
            lastAmount = value;
        }

        private string[] Possible() => new[] {"all", available ? "blue" : "red"};
        private static bool ValidateAmount(int value) => value == 1;
    }
}
