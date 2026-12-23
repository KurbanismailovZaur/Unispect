using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Fire = Unispect.Tests.ActionTestAsset.Fire;
using Frost = Unispect.Tests.ActionTestAsset.Frost;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class ReferenceTests
    {
        [Serializable] private class BaseItem { public int value = 2; }
        [Serializable] private class DerivedItem : BaseItem { public int extra = 8; }
        [Serializable] private class ManagedItems
        {
            [SerializeReference] public System.Collections.Generic.List<BaseItem> items = new();
        }
        [Serializable] private class InlineItems
        {
            public System.Collections.Generic.List<BaseItem> items = new();
        }

        [Test]
        public void TransferFlagsInlineReplacementOfPolymorphicRowsAsLoss()
        {
            var old = new ManagedItems();
            var item = new DerivedItem();
            old.items.AddRange(new BaseItem[] {item, null, item});
            var plan = new ReferenceTransfer(old, typeof(InlineItems), true, true);
            CollectionAssert.Contains(plan.Lost, "items");
            Assert.That(plan.Kept, Is.Empty);
            Assert.That(((InlineItems)plan.Create()).items, Is.Empty);
        }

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

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator SwitchingInAnAttachedPanelBindsTheNewFields()
        {
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                window.ShowUtility();
                var view = ReferenceView.Create(Ability);
                window.rootVisualElement.Add(view);
                view.Bind(_serialized);
                yield return null;
                new ReferenceChange(Ability, typeof(Frost), true).Apply();
                _session.Flush();
                yield return null;
                var power = view.Q<VisualElement>("usp-native:ability.power");
                Assert.That(power, Is.Not.Null);
                Assert.That(power.Q<IntegerField>(), Is.Not.Null);
                Assert.That(view.Q<VisualElement>("usp-native:ability.damage"), Is.Null);
            }
            finally { window.Close(); }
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
        public void PendingReferenceChangeRechecksTheSecondOwner()
        {
            var oldA = _first.ability;
            var oldB = _second.ability;
            var pending = new ReferenceChange(Ability, typeof(Frost), true);
            _second.canSwap = false;
            Assert.Throws<InvalidOperationException>(pending.Apply);
            Assert.That(_first.ability, Is.SameAs(oldA));
            Assert.That(_second.ability, Is.SameAs(oldB));
        }

        [Test]
        public void PendingReferenceChangePreservesUncommittedConditions()
        {
            var pending = new ReferenceChange(Ability, typeof(Frost), true);
            _serialized.FindProperty(nameof(ActionTestAsset.canSwap)).boolValue = false;
            Assert.Throws<InvalidOperationException>(pending.Apply);
            Assert.That(_serialized.hasModifiedProperties, Is.True);
            Assert.That(_first.canSwap && _second.canSwap, Is.True);
            Assert.That(_first.ability, Is.TypeOf<Fire>());
            Assert.That(_second.ability, Is.TypeOf<Fire>());
        }

        [Test]
        public void PendingReferenceChangeCannotWriteInsideAHiddenList()
        {
            var list = _session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.list)));
            var pending = new ReferenceChange(list.Element(0), typeof(Frost), true);
            _first.canSwap = false;
            Assert.Throws<InvalidOperationException>(pending.Apply);
            Assert.That(_first.list[0], Is.Null);
            Assert.That(_second.list[0], Is.Null);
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
