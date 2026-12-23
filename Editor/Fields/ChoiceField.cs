using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    internal static class ChoiceField
    {
        internal readonly struct Option
        {
            internal string Text { get; }
            internal object Value { get; }
            internal string Hint { get; }

            internal Option(string text, object value, string hint = null)
            {
                Text = text ?? "None";
                Value = value;
                Hint = hint;
            }
        }

        internal static bool TryCreate(MemberNode node, string label, out VisualElement field)
        {
            var asset = node.Get<AssetDropdownAttribute>();
            var dropdown = node.Get<DropdownAttribute>();
            Func<List<Option>> load;
            if (asset != null)
            {
                if (!typeof(Object).IsAssignableFrom(node.ValueType))
                    throw new ArgumentException("AssetDropdown requires an asset reference.");
                load = () => AssetOptions.Resolve(node.ValueType, asset);
            }
            else if (dropdown != null) load = () => Options(node, dropdown);
            else if (node.Get<SceneAttribute>() is { } scene) load = () => Scenes(node, scene);
            else if (node.Get<MaterialPropertyAttribute>() is { } material)
                load = () => Shared(node, i => MaterialOptions(node, i, material.Material));
            else if (node.Get<AnimatorParameterAttribute>() is { } animation)
                load = () => Shared(node, i => AnimatorOptions(node, i, animation.Animator));
            else
            {
                field = null;
                return false;
            }

            var button = new Button {name = "usp-choice", enableRichText = false};
            button.AddToClassList("usp-menu-button");
            List<Option> Choices()
            {
                var options = load();
                if (asset != null && asset.AllowNone && node.Get<RequiredAttribute>() == null)
                    options.Insert(0, new Option("None", null));
                return options;
            }
            button.clicked += () =>
            {
                try
                {
                    var popup = new ChoicePopup(node, Choices, button.worldBound.width, dropdown?.Searchable ?? true, button);
                    UnityEditor.PopupWindow.Show(button.worldBound, popup);
                }
                catch (Exception ex) { button.text = ex.GetBaseException().Message; }
            };

            node.Session.BindRefresh(button, () =>
            {
                if (node.IsMixed)
                {
                    button.text = "—";
                    return;
                }
                var value = node.Read(0);
                if (asset != null)
                    button.text = value is Object obj && obj ? asset.GetDisplayName(obj) : "None";
                else if (dropdown != null)
                    button.text = Values(node, 0, dropdown).FirstOrDefault(o => Equals(value, o.Value)).Text ??
                                  value?.ToString() ?? "None";
                else if (node.ValueType == typeof(int))
                    button.text = load().FirstOrDefault(o => Equals(value, o.Value)).Text ?? value.ToString();
                else button.text = value?.ToString() ?? "None";
                button.tooltip = button.text;
            });
            var control = Theme.Box("usp-control");
            control.style.flexGrow = 1;
            control.Add(button);
            var caret = Theme.Label("▾", "usp-muted");
            caret.pickingMode = PickingMode.Ignore;
            control.Add(caret);
            field = Decorations.WithLabel(label, control);
            return true;
        }

        internal static List<Option> Shared(MemberNode node, Func<int, IEnumerable<Option>> get)
        {
            var options = get(0).ToList();
            for (int i = 1; i < node.Count; i++)
            {
                var values = new HashSet<object>(get(i).Select(o => o.Value));
                options.RemoveAll(o => !values.Contains(o.Value));
            }
            return options;
        }

        internal static List<Option> Options(MemberNode node, DropdownAttribute source) =>
            Shared(node, i => Values(node, i, source));

        private static IEnumerable<Option> Values(MemberNode node, int i, DropdownAttribute source)
        {
            if (!MemberCache.TryRead(node.Owner(i), source.Values, out var value, out var error))
                throw new ArgumentException(error);
            if (value is not IEnumerable values || value is string)
                throw new ArgumentException($"'{source.Values}' must provide a sequence of values.");

            foreach (var item in values)
            {
                var choice = item is IDropdownItem custom
                    ? new Option(custom.Text, custom.Value)
                    : new Option(item?.ToString(), item);
                if (choice.Value == null ? !node.ValueType.IsValueType : node.ValueType.IsInstanceOfType(choice.Value))
                    yield return choice;
                else throw new ArgumentException($"Expected {node.ValueType.Name} in {source.Values}.");
            }
        }

        private static List<Option> Scenes(MemberNode node, SceneAttribute settings)
        {
            var options = new List<Option>();
            var type = node.ValueType;
            var paths = settings.BuildOnly || type == typeof(int)
                ? EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                : AssetDatabase.FindAssets("t:Scene", new[] {"Assets"}).Select(AssetDatabase.GUIDToAssetPath);
            foreach (var path in paths)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                object value = type == typeof(int) ? options.Count :
                    type == typeof(SceneAsset) ? AssetDatabase.LoadAssetAtPath<SceneAsset>(path) :
                    type == typeof(string) ? settings.StorePath ? path : name :
                    throw new ArgumentException("Use Scene on a string, build index or SceneAsset.");
                options.Add(new Option(name, value, path));
            }
            return options;
        }

        private static IEnumerable<Option> MaterialOptions(MemberNode node, int index, string name)
        {
            if (!MemberCache.TryRead(node.Owner(index), name, out var obj, out var error))
                throw new ArgumentException(error);
            if (obj is not Material material || !material || !material.shader) yield break;
            var shader = material.shader;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                var key = shader.GetPropertyName(i);
                yield return new Option(key, node.ValueType == typeof(int) ? Shader.PropertyToID(key) : (object)key,
                    shader.GetPropertyDescription(i));
            }
        }

        private static IEnumerable<Option> AnimatorOptions(MemberNode node, int index, string name)
        {
#if UNISPECT_ANIMATION
            if (!MemberCache.TryRead(node.Owner(index), name, out var obj, out var error))
                throw new ArgumentException(error);
            if (obj is Animator animator && animator) obj = animator.runtimeAnimatorController;
            if (obj is AnimatorOverrideController replacement && replacement) obj = replacement.runtimeAnimatorController;
            if (obj is not UnityEditor.Animations.AnimatorController controller || !controller) yield break;
            foreach (var p in controller.parameters)
                yield return new Option(p.name, node.ValueType == typeof(int) ? p.nameHash : (object)p.name, p.type.ToString());
#else
            throw new InvalidOperationException("Enable the Animation module to select an animator parameter.");
#endif
        }
    }

    [InitializeOnLoad]
    internal static partial class AssetOptions
    {
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        private static readonly Dictionary<(Type, string, string), string[]> Paths = new();
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        private static readonly Dictionary<(Type, string), WeakReference<Object>> Assets = new();

        static AssetOptions()
        {
            EditorApplication.projectChanged += Clear;
        }

        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void Shutdown()
        {
            EditorApplication.projectChanged -= Clear;
            Clear();
        }

        internal static void Clear()
        {
            Paths.Clear();
            Assets.Clear();
        }

        internal static List<ChoiceField.Option> Resolve(Type type, AssetDropdownAttribute attr)
        {
            string filter = string.IsNullOrWhiteSpace(attr.Filter) ? "t:" + type.Name : attr.Filter;
            var folders = attr.SearchInFolders;
            var key = (type, filter, folders == null ? "" : string.Join("\n", folders));
            if (!Paths.TryGetValue(key, out var paths))
            {
                var guids = folders is {Length: > 0}
                    ? AssetDatabase.FindAssets(filter, folders)
                    : AssetDatabase.FindAssets(filter);
                Paths[key] = paths = guids.Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            }

            var choices = new List<ChoiceField.Option>(paths.Length);
            foreach (var path in paths)
            {
                if (!Assets.TryGetValue((type, path), out var reference) ||
                    !reference.TryGetTarget(out var obj) || !obj)
                {
                    obj = AssetDatabase.LoadAssetAtPath(path, type);
                    if (obj) Assets[(type, path)] = new WeakReference<Object>(obj);
                }
                if (obj) choices.Add(new ChoiceField.Option(attr.GetDisplayName(obj), obj, path));
            }
            return choices;
        }
    }
}
