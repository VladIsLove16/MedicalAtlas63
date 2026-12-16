using System;
using System.Text.RegularExpressions;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Research;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Copies an existing Preview scene and adds a SAVED Canvas controller.
    /// No procedural runtime UI, changes to original scenes or project settings.
    /// </summary>
    public static class AtlasResearchSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";

        [MenuItem("Tools/Medical Atlas/Research/Create Benchmark Scene From Selected Pack")]
        public static void CreateScene()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null ||
                string.IsNullOrEmpty(pack.PackId) ||
                !Regex.IsMatch(pack.PackId, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a valid AnatomyPack asset.", "OK");
                return;
            }
            var diagnostics = AtlasContentValidation.Check(pack);
            if (AtlasContentValidation.HasErrors(diagnostics))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Fix ContentPack errors before research authoring:\n" +
                    string.Join("\n", diagnostics), "OK");
                return;
            }

            var source = SceneFolder + "/" + pack.PackId + "-Preview.unity";
            var target = SceneFolder + "/" + pack.PackId + "-Benchmark.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Create Preview Scene From Selected Pack first.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Benchmark scene already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException("Failed to duplicate Preview scene.");
            try
            {
                AssetDatabase.ImportAsset(target);
                var scene = EditorSceneManager.OpenScene(target);
                var viewer =
                    UnityEngine.Object.FindObjectOfType<AtlasContentPreviewController>();
                if (viewer == null || viewer.ContentPack != pack)
                    throw new InvalidOperationException(
                        "Copied preview is missing the selected pack.");
                var canvas = viewer.GetComponentInChildren<Canvas>(true);
                if (canvas == null)
                    throw new InvalidOperationException(
                        "Preview has no saved Canvas.");
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                    throw new InvalidOperationException("Built-in UI font missing.");

                var holder = new GameObject("Frame Time Research",
                    typeof(AtlasPerformanceRecorder));
                holder.transform.SetParent(viewer.transform, false);
                var rect = Rect("Performance Panel", canvas.transform,
                    new Vector2(700f, 260f), new Vector2(-20f, -20f), true);
                rect.gameObject.AddComponent<Image>().color =
                    new Color(.055f, .095f, .15f, .965f);
                Label("Title", rect, font, 660f, 40f,
                    18f, -12f, 22).text =
                    "Измерение производительности 3D-атласа";
                var status = Label("Capture State", rect, font,
                    660f, 114f, 18f, -56f, 17);
                var begin = Button("Begin", rect, font,
                    "Старт", 18f, -186f, 200f, 48f);
                var end = Button("End", rect, font,
                    "Завершить", 250f, -186f, 200f, 48f);
                var export = Button("Export", rect, font,
                    "Экспорт CSV", 480f, -186f, 200f, 48f);

                holder.GetComponent<AtlasPerformanceRecorder>().Bind(
                    pack.PackId + ".preview", status, begin, end, export);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, target))
                    throw new InvalidOperationException(
                        "Failed to save benchmark scene.");
                Selection.activeGameObject = holder;
                Debug.Log("Medical Atlas: created independent Benchmark scene " +
                    target + ". Original Preview unchanged.");
            }
            catch
            {
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(target);
                throw;
            }
        }

        private static RectTransform Rect(string name, Transform parent,
            Vector2 size, Vector2 position, bool topRight = false)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            var anchor = topRight ? Vector2.one : new Vector2(0f, 1f);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = topRight ? Vector2.one : new Vector2(0f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font,
            float width, float height, float x, float y, int size)
        {
            var rect = Rect(name, parent, new Vector2(width, height),
                new Vector2(x, y));
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Button Button(string name, Transform parent, Font font,
            string caption, float x, float y, float width, float height)
        {
            var rect = Rect(name, parent, new Vector2(width, height),
                new Vector2(x, y));
            rect.gameObject.AddComponent<Image>().color =
                new Color(.11f, .38f, .56f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font,
                width, height, 0, 0, 17);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
