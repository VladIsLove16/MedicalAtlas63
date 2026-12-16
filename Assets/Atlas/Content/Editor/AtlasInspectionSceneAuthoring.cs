using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Inspection;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a new inspection scene by COPYING the selected pack's existing
    /// Preview scene. All Canvas, buttons, slider, markers and line are saved
    /// as ordinary editable scene objects. Existing scenes/prefabs untouched.
    /// </summary>
    public static class AtlasInspectionSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";
        private const string MaterialFolder = "Assets/Atlas/Inspection/Materials";
        private const string RulerMaterial = MaterialFolder + "/InspectionRuler.mat";

        [MenuItem("Tools/Medical Atlas/Content/Create Inspection Scene From Selected Pack")]
        public static void CreateScene()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select an AtlasAnatomyPack in the Project window.", "OK");
                return;
            }
            if (string.IsNullOrEmpty(pack.PackId) ||
                !Regex.IsMatch(pack.PackId, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Content Pack must have a filename-safe identifier.", "OK");
                return;
            }
            var diagnostics = AtlasContentValidation.Check(pack);
            if (AtlasContentValidation.HasErrors(diagnostics))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Pack must pass metadata/prefab validation:\n" +
                    string.Join("\n", diagnostics), "OK");
                return;
            }

            var source = SceneFolder + "/" + pack.PackId + "-Preview.unity";
            var target = SceneFolder + "/" + pack.PackId + "-Inspection.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "First create the Preview scene with Tools > Medical Atlas > " +
                    "Content > Create Preview Scene From Selected Pack.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Inspection scene already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException("Failed to duplicate Preview scene.");
            AssetDatabase.ImportAsset(target);
            var scene = EditorSceneManager.OpenScene(target);
            var viewer = UnityEngine.Object.FindObjectOfType<AtlasContentPreviewController>();
            if (viewer == null || viewer.ContentPack != pack)
                throw new InvalidOperationException(
                    "Copied Preview scene has no matching content controller.");

            var camera = viewer.GetComponentInChildren<Camera>(true);
            var canvas = viewer.GetComponentInChildren<Canvas>(true);
            var models = viewer.GetComponentsInChildren<AtlasStandObject>(true);
            if (camera == null || canvas == null || models.Length == 0)
                throw new InvalidOperationException("Preview has no camera, canvas or models.");

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Unity built-in Canvas font unavailable.");
            var material = FindOrCreateRulerMaterial();

            var root = new GameObject("Inspection Tool Scene Objects",
                typeof(AtlasInspectionOverlay));
            root.transform.SetParent(viewer.transform, false);
            var markerOne = Marker("Measurement Marker A", root.transform, material);
            var markerTwo = Marker("Measurement Marker B", root.transform, material);

            var lineGo = new GameObject("Straight Ruler Line", typeof(LineRenderer));
            lineGo.transform.SetParent(root.transform, false);
            var line = lineGo.GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = 0.023f;
            line.numCapVertices = 5;
            line.sharedMaterial = material;
            line.enabled = false;

            var panel = RectObject("Inspection Canvas Panel", canvas.transform,
                660, 420, 20, 20, bottomLeft: true);
            panel.gameObject.AddComponent<Image>().color =
                new Color(0.055f, 0.095f, 0.15f, 0.96f);
            Label("Heading", panel, font, 630, 36, 16, -12, 21).text =
                "Исследование модели · DEMO / масштаб требует проверки";

            var groups = Label("Layer Label", panel, font,
                630, 56, 16, -54, 16);
            var calibration = Label("Calibration Warning", panel, font,
                630, 62, 16, -113, 15);
            var measurement = Label("Ruler Reading", panel, font,
                630, 89, 16, -179, 15);
            var opacity = Label("Opacity Label", panel, font,
                630, 30, 16, -271, 15);

            var prev = Button("Previous Group", panel, font,
                "◀ Слой", 15, -309, 95, 37);
            var next = Button("Next Group", panel, font,
                "Слой ▶", 118, -309, 95, 37);
            var toggle = Button("Toggle Group", panel, font,
                "Вкл./выкл.", 221, -309, 138, 37);
            var isolate = Button("Isolate Group", panel, font,
                "Слой отдельно", 367, -309, 130, 37);
            var showAll = Button("Show All Groups", panel, font,
                "Все слои", 505, -309, 138, 37);
            var measure = Button("Toggle Measurement", panel, font,
                "Линейка ВКЛ/ВЫКЛ", 15, -365, 170, 38);
            var clear = Button("Clear Measurement", panel, font,
                "Очистить", 195, -365, 130, 38);
            var sliderRoot = RectObject("Opacity Slider", panel,
                305, 24, 340, -373);
            sliderRoot.gameObject.AddComponent<Image>().color =
                new Color(0.11f, 0.37f, 0.52f, 0.6f);
            var slider = sliderRoot.gameObject.AddComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0.2f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.value = 1f;
            var fill = RectObject("Fill", sliderRoot, 290, 12, 8, 6);
            fill.gameObject.AddComponent<Image>().color =
                new Color(0.36f, 0.79f, 0.93f);
            slider.fillRect = fill;

            root.GetComponent<AtlasInspectionOverlay>().Bind(
                viewer, camera, models, markerOne, markerTwo, line,
                groups, calibration, measurement, opacity,
                prev, next, toggle, isolate, showAll, measure, clear, slider);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, target))
                throw new InvalidOperationException("Failed to save Inspection scene.");
            Selection.activeGameObject = root;
            Debug.Log("Medical Atlas: created separate inspection scene: " + target +
                ". Existing Preview, prefabs and Content Pack were not overwritten.");
        }

        private static Material FindOrCreateRulerMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(RulerMaterial);
            if (material != null) return material;
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Atlas/Inspection", "Materials");
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null)
                throw new InvalidOperationException(
                    "No URP/Unlit shader available for measurement markers.");
            material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(1f, 0.87f, 0.2f));
            else if (material.HasProperty("_Color"))
                material.SetColor("_Color", new Color(1f, 0.87f, 0.2f));
            AssetDatabase.CreateAsset(material, RulerMaterial);
            return material;
        }

        private static Transform Marker(string name, Transform parent, Material material)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = name;
            marker.transform.SetParent(parent, false);
            marker.transform.localScale = Vector3.one * 0.075f;
            marker.GetComponent<Renderer>().sharedMaterial = material;
            var collider = marker.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
            marker.SetActive(false);
            return marker.transform;
        }

        private static RectTransform RectObject(string name, Transform parent,
            float width, float height, float x, float y, bool bottomLeft = false)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            var anchor = bottomLeft ? new Vector2(0f, 0f) : new Vector2(0f, 1f);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0f, bottomLeft ? 0f : 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font,
            float width, float height, float x, float y, int size)
        {
            var rect = RectObject(name, parent, width, height, x, y);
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
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.09f, 0.37f, 0.53f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font, width, height, 0f, 0f, 14);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
