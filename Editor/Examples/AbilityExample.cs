using System;
using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class AbilityExample : ScriptableObject
    {
        public interface IAbility { }

        [Serializable, TypeMenu("Elemental/Frost")]
        public sealed class Frost : IAbility
        {
            public int damage = 18;
            [Unit("s")] public float freezeTime = 3;
        }

        [Serializable, TypeMenu("Elemental/Spark")]
        public sealed class Spark : IAbility
        {
            public int damage = 8;
            public int jumps = 2;
        }

        [Serializable, TypeMenu("Support/Shield")]
        public sealed class Shield : IAbility
        {
            public float absorb = 40;
        }

        public bool allowSupport = true;

        [SerializeReference, TypeFilter(nameof(GetAvailableTypes))]
        public IAbility skill = new Frost();

        [SerializeReference]
        public IAbility secondary;

        private Type[] GetAvailableTypes() => allowSupport
            ? new[] {typeof(Frost), typeof(Spark), typeof(Shield)}
            : new[] {typeof(Frost), typeof(Spark)};
    }
}
