using System;
using Unispect.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Unispect.Examples
{
    // Список страниц неизменяем и не содержит экземпляров примеров.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class ExamplesWindow : EditorWindow
    {
        private static readonly (Type type, string title, string hint)[] Pages =
        {
            (typeof(LoadoutExample), "Inspector", "Change a role, switch tabs or search for a field inside a group."),
            (typeof(CatalogExample), "Tables", "Sort by power or find the duplicate ID. Sorting leaves the asset order intact."),
            (typeof(PricesExample), "Dictionaries", "Edit a price or try a duplicate key. The first map uses Unity serialization."),
            (typeof(AbilityExample), "References", "Switch from Frost to Spark. Review which settings can transfer before applying."),
            (typeof(CommandsExample), "Buttons", "Run a task, interrupt it or try the confirmation prompt."),
            (typeof(ChecksExample), "Validation", "Repair the invalid price or fix the remaining fields by hand."),
            (typeof(ArtworkExample), "Previews", "Drag the mesh to rotate it. Scroll to zoom and double-click to reset.")
        };

        [SerializeField] private int _selected;
        private Button[] _tabs;
        private VisualElement _host;
        private Label _hint;
        private ScriptableObject _sample;
        private SerializedObject _source;

        [MenuItem("Tools/Unispect/Examples", priority = 100)]
        internal static void Open()
        {
            var window = GetWindow<ExamplesWindow>();
            window.titleContent = new GUIContent("Unispect");
            window.minSize = new Vector2(335, 330);
            window.Show();
        }

        public void CreateGUI()
        {
            Release();
            var root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/com.codomaster.unispect/Editor/Examples/Examples.uss");
            if (style) root.styleSheets.Add(style);
            root.AddToClassList("ux-examples");
            root.EnableInClassList("ux-light", !EditorGUIUtility.isProSkin);
            var header = new VisualElement();
            header.AddToClassList("ux-header");
            var label = new Label("Unispect");
            label.AddToClassList("ux-wordmark");
            header.Add(label);
            var caption = new Label("EXAMPLES");
            caption.AddToClassList("ux-caption");
            header.Add(caption);
            header.Add(new Button(OpenSource) {text = "View code", tooltip = "Open this example in your code editor"});
            header.Add(new Button(() => Select(_selected)) {text = "Reset", tooltip = "Restore the sample values"});
            root.Add(header);

            var content = new VisualElement();
            content.AddToClassList("ux-content");
            root.Add(content);
            var navigation = new VisualElement();
            navigation.AddToClassList("ux-nav");
            content.Add(navigation);
            _tabs = new Button[Pages.Length];
            for (int i = 0; i < _tabs.Length; ++i)
            {
                int page = i;
                var tab = new Button(() => Select(page)) {text = Pages[i].title, name = "example-" + i};
                tab.AddToClassList("ux-navitem");
                navigation.Add(tab);
                _tabs[i] = tab;
            }

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            scroll.style.minWidth = 0;
            content.Add(scroll);
            var body = new VisualElement();
            body.AddToClassList("ux-body");
            scroll.Add(body);
            _hint = new Label();
            _hint.AddToClassList("ux-hint");
            body.Add(_hint);
            _host = new VisualElement();
            body.Add(_host);
            content.RegisterCallback<GeometryChangedEvent>(evt =>
                content.EnableInClassList("ux-narrow", evt.newRect.width < 630));
            Select(Math.Clamp(_selected, 0, Pages.Length - 1));
        }

        internal void Select(int index)
        {
            Release();
            _selected = index;
            for (int i = 0; i < _tabs.Length; ++i)
                _tabs[i].EnableInClassList("ux-active", i == index);
            var page = Pages[index];
            _hint.text = page.hint;
            _sample = CreateInstance(page.type);
            _sample.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
            _sample.name = page.title;
            _source = new SerializedObject(_sample);
            var inspector = UnispectInspector.Create(_source);
            _host.Add(inspector);
            inspector.Bind(_source);
            _host.GetFirstAncestorOfType<ScrollView>().scrollOffset = Vector2.zero;
        }

        private void OpenSource()
        {
            if (_sample && MonoScript.FromScriptableObject(_sample) is { } source)
                AssetDatabase.OpenAsset(source);
        }

        private void OnDisable() => Release();

        private void Release()
        {
            _host?.Unbind();
            _host?.Clear();
            _source?.Dispose();
            _source = null;
            if (_sample)
            {
                Undo.ClearUndo(_sample);
                DestroyImmediate(_sample);
            }
            _sample = null;
        }
    }
}
