using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed class ValidationScan : IDisposable
    {
        private readonly ValidationSources _sources;
        private readonly CancellationToken _token;
        private readonly bool _failOnWarnings;
        private readonly string _globalId;
        private readonly HashSet<EntityId> _visited = new();
        private readonly List<ValidationIssue> _issues = new();
        private readonly Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<ValidationSources.Source> _files;
        private IEnumerator<Object> _iterator;
        private int _index;
        private bool _matched;

        internal ValidationReport Report { get; private set; }
        internal string Path => _files != null && _index < _files.Count ? _files[_index].Path : "";
        internal int Completed => _index;
        internal int Total => _files?.Count ?? 0;

        internal ValidationScan(ValidationOptions options, CancellationToken token)
        {
            _sources = new ValidationSources(options, token);
            _token = token;
            _failOnWarnings = options.FailOnWarnings;
            _globalId = options.GlobalId;
        }

        private void Problem(string message) => _issues.Add(new ValidationIssue(
            new ValidationLocation(Path), "", "Scan", ValidationResult.Error(message)));

        private bool Match(Object target)
        {
            if (string.IsNullOrEmpty(_globalId))
                return true;
            if (GlobalObjectId.GetGlobalObjectIdSlow(target).ToString() != _globalId)
                return false;
            _matched = true;
            return true;
        }

        private IEnumerable<Object> Hierarchy(GameObject root)
        {
            var pending = new Stack<Transform>();
            pending.Push(root.transform);
            while (pending.Count != 0)
            {
                _token.ThrowIfCancellationRequested();
                Transform transform = pending.Pop();
                if (!transform)
                    continue;
                GameObject current = transform.gameObject;
                bool selected = Match(current);
                if (selected)
                    yield return current;
                if (!current)
                    continue;
                foreach (Component component in current.GetComponents<Component>())
                {
                    _token.ThrowIfCancellationRequested();
                    if (!component)
                    {
                        if (selected)
                            _issues.Add(new ValidationIssue(new ValidationLocation(current, Path), "", "MissingScript",
                                ValidationResult.Error("A component has a missing script.")));
                    }
                    else if (selected ? component is MonoBehaviour || ValidationPlan.HasValidator(component.GetType()) :
                             Match(component))
                        yield return component;
                }
                if (!transform)
                    continue;
                for (int i = transform.childCount - 1; i >= 0; i--)
                    pending.Push(transform.GetChild(i));
            }
        }

        private IEnumerable<Object> SceneObjects(ValidationSources.Source source)
        {
            Scene scene = source.Scene.IsValid() ? source.Scene : SceneManager.GetSceneByPath(source.Path);
            bool preview = !scene.isLoaded;
            if (preview)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("Scan closed scenes in Edit Mode.");
                scene = EditorSceneManager.OpenPreviewScene(source.Path);
            }
            try
            {
                if (!scene.IsValid() || !scene.isLoaded)
                    throw new InvalidOperationException("The scene could not be opened.");
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (!root)
                        continue;
                    foreach (Object item in Hierarchy(root))
                        yield return item;
                }
            }
            finally
            {
                // Закрываем только сцену, которую открыла эта проверка. Даже при отмене между кадрами.
                if (preview && scene.IsValid() && !EditorSceneManager.ClosePreviewScene(scene))
                    Problem("The preview scene could not be closed.");
            }
        }

        private IEnumerable<Object> Enumerate(ValidationSources.Source source)
        {
            if (source.Selected)
            {
                if (source.Selected is GameObject selected)
                    foreach (Object item in Hierarchy(selected))
                        yield return item;
                else
                    yield return source.Selected;
                yield break;
            }
            if (source.Scene.IsValid() || source.Path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                foreach (Object item in SceneObjects(source))
                    yield return item;
                yield break;
            }

            bool prefab = source.Path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);
            if (prefab)
            {
                PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
                GameObject root = stage != null && stage.assetPath == source.Path && stage.prefabContentsRoot
                    ? stage.prefabContentsRoot : AssetDatabase.LoadAssetAtPath<GameObject>(source.Path);
                if (!root)
                    throw new InvalidOperationException("The prefab could not be loaded.");
                foreach (Object item in Hierarchy(root))
                    yield return item;
            }

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(source.Path);
            if (!prefab && assets.Length == 0)
                throw new InvalidOperationException("The asset could not be loaded.");
            foreach (Object asset in assets)
            {
                _token.ThrowIfCancellationRequested();
                if (!asset)
                {
                    Problem("An asset is missing or cannot be deserialized.");
                    continue;
                }
                if ((asset is ScriptableObject || !string.IsNullOrEmpty(_globalId) ||
                    asset is not (GameObject or Component) && ValidationPlan.HasValidator(asset.GetType())) &&
                    Match(asset))
                    yield return asset;
            }
        }

        private void Check(Object target)
        {
            if (!target || !_visited.Add(target.GetEntityId()))
                return;
            _counts.TryGetValue(Path, out int count);
            _counts[Path] = count + 1;
            try
            {
                using var walker = new ValidationWalker(target, _token, sourcePath: Path);
                _issues.AddRange(walker.Run());
            }
            catch (Exception exception) when (!(exception is OperationCanceledException && _token.IsCancellationRequested))
            {
                Problem($"Could not check {target.name}. {exception.GetBaseException().Message}");
            }
        }

        private void Release()
        {
            IEnumerator<Object> iterator = _iterator;
            _iterator = null;
            iterator?.Dispose();
        }

        private void Finish(bool cancelled)
        {
            try
            {
                Release();
            }
            catch (Exception exception)
            {
                Problem(exception.GetBaseException().Message);
            }

            Report = new ValidationReport(_issues, _counts.Values.Sum(), _failOnWarnings, cancelled, _counts);
        }

        internal bool Step(int milliseconds)
        {
            if (Report != null)
                return true;
            var timer = Stopwatch.StartNew();
            try
            {
                _files ??= _sources.Build();
                do
                {
                    _token.ThrowIfCancellationRequested();
                    if (_index >= _files.Count)
                    {
                        if (!string.IsNullOrEmpty(_globalId) && !_matched)
                            Problem("No object matches this GlobalObjectId.");
                        Finish(false);
                        return true;
                    }

                    try
                    {
                        _iterator ??= Enumerate(_files[_index]).GetEnumerator();
                        if (_iterator.MoveNext())
                        {
                            Check(_iterator.Current);
                            continue;
                        }
                    }
                    catch (Exception exception) when (!(exception is OperationCanceledException && _token.IsCancellationRequested))
                    {
                        Problem(exception.GetBaseException().Message);
                    }
                    Release();
                    _index++;
                } while (timer.ElapsedMilliseconds < milliseconds);
            }
            catch (OperationCanceledException) when (_token.IsCancellationRequested)
            {
                Finish(true);
            }
            catch (Exception exception)
            {
                Problem(exception.GetBaseException().Message);
                Finish(false);
            }
            return Report != null;
        }

        public void Dispose()
        {
            if (Report == null)
                Finish(true);
        }
    }
}
