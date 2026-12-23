using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript, DeclareFoldoutGroup("Motion", Expanded = true)]
    internal sealed class LoadoutExample : ScriptableObject
    {
        public enum Role { Scout, Guard, Healer }

        [BoxGroup("Character"), Required]
        public string displayName = "Juniper";

        [BoxGroup("Character"), EnumToggleButtons]
        public Role role;

        [BoxGroup("Character"), Dropdown(nameof(Regions))]
        public string origin = "harbor";

        [Group("Motion"), Slider(1, 25), Unit("m/s")]
        public float speed = 8.5f;

        [Group("Motion"), MinMaxSlider(0, 40), Unit("m")]
        public Vector2 range = new(8, 24);

        [Group("Motion")]
        public bool dash = true;

        [Group("Motion"), ShowIf(nameof(dash)), Slider(0, 10), Unit("s")]
        public float cooldown = 2;

        [TabGroup("Details", "Stats"), Slider(1, 100)]
        public int vitality = 70;

        [TabGroup("Details", "Stats"), EnableIf(nameof(role), Role.Healer)]
        public int healing = 15;

        [TabGroup("Details", "Stats"), ShowInInspector, ReadOnly]
        public float Power => Mathf.RoundToInt(vitality * speed);

        [TabGroup("Details", "Notes"), PropertyTextArea]
        public string notes = "Fast movement and a short dash.";

        private static DropdownList<string> Regions => new()
        {
            {"North harbor", "harbor"}, {"Pine ridge", "ridge"}, {"Sun valley", "valley"}
        };

        [Button("Restore speed")]
        private void RestoreSpeed() => speed = 8.5f;
    }
}
