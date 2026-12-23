using UnityEditor;
using UnityEngine.UIElements;

namespace Unispect.Editor
{
    internal static class Theme
    {
        internal static void Apply(VisualElement root)
        {
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/com.codomaster.unispect/Editor/UI/Unispect.uss");
            if (sheet && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            root.AddToClassList("usp");
            root.EnableInClassList("usp-light", !EditorGUIUtility.isProSkin);
        }

        internal static void Row(VisualElement row)
        {
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
        }

        internal static Label Label(string value, string style)
        {
            var label = new Label(value);
            label.AddToClassList(style);
            return label;
        }

        internal static VisualElement Box(string style)
        {
            var box = new VisualElement();
            box.AddToClassList(style);
            return box;
        }
    }
}
