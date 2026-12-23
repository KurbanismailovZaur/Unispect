using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using Subject = Unispect.Tests.CollectionSubject;

namespace Unispect.Tests
{
    public sealed class DictionaryEditingTests : CollectionTestBase
    {
        private sealed class FirstWord : IEqualityComparer<string>
        {
            public bool Equals(string a, string b) => a?.Split(' ')[0] == b?.Split(' ')[0];
            public int GetHashCode(string text) => text.Split(' ')[0].GetHashCode();
        }

        [Test]
        public void FailingCallbackRevertsNativeMapAndSideEffects()
        {
            First.rejected.Add("Ruby", 10);
            var model = Inspect(nameof(Subject.rejected));
            var edits = new CollectionEdits(model);
            Assert.Catch(() => edits.Remove(new[] {0}));
            Assert.That(First.edits, Is.Zero);
            Assert.That(First.rejected["Ruby"], Is.EqualTo(10));
            Assert.That(model.Count, Is.EqualTo(1));
        }

        [Test]
        public void RejectsUnusableSuffixesWithoutReplacingTheDictionary()
        {
            var data = new Dictionary<string, int>(new FirstWord()) { { "Gem", 1 } };
            First.ReflectedKeys = data;
            var edits = new CollectionEdits(Inspect(nameof(Subject.ReflectedKeys)));
            Assert.Throws<InvalidOperationException>(() => edits.Duplicate(new[] { 0 }));
            Assert.That(First.ReflectedKeys, Is.SameAs(data));
            Assert.That(data.Count, Is.EqualTo(1));
        }

        private CollectionModel NativeKeys()
        {
            First.keys.Add("Ruby", 10);
            First.keys.Add("Ice", 20);
            var model = Inspect(nameof(Subject.keys));
            Assert.That(model.NativeMap, Is.True);
            return model;
        }

        [Test]
        public void DuplicatePlaceholderKeepsItsValueAndAppearsInTheErrorFilter()
        {
            var model = NativeKeys();
            var serialized = model.Node.SerializedObject;
            using (var key = serialized.FindProperty(model.Path(1) + ".key"))
                key.stringValue = "Ruby";
            serialized.ApplyModifiedProperties();
            serialized.Update();
            model.Refresh();

            Assert.That(First.keys.Count, Is.EqualTo(1));
            Assert.That(model.Count, Is.EqualTo(2));
            Assert.That(model.Ignored(1), Does.Contain("Duplicate"));
            Assert.That(model.Read(0, 1, true), Is.EqualTo("Ruby"));
            Assert.That(model.Read(0, 1), Is.EqualTo(20));

            var view = new CollectionProjection(model) { OnlyErrors = true };
            view.Refresh();
            Assert.That(view.Visible, Is.EqualTo(new[] { 1 }));
            var edit = new CollectionEdits(model);
            edit.Remove(new[] { 1 });
            Assert.That(model.Count, Is.EqualTo(1));
            Assert.That(model.Ignored(0), Is.Null);
            Assert.That(First.keys["Ruby"], Is.EqualTo(10));
        }

        [Test]
        public void NullObjectPlaceholderCanBeFixedViaItsSerializedKey()
        {
            var model = Inspect(nameof(Subject.objects));
            Assert.That(model.NativeMap, Is.True);
            new CollectionEdits(model).Add();
            Assert.That(model.Ignored(0), Does.Contain("Null"));
            Assert.That(First.objects.Count, Is.Zero);

            var serialized = model.Node.SerializedObject;
            using (var key = serialized.FindProperty(model.Path(0) + ".key"))
                key.objectReferenceValue = Second;
            serialized.ApplyModifiedProperties();
            serialized.Update();
            model.Refresh();
            Assert.That(model.Ignored(0), Is.Null);
            Assert.That(First.objects.ContainsKey(Second), Is.True);
        }

        [Test]
        public void NativePasteGeneratesDistinctKeysWithoutOverwritingRows()
        {
            var model = NativeKeys();
            var edit = new CollectionEdits(model);
            edit.Paste(edit.Copy(new[] { 0, 1 }));
            Assert.That(model.Count, Is.EqualTo(4));
            Assert.That(First.keys["Ruby copy"], Is.EqualTo(10));
            Assert.That(First.keys["Ice copy"], Is.EqualTo(20));
            Assert.That(First.keys["Ruby"], Is.EqualTo(10));
            Assert.That(First.keys["Ice"], Is.EqualTo(20));
            edit.Add();
            Assert.That(First.keys["New key"], Is.Zero);
        }

        [Test]
        public void UndoRestoresNativeDictionaryAfterBatchDeletion()
        {
            var model = NativeKeys();
            new CollectionEdits(model).Remove(new[] { 0, 1 });
            Assert.That(First.keys, Is.Empty);
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(First.keys["Ruby"], Is.EqualTo(10));
            Assert.That(First.keys["Ice"], Is.EqualTo(20));
        }

        [Test]
        public void NativeNonPrimitiveValuesAreCopiedIndependently()
        {
            First.items["A"] = new Subject.Item
            {
                title = "Gem",
                price = 3,
                group = new Subject.Group { numbers = new List<int> { 2, 4 } }
            };
            var model = Inspect(nameof(Subject.items));
            Assert.That(model.NativeMap, Is.True);
            new CollectionEdits(model).Duplicate(new[] { 0 });
            Assert.That(First.items["A copy"].title, Is.EqualTo("Gem"));
            Assert.That(First.items["A copy"].group.numbers, Is.EqualTo(new[] { 2, 4 }));
            Assert.That(First.items["A copy"].group.numbers, Is.Not.SameAs(First.items["A"].group.numbers));
        }

        [Test]
        public void ReflectedOperationsAndKeyEditingPreserveComparer()
        {
            First.ReflectedKeys["Gem"] = 3;
            var model = Inspect(nameof(Subject.ReflectedKeys));
            Assert.That(model.NativeMap, Is.False);
            var comparer = First.ReflectedKeys.Comparer;
            var edit = new CollectionEdits(model);
            edit.Duplicate(new[] { 0 });
            Assert.That(First.ReflectedKeys["GEM COPY"], Is.EqualTo(3));
            model.Node.DictionaryPart(1, true).Set(_ => "Shard", "Rename key");
            Assert.That(First.ReflectedKeys["shard"], Is.EqualTo(3));
            Assert.Throws<ArgumentException>(() =>
                model.Node.DictionaryPart(1, true).Set(_ => "GeM", "Reject duplicate key"));
            Assert.That(First.ReflectedKeys["SHARD"], Is.EqualTo(3));
            edit.Remove(new[] { 0 });
            Assert.That(First.ReflectedKeys.ContainsKey("gem"), Is.False);
            Assert.That(First.ReflectedKeys.Comparer, Is.SameAs(comparer));
        }

        [Test]
        public void MultiObjectDictionaryEditsAreBlockedBeforeEitherTargetChanges()
        {
            First.keys["one"] = 1;
            Second.keys["two"] = 2;
            var model = Inspect(nameof(Subject.keys), First, Second);
            Assert.That(model.MultipleMaps, Is.True);
            Assert.That(model.CanAdd || model.CanRemove || model.CanReorder, Is.False);
            Assert.Throws<InvalidOperationException>(() => new CollectionEdits(model).Add());
            Assert.That(First.keys, Is.EquivalentTo(new Dictionary<string, int> { ["one"] = 1 }));
            Assert.That(Second.keys, Is.EquivalentTo(new Dictionary<string, int> { ["two"] = 2 }));
        }
    }
}
