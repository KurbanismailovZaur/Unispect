using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    /// <summary>Снимок результата. Не удерживает объект сцены или делегат исправления в памяти.</summary>
    public sealed class ValidationIssue
    {
        internal ValidationLocation Location { get; }
        internal string Stamp { get; }
        internal int Order { get; }
        public string AssetPath => Location.AssetPath;
        public string GlobalId => Location.GlobalId;
        public string ObjectPath => Location.ObjectPath;
        public string ObjectType => Location.ObjectType;
        public Object Target => Location.Current;
        public string Path { get; }
        public string Rule { get; }
        public string Message { get; }
        public ValidationSeverity Severity { get; }
        public string FixLabel { get; }
        public bool CanFix => !string.IsNullOrEmpty(FixLabel);

        internal ValidationIssue(ValidationLocation location, string path, string rule,
            ValidationResult result, string stamp = null, int order = 0)
        {
            Location = location;
            Path = path;
            Rule = rule;
            Message = result.Message;
            Severity = result.Severity;
            FixLabel = result.FixLabel;
            Stamp = stamp;
            Order = order;
        }

        internal bool Matches(ValidationIssue issue) =>
            Path == issue.Path && Rule == issue.Rule && Severity == issue.Severity &&
            Message == issue.Message && FixLabel == issue.FixLabel && Order == issue.Order;
    }

    internal sealed class ValidationLocation
    {
        private readonly EntityId _id;
        private readonly Hash128 _fileVersion;
        private readonly bool _hasId;
        private readonly int[] _hierarchy;
        private readonly int _component = -1;

        internal string AssetPath { get; }
        internal string GlobalId { get; }
        internal string ObjectPath { get; }
        internal string ObjectType { get; }
        internal bool IsPreview { get; }
        internal Object Current => _hasId ? EditorUtility.EntityIdToObject(_id) : null;

        internal ValidationLocation(string path)
        {
            AssetPath = path;
            ObjectPath = System.IO.Path.GetFileName(path);
            ObjectType = GlobalId = "";
        }

        internal ValidationLocation(Object target, string sourcePath = null)
        {
            _id = target.GetEntityId();
            _hasId = true;
            ObjectType = target.GetType().FullName;
            AssetPath = AssetDatabase.GetAssetPath(target);
            ObjectPath = target.name;
            GameObject gameObject = GetGameObject(target);
            if (gameObject)
            {
                for (Transform parent = gameObject.transform.parent; parent; parent = parent.parent)
                    ObjectPath = parent.name + "/" + ObjectPath;

                if (!EditorUtility.IsPersistent(target))
                {
                    Scene scene = gameObject.scene;
                    PrefabStage stage = PrefabStageUtility.GetPrefabStage(gameObject);
                    AssetPath = stage != null ? stage.assetPath : scene.path;
                    IsPreview = stage == null && EditorSceneManager.IsPreviewScene(scene);
                    if (IsPreview)
                    {
                        if (string.IsNullOrEmpty(AssetPath))
                            AssetPath = sourcePath ?? "";
                        if (!string.IsNullOrEmpty(AssetPath))
                            _fileVersion = AssetDatabase.GetAssetDependencyHash(AssetPath);
                        var indices = new Stack<int>();
                        for (Transform item = gameObject.transform; item; item = item.parent)
                            indices.Push(item.GetSiblingIndex());
                        _hierarchy = indices.ToArray();
                        if (target is Component component)
                            _component = Array.IndexOf(gameObject.GetComponents<Component>(), component);
                    }
                }
            }

            GlobalId = "";
            if (!string.IsNullOrEmpty(AssetPath))
            {
                GlobalObjectId id = GlobalObjectId.GetGlobalObjectIdSlow(target);
                if (id.targetObjectId != 0 && !id.assetGUID.Equals(default(UnityEngine.GUID)))
                    GlobalId = id.ToString();
            }
        }

        internal static GameObject GetGameObject(Object target) =>
            target is Component component ? component.gameObject : target as GameObject;

        internal Object Resolve(bool openScene)
        {
            Object current = Current;
            if (current)
                return current;
            Scene scene = default;
            if (IsPreview)
            {
                if (string.IsNullOrEmpty(AssetPath) || _fileVersion != AssetDatabase.GetAssetDependencyHash(AssetPath))
                    return null;
                scene = SceneManager.GetSceneByPath(AssetPath);
                if (!scene.isLoaded && openScene && !EditorApplication.isPlayingOrWillChangePlaymode)
                    scene = EditorSceneManager.OpenScene(AssetPath, OpenSceneMode.Additive);
            }

            Object resolved = !string.IsNullOrEmpty(GlobalId) && GlobalObjectId.TryParse(GlobalId, out GlobalObjectId id)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) : null;
            if (!resolved && IsPreview && scene.isLoaded && !scene.isDirty && string.IsNullOrEmpty(GlobalId))
                resolved = FindByHierarchy(scene);
            return resolved && resolved.GetType().FullName == ObjectType ? resolved : null;
        }

        // У некоторых объектов preview-сцены Unity ещё не выдала GlobalObjectId.
        // Индексы допустимы только в неизменённом файле и чистой открытой сцене.
        private Object FindByHierarchy(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            if (_hierarchy.Length == 0 || _hierarchy[0] >= roots.Length)
                return null;
            Transform current = roots[_hierarchy[0]].transform;
            for (int i = 1; i < _hierarchy.Length; i++)
            {
                if (_hierarchy[i] >= current.childCount)
                    return null;
                current = current.GetChild(_hierarchy[i]);
            }
            if (_component < 0)
                return current.gameObject;
            Component[] components = current.GetComponents<Component>();
            return _component < components.Length ? components[_component] : null;
        }
    }
}
