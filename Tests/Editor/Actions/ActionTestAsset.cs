using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Serialization;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class ActionTestAsset : ScriptableObject
    {
        public interface IAbility { }

        [Serializable]
        public sealed class Fire : IAbility
        {
            [SerializeField] private int _radius = 10;
            public int damage;
            public Object icon;
            public string obsolete;
            public Vector3 point;
            [SerializeReference] public IAbility next;

            public int Radius { get => _radius; set => _radius = value; }
        }

        [Serializable, TypeMenu("Elements/Storm/Cold snap")]
        public sealed class Frost : IAbility
        {
            [SerializeField] private int _radius = -1;
            [FormerlySerializedAs("damage")] public int power = 9;
            public Object icon;
            public int obsolete = 11;
            public Vector3 point;
            [SerializeReference] public IAbility next;

            public int Radius => _radius;
        }

        public sealed class Reflected : IAbility
        {
            [ShowInInspector] public int Score { get; set; }
        }

        public sealed class ReflectedCopy : IAbility
        {
            [ShowInInspector] public int Score { get; set; }
        }

        [Serializable]
        public sealed class BadConstructor : IAbility
        {
            public BadConstructor() => throw new InvalidOperationException("Failed constructor");
        }

        [Serializable]
        public struct Counter
        {
            public int total;
            [Button] public void Increment() => total++;
        }

        public static int staticRuns;

        [SerializeReference, TypeFilter(nameof(Available))] public IAbility ability;
        [SerializeReference, HideReferencePicker] public IAbility hidden;
        [SerializeReference, TypeFilter(nameof(Available))] public List<IAbility> list = new();
        [ShowInInspector] public IAbility Extra { get; set; }
        public Counter counter;
        public bool restrict;
        [InlineButton(nameof(Boost), "Add")] public int score;
        public string note;
        [NonSerialized] public int starts;
        [NonSerialized] public TaskCompletionSource<bool> gate;
        [NonSerialized] public CancellationToken token;

        [Button]
        public static void StaticRun() => staticRuns++;

        private IEnumerable<Type> Available()
        {
            if (!restrict)
                yield return typeof(Fire);
            yield return typeof(Frost);
            yield return typeof(Reflected);
            yield return typeof(Transform);
            yield return typeof(IAbility);
            yield return typeof(Frost);
        }

        [Button("Boost", Confirm = "Change the score?")]
        public void Boost(int delta = 3, string suffix = "points")
        {
            score += delta;
            note = suffix;
        }

        [Button]
        public void Accept(int? optional = null, params float[] values) => score = optional ?? values.Length;

        [Button]
        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            starts++;
            token = cancellationToken;
            gate = new TaskCompletionSource<bool>();
            cancellationToken.Register(() => gate.TrySetCanceled());
            return gate.Task;
        }

        [Button]
        public void Fail() => throw new InvalidOperationException("Expected error");
    }
}
