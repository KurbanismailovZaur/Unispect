using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Fire = Unispect.Tests.ActionTestAsset.Fire;
using Frost = Unispect.Tests.ActionTestAsset.Frost;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class ReferenceTests
    {
        private ActionTestAsset _first;
        private ActionTestAsset _second;
        private SerializedObject _serialized;
        private InspectorSession _session;

        private MemberNode Ability => _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.ability)));

        [SetUp]
        public void SetUp()
        {
            _first = ScriptableObject.CreateInstance<ActionTestAsset>();
            _second = ScriptableObject.CreateInstance<ActionTestAsset>();
            _first.ability = new Fire { damage = 4, obsolete = "first", icon = _second, Radius = 7 };
            _second.ability = new Fire { damage = 12, obsolete = "second", Radius = 15 };
            _first.name = "First";
            _second.name = "Second";
            _first.list.Add(null);
            _second.list.Add(null);
            _serialized = new SerializedObject(new Object[] { _first, _second });
            _session = new InspectorSession(_serialized);
        }

        [TearDown]
        public void TearDown()
        {
            _session.Dispose();
            _serialized.Dispose();
            Undo.ClearUndo(_first);
            Undo.ClearUndo(_second);
            Object.DestroyImmediate(_first);
            Object.DestroyImmediate(_second);
        }

        [Test]
        public void SearchIncludesCustomNameCategoryNamespaceAndActualType()
        {
            var choice = new TypeChoice(typeof(Frost));
            Assert.That(choice.Name, Is.EqualTo("Cold snap"));
            Assert.That(choice.Category, Is.EqualTo("Elements/Storm"));
            Assert.That(choice.Matches(new[] { "ELements", "storm", "snap", "Frost", "Tests" }), Is.True);
            Assert.That(choice.Matches(new[] { "Cold", "Fire" }), Is.False);
            Assert.That(new TypeChoice(null).Matches(new[] { "Null" }), Is.True);
        }

        [Test]
        public void FilterIntersectsOwnersAndWorksOnListElements()
        {
            var types = ReferenceTypes.Available(Ability).Select(choice => choice.Type).ToArray();
            Assert.That(types, Is.EquivalentTo(new[] { typeof(Fire), typeof(Frost) }));
            _second.restrict = true;
            var restricted = ReferenceTypes.Available(Ability);
            Assert.That(restricted.Select(choice => choice.Type), Is.EqualTo(new[] { typeof(Frost) }));
            var list = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.list)));
            Assert.That(ReferenceTypes.Available(list.Element(0)).Single().Type, Is.EqualTo(typeof(Frost)));
        }

        [Test]
        public void RechecksFilterBeforeAssignment()
        {
            _first.ability = _second.ability = null;
            var pending = new ReferenceChange(Ability, typeof(Fire), true);
            _second.restrict = true;
            Assert.Throws<InvalidOperationException>(pending.Apply);
            Assert.That(_first.ability, Is.Null);
            Assert.That(_second.ability, Is.Null);
        }

        [Test]
        public void ReplacingAReferenceWhileThePickerIsOpenRejectsTheOldSelection()
        {
            var pending = new ReferenceChange(Ability, typeof(Frost), true);
            var replacement = new Fire { damage = 88 };
            _second.ability = replacement;
            Assert.Throws<InvalidOperationException>(pending.Apply);
            Assert.That(_second.ability, Is.SameAs(replacement));
            Assert.That(_first.ability, Is.TypeOf<Fire>());
        }

        [Test]
        public void TransfersRenamedAndPrivateFieldsWithoutCloningUnityObjects()
        {
            var pending = new ReferenceChange(Ability, typeof(Frost), true);
            Assert.That(pending.Lost, Has.Count.EqualTo(2));
            Assert.That(pending.Lost.All(name => name.EndsWith("obsolete")), Is.True);
            Assert.That(pending.Kept.Any(name => name.Contains("damage → power")), Is.True);
            pending.Apply();
            var first = (Frost)_first.ability;
            var second = (Frost)_second.ability;
            Assert.That(first, Is.Not.SameAs(second));
            Assert.That(first.power, Is.EqualTo(4));
            Assert.That(second.power, Is.EqualTo(12));
            Assert.That(first.Radius, Is.EqualTo(7));
            Assert.That(second.Radius, Is.EqualTo(15));
            Assert.That(first.obsolete, Is.EqualTo(11));
            Assert.That(first.icon, Is.SameAs(_second));
            Undo.PerformUndo();
            Assert.That(_first.ability, Is.TypeOf<Fire>());
            Assert.That(((Fire)_second.ability).damage, Is.EqualTo(12));
        }

        [Test]
        public void SameTypeDoesNotResetValuesEvenWhenOtherTargetsNeedChanging()
        {
            var current = _first.ability;
            var same = new ReferenceChange(Ability, typeof(Fire), false);
            Assert.That(same.Unchanged, Is.True);
            same.Apply();
            Assert.That(_first.ability, Is.SameAs(current));
            _second.ability = new Frost();
            new ReferenceChange(Ability, typeof(Fire), false).Apply();
            Assert.That(_first.ability, Is.SameAs(current));
            Assert.That(((Fire)_first.ability).damage, Is.EqualTo(4));
            Assert.That(((Fire)_second.ability).damage, Is.Zero);
        }

        [Test]
        public void ClearingIsExplicitAndCanBeUndone()
        {
            var clear = new ReferenceChange(Ability, null, false);
            Assert.That(clear.Lost, Is.Not.Empty);
            clear.Apply();
            Assert.That(_first.ability, Is.Null);
            Assert.That(_second.ability, Is.Null);
            Undo.PerformUndo();
            Assert.That(_first.ability, Is.TypeOf<Fire>());
        }

        [Test]
        public void ReflectedMembersSupportNonSerializableClasses()
        {
            var extra = _session.Root(typeof(ActionTestAsset).GetProperty(nameof(ActionTestAsset.Extra)));
            _first.Extra = new ActionTestAsset.Reflected { Score = 49 };
            _second.Extra = new ActionTestAsset.Reflected { Score = 13 };
            new ReferenceChange(extra, typeof(ActionTestAsset.ReflectedCopy), true).Apply();
            Assert.That(((ActionTestAsset.ReflectedCopy)_first.Extra).Score, Is.EqualTo(49));
            Assert.That(((ActionTestAsset.ReflectedCopy)_second.Extra).Score, Is.EqualTo(13));
        }

        [Test]
        public void NoUserConstructorRunsDuringPreview()
        {
            var extra = _session.Root(typeof(ActionTestAsset).GetProperty(nameof(ActionTestAsset.Extra)));
            var pending = new ReferenceChange(extra, typeof(ActionTestAsset.BadConstructor), true);
            Assert.Throws<TargetInvocationException>(pending.Apply);
            Assert.That(_first.Extra, Is.Null);
            Assert.That(_second.Extra, Is.Null);
        }

        [Test]
        public void SelfReferenceFollowsReplacement()
        {
            var original = new Fire();
            original.next = original;
            var result = (Frost)new ReferenceTransfer(original, typeof(Frost), true, true).Create();
            Assert.That(result.next, Is.SameAs(result));
        }

        [Test]
        public void PickerCanBeHiddenAndDefaultPopupUsesToolkit()
        {
            var hidden = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.hidden)));
            Assert.That(ReferenceView.Create(hidden).Q<Button>("usp-reference-type"), Is.Null);
            Assert.That(ReferenceView.Create(Ability).Q<Button>("usp-reference-type"), Is.Not.Null);
            var view = new TypePicker(Ability).CreateGUI();
            Assert.That(view.Q<ListView>("usp-type-options").itemsSource.Count, Is.EqualTo(3));
            Assert.That(view.Q<Toggle>("usp-keep").value, Is.True);
            Assert.That(view.Q<Button>("usp-apply-type"), Is.Not.Null);
        }
    }
}
