using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class MarkerValidator : ObjectValidator<GameObject>
    {
        internal const string Marker = "__UnispectValidationMarker_72CB1A__";

        public override ValidationResult Validate(GameObject target) =>
            target.name == Marker ? ValidationResult.Error("Test marker") : ValidationResult.Valid;
    }

    internal sealed class ValidationTestScene : IDisposable
    {
        private readonly Scene _active = SceneManager.GetActiveScene();
        internal Scene Scene { get; }

        internal ValidationTestScene()
        {
            Scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(Scene);
        }

        public void Dispose()
        {
            if (_active.IsValid() && _active.isLoaded)
                SceneManager.SetActiveScene(_active);
            if (Scene.IsValid() && Scene.isLoaded)
                EditorSceneManager.CloseScene(Scene, true);
        }
    }

    internal sealed class ValidationScanTests
    {
        private string _folder;

        private static string[] OpenScenes() => EditorSceneManager.GetSceneManagerSetup()
            .Select(s => $"{s.path}|{s.isActive}|{s.isLoaded}").ToArray();

        [SetUp]
        public void SetUp()
        {
            string guid = AssetDatabase.CreateFolder("Assets", "UnispectValidation_" + Guid.NewGuid().ToString("N"));
            _folder = AssetDatabase.GUIDToAssetPath(guid);
            Assert.That(_folder, Does.StartWith("Assets/UnispectValidation_"));
        }

        [TearDown]
        public void TearDown()
        {
            if (_folder?.StartsWith("Assets/UnispectValidation_", StringComparison.Ordinal) == true)
                AssetDatabase.DeleteAsset(_folder);
        }

        [Test]
        public void ReportsSubAssetsScopesAndGlobalIdWithoutApplyingFixes()
        {
            string path = _folder + "/Settings.asset";
            var main = ScriptableObject.CreateInstance<ValidationProbe>();
            main.key = "";
            main.name = "Settings";
            AssetDatabase.CreateAsset(main, path);
            var child = ScriptableObject.CreateInstance<ValidationProbe>();
            child.amount = -1;
            child.name = "Child";
            AssetDatabase.AddObjectToAsset(child, main);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssetIfDirty(main);
            string id = GlobalObjectId.GetGlobalObjectIdSlow(child).ToString();

            var options = new ValidationOptions { Root = _folder };
            ValidationReport report = UnispectValidator.Scan(options);
            Assert.That(report.Status, Is.EqualTo(ValidationStatus.Invalid), report.ToJson());
            Assert.That(report.Objects, Is.EqualTo(2));
            Assert.That(report.Errors, Is.EqualTo(1));
            Assert.That(report.Warnings, Is.EqualTo(1));
            Assert.That(report.Issues.All(i => i.AssetPath == path), Is.True);
            Assert.That(report.ToJson(false), Does.Contain("\"status\":\"Invalid\""));
            Assert.That(report.ToJson(), Does.Contain(id));

            options.GlobalId = id;
            report = UnispectValidator.Scan(options);
            Assert.That(report.Status, Is.EqualTo(ValidationStatus.Passed), report.ToJson());
            Assert.That(report.Issues.Single().ObjectPath, Is.EqualTo("Child"));
            options.FailOnWarnings = true;
            Assert.That(UnispectValidator.Scan(options).Status, Is.EqualTo(ValidationStatus.Invalid));
            options.GlobalId = null;
            options.Exclusions = new[] { path };
            Assert.That(UnispectValidator.Scan(options).Issues, Is.Empty);
            Assert.That(main.key, Is.Empty);
            Assert.That(child.amount, Is.EqualTo(-1));
        }

        [Test]
        public void ChangedFilesReplaceStaleResultsWithoutTouchingOtherFiles()
        {
            var a = ScriptableObject.CreateInstance<ValidationProbe>();
            var b = ScriptableObject.CreateInstance<ValidationProbe>();
            a.key = b.key = "";
            string first = _folder + "/First.asset";
            string second = _folder + "/Second.asset";
            AssetDatabase.CreateAsset(a, first);
            AssetDatabase.CreateAsset(b, second);
            var options = new ValidationOptions { Root = _folder };
            ValidationReport before = UnispectValidator.Scan(options);
            Assert.That(before.Errors, Is.EqualTo(2), before.ToJson());

            a.key = "restored";
            EditorUtility.SetDirty(a);
            options.Scope = ValidationScope.Changed;
            options.Paths = new[] { first };
            ValidationReport partial = UnispectValidator.Scan(options);
            Assert.That(partial.Objects, Is.EqualTo(1), partial.ToJson());
            ValidationReport after = before.Replace(partial, options.Paths);
            Assert.That(after.Issues.Single().AssetPath, Is.EqualTo(second));
            Assert.That(after.Objects, Is.EqualTo(2));

            Assert.That(AssetDatabase.DeleteAsset(second), Is.True);
            options.Paths = new[] { second };
            ValidationReport removed = after.Replace(UnispectValidator.Scan(options), options.Paths);
            Assert.That(removed.Issues, Is.Empty, removed.ToJson());
            Assert.That(removed.Objects, Is.EqualTo(1));
        }

        [Test]
        public void ProjectScanIncludesInactivePrefabChildrenAndDoesNotReplaceOpenScenes()
        {
            using (var scene = new ValidationTestScene())
            {
                var root = new GameObject("Root");
                var child = new GameObject(MarkerValidator.Marker);
                child.transform.SetParent(root.transform);
                child.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(root, _folder + "/Marker.prefab");
                Assert.That(EditorSceneManager.SaveScene(scene.Scene, _folder + "/Marker.unity"), Is.True);
            }
            using var unsaved = new ValidationTestScene();
            var unsavedObject = new GameObject("Keep me");
            EditorSceneManager.MarkSceneDirty(unsaved.Scene);
            var setup = OpenScenes();
            int previewCount = EditorSceneManager.previewSceneCount;
            Object[] selection = Selection.objects;
            var options = new ValidationOptions { Root = _folder };
            ValidationReport report = UnispectValidator.Scan(options);
            Assert.That(report.Errors, Is.EqualTo(2), report.ToJson());
            Assert.That(report.Issues.All(i => i.Message == "Test marker"), Is.True);
            options.Scope = ValidationScope.Prefabs;
            Assert.That(UnispectValidator.Scan(options).Issues.Single().AssetPath, Does.EndWith(".prefab"));
            options.Scope = ValidationScope.Scenes;
            Assert.That(UnispectValidator.Scan(options).Issues.Single().AssetPath, Does.EndWith(".unity"));
            Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previewCount));
            CollectionAssert.AreEqual(setup, OpenScenes());
            CollectionAssert.AreEqual(selection, Selection.objects);
            Assert.That(unsaved.Scene.isDirty, Is.True);
            Assert.That(unsavedObject, Is.Not.Null);
        }

        [Test]
        public void CancellingBetweenObjectsClosesOnlyThePreviewScene()
        {
            using (var scene = new ValidationTestScene())
            {
                _ = new GameObject("First");
                _ = new GameObject("Second");
                Assert.That(EditorSceneManager.SaveScene(scene.Scene, _folder + "/Temporary.unity"), Is.True);
            }
            string[] setup = OpenScenes();
            int previews = EditorSceneManager.previewSceneCount;
            using var cancellation = new CancellationTokenSource();
            using var scan = new ValidationScan(new ValidationOptions { Root = _folder }, cancellation.Token);
            Assert.That(scan.Step(0), Is.False);
            Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previews + 1));
            cancellation.Cancel();
            Assert.That(scan.Step(0), Is.True);
            Assert.That(scan.Report.Status, Is.EqualTo(ValidationStatus.Cancelled));
            Assert.That(EditorSceneManager.previewSceneCount, Is.EqualTo(previews));
            CollectionAssert.AreEqual(setup, OpenScenes());
        }

        [Test]
        public void WindowRefreshesSearchAndClearsResolvedIssues()
        {
            var asset = ScriptableObject.CreateInstance<ValidationProbe>();
            asset.key = "";
            asset.amount = -1;
            string path = _folder + "/Settings.asset";
            AssetDatabase.CreateAsset(asset, path);
            var window = ScriptableObject.CreateInstance<ValidatorWindow>();
            try
            {
                window.CreateGUI();
                var root = window.rootVisualElement;
                root.Q<EnumField>().value = ValidationScope.Project;
                root.Query<TextField>().ToList().Single(field => field.label == "Root").value = _folder;
                window.StartScan();
                for (int i = 0; i < 4; i++)
                    window.Tick();

                ListView list = root.Q<ListView>();
                Assert.That(list.itemsSource.Count, Is.EqualTo(2));
                var search = root.Q<ToolbarSearchField>();
                search.value = "negative";
                Assert.That(list.itemsSource.Count, Is.EqualTo(1));
                search.value = "";
                Assert.That(list.itemsSource.Count, Is.EqualTo(2));

                asset.key = "set";
                asset.amount = 0;
                EditorUtility.SetDirty(asset);
                window.StartScan(new[] { path });
                for (int i = 0; i < 4; i++)
                    window.Tick();
                Assert.That(list.itemsSource.Count, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void FailedCancelledAndEmptyAreDifferentOutcomes()
        {
            Assert.That(UnispectValidator.Scan(new ValidationOptions { Root = _folder }).Status,
                Is.EqualTo(ValidationStatus.Passed));
            Assert.That(UnispectValidator.Scan(new ValidationOptions { Root = _folder + "/Missing.asset" }).Status,
                Is.EqualTo(ValidationStatus.Failed));
            Assert.That(UnispectValidator.Scan(new ValidationOptions { GlobalId = "bad-id" }).Status,
                Is.EqualTo(ValidationStatus.Failed));
            Assert.That(UnispectValidator.Scan(cancellationToken: new CancellationToken(true)).Status,
                Is.EqualTo(ValidationStatus.Cancelled));
        }
    }
}
