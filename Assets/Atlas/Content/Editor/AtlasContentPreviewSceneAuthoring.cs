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
    /// Creates a NEW, saved synthetic/preview scene; never modifies an existing
    /// anatomy scene, atlas prefab, or the user's selected Content Pack.
    /// </summary>
    public static class AtlasContentPreviewSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";
        private static readonly Color Panel = new Color(0.055f, 0.095f, 0.145f, 0.97f);
        private static readonly Color TextColor = new Color(0.96f, 0.98f, 1f);
        private static readonly Color ButtonColor = new Color(0.10f, 0.37f, 0.54f);

        [MenuItem("Tools/Medical Atlas/Content/Create Preview Scene From Selected Pack")]
        public static void CreateScene()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select an AnatomyPack asset in the Project window.", "OK");
                return;
            }

            var findings = AtlasContentValidation.Check(pack);
            if (AtlasContentValidation.HasErrors(findings))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Content Pack is invalid. Run Tools > Medical Atlas > Content > " +
                    "Validate Selected Pack before creating the scene.\n\n" +
                    string.Join("\n", findings), "OK");
                return;
            }

            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder("Assets/Atlas/Content", "Scenes");
            string target = SceneFolder + "/" + pack.PackId + "-Preview.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Preview scene already exists. It will NOT be overwritten:\n" + target,
                    "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("Atlas Content Preview",
                typeof(AtlasContentPreviewController));
            var orbit = new GameObject("Orbit Center").transform;
            orbit.position = Vector3.zero;
            orbit.SetParent(app.transform, true);

            var cameraObject = new GameObject("Preview Camera", typeof(Camera),
                typeof(AudioListener));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(app.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.14f, 0.20f);
            camera.fieldOfView = 58f;
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 300f;

            var lightObject = new GameObject("Key Light", typeof(Light));
            lightObject.transform.rotation = Quaternion.Euler(38f, -32f, 0f);
            lightObject.transform.SetParent(app.transform, true);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.45f;

            var modelsParent = new GameObject("Content Instances").transform;
            modelsParent.SetParent(app.transform, false);
            var models = new List<AtlasStandObject>();
            foreach (var entry in pack.Entries)
            {
                if (entry == null || entry.Kind != AtlasAnatomyKind.Structure) continue;
                if (entry.Prefab == null)
                    throw new InvalidOperationException("Validated pack has missing prefab: " + entry.Id);
                var instance = PrefabUtility.InstantiatePrefab(entry.Prefab, scene) as GameObject;
                if (instance == null)
                    throw new InvalidOperationException("Prefab instantiation failed: " + entry.Id);
                instance.name = entry.Id + " (Preview Instance)";
                instance.transform.SetParent(modelsParent, false);
                instance.transform.localPosition = entry.EditorPlacement;
                var binding = instance.GetComponent<AtlasStandObject>();
                if (binding == null)
                    throw new InvalidOperationException("Validated prefab has no AtlasStandObject: " +
                        entry.Id);
                models.Add(binding);
            }

            // Everything below becomes serialized GameObjects in the scene.
            var canvasObject = new GameObject("Preview Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(app.transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.3f;

            var card = Rect("Preview Controls", canvasObject.transform,
                new Vector2(520, 525), new Vector2(20, -20));
            card.gameObject.AddComponent<Image>().color = Panel;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Built-in uGUI font unavailable.");

            var heading = Label("Heading", card, font, 470, 72, 20, -20, 19);
            var selected = Label("Selected Structure", card, font, 470, 195, 20, -103, 17);
            var help = Label("Interaction Help", card, font, 470, 55, 20, -310, 15);
            var previous = MakeButton("Previous", card, font, "Previous", 20, -390, 147, 45);
            var next = MakeButton("Next", card, font, "Next", 190, -390, 147, 45);
            var visibility = MakeButton("Visibility", card, font, "Hide / Show", 20, -450, 147, 45);
            var isolate = MakeButton("Isolate", card, font, "Isolate", 190, -450, 147, 45);
            var all = MakeButton("Show All", card, font, "Show All", 357, -390, 143, 45);
            var reset = MakeButton("Reset", card, font, "Reset", 357, -450, 143, 45);

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem),
                typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(app.transform, false);

            app.GetComponent<AtlasContentPreviewController>().Bind(
                pack, models.ToArray(), camera, orbit, heading, selected, help,
                previous, next, visibility, isolate, all, reset);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, target))
                throw new InvalidOperationException("Could not save preview scene: " + target);

            Selection.activeGameObject = app;
            Debug.Log("Medical Atlas: preview scene created at " + target +
                ". Test content only. Existing scenes/prefabs untouched.");
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 size,
            Vector2 location)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = location;
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font, float width,
            float height, float left, float top, int size)
        {
            var root = Rect(name, parent, new Vector2(width, height), new Vector2(left, top));
            var text = root.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = TextColor;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Button MakeButton(string name, Transform parent, Font font,
            string caption, float x, float y, float width, float height)
        {
            var root = Rect(name, parent, new Vector2(width, height), new Vector2(x, y));
            root.gameObject.AddComponent<Image>().color = ButtonColor;
            var button = root.gameObject.AddComponent<Button>();
            var label = Label("Caption", root, font, width, height, 0, 0, 15);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
