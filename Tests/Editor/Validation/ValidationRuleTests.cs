using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class PositiveAttribute : ValidationAttribute { }

    internal sealed class PositiveValidator : AttributeValidator<PositiveAttribute>
    {
        public override ValidationResult Validate(ValidationContext context, PositiveAttribute attribute) =>
            (int)context.Value > 0 ? ValidationResult.Valid : ValidationResult.Error($"Fix {context.Path}");
    }

    internal sealed class CompatibilityValidator : ObjectValidator<ValidationProbe>
    {
        public override ValidationResult Validate(ValidationProbe target) => target.incompatible ?
            ValidationResult.Info("Incompatible combination") : ValidationResult.Valid;
    }

    internal sealed class ValidationRuleTests
    {
        private sealed class Invalid : ScriptableObject
        {
            [Required] public int count = 0;
            [Required(FixAction = "Unknown")] public string fixedName = "set";
            [ShowIf("Unknown")] public int shown = 0;
            [EnableIf("Unknown")] public int enabledValue = 0;
            [HideIf("Unknown")] public int hidden = 0;
            [DisableIf("Unknown")] public int disabledValue = 0;
            [OnValueChanged(nameof(Wrong))] public int invalidCallback = 0;
            [ValidateInput(nameof(Wrong))] public int invalidRule = 0;
            [ValidateInput(nameof(Throw))] public int bad = 0;
            [ValidateInput(nameof(Message))] public int byMessage = 0;
            [MinCount(3), MaxCount(1)] public int[] bounds = Array.Empty<int>();
            [Unique] public string scalar = "text";
            [NotEmpty] public int number = 0;
            [PathExists] public int notPath = 0;
            [RequiredGet] public string notComponent = "";
            [AssetsOnly, SceneObjectsOnly] public Object conflicting = null;
            [Dropdown("MissingValues")] public int choice = 0;
            [Slider(5, 0)] public int range = 0;
            [InlineButton("MissingAction")] public int missingButton = 0;
            [Button] private void Unsupported(TimeSpan duration) { }
            [TableList("MissingColumn")] public List<ValidationProbe.Link> rows = new();

            private void Wrong(string value) { }
            private bool Throw() => throw new InvalidOperationException("Bad callback");
            private static string Message() => "Specific reason";
        }

        private sealed class SourceTypes : ScriptableObject
        {
            public int mode = 1;
            [ShowIf(nameof(mode))] public int booleanMismatch = 0;
            [ShowIf(nameof(mode), null)] public int nullMismatch = 0;
            [ShowIf(nameof(mode), 1)] public int validInt = 0;
            [HideIf(nameof(Maybe), null)] public int nullable = 0;
            [EnableIf(nameof(Maybe))] public int nullableBool = 0;
            [InfoBox("Note", VisibleIf = nameof(mode))] public string hint = "";
            [Dropdown(nameof(Text))] public string badText = "";
            [Dropdown(nameof(Ids))] public string badItem = "";
            [Dropdown(nameof(Labels))] public string badLabel = "";
            [Dropdown(nameof(Ids))] public List<int> validList = new();
            [Dropdown(nameof(Labels))] public int validLabel = 0;
            private bool? Maybe => null;
            private string Text => "not a list";
            private static int[] Ids() => throw new InvalidOperationException("Do not enumerate.");
            private DropdownList<int> Labels => throw new InvalidOperationException("Do not load.");
        }

        private interface IAbility { }

        private sealed class AbilitySource : ScriptableObject, IAbility
        {
            [Dropdown(nameof(Abilities))] public ScriptableObject selected = null;
            private IEnumerable<IAbility> Abilities => new IAbility[] {this};
        }

        private sealed class LimitSources : ScriptableObject
        {
            public Vector3 point = Vector3.one;
            public int index = 2;
            [Slider(nameof(point), nameof(index))] public float speed = 0;
            [Slider(nameof(index), nameof(point))] public int distance = 0;
            [Slider(float.NaN, 1)] public float invalid = 0;
            [MinMaxSlider(0, float.PositiveInfinity)] public Vector2 span = Vector2.zero;
            [AnimatorParameter(nameof(index))] public string parameter = "";
            [Slider(nameof(index), nameof(Max))] public float valid = 0;
            [Slider(nameof(Min), nameof(index))] public float comparable = 0;
            private IComparable Min => 0;
            private double Max => throw new InvalidOperationException("Do not read limits during validation.");
        }

        private sealed class Host
        {
            [RequiredGet(IncludeSelf = false, InChildren = true, IncludeInactive = true)]
            public Transform[] children = null;
            [RequiredGet(InParents = true)]
            public List<Transform> parents = null;
            [RequiredGet]
            public Transform first = null;
            [AssetsOnly] public Object asset = null;
            [SceneObjectsOnly] public Object scene = null;
        }

        private ValidationProbe _probe;

        private static ValidationResult[] Evaluate(Host owner, string field, Transform target)
        {
            var results = new List<ValidationResult>();
            var member = typeof(Host).GetField(field);
            var context = new ValidationContext(target, owner, member, member.GetValue(owner), field);
            new FieldValidation(context, CancellationToken.None, (_, _, result, _) => results.Add(result))
                .Run(Attribute.GetCustomAttributes(member), null);
            return results.ToArray();
        }

        [SetUp]
        public void SetUp() => _probe = ScriptableObject.CreateInstance<ValidationProbe>();

        [TearDown]
        public void TearDown()
        {
            Undo.ClearUndo(_probe);
            Object.DestroyImmediate(_probe);
        }

        [Test]
        public void CollectionsUseUnityPathsAndDoNotRevisitCyclicParents()
        {
            _probe.rows.Add(default);
            _probe.cells.Add("key", default);
            _probe.link = new ValidationProbe.Link();
            _probe.link.next = _probe.link;
            _probe.ids = new List<string> { "a", "b", "a", "c" };
            _probe.title = "  ";
            _probe.path = "Assets/__not_a_real_unispect_path__";

            var issues = ValidationBridge.Check(_probe);
            CollectionAssert.AreEquivalent(new[]
            {
                "rows.Array.data[0].key", "cells.Array.data[0].value.key", "link.label",
                "ids.Array.data[2]", "ids", "title", "path"
            }, issues.Select(ValidationBridge.PathOf));
            Assert.That(issues.All(ValidationBridge.IsError), Is.True);
        }

        [Test]
        public void PartialCheckKeepsOtherFailuresAndRechecksDependencies()
        {
            _probe.used = 2;
            _probe.key = "";
            _probe.ids.Clear();
            var before = ValidationBridge.Check(_probe);
            ValidationIssue cached = before.Single(i => i.Path == "ids");
            Assert.That(before.Count, Is.EqualTo(3));

            _probe.limit = 3;
            var after = ValidationBridge.Check(_probe, "limit");
            Assert.That(after.Single(i => i.Path == "ids"), Is.SameAs(cached));
            CollectionAssert.AreEquivalent(new[] { "key", "ids" }, after.Select(i => i.Path));
            _probe.key = "now set";
            Assert.That(ValidationBridge.Check(_probe, "key").Single(), Is.SameAs(cached));

            UnispectValidator.Reset();
            Assert.That(ValidationBridge.Check(_probe, "key").Single(), Is.Not.SameAs(cached));
        }

        [Test]
        public void ExtensionRulesAreDiscoveredWithoutRegistration()
        {
            _probe.speed = 0;
            _probe.incompatible = true;
            var issues = UnispectValidator.Check(_probe);
            Assert.That(issues.Single(i => i.Path == "speed").Message, Is.EqualTo("Fix speed"));
            Assert.That(issues.Single(i => i.Path == "").Severity, Is.EqualTo(ValidationSeverity.Info));
        }

        [Test]
        public void BadConfigurationAndExceptionsDoNotStopOtherRules()
        {
            Invalid target = ScriptableObject.CreateInstance<Invalid>();
            try
            {
                var issues = UnispectValidator.Check(target);
                string[] expected =
                {
                    "count", "fixedName", "shown", "hidden", "enabledValue", "disabledValue",
                    "invalidCallback", "invalidRule", "bounds", "scalar", "number", "notPath",
                    "notComponent", "conflicting", "choice", "range", "missingButton", "Unsupported", "rows"
                };
                CollectionAssert.IsSubsetOf(expected, issues.Where(i => i.Rule == "Configuration")
                    .Select(i => i.Path).ToArray());
                Assert.That(issues.Single(i => i.Rule == "Exception").Message, Does.Contain("Bad callback"));
                Assert.That(issues.Single(i => i.Path == "byMessage").Message, Is.EqualTo("Specific reason"));
            }
            finally
            {
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void IncompatibleSourcesAreReportedWithoutRunningOptionGetters()
        {
            var target = ScriptableObject.CreateInstance<SourceTypes>();
            try
            {
                var issues = UnispectValidator.Check(target);
                CollectionAssert.AreEquivalent(
                    new[] {"booleanMismatch", "nullMismatch", "hint", "badText", "badItem", "badLabel"},
                    issues.Select(i => i.Path));
                Assert.That(issues.All(i => i.Rule == "Configuration"), Is.True);
                using var source = new SerializedObject(target);
                using var session = new InspectorSession(source);
                var node = session.Root(typeof(SourceTypes).GetField(nameof(SourceTypes.booleanMismatch)));
                var state = Conditions.Evaluate(node);
                Assert.That(state.Visible, Is.True);
                Assert.That(state.Enabled, Is.False);
                Assert.That(state.Reason, Does.Contain("Int32"));
            }
            finally { Object.DestroyImmediate(target); }
        }

        [Test]
        public void InterfaceChoicesCanAlsoBeAssignableUnityObjects()
        {
            var target = ScriptableObject.CreateInstance<AbilitySource>();
            try
            {
                target.selected = target;
                Assert.That(UnispectValidator.Check(target), Is.Empty);
                using var source = new SerializedObject(target);
                using var session = new InspectorSession(source);
                var node = session.Root(typeof(AbilitySource).GetField(nameof(AbilitySource.selected)));
                Assert.That(ChoiceField.TryCreate(node, "Choice", out _), Is.True);
            }
            finally { Object.DestroyImmediate(target); }
        }

        [Test]
        public void InvalidSliderAndAnimatorSourcesAreConfigurationIssues()
        {
            var target = ScriptableObject.CreateInstance<LimitSources>();
            try
            {
                var issues = UnispectValidator.Check(target);
                CollectionAssert.AreEquivalent(new[] {"speed", "distance", "invalid", "span", "parameter"},
                    issues.Select(i => i.Path));
                Assert.That(issues.All(i => i.Rule == "Configuration"), Is.True);
                using var source = new SerializedObject(target);
                using var session = new InspectorSession(source);
                var node = session.Root(typeof(LimitSources).GetField(nameof(LimitSources.comparable)));
                Assert.That(SpecialField.TryCreate(node, "Value", out _), Is.True);
            }
            finally { Object.DestroyImmediate(target); }
        }

        [Test]
        public void RequiredGetCollectsActiveAndInactiveComponentsWithoutDuplicates()
        {
            using var scene = new ValidationTestScene();
            var root = scene.Create("Root");
            var child = scene.Create("Child");
            child.transform.SetParent(root.transform);
            child.SetActive(false);
            try
            {
                var owner = new Host();
                Evaluate(owner, "children", root.transform).Single().FixAction();
                Evaluate(owner, "parents", child.transform).Single().FixAction();
                Evaluate(owner, "first", child.transform).Single().FixAction();
                CollectionAssert.AreEqual(new[] { child.transform }, owner.children);
                CollectionAssert.AreEqual(new[] { child.transform, root.transform }, owner.parents);
                Assert.That(owner.first, Is.SameAs(child.transform));
                Assert.That(Evaluate(owner, "children", root.transform), Is.Empty);

                owner.asset = root;
                owner.scene = _probe;
                Assert.That(Evaluate(owner, "asset", root.transform).Length, Is.EqualTo(1));
                Assert.That(Evaluate(owner, "scene", root.transform).Length, Is.EqualTo(1));
                owner.scene = child;
                Assert.That(Evaluate(owner, "scene", root.transform), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void FixesRevalidateAndRejectStaleValues()
        {
            _probe.amount = -1;
            var issue = UnispectValidator.Check(_probe).Single();
            Assert.That(ValidationBridge.CanFix(issue), Is.True);
            Assert.That(issue.Severity, Is.EqualTo(ValidationSeverity.Warning));
            _probe.amount = -2;
            Assert.That(UnispectValidator.TryFix(issue, out string error), Is.False);
            Assert.That(error, Does.Contain("changed"));
            Assert.That(_probe.amount, Is.EqualTo(-2));
            Assert.That(UnispectValidator.TryFix(UnispectValidator.Check(_probe).Single(), out error), Is.True, error);
            Assert.That(_probe.amount, Is.Zero);
            Assert.That(UnispectValidator.Check(_probe), Is.Empty);
            Undo.PerformUndo();
            Assert.That(_probe.amount, Is.EqualTo(-2));
        }

        [TestCase(-1)]
        [TestCase(-2)]
        public void FailingOrIneffectiveFixRollsBackItsChanges(int original)
        {
            _probe.retry = original;
            var issue = UnispectValidator.Check(_probe).Single();
            Assert.That(UnispectValidator.TryFix(issue, out string error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.That(_probe.retry, Is.EqualTo(original));
        }

        [Test]
        public void BatchFixesBothFieldsInTheSameHiddenRowAndStillRejectsReordering()
        {
            _probe.Hidden.Add(new ValidationProbe.Pair { index = 1 });
            _probe.Hidden.Add(new ValidationProbe.Pair { index = 2 });
            var original = UnispectValidator.Check(_probe);
            Assert.That(original.Count, Is.EqualTo(4));
            _probe.Hidden.Reverse();
            Assert.That(ValidationFixes.Apply(original, out _), Is.Zero);
            var current = UnispectValidator.Check(_probe);
            Assert.That(ValidationFixes.Apply(current, out string message), Is.EqualTo(4), message);
            Assert.That(_probe.Hidden.All(row => row.first == "A" && row.second == "B"), Is.True);
            Undo.PerformUndo();
            Assert.That(UnispectValidator.Check(_probe).Count, Is.EqualTo(4));
        }

        [Test]
        public void BatchFixWritesBoxedStructsAndSupportsSingleUndo()
        {
            _probe.key = "";
            _probe.derived = "";
            _probe.rows.Add(default);
            _probe.cells.Add("key", default);
            var issues = UnispectValidator.Check(_probe);
            int applied = ValidationFixes.Apply(issues, out string message);
            Assert.That(applied, Is.EqualTo(4), message);
            Assert.That(_probe.key, Is.EqualTo("default"));
            Assert.That(_probe.derived, Is.EqualTo("generated"));
            Assert.That(_probe.rows[0].key, Is.EqualTo("filled"));
            Assert.That(_probe.cells["key"].key, Is.EqualTo("filled"));
            Assert.That(UnispectValidator.Check(_probe), Is.Empty);
            Undo.PerformUndo();
            Assert.That(UnispectValidator.Check(_probe).Count, Is.EqualTo(4));
        }
    }
}
