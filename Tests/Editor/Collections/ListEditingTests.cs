using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Subject = Unispect.Tests.CollectionSubject;

namespace Unispect.Tests
{
    public sealed class ListEditingTests : CollectionTestBase
    {
        private CollectionModel Mixed(string field)
        {
            First.array = new[] { 4, 8 };
            Second.array = new[] { 10, 20, 30, 40 };
            First.transient = First.array.ToArray();
            Second.transient = Second.array.ToArray();
            First.list = First.array.ToList();
            Second.list = Second.array.ToList();
            First.Reflected = First.array.ToList();
            Second.Reflected = Second.array.ToList();
            return Inspect(field, First, Second);
        }

        [TestCase(nameof(Subject.array))]
        [TestCase(nameof(Subject.list))]
        [TestCase(nameof(Subject.transient))]
        [TestCase(nameof(Subject.Reflected))]
        public void EveryTargetKeepsItsOwnRowsOnStructuralEdits(string field)
        {
            var model = Mixed(field);
            var edit = new CollectionEdits(model);
            Assert.That(model.Count, Is.EqualTo(2));
            Assert.That(model.MaxCount, Is.EqualTo(4));

            edit.Add();
            Assert.That(model.List(0), Is.EqualTo(new[] { 4, 8, 0 }));
            Assert.That(model.List(1), Is.EqualTo(new[] { 10, 20, 30, 40, 0 }));
            edit.Move(new[] { 0 }, 2);
            edit.Remove(new[] { 1 });
            edit.Duplicate(new[] { 0 });

            Assert.That(model.Node.Read(0), Is.EqualTo(new[] { 8, 8, 0 }));
            Assert.That(model.Node.Read(1), Is.EqualTo(new[] { 20, 20, 30, 40, 0 }));
        }

        [TestCase(nameof(Subject.array))]
        [TestCase(nameof(Subject.Reflected))]
        public void SizeChangesTheSharedPrefixWithoutTruncatingLongerTargets(string field)
        {
            var model = Mixed(field);
            var edit = new CollectionEdits(model);
            edit.Resize(1);
            Assert.That(model.Node.Read(0), Is.EqualTo(new[] { 4 }));
            Assert.That(model.Node.Read(1), Is.EqualTo(new[] { 10, 30, 40 }));
            edit.Resize(3);
            Assert.That(model.Node.Read(0), Is.EqualTo(new[] { 4, 0, 0 }));
            Assert.That(model.Node.Read(1), Is.EqualTo(new[] { 10, 0, 0, 30, 40 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => edit.Resize(-1));
        }

        [Test]
        public void StructuralEditPreservesAnUncommittedArrayCell()
        {
            var model = Mixed(nameof(Subject.array));
            var source = model.Node.SerializedObject;
            source.FindProperty(nameof(Subject.array)).GetArrayElementAtIndex(0).intValue = 99;
            var edits = new CollectionEdits(model);
            Assert.Throws<InvalidOperationException>(() => edits.Add());
            Assert.That(source.hasModifiedProperties, Is.True);
            Assert.That(source.FindProperty(nameof(Subject.array)).GetArrayElementAtIndex(0).intValue, Is.EqualTo(99));
            Assert.That(First.array, Is.EqualTo(new[] {4, 8}));
            Assert.That(Second.array, Is.EqualTo(new[] {10, 20, 30, 40}));
            source.ApplyModifiedProperties();
            model.Refresh();
            edits.Add();
            Assert.That(First.array, Is.EqualTo(new[] {99, 8, 0}));
            Assert.That(Second.array, Is.EqualTo(new[] {99, 20, 30, 40, 0}));
        }

        [Test]
        public void NonAdjacentRowsMoveAsAnOrderedBlock()
        {
            First.list = Enumerable.Range(0, 8).ToList();
            var model = Inspect(nameof(Subject.list));
            var edit = new CollectionEdits(model);
            Assert.That(edit.Move(new[] { 6, 1, 4 }, 5), Is.EqualTo(3));
            Assert.That(First.list, Is.EqualTo(new[] { 0, 2, 3, 1, 4, 6, 5, 7 }));
            Assert.Throws<InvalidOperationException>(() => edit.Remove(new[] { 0, 8 }));
            Assert.That(First.list.Count, Is.EqualTo(8));
        }

        [Test]
        public void MultiObjectClipboardFollowsOwnersWhenSelectionOrderChanges()
        {
            var source = Mixed(nameof(Subject.Reflected));
            var copy = new CollectionEdits(source).Copy(new[] { 0, 1 });
            First.Reflected[0] = 100;
            Second.Reflected[0] = 200;

            var destination = Inspect(nameof(Subject.Reflected), Second, First);
            new CollectionEdits(destination).Paste(copy);
            Assert.That(First.Reflected, Is.EqualTo(new[] { 100, 8, 4, 8 }));
            Assert.That(Second.Reflected, Is.EqualTo(new[] { 200, 20, 30, 40, 10, 20 }));

            var other = ScriptableObject.CreateInstance<Subject>();
            try
            {
                var unrelated = Inspect(nameof(Subject.Reflected), other);
                Assert.That(copy.CanPaste(unrelated), Is.False);
                Assert.Throws<InvalidOperationException>(() => new CollectionEdits(unrelated).Paste(copy));
                Assert.That(other.Reflected, Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void CopyPreservesUnityObjectsAndManagedAliasesButDetachesMutableValues()
        {
            var item = new Subject.Link { asset = Second, numbers = new List<int> { 7 } };
            First.links.Add(item);
            First.links.Add(item);
            var copy = new CollectionEdits(Inspect(nameof(Subject.links))).Copy(new[] { 0, 1 });

            var destination = Inspect(nameof(Subject.links), First, Second);
            new CollectionEdits(destination).Paste(copy);
            Assert.That(First.links[2], Is.SameAs(First.links[3]));
            Assert.That(Second.links[0], Is.SameAs(Second.links[1]));
            Assert.That(First.links[2], Is.Not.SameAs(Second.links[0]));
            Assert.That(First.links[2].asset, Is.SameAs(Second));
            Assert.That(Second.links[0].asset, Is.SameAs(Second));
            First.links[2].numbers[0] = 11;
            Assert.That(item.numbers[0], Is.EqualTo(7));
            Assert.That(Second.links[0].numbers[0], Is.EqualTo(7));
        }

        [Test]
        public void ClipboardCopiesCyclesWithoutRecursingIndefinitely()
        {
            var item = new Subject.Link { asset = Second, numbers = new List<int> { 5 } };
            item.next = item;
            var copy = (Subject.Link)new CollectionValues().Copy(item);
            Assert.That(copy, Is.Not.SameAs(item));
            Assert.That(copy.next, Is.SameAs(copy));
            Assert.That(copy.numbers, Is.Not.SameAs(item.numbers));
            Assert.That(copy.asset, Is.SameAs(Second));
        }

        [Test]
        public void EditingAListWithinNestedStructsCommitsAllOwners()
        {
            First.table.Add(new Subject.Item { price = 3, group = new Subject.Group
                { id = 1, numbers = new List<int> { 1, 2 } } });
            Second.table.Add(new Subject.Item { price = 5, group = new Subject.Group
                { id = 2, numbers = new List<int> { 3, 4, 5 } } });
            var table = Inspect(nameof(Subject.table), First, Second);
            var field = table.Node.Element(0).Child(typeof(Subject.Item).GetField(nameof(Subject.Item.group)))
                .Child(typeof(Subject.Group).GetField(nameof(Subject.Group.numbers)));
            new CollectionEdits(new CollectionModel(field)).Remove(new[] { 0 });
            Assert.That(First.table[0].group.numbers, Is.EqualTo(new[] { 2 }));
            Assert.That(Second.table[0].group.numbers, Is.EqualTo(new[] { 4, 5 }));
            Assert.That(First.table[0].price, Is.EqualTo(3));
            Assert.That(Second.table[0].price, Is.EqualTo(5));
        }

        [Test]
        public void AStaticListIsChangedExactlyOnce()
        {
            Subject.Shared = new List<int> { 2 };
            var model = Inspect(nameof(Subject.Shared), First, Second);
            new CollectionEdits(model).Add();
            Assert.That(Subject.Shared, Is.EqualTo(new[] { 2, 0 }));
        }

        [Test]
        public void UndoRestoresBothSerializedArraysAndTheirSizes()
        {
            var model = Mixed(nameof(Subject.array));
            new CollectionEdits(model).Remove(new[] { 0 });
            Assert.That(First.array, Is.EqualTo(new[] { 8 }));
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(First.array, Is.EqualTo(new[] { 4, 8 }));
            Assert.That(Second.array, Is.EqualTo(new[] { 10, 20, 30, 40 }));
        }
    }
}
