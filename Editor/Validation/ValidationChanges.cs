using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Unispect.Editor
{
    [InitializeOnLoad]
    internal static partial class ValidationChanges
    {
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        private static readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

        internal static string[] Paths => _paths.ToArray();
        // Событие принадлежит окну, которое снимает подписку в OnDisable.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal static event Action<string> Changed;

        static ValidationChanges()
        {
            ObjectChangeEvents.changesPublished += OnChanges;
            EditorSceneManager.sceneSaved += OnScene;
            EditorSceneManager.sceneClosing += (scene, _) => OnSceneLifecycle(scene);
            PrefabStage.prefabStageDirtied += stage => Track(stage.assetPath);
            PrefabStage.prefabStageOpened += stage => Changed?.Invoke(stage.assetPath);
            PrefabStage.prefabStageClosing += stage => Changed?.Invoke(stage.assetPath);
            EditorSceneManager.sceneOpened += (scene, _) => OnSceneLifecycle(scene);
            EditorApplication.playModeStateChanged += _ => _paths.Clear();
        }

        private static void OnSceneLifecycle(Scene scene)
        {
            if (scene.IsValid() && !EditorSceneManager.IsPreviewScene(scene))
                Changed?.Invoke(scene.path);
        }

        private static void OnScene(Scene scene)
        {
            if (!scene.IsValid())
                return;
            if (EditorSceneManager.IsPreviewScene(scene))
            {
                PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null && stage.scene == scene)
                    Track(stage.assetPath);
                return;
            }
            if (string.IsNullOrEmpty(scene.path))
                Changed?.Invoke("");
            else
                Track(scene.path);
        }

        private static void OnChanges(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
            {
                switch (stream.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeAssetObjectProperties:
                        stream.GetChangeAssetObjectPropertiesEvent(i, out var asset);
                        Track(AssetDatabase.GUIDToAssetPath(asset.guid));
                        break;
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var properties);
                        OnScene(properties.scene);
                        break;
                    case ObjectChangeKind.ChangeGameObjectStructure:
                        stream.GetChangeGameObjectStructureEvent(i, out var structure);
                        OnScene(structure.scene);
                        break;
                    case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                        stream.GetChangeGameObjectStructureHierarchyEvent(i, out var hierarchy);
                        OnScene(hierarchy.scene);
                        break;
                    case ObjectChangeKind.ChangeGameObjectParent:
                        stream.GetChangeGameObjectParentEvent(i, out var parent);
                        OnScene(parent.previousScene);
                        OnScene(parent.newScene);
                        break;
                    case ObjectChangeKind.ChangeChildrenOrder:
                        stream.GetChangeChildrenOrderEvent(i, out var order);
                        OnScene(order.scene);
                        break;
                    case ObjectChangeKind.CreateGameObjectHierarchy:
                        stream.GetCreateGameObjectHierarchyEvent(i, out var create);
                        OnScene(create.scene);
                        break;
                    case ObjectChangeKind.DestroyGameObjectHierarchy:
                        stream.GetDestroyGameObjectHierarchyEvent(i, out var destroy);
                        OnScene(destroy.scene);
                        break;
                    case ObjectChangeKind.ChangeScene:
                        stream.GetChangeSceneEvent(i, out var scene);
                        OnScene(scene.scene);
                        break;
                }
            }
        }

        internal static void Track(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || string.IsNullOrEmpty(path) ||
                !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                return;
            _paths.Add(path);
            Changed?.Invoke(path);
        }
    }

    internal sealed class ValidationPostprocessor : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
            string[] movedAssets, string[] movedFromAssetPaths)
        {
            foreach (string path in importedAssets)
                ValidationChanges.Track(path);
            foreach (string path in deletedAssets)
                ValidationChanges.Track(path);
            foreach (string path in movedAssets)
                ValidationChanges.Track(path);
            foreach (string path in movedFromAssetPaths)
                ValidationChanges.Track(path);
        }
    }
}
