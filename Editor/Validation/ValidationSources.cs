using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class ValidationSources
    {
        internal readonly struct Source
        {
            internal string Path { get; }
            internal Object Selected { get; }
            internal Scene Scene { get; }

            internal Source(string path, Object selected = null, Scene scene = default)
            {
                Path = path;
                Selected = selected;
                Scene = scene;
            }
        }

        private readonly CancellationToken _token;
        private readonly ValidationScope _scope;
        private readonly string _root;
        private readonly string[] _exclusions;
        private readonly string[] _paths;
        private readonly string _globalId;
        private readonly bool _ignoreDeleted;
        private readonly HashSet<string> _scheduled = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<Source> _sources = new();

        internal ValidationSources(ValidationOptions options, CancellationToken token)
        {
            _token = token;
            _scope = options.Scope;
            _root = Normalize(options.Root);
            _exclusions = Normalize(options.Exclusions);
            _paths = Normalize(options.Paths);
            _globalId = options.GlobalId;
            _ignoreDeleted = options.IgnoreDeleted;
        }

        private static string Normalize(string path) => path?.Trim().Replace('\\', '/').TrimEnd('/') ?? "";

        private static string[] Normalize(string[] paths) => (paths ?? Array.Empty<string>()).Select(Normalize)
            .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        internal static bool Under(string path, string folder) =>
            string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

        private bool Included(string path) =>
            !_exclusions.Any(exclusion => Under(path, exclusion));

        private bool Accepts(string path)
        {
            bool scene = path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
            bool prefab = path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);
            return _scope switch
            {
                ValidationScope.Scenes => scene,
                ValidationScope.Prefabs => prefab,
                ValidationScope.Assets => !scene && !prefab,
                _ => true
            };
        }

        private void AddFile(string path)
        {
            _token.ThrowIfCancellationRequested();
            if (Under(path, _root) && Included(path) && Accepts(path) && _scheduled.Add(path))
                _sources.Add(new Source(path));
        }

        private void AddFolder(string path)
        {
            // Поиск по типу находит ScriptableObject в контейнерах с произвольным расширением.
            // Второй проход включает файлы с отсутствующими скриптами.
            if (_scope is not ValidationScope.Scenes and not ValidationScope.Prefabs)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { path }))
                    AddFile(AssetDatabase.GUIDToAssetPath(guid));
                foreach (Type type in ValidationPlan.ExtraAssetTypes())
                    foreach (string guid in AssetDatabase.FindAssets("t:" + type.Name, new[] { path }))
                        AddFile(AssetDatabase.GUIDToAssetPath(guid));
            }
            foreach (string candidate in AssetDatabase.GetAllAssetPaths())
            {
                _token.ThrowIfCancellationRequested();
                if (Under(candidate, path) &&
                    (candidate.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)))
                    AddFile(candidate);
            }
        }

        private void AddPath(string path, bool ignoreDeleted)
        {
            if (!Under(path, "Assets") || path.Split('/').Any(s => s is "." or ".." or ""))
                throw new ArgumentException($"Expected an Assets path, got '{path}'.");
            if (!Under(path, _root) || !Included(path))
                return;
            if (AssetDatabase.IsValidFolder(path))
                AddFolder(path);
            else if (AssetDatabase.GetMainAssetTypeAtPath(path) != null)
                AddFile(path);
            else if (!ignoreDeleted)
                throw new ArgumentException($"Cannot find '{path}'.");
        }

        private void AddSelection()
        {
            foreach (Object selected in Selection.objects)
            {
                _token.ThrowIfCancellationRequested();
                if (!selected)
                    continue;
                string path = EditorUtility.IsPersistent(selected) ? AssetDatabase.GetAssetPath(selected) :
                    ValidationLocation.GetGameObject(selected)?.scene.path ?? "";
                if (!Included(path))
                    continue;
                if (selected is SceneAsset || !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path))
                    AddPath(path, false);
                else
                    _sources.Add(new Source(path, selected));
            }
        }

        private void AddOpenScenes()
        {
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot && Included(stage.assetPath))
                _sources.Add(new Source(stage.assetPath, stage.prefabContentsRoot));
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                _token.ThrowIfCancellationRequested();
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !EditorSceneManager.IsPreviewScene(scene) && Included(scene.path))
                    _sources.Add(new Source(scene.path, scene: scene));
            }
        }

        internal IReadOnlyList<Source> Build()
        {
            _token.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(typeof(ValidationScope), _scope))
                throw new ArgumentException("Unknown validation scope.");

            if (_scope is not ValidationScope.Selection and not ValidationScope.OpenScenes &&
                string.IsNullOrEmpty(_globalId) && (!Under(_root, "Assets") ||
                _root.Split('/').Any(s => s is "." or ".." or "")))
                throw new ArgumentException($"Expected an Assets root, got '{_root}'.");

            if (!string.IsNullOrEmpty(_globalId))
            {
                if (!GlobalObjectId.TryParse(_globalId, out GlobalObjectId id) || id.targetObjectId == 0)
                    throw new ArgumentException("Invalid GlobalObjectId.");
                string path = AssetDatabase.GUIDToAssetPath(id.assetGUID);
                if (string.IsNullOrEmpty(path) || !Included(path))
                    throw new ArgumentException("The requested object is missing or excluded.");
                _sources.Add(new Source(path));
            }
            else if (_scope == ValidationScope.Selection)
                AddSelection();
            else if (_scope == ValidationScope.OpenScenes)
                AddOpenScenes();
            else if (_paths.Length > 0)
                foreach (string path in _paths)
                    AddPath(path, _ignoreDeleted || _scope == ValidationScope.Changed);
            else if (_scope == ValidationScope.Changed)
                foreach (string path in ValidationChanges.Paths)
                    AddPath(path, true);
            else
                AddPath(_root, false);

            _sources.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
            return _sources;
        }
    }
}
