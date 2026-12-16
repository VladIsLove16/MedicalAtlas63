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
    /// Copies the exact authored Comparison viewport to a new scene, adding
    /// serialized task controls. Existing scene, models and prefabs untouched.
    /// </summary>
    public static class AtlasResearchTaskSceneAuthoring
    {
        private const string Scenes = "Assets/Atlas/Content/Scenes";

        [MenuItem("Tools/Medical Atlas/Research/Create Task Protocol Scene")]
        public static void Create()
        {
            var protocol = Selection.activeObject as AtlasResearchTaskProtocolAsset;
            if (protocol == null || !protocol.Validate().IsValid)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a valid Research Task Protocol ScriptableObject.", "OK");
                return;
            }
            if (!Regex.IsMatch(protocol.ProtocolId ?? "",
                @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
                throw new InvalidOperationException("Invalid protocol identifier.");

            var study = protocol.Study;
            var source = Scenes + "/" + study.StudyId + "-Comparison.unity";
            var target = Scenes + "/" + study.StudyId + "-" +
                protocol.ProtocolId + "-TaskProtocol.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Create the source Comparison scene first.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Task scene already exists; no files overwritten:\n" + target,
                    "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException("Could not copy Comparison scene.");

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
                        "Copied scene references the wrong VariationStudy.");

                var canvas = viewer.GetComponentInChildren<Canvas>(true);
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (canvas == null || font == null)
                    throw new InvalidOperationException(
                        "Comparison scene requires a serialized Canvas/uGUI font.");

                var rootGo = new GameObject("Research Task Protocol",
                    typeof(AtlasResearchTaskPanel));
                rootGo.transform.SetParent(viewer.transform, false);

                var card = Rect("Task Protocol Canvas Panel",
                    canvas.transform, 735, 375, -20, 20, true);
                card.gameObject.AddComponent<Image>().color =
                    new Color(0.055f, 0.095f, 0.145f, 0.965f);
                var title = Label("Protocol Title", card, font,
                    695, 36, 16, -12, 21);
                var prompt = Label("Task Prompt", card, font,
                    695, 100, 16, -55, 18);
                var feedback = Label("Task Status", card, font,
                    695, 58, 16, -162, 15);
                var warning = Label("Privacy & Method Warning",
                    card, font, 695, 60, 16, -226, 14);
                warning.color = new Color(1f, 0.83f, 0.46f, 1f);

                var start = Button("Begin", card, font,
                    "Начать", 16, -313, 127, 42);
                var submit = Button("Submit", card, font,
                    "Ответить", 151, -313, 127, 42);
                var next = Button("Next", card, font,
                    "Следующее", 286, -313, 127, 42);
                var abort = Button("Abort", card, font,
                    "Прервать", 421, -313, 127, 42);
                var export = Button("Export CSV", card, font,
                    "CSV", 556, -313, 160, 42);

                rootGo.GetComponent<AtlasResearchTaskPanel>().Bind(
                    viewer, protocol, title, prompt, feedback, warning,
                    start, submit, next, abort, export);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, target))
                    throw new InvalidOperationException(
                        "Failed saving Research Task scene.");
                Selection.activeGameObject = rootGo;
                Debug.Log("Medical Atlas: NEW research task scene: " + target +
                    ". Original Comparison scene and source assets untouched.");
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
            float width, float height, float x, float y, bool topRight = false)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = topRight ? Vector2.one : new Vector2(0, 1);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = topRight ? Vector2.one : new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font,
            float width, float height, float x, float y, int size)
        {
            var rect = Rect(name, parent, width, height, x, y);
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

        private static Button Button(string name, Transform parent,
            Font font, string caption, float x, float y,
            float width, float height)
        {
            var rect = Rect(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.37f, 0.53f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font,
                width, height, 0, 0, 15);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
