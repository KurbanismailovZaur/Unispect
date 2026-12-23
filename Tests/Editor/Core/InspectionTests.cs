using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class InspectionTests
    {
        private InspectionSubject _a;
        private InspectionSubject _b;
        private SerializedObject _source;
        private InspectorSession _session;

        [SetUp]
        public void SetUp()
        {
            _a = ScriptableObject.CreateInstance<InspectionSubject>();
            _b = ScriptableObject.CreateInstance<InspectionSubject>();
            _a.name = "First";
            _b.name = "Second";
            _a.available = true;
            _b.available = false;
            _b.amount = 5;
            _b.Buffer = new[] {9, 8};
            Select(_a);
        }

        [TearDown]
        public void TearDown()
        {
            _session.Dispose();
            _source.Dispose();
            foreach (var target in new[] {_a, _b})
            {
                Undo.ClearUndo(target);
                Object.DestroyImmediate(target);
            }
        }

        private void Select(params Object[] targets)
        {
            _session?.Dispose();
            _source?.Dispose();
            _source = new SerializedObject(targets);
            _session = new InspectorSession(_source);
        }

        private MemberNode Node(string name) =>
            _session.Root(MemberCache.Members(typeof(InspectionSubject)).Single(m => m.Name == name));

        [Test]
        public void InspectingDoesNotInitializeNullPropertiesOrChangeInput()
        {
            var root = UnispectInspector.Create(_source);
            Assert.That(root.Q<VisualElement>("usp:Optional"), Is.Not.Null);
            Assert.That(_a.Optional, Is.Null);
            Assert.That(_a.managed, Is.Null);
            Assert.That(_a.calls, Is.Zero);
            Assert.That(_source.hasModifiedProperties, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ConditionsAndValidationUseEverySelectedObject(bool reversed)
        {
            Select(reversed ? _b : _a, reversed ? _a : _b);
            var amount = Node("amount");
            var state = Conditions.Evaluate(amount);
            Assert.That(state.Visible, Is.True);
            Assert.That(state.Enabled, Is.False);
            Assert.That(state.Reason, Does.Contain("1 of 2"));
            Assert.That(amount.IsMixed, Is.True);
            Assert.That(_session.HasErrors("amount"), Is.True);
            var help = _session.Draw(amount).Query<HelpBox>().ToList();
            Assert.That(help.Count, Is.EqualTo(1));
            StringAssert.Contains("Second", help[0].text);
        }

        [Test]
        public void ToggleGroupRechecksAllOwnersImmediatelyBeforeWriting()
        {
            _b.available = true;
            Select(_a, _b);
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                window.ShowUtility();
                var panel = InspectorGroups.Build(_session, typeof(InspectionSubject), null,
                    new[] {Node("hasDash"), Node("cooldown")}, false);
                window.rootVisualElement.Add(panel);
                var toggle = panel.Q<Toggle>(className: "usp-group-head");
                Assert.That(toggle.enabledInHierarchy, Is.True);
                _b.available = false;
                toggle.value = true;
                Assert.That(_a.hasDash || _b.hasDash || toggle.value, Is.False);
                Assert.That(toggle.enabledSelf, Is.False);
                Assert.That(toggle.tooltip, Does.Contain("1 of 2"));
                _b.available = true;
                _session.Flush();
                Assert.That(toggle.enabledSelf, Is.True);
                toggle.value = true;
                Assert.That(_a.hasDash && _b.hasDash, Is.True);
                Undo.PerformUndo();
                _session.Flush();
                Assert.That(_a.hasDash || _b.hasDash || toggle.value, Is.False);
                _b.showDash = false;
                _session.Flush();
                Assert.That(toggle.enabledSelf, Is.False);
                _a.showDash = false;
                _session.Flush();
                Assert.That(toggle.parent.style.display.value, Is.EqualTo(DisplayStyle.None));
            }
            finally { window.Close(); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ToggleGroupIsLockedWhenAnyOwnerDisallowsEditing(bool reversed)
        {
            Select(reversed ? _b : _a, reversed ? _a : _b);
            var root = InspectorGroups.Build(_session, typeof(InspectionSubject), null,
                new[] {Node("hasDash"), Node("cooldown")}, false);
            Assert.That(root.Q<Toggle>(className: "usp-group-head").enabledSelf, Is.False);
        }

        [Test]
        public void ReadOnlyGroupChecksEveryOwnerBeforeAllowingChildEdits()
        {
            Select(_a, _b);
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                window.ShowUtility();
                var root = InspectorGroups.Build(_session, typeof(InspectionSubject), null,
                    new[] {Node("useLimits"), Node("limit")}, false);
                window.rootVisualElement.Add(root);
                var toggle = root.Q<Toggle>(className: "usp-group-head");
                var field = root.Q<VisualElement>("usp:limit");
                Assert.That(toggle.enabledSelf, Is.False);
                Assert.That(field.enabledInHierarchy, Is.True);
                _b.showDash = false;
                _session.Flush();
                Assert.That(field.enabledInHierarchy, Is.False);
                _b.showDash = true;
                _session.Flush();
                Assert.That(field.enabledInHierarchy, Is.True);
                Assert.That(toggle.enabledSelf, Is.False);
            }
            finally { window.Close(); }
        }

        [Test]
        public void DirectEditChecksConditionsBeforeInvokingCallbacks()
        {
            Select(_a, _b);
            Node("amount").Set(_ => 31, "Blocked change");
            Assert.That(_a.amount, Is.EqualTo(1));
            Assert.That(_b.amount, Is.EqualTo(5));
            Assert.That(_a.calls + _b.calls, Is.Zero);
        }

        [Test]
        public void GroupedEditsRecheckTheToggleAtCommitTime()
        {
            _a.hasDash = _b.hasDash = _b.available = true;
            Select(_a, _b);
            var node = Node("cooldown");
            InspectorGroups.Build(_session, typeof(InspectionSubject), null, new[] {Node("hasDash"), node}, false);
            _b.hasDash = false;
            node.Set(_ => 20, "Blocked change");
            Assert.That(_a.cooldown, Is.EqualTo(3));
            Assert.That(_b.cooldown, Is.EqualTo(3));
            _b.hasDash = true;
            node.Set(_ => 20, "Set cooldown");
            Assert.That(_a.cooldown, Is.EqualTo(20));
            Assert.That(_b.cooldown, Is.EqualTo(20));
        }

        [TestCase("condition")]
        [TestCase("intersection")]
        [TestCase("external change")]
        [TestCase("pending source")]
        [TestCase("pending field")]
        [TestCase("allowed")]
        public void DropdownRechecksTheCurrentSelectionWhenCommitting(string scenario)
        {
            _b.available = true;
            Select(_a, _b);
            var node = Node("chosen");
            List<ChoiceField.Option> Load() => ChoiceField.Options(node, node.Get<DropdownAttribute>());
            var option = Load().Single(o => Equals(o.Value, "blue"));
            var popup = new ChoicePopup(node, Load, 300, true);
            if (scenario == "condition") _b.canChoose = false;
            if (scenario == "intersection") _b.available = false;
            if (scenario == "external change") _b.chosen = "changed";
            if (scenario == "pending source") _source.FindProperty("available").boolValue = false;
            if (scenario == "pending field") _source.FindProperty("chosen").stringValue = "typing";
            if (scenario == "allowed")
            {
                popup.Apply(option);
                Assert.That(_a.chosen, Is.EqualTo("blue"));
                Assert.That(_b.chosen, Is.EqualTo("blue"));
                Undo.PerformUndo();
            }
            else Assert.Throws<InvalidOperationException>(() => popup.Apply(option));
            if (scenario.StartsWith("pending"))
            {
                Assert.That(_source.hasModifiedProperties, Is.True);
                Assert.That(_a.available && _b.available, Is.True);
                if (scenario == "pending field")
                    Assert.That(_source.FindProperty("chosen").stringValue, Is.EqualTo("typing"));
            }
            Assert.That(_a.chosen, Is.EqualTo("all"));
            Assert.That(_b.chosen, Is.EqualTo(scenario == "external change" ? "changed" : "all"));
        }

        [Test]
        public void ReadsPrivateConditionsAndNeverWritesReadOnlyFields()
        {
            Assert.That(Conditions.Evaluate(Node("note")).Enabled, Is.True);
            var id = Node("id");
            id.Set(_ => "bad", "Test");
            Assert.That(_a.id, Is.EqualTo("alpha"));
            Assert.That(Conditions.Evaluate(Node("State")).Enabled, Is.False);
        }

        [Test]
        public void SerializedEditsInvokeCallbackOncePerTargetAndUndoTogether()
        {
            _b.available = true;
            Select(_a, _b);
            var amount = Node("amount");
            amount.Set(i => 10 + i, "Change numbers");
            Assert.That(_a.lastAmount, Is.EqualTo(10));
            Assert.That(_b.lastAmount, Is.EqualTo(11));
            Assert.That(_a.calls, Is.EqualTo(1));
            Assert.That(_b.calls, Is.EqualTo(1));
            Undo.PerformUndo();
            Assert.That(_a.amount, Is.EqualTo(1));
            Assert.That(_b.amount, Is.EqualTo(5));
        }

        [Test]
        public void InitialBindRebindAndUndoDoNotFireValueCallbacks()
        {
            var amount = Node("amount");
            var watch = new PropertyWatch(amount, amount.Property);
            watch.Changed();
            Assert.That(_a.calls, Is.Zero);
            amount.Property.intValue = 15;
            _source.ApplyModifiedProperties();
            watch.Changed();
            watch.Changed();
            Assert.That(_a.calls, Is.EqualTo(1));
            Assert.That(_a.lastAmount, Is.EqualTo(15));
            Undo.PerformUndo();
            watch.Restore();
            int calls = _a.calls;
            watch.Changed();
            Assert.That(_a.calls, Is.EqualTo(calls));
        }

        [Test]
        public void ArrayUpdateKeepsEveryPrefix()
        {
            Select(_a, _b);
            var node = Node("Buffer");
            Assert.That(node.Property, Is.Null);
            node.Set(i => ((int[])node.Read(i)).Append(0).ToArray(), "Append");
            CollectionAssert.AreEqual(new[] {1, 2, 0}, _a.Buffer);
            CollectionAssert.AreEqual(new[] {9, 8, 0}, _b.Buffer);
            Assert.That(_a.Buffer, Is.Not.SameAs(_b.Buffer));
        }

        [Test]
        public void NestedStructAndArrayElementWriteBack()
        {
            var member = typeof(InspectionSubject.Part).GetField("count");
            Node("nested").Child(member).Set(_ => 31, "Count");
            Node("parts").Element(0).Child(member).Set(_ => 42, "Part count");
            Assert.That(_a.nested.count, Is.EqualTo(31));
            Assert.That(_a.parts[0].count, Is.EqualTo(42));
        }

        [Test]
        public void DictionaryChildWritesThroughUnitySerialization()
        {
            var child = Node("records").DictionaryPart(0, false).Child(typeof(InspectionSubject.Part).GetField("count"));
            Assert.That(child.Property.propertyPath, Is.EqualTo("records.Array.data[0].value.count"));
            child.Set(_ => 83, "Map value");
            Assert.That(_a.records["a"].count, Is.EqualTo(83));
            Undo.PerformUndo();
            Assert.That(_a.records["a"].count, Is.EqualTo(9));
        }

        [Test]
        public void ReflectedKeyRetainsComparer()
        {
            var property = Node("Reflected");
            var comparer = _a.Reflected.Comparer;
            property.DictionaryPart(0, true).Set(_ => "Gem", "Key");
            property.DictionaryPart(0, false).Set(_ => 6, "Value");
            Assert.That(_a.Reflected.Comparer, Is.SameAs(comparer));
            Assert.That(_a.Reflected["GEM"], Is.EqualTo(6));
        }

        [Test]
        public void ChoiceListUsesIntersection()
        {
            Select(_a, _b);
            var node = Node("chosen");
            var choices = ChoiceField.Shared(node, i =>
                (i == 0 ? new[] {"all", "blue"} : new[] {"all", "red"}).Select(s => new ChoiceField.Option(s, s)));
            Assert.That(choices.Select(x => x.Text), Is.EqualTo(new[] {"all"}));
        }

        [Test]
        public void SearchIncludesMembersValuesAndGroups()
        {
            _session.Search("text");
            Assert.That(_session.Matches(Node("note")), Is.True);
            Assert.That(_session.Matches(Node("amount")), Is.False);
            _session.Search("advanced");
            Assert.That(_session.Matches(Node("note")), Is.True);
            _session.Search("count");
            Assert.That(_session.Matches(Node("parts")), Is.True);
            _session.Search("");
            Assert.That(_session.Matches(Node("amount")), Is.True);
        }

        [Test]
        public void SearchDoesNotCallButtonsOrChangeData()
        {
            _session.Search("restore");
            var action = Node("Restore");
            _a.amount = 9;
            Assert.That(_session.Matches(action), Is.True);
            _session.Draw(action);
            Assert.That(_a.amount, Is.EqualTo(9));
        }

        [Test]
        public void CallbackCanInvalidateAnotherBranch()
        {
            Assert.That(_session.HasErrors("requiredName"), Is.False);
            Node("revision").Set(_ => 5, "Clear name");
            _session.Flush();
            Assert.That(_session.HasErrors("requiredName"), Is.True);
        }

        [TestCase("span", false)]
        [TestCase("span", true)]
        [TestCase("counts", false)]
        [TestCase("counts", true)]
        public void EditingOneLimitPreservesEachTargetsOtherLimit(string name, bool upper)
        {
            _b.span = new Vector2(3, 90);
            _b.counts = new Vector2Int(4, 80);
            Select(_a, _b);
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                var node = Node(name);
                object first = node.Read(0), second = node.Read(1);
                var view = _session.Draw(node);
                window.ShowUtility();
                window.rootVisualElement.Add(view);
                var edit = view.Q<FloatField>(upper ? "usp-max" : "usp-min");
                var other = view.Q<FloatField>(upper ? "usp-min" : "usp-max");
                Assert.That(edit.showMixedValue && other.showMixedValue, Is.True);
                edit.value = upper ? 42 : 5;
                _session.Flush();
                Assert.That(edit.showMixedValue, Is.False);
                Assert.That(other.showMixedValue, Is.True);
                if (name == "span")
                {
                    Assert.That(_a.span, Is.EqualTo(upper ? new Vector2(1, 42) : new Vector2(5, 10)));
                    Assert.That(_b.span, Is.EqualTo(upper ? new Vector2(3, 42) : new Vector2(5, 90)));
                }
                else
                {
                    Assert.That(_a.counts, Is.EqualTo(upper ? new Vector2Int(2, 42) : new Vector2Int(5, 20)));
                    Assert.That(_b.counts, Is.EqualTo(upper ? new Vector2Int(4, 42) : new Vector2Int(5, 80)));
                }
                Undo.PerformUndo();
                Assert.That(node.Read(0), Is.EqualTo(first));
                Assert.That(node.Read(1), Is.EqualTo(second));
            }
            finally { window.Close(); }
        }

        [Test]
        public void ValueFieldsHandleMixedValuesWithoutWritingOnRefresh()
        {
            int calls = 0;
            var input = (IntegerField)ValueField.Create(typeof(int), "Count", 10, _ => calls++, true);
            Assert.That(input.showMixedValue, Is.True);
            ((Action<object, bool>)input.userData)(3, false);
            Assert.That(input.value, Is.EqualTo(3));
            Assert.That(calls, Is.Zero);
            var window = ScriptableObject.CreateInstance<InspectionTestWindow>();
            try
            {
                window.ShowUtility();
                window.rootVisualElement.Add(input);
                Assert.That(input.panel, Is.Not.Null);
                input.value = 6;
                Assert.That(calls, Is.EqualTo(1));
            }
            finally { window.Close(); }
        }

        [Test]
        public void ReflectedAccessorHandlesPrivateStaticMethodsAndMissingMembers()
        {
            Assert.That(MemberCache.TryRead(_a, "$Allowed", out var value, out _), Is.True);
            Assert.That(value, Is.EqualTo(true));
            Assert.That(MemberCache.TryRead(_a, "Missing", out _, out var error), Is.False);
            Assert.That(error, Does.Contain("Missing"));
        }

        [Test]
        public void NativePropertyFieldHasUnityBindingPath()
        {
            var field = _session.Draw(Node("amount")).Q<PropertyField>();
            Assert.That(field.bindingPath, Is.EqualTo("amount"));
        }
    }
}
