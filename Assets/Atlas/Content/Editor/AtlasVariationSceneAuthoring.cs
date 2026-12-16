using System;
using System.Collections.Generic;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates an independent comparison scene from a selected, validated Study.
    /// No runtime UI generation or modification of existing scenes/prefabs.
    /// Left/right objects share coordinates; cameras share pose and use distinct
    /// scene-only culling layers (29 and 30) for split-screen rendering.
    /// </summary>
    public static class AtlasVariationSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";
        private static readonly Color Panel = new Color(0.06f, 0.10f, 0.16f, 0.91f);

        [MenuItem("Tools/Medical Atlas/Content/Create Comparison Scene From Selected Study")]
        public static void CreateScene()
        {
            var study = Selection.activeObject as AtlasVariationStudyAsset;
            if (study == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a VariationStudy asset in Project first.", "OK");
                return;
            }

            var report = study.Validate();
            var errors = new List<string>();
            foreach (var issue in report.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    errors.Add(issue.Code + ": " + issue.Message);
            if (study.LeftPack != null)
                AddPackErrors(study.LeftPack, "LEFT", errors);
            if (study.RightPack != null)
                AddPackErrors(study.RightPack, "RIGHT", errors);
            if (errors.Count > 0)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Study failed validation:\n" + string.Join("\n", errors), "OK");
                return;
            }

            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder("Assets/Atlas/Content", "Scenes");
            string target = SceneFolder + "/" + study.StudyId + "-Comparison.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Comparison scene already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("Atlas Variation Comparison",
                typeof(AtlasVariationComparisonController));
            var orbit = new GameObject("Shared Orbit Center").transform;
            orbit.SetParent(app.transform, false);

            var leftCamera = MakeCamera(app.transform, "Left Camera",
                new Rect(0f, 0f, 0.5f, 1f), 29, true);
            var rightCamera = MakeCamera(app.transform, "Right Camera",
                new Rect(0.5f, 0f, 0.5f, 1f), 30, false);

            var lightGo = new GameObject("Shared Directional Light", typeof(Light));
            lightGo.transform.SetParent(app.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;

            var leftParent = new GameObject("LEFT | Content Instances").transform;
            leftParent.SetParent(app.transform, false);
            var rightParent = new GameObject("RIGHT | Content Instances").transform;
            rightParent.SetParent(app.transform, false);

            var leftInstances = InstantiatePack(study.LeftPack, leftParent, scene, 29);
            var rightInstances = InstantiatePack(study.RightPack, rightParent, scene, 30);

            var canvasGo = new GameObject("Variation Canvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(app.transform, false);
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.35f;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Unity built-in UI font unavailable.");

            // Two independently named panes but a single synchronized selection.
            var leftTitle = Label("Left Variant Title", canvasGo.transform, font,
                800, 54, 25, -20, 25);
            var rightTitle = Label("Right Variant Title", canvasGo.transform, font,
                800, 54, 1040, -20, 25);

            var card = RectObject("Selected Correspondence", canvasGo.transform,
                720, 230, 20, -90);
            card.gameObject.AddComponent<Image>().color = Panel;
            var details = Label("Editorial Annotation", card, font,
                680, 205, 20, -12, 16);

            var controlCard = RectObject("Comparison Controls", canvasGo.transform,
                720, 135, 20, -330);
            controlCard.gameObject.AddComponent<Image>().color = Panel;
            var instructions = Label("Instructions", controlCard, font,
                675, 90, 20, -10, 15);

            var previous = MakeButton("Previous", canvasGo.transform, font,
                "Previous", 20, -485, 132, 45);
            var next = MakeButton("Next", canvasGo.transform, font,
                "Next", 165, -485, 132, 45);
            var diff = MakeButton("Differences", canvasGo.transform, font,
                "Differences", 310, -485, 175, 45);
            var isolate = MakeButton("Isolate", canvasGo.transform, font,
                "Isolate", 500, -485, 112, 45);
            var reset = MakeButton("Reset", canvasGo.transform, font,
                "Reset", 625, -485, 112, 45);

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem),
                typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(app.transform, false);

            app.GetComponent<AtlasVariationComparisonController>().Bind(study,
                leftInstances, rightInstances, leftCamera, rightCamera, orbit,
                leftTitle, rightTitle, details, instructions,
                previous, next, diff, isolate, reset);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, target))
                throw new InvalidOperationException("Could not save comparison scene.");
            Selection.activeGameObject = app;
            Debug.Log("Medical Atlas: NEW comparison scene authored at " + target +
                ". No existing scene/prefab/content asset was overwritten.");
        }

        private static void AddPackErrors(AtlasAnatomyPack pack,
            string side, List<string> errors)
        {
            foreach (var line in AtlasContentValidation.Check(pack))
                if (line.StartsWith("ERROR ", StringComparison.Ordinal))
                    errors.Add(side + ": " + line);
        }

        private static Camera MakeCamera(Transform parent, string name,
            Rect viewport, int layer, bool audio)
        {
            var go = audio
                ? new GameObject(name, typeof(Camera), typeof(AudioListener))
                : new GameObject(name, typeof(Camera));
            go.transform.SetParent(parent, false);
            if (audio) go.tag = "MainCamera";
            var camera = go.GetComponent<Camera>();
            camera.rect = viewport;
            camera.cullingMask = 1 << layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.14f, 0.20f);
            camera.fieldOfView = 58f;
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 300f;
            return camera;
        }

        private static AtlasStandObject[] InstantiatePack(AtlasAnatomyPack pack,
            Transform parent, Scene scene, int layer)
        {
            var result = new List<AtlasStandObject>();
            foreach (var entry in pack.Entries)
            {
                if (entry == null || entry.Kind != AtlasAnatomyKind.Structure) continue;
                if (entry.Prefab == null)
                    throw new InvalidOperationException("Unbound prefab " + entry.Id);
                var go = PrefabUtility.InstantiatePrefab(entry.Prefab, scene) as GameObject;
                if (go == null)
                    throw new InvalidOperationException("Cannot create " + entry.Id);
                go.name = entry.Id + " | " + pack.PackId;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = entry.EditorPlacement;
                SetLayerRecursively(go.transform, layer);
                var binding = go.GetComponent<AtlasStandObject>();
                if (binding == null || binding.StructureId != entry.Id)
                    throw new InvalidOperationException("Prefab binding mismatch " + entry.Id);
                result.Add(binding);
            }
            return result.ToArray();
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root) SetLayerRecursively(child, layer);
        }

        private static RectTransform RectObject(string name, Transform parent,
            float width, float height, float x, float y)
        {
            var obj = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            obj.SetParent(parent, false);
            obj.anchorMin = new Vector2(0f, 1f);
            obj.anchorMax = new Vector2(0f, 1f);
            obj.pivot = new Vector2(0f, 1f);
            obj.anchoredPosition = new Vector2(x, y);
            obj.sizeDelta = new Vector2(width, height);
            return obj;
        }

        private static Text Label(string name, Transform parent, Font font,
            float width, float height, float x, float y, int size)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = TextAnchor.UpperLeft;
            label.color = Color.white;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        private static Button MakeButton(string name, Transform parent, Font font,
            string text, float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.37f, 0.54f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font, width, height, 0f, 0f, 15);
            label.text = text;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
