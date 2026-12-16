using System;
using System.Text.RegularExpressions;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Research;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates separate benchmark copies of each already-authored visualization
    /// scene. Does NOT replace any demo, comparison, registration, material,
    /// prefab, source data or ProjectSettings object.
    /// </summary>
    public static class AtlasResearchBenchmarkSceneAuthoring
    {
        private const string Scenes = "Assets/Atlas/Content/Scenes";

        [MenuItem("Tools/Medical Atlas/Research/Create Comparison Benchmark Scene")]
        public static void Comparison() =>
            Create("Comparison", "BenchmarkComparison", "comparison");

        [MenuItem("Tools/Medical Atlas/Research/Create Shared Clipping Benchmark Scene")]
        public static void SharedClipping() =>
            Create("SynchronizedClipping", "BenchmarkClipping",
                "synchronized_clipping");

        [MenuItem("Tools/Medical Atlas/Research/Create Registered Clipping Benchmark Scene")]
        public static void RegisteredClipping() =>
            Create("RegisteredClipping", "BenchmarkRegistered",
                "registered_clipping");

        private static void Create(string sourceSuffix,
            string outputSuffix, string condition)
        {
            var study = Selection.activeObject as AtlasVariationStudyAsset;
            if (study == null || !study.Validate().IsValid)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a valid VariationStudy in Project.", "OK");
                return;
            }
            if (string.IsNullOrEmpty(study.StudyId) ||
                !Regex.IsMatch(study.StudyId,
                    @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
                throw new InvalidOperationException("Invalid Study identifier.");

            var source = Scenes + "/" + study.StudyId +
                "-" + sourceSuffix + ".unity";
            var target = Scenes + "/" + study.StudyId +
                "-" + outputSuffix + ".unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "First create the original '" + sourceSuffix +
                    "' scene for this VariationStudy.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Benchmark scene exists; no assets were overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException(
                    "Failed to make an independent benchmark scene copy.");

            try
            {
                AssetDatabase.ImportAsset(target);
                var scene = EditorSceneManager.OpenScene(target);
                AtlasVariationComparisonController viewer = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    viewer = root.GetComponentInChildren<
                        AtlasVariationComparisonController>(true);
                    if (viewer != null) break;
                }
                if (viewer == null || viewer.Study != study)
                    throw new InvalidOperationException(
                        "Copied scene is not the selected VariationStudy.");

                var canvas = viewer.GetComponentInChildren<Canvas>(true);
                if (canvas == null)
                    throw new InvalidOperationException(
                        "Copied comparison has no serialized Canvas.");

                var font = Resources.GetBuiltinResource<Font>(
                    "LegacyRuntime.ttf");
                if (font == null)
                    throw new InvalidOperationException(
                        "Built-in UI font missing.");

                // Do not cover the previous registered-scene evidence banner.
                // This is a new scene-only adjustment; originals remain intact.
                if (condition == "registered_clipping")
                {
                    var footer = FindChildByName(
                        canvas.transform, "Registration Evidence Footer");
                    if (footer != null)
                    {
                        var rect = footer.GetComponent<RectTransform>();
                        if (rect != null)
                            rect.anchoredPosition = new Vector2(0f, 335f);
                    }
                }

                var rootGo = new GameObject("Research Benchmark Controls",
                    typeof(AtlasResearchBenchmarkPanel));
                rootGo.transform.SetParent(viewer.transform, false);

                var panel = RectObject("Benchmark Canvas Panel",
                    canvas.transform, 635f, 300f, 22f, 18f);
                panel.gameObject.AddComponent<Image>().color =
                    new Color(0.055f, 0.095f, 0.145f, 0.97f);
                var heading = Label("Title", panel, font,
                    600f, 32f, 17f, -12f, 20);
                heading.text = "Исследовательский замер: " + condition;
                var status = Label("Recording Status", panel, font,
                    600f, 80f, 17f, -55f, 15);
                var stats = Label("Frame Metrics", panel, font,
                    600f, 68f, 17f, -137f, 15);
                var warning = Label("Benchmark Warning", panel, font,
                    600f, 48f, 17f, -207f, 13);
                warning.color = new Color(1f, 0.82f, 0.46f);

                var begin = Button("Begin", panel, font, "Старт",
                    17f, -257f, 127f, 38f);
                var stop = Button("Stop", panel, font, "Стоп",
                    153f, -257f, 127f, 38f);
                var clear = Button("Clear", panel, font, "Сброс",
                    290f, -257f, 127f, 38f);
                var save = Button("Export", panel, font, "CSV",
                    427f, -257f, 188f, 38f);

                rootGo.GetComponent<AtlasResearchBenchmarkPanel>().Bind(
                    viewer, condition, status, stats, warning,
                    begin, stop, clear, save);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, target))
                    throw new InvalidOperationException(
                        "Failed to save benchmark scene.");
                Selection.activeGameObject = rootGo;
                Debug.Log("Medical Atlas: NEW benchmark scene: " + target +
                    ". Original scene unchanged; CSV export is opt-in in Play.");
            }
            catch
            {
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(target);
                throw;
            }
        }

        private static Transform FindChildByName(
            Transform root, string desired)
        {
            foreach (Transform child in root)
            {
                if (child.name == desired) return child;
                var found = FindChildByName(child, desired);
                if (found != null) return found;
            }
            return null;
        }

        private static RectTransform RectObject(
            string name, Transform parent, float width,
            float height, float x, float y)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Text Label(string name, Transform parent,
            Font font, float width, float height, float x, float y,
            int size)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            // Child label inside bottom-left anchored panel: x/y here are
            // converted to top-left distance for predictable scene authoring.
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = Color.white;
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        private static Button Button(string name, Transform parent,
            Font font, string caption, float x, float y,
            float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.37f, 0.53f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font,
                width, height, 0f, 0f, 14);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
