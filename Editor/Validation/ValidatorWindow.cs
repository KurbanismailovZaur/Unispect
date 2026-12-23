using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal sealed partial class ValidatorWindow : EditorWindow
    {
        private readonly HashSet<string> _changed = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<ValidationIssue> _selected = new();
        private readonly List<ValidationIssue> _visible = new();
        [SerializeField] private ValidationScope _scope = ValidationScope.OpenScenes;
        [SerializeField] private string _root = "Assets";
        [SerializeField] private string _skip = "";
        [SerializeField] private bool _live = true;
        [SerializeField] private bool _markers = true;
        private ValidationReport _report;
        private ValidationScan _scan;
        private CancellationTokenSource _cancellation;
        private string[] _partial;
        private double _deadline;
        private bool _full;
        private bool _preview;
        private bool _ready;

        private bool InScene => _scope is ValidationScope.Selection or ValidationScope.OpenScenes;

        [MenuItem("Tools/Unispect/Validator")]
        internal static void Open() => GetWindow<ValidatorWindow>("Validator").Show();

        internal static void Validate(GameObject target)
        {
            if (!target)
                return;
            Selection.activeGameObject = target;
            var window = GetWindow<ValidatorWindow>("Validator");
            window.Show();
            window._scope = ValidationScope.Selection;
            window._scopeField?.SetValueWithoutNotify(ValidationScope.Selection);
            window.StartScan();
        }

        internal static void Reveal(ValidationIssue issue)
        {
            try
            {
                Object target = issue.Location.Resolve(true);
                if (target)
                {
                    if (target is GameObject)
                    {
                        Selection.activeObject = target;
                        EditorGUIUtility.PingObject(target);
                    }
                    else
                        InspectorNavigation.Reveal(target, issue.Path);
                }
                else if (!string.IsNullOrEmpty(issue.AssetPath))
                {
                    Object asset = AssetDatabase.LoadMainAssetAtPath(issue.AssetPath);
                    if (asset)
                    {
                        Selection.activeObject = asset;
                        EditorGUIUtility.PingObject(asset);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Unispect. " + exception.GetBaseException().Message);
            }
        }

        private void OnEnable()
        {
            minSize = new Vector2(320, 320);
            IgnoredWarnings.instance.Changed += OnIgnored;
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayMode;
            ValidationChanges.Changed += OnChanged;
            Selection.selectionChanged += OnSelection;
            Undo.undoRedoPerformed += OnUndo;
        }

        private void OnDisable()
        {
            _ready = false;
            IgnoredWarnings.instance.Changed -= OnIgnored;
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            ValidationChanges.Changed -= OnChanged;
            Selection.selectionChanged -= OnSelection;
            Undo.undoRedoPerformed -= OnUndo;
            Stop();
            ValidationHierarchy.Show(null);
        }

        private void OnIgnored()
        {
            if (!_ready) return;
            PopulateIgnored();
            if (_report != null || _scan != null)
                StartScan();
        }

        private void OnPlayMode(PlayModeStateChange state)
        {
            Stop();
            ResetResults();
            if (_live && state == PlayModeStateChange.EnteredEditMode)
                Queue(true);
        }

        private void OnSelection()
        {
            if (_live && _scope == ValidationScope.Selection)
                Queue(true);
        }

        private void OnChanged(string path)
        {
            if (!_live || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (_scope == ValidationScope.Selection)
                Queue(true);
            else if (_scope == ValidationScope.OpenScenes)
            {
                if (path.Length == 0 || path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    Queue(true);
            }
            else if (!string.IsNullOrEmpty(path) && ValidationSources.Under(path, _root))
            {
                _changed.Add(path);
                Queue(false);
            }
        }

        private void OnUndo()
        {
            if (!_live || _report == null)
                return;
            if (!InScene)
                foreach (string path in _report.Issues.Select(i => i.AssetPath))
                    if (!string.IsNullOrEmpty(path))
                        _changed.Add(path);
            Queue(InScene);
        }

        private void Queue(bool full)
        {
            _full |= full;
            _deadline = EditorApplication.timeSinceStartup + 0.4;
        }

        private void ResetResults()
        {
            _report = null;
            _changed.Clear();
            _full = false;
            _preview = false;
            _selected.Clear();
            ValidationHierarchy.Show(null);
            if (_ready)
                Refresh();
        }

        private void SettingsChanged()
        {
            Stop();
            ResetResults();
            if (_live)
                Queue(true);
        }

        private void Stop()
        {
            _cancellation?.Cancel();
            _scan?.Dispose();
            _scan = null;
            _cancellation?.Dispose();
            _cancellation = null;
            _partial = null;
        }

        internal void StartScan(string[] paths = null)
        {
            Stop();
            _full = false;
            _changed.Clear();
            _preview = false;
            _selected.Clear();
            _cancellation = new CancellationTokenSource();
            _partial = paths;
            _scan = new ValidationScan(new ValidationOptions
            {
                Root = _root,
                Scope = _scope,
                Exclusions = _skip.Split(';'),
                Paths = paths ?? Array.Empty<string>(),
                IgnoreDeleted = paths != null
            }, _cancellation.Token);
            if (_ready)
                Refresh();
        }

        internal void Tick()
        {
            if (!_ready)
                return;
            if (_scan == null)
            {
                if (!_preview && _live && (_full || _changed.Count > 0) &&
                    EditorApplication.timeSinceStartup >= _deadline &&
                    !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
                    !EditorApplication.isUpdating)
                    StartScan(_full || _report == null ? null : _changed.ToArray());
                return;
            }

            if (!_scan.Step(8))
            {
                _progress.value = 100f * _scan.Completed / Math.Max(1, _scan.Total);
                _progress.title = $"{_scan.Completed} / {_scan.Total}  {System.IO.Path.GetFileName(_scan.Path)}";
                _progress.tooltip = _scan.Path;
                return;
            }

            ValidationReport update = _scan.Report;
            if (update.Status != ValidationStatus.Cancelled)
            {
                _report = _partial != null && _report != null ? _report.Replace(update, _partial) : update;
                ValidationHierarchy.Show(_markers ? _report : null);
            }
            else
            {
                _changed.Clear();
                _full = false;
                Notify("Cancelled. Previous results kept.");
            }
            Stop();
            Refresh();
        }

        private void Preview(IEnumerable<ValidationIssue> issues)
        {
            ValidationIssue[] selection = issues.Where(i => i.CanFix).ToArray();
            if (selection.Length == 0)
                return;
            _visible.Clear();
            _visible.AddRange(selection);
            _selected.Clear();
            _selected.UnionWith(selection);
            _preview = true;
            Refresh();
        }

        private void Apply()
        {
            ValidationIssue[] issues = _visible.Where(i => _selected.Contains(i)).ToArray();
            ValidationFixes.Apply(issues, out string message);
            Notify(message);
            string[] paths = _changed.Concat(issues.Select(i => i.AssetPath))
                .Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            StartScan(InScene || _full || paths.Length == 0 ? null : paths);
        }
    }
}
