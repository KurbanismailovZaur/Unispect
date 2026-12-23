using System.Linq;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    public abstract class CollectionTestBase
    {
        private SerializedObject _serialized;

        protected CollectionSubject First { get; private set; }
        protected CollectionSubject Second { get; private set; }
        internal InspectorSession Session { get; private set; }

        [SetUp]
        public void CreateTargets()
        {
            First = ScriptableObject.CreateInstance<CollectionSubject>();
            Second = ScriptableObject.CreateInstance<CollectionSubject>();
            First.name = "First";
            Second.name = "Second";
        }

        [TearDown]
        public void ReleaseTargets()
        {
            Session?.Dispose();
            _serialized?.Dispose();
            Session = null;
            _serialized = null;
            Undo.ClearUndo(First);
            Undo.ClearUndo(Second);
            Object.DestroyImmediate(First);
            Object.DestroyImmediate(Second);
            CollectionSubject.Shared.Clear();
        }

        internal CollectionModel Inspect(string name, params CollectionSubject[] targets)
        {
            Session?.Dispose();
            _serialized?.Dispose();
            _serialized = new SerializedObject(targets.Length == 0 ? new[] { First } : targets);
            Session = new InspectorSession(_serialized);
            var member = typeof(CollectionSubject).GetMember(name).Single();
            return new CollectionModel(Session.Root(member));
        }
    }
}
