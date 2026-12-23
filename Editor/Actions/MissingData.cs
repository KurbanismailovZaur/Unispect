using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unispect.Editor
{
    // Читаем только однозначные значения из сводки Unity. Вложенные блоки, массивы
    // и неизвестные форматы попадают в отчёт потерь. Файлы проекта не переписываем.
    // Инвариантная культура не содержит данных проекта.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class MissingData
    {
        private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

        private static bool TryString(string text, out object value)
        {
            value = null;
            if (text.StartsWith("'") && text.EndsWith("'") && text.Length >= 2)
                value = text.Substring(1, text.Length - 2).Replace("''", "'");
            else if (text.StartsWith("\"") && text.EndsWith("\"") && text.Length >= 2)
                value = Regex.Unescape(text.Substring(1, text.Length - 2));
            else if (text.Length == 0 || "{[|>'\"".IndexOf(text[0]) < 0)
                value = text;
            return value != null;
        }

        private static Dictionary<string, string> Components(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string part in text.Substring(1, text.Length - 2).Split(','))
            {
                int colon = part.IndexOf(':');
                if (colon < 1)
                    throw new FormatException();
                result.Add(part.Substring(0, colon).Trim(), part.Substring(colon + 1).Trim());
            }
            return result;
        }

        private static bool TryAsset(Dictionary<string, string> parts, Type type, out object value)
        {
            value = null;
            if (!parts.TryGetValue("fileID", out string text) || !long.TryParse(text, out long fileId))
                return false;
            if (fileId == 0)
                return true;
            if (!parts.TryGetValue("guid", out string guid) || !Guid.TryParseExact(guid, "N", out _))
                return false;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
                return false;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset == null || !type.IsInstanceOfType(asset) ||
                    !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string actual, out long id) ||
                    id != fileId || !string.Equals(actual, guid, StringComparison.OrdinalIgnoreCase))
                    continue;
                value = asset;
                return true;
            }
            return false;
        }

        private static bool TryInline(string text, Type type, out object value)
        {
            var parts = Components(text);
            if (typeof(Object).IsAssignableFrom(type))
                return TryAsset(parts, type, out value);

            int I(string key) => int.Parse(parts[key], NumberStyles.Integer, _culture);
            float F(string key) => float.Parse(parts[key], NumberStyles.Float, _culture);

            value = null;
            if (parts.Count == 2 && type == typeof(Vector2))
                value = new Vector2(F("x"), F("y"));
            else if (parts.Count == 2 && type == typeof(Vector2Int))
                value = new Vector2Int(I("x"), I("y"));
            else if (parts.Count == 3 && type == typeof(Vector3))
                value = new Vector3(F("x"), F("y"), F("z"));
            else if (parts.Count == 3 && type == typeof(Vector3Int))
                value = new Vector3Int(I("x"), I("y"), I("z"));
            else if (parts.Count == 4 && type == typeof(Vector4))
                value = new Vector4(F("x"), F("y"), F("z"), F("w"));
            else if (parts.Count == 4 && type == typeof(Quaternion))
                value = new Quaternion(F("x"), F("y"), F("z"), F("w"));
            else if (parts.Count == 4 && type == typeof(Color))
                value = new Color(F("r"), F("g"), F("b"), F("a"));
            else if (parts.Count == 4 && type == typeof(Rect))
                value = new Rect(F("x"), F("y"), F("width"), F("height"));
            return value != null;
        }

        internal static IEnumerable<(string name, string text)> Fields(string data)
        {
            if (string.IsNullOrWhiteSpace(data))
                yield break;
            using var reader = new StringReader(data);
            int indent = -1;
            string name = null;
            string text = null;
            while (reader.ReadLine() is string line)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                int spaces = line.Length - line.TrimStart().Length;
                if (indent < 0)
                    indent = spaces;
                string item = line.Trim();
                if (spaces != indent || item.StartsWith("- "))
                {
                    name ??= "(nested data)";
                    text = null;
                    continue;
                }

                if (name != null)
                    yield return (name, text);
                int colon = item.IndexOf(':');
                name = colon <= 0 ? "(unknown data)" : item.Substring(0, colon);
                text = colon <= 0 ? null : item.Substring(colon + 1).Trim();
            }
            if (name != null)
                yield return (name, text);
        }

        internal static bool TryRead(string text, Type type, out object value)
        {
            value = null;
            if (text == null)
                return false;
            try
            {
                if (text.StartsWith("{") && text.EndsWith("}"))
                    return TryInline(text, type, out value);
                if (type == typeof(string))
                    return TryString(text, out value);
                if (type.IsEnum)
                    return Enum.TryParse(type, text, false, out value);
                if (type == typeof(bool))
                {
                    if (text == "0" || text == "1")
                        value = text == "1";
                    else
                        value = bool.Parse(text);
                }
                else if (type == typeof(float))
                    value = float.Parse(text, NumberStyles.Float, _culture);
                else if (type == typeof(double))
                    value = double.Parse(text, NumberStyles.Float, _culture);
                else if (type == typeof(char))
                    value = (char)ushort.Parse(text, _culture);
                else if (type.IsPrimitive)
                    value = Convert.ChangeType(text, type, _culture);
                return value != null;
            }
            catch (Exception error) when (error is FormatException || error is OverflowException ||
                error is ArgumentException || error is InvalidCastException || error is KeyNotFoundException)
            {
                value = null;
                return false;
            }
        }
    }
}
