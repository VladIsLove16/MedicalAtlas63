using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Atlas.Clipping;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a new two-viewport cutting-plane scene by copying a previously
    /// validated Comparison scene. Neither the old Comparison scene nor its
    /// model prefabs, serialized materials or shader assets are overwritten.
    /// </summary>
    public static class AtlasSynchronizedClippingSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";
        private const string MaterialsFolder = "Assets/Atlas/Clipping/Materials";
        private const string FrameMaterialPath =
            MaterialsFolder + "/ClippingPlaneFrame.mat";
        private const int LeftLayer = 29;
        private const int RightLayer = 30;

        [MenuItem("Tools/Medical Atlas/Content/Create Synchronized Clipping Scene From Selected Study")]
        public static void CreateScene()
        {
            var study = Selection.activeObject as AtlasVariationStudyAsset;
            if (study == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a VariationStudy asset in the Project window.", "OK");
                return;
            }
            if (string.IsNullOrEmpty(study.StudyId) ||
                !Regex.IsMatch(study.StudyId, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "The Study needs a stable filename-safe ID.", "OK");
                return;
            }

            var problems = new List<string>();
            var report = study.Validate();
            foreach (var issue in report.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    problems.Add(issue.ToString());
            if (study.LeftPack != null)
                AddPackErrors(study.LeftPack, "LEFT", problems);
            if (study.RightPack != null)
                AddPackErrors(study.RightPack, "RIGHT", problems);
            if (report.IsValid)
            {
                var clipReport = AtlasSynchronizedClipping.Validate(
                    study.LeftPack.BuildGraph(), study.RightPack.BuildGraph(),
                    study.RegionId);
                foreach (var issue in clipReport.Issues)
                    problems.Add(issue.ToString());
            }
            if (problems.Count != 0)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Cannot author synchronized clipping:\n" +
                    string.Join("\n", problems), "OK");
                return;
            }

            var source = SceneFolder + "/" + study.StudyId + "-Comparison.unity";
            var target = SceneFolder + "/" + study.StudyId +
                "-SynchronizedClipping.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "First create the standard Comparison scene using " +
                    "Tools > Medical Atlas > Content > " +
                    "Create Comparison Scene From Selected Study.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Synchronized Clipping scene already exists and will NOT " +
                    "be overwritten:\n" + target, "OK");
                return;
            }

            var shader = Shader.Find("MedicalAtlas/URP/ClippedSurface");
            if (shader == null || !shader.isSupported)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "The required URP clipping shader is unavailable on this " +
                    "platform. Check Unity Console shader import errors.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException(
                    "Failed to make an independent Comparison scene copy.");

            try
            {
                AssetDatabase.ImportAsset(target);
                var scene = EditorSceneManager.OpenScene(target);
                var viewer =
                    UnityEngine.Object.FindObjectOfType<AtlasVariationComparisonController>();
                if (viewer == null || viewer.Study != study)
                    throw new InvalidOperationException(
                        "Copied scene does not reference the chosen VariationStudy.");

                var canvas = viewer.GetComponentInChildren<Canvas>(true);
                if (canvas == null || viewer.LeftCamera == null ||
                    viewer.RightCamera == null)
                    throw new InvalidOperationException(
                        "Comparison scene must contain both cameras and one Canvas.");

                var left = CopyModelRefs(viewer.LeftInstances, LeftLayer);
                var right = CopyModelRefs(viewer.RightInstances, RightLayer);
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                    throw new InvalidOperationException(
                        "Unity built-in UI font is unavailable.");
                var frameMaterial = FindOrCreateFrameMaterial();

                var root = new GameObject("Synchronized Plane Tools",
                    typeof(AtlasSynchronizedClippingPanel));
                root.transform.SetParent(viewer.transform, false);

                // Two visually identical frame objects in the SAME world plane,
                // but each viewport culls only its own renderer layer.
                var leftFrame = MakePlaneFrame("Left Plane Outline", root.transform,
                    LeftLayer, frameMaterial);
                var rightFrame = MakePlaneFrame("Right Plane Outline", root.transform,
                    RightLayer, frameMaterial);

                var panel = RectObject("Synchronized Cutting Plane Canvas",
                    canvas.transform, 742f, 388f, -24f, -92f, true);
                panel.gameObject.AddComponent<Image>().color =
                    new Color(0.055f, 0.095f, 0.15f, 0.965f);
                Label("Title", panel, font, 704f, 42f, 17f, -12f, 21).text =
                    "Общий 3D-срез двух вариантов";
                var status = Label("One Plane State", panel, font,
                    704f, 91f, 17f, -60f, 17);
                var warning = Label("Clipping Limits", panel, font,
                    704f, 93f, 17f, -153f, 15);
                warning.color = new Color(1f, 0.83f, 0.46f, 1f);

                var x = MakeButton("Axis X", panel, font,
                    "X", 17f, -254f, 90f, 42f);
                var y = MakeButton("Axis Y", panel, font,
                    "Y", 115f, -254f, 90f, 42f);
                var z = MakeButton("Axis Z", panel, font,
                    "Z", 213f, -254f, 90f, 42f);
                var flip = MakeButton("Flip Clipping Side", panel, font,
                    "Сторона ↔", 312f, -254f, 175f, 42f);
                var toggle = MakeButton("Toggle Shared Plane", panel, font,
                    "Вкл. / выкл.", 496f, -254f, 223f, 42f);
                Label("Offset Label", panel, font, 185f, 38f,
                    17f, -307f, 15).text = "Сдвиг общей плоскости:";
                var slider = MakeSlider("Shared Plane Offset",
                    panel, 220f, -305f, 365f, 32f);
                var reset = MakeButton("Reset Shared Plane", panel, font,
                    "Сброс сечения", 596f, -305f, 123f, 38f);

                root.GetComponent<AtlasSynchronizedClippingPanel>().Bind(
                    viewer, left, right, shader, leftFrame, rightFrame,
                    status, warning, x, y, z, flip, toggle, reset, slider);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, target))
                    throw new InvalidOperationException(
                        "Failed to save synchronized Clipping scene.");
                AssetDatabase.SaveAssets();
                Selection.activeGameObject = root;
                Debug.Log("Medical Atlas: new synchronized slicing scene: " +
                    target + ". Original Variation/Comparison content was untouched.");
            }
            catch
            {
                // A failed authoring attempt must not leave a deceptive,
                // half-generated comparison scene on disk.
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(target);
                throw;
            }
        }

        private static void AddPackErrors(
            AtlasAnatomyPack pack, string side, List<string> errors)
        {
            foreach (var line in AtlasContentValidation.Check(pack))
                if (line.StartsWith("ERROR ", StringComparison.Ordinal))
                    errors.Add(side + ": " + line);
        }

        private static AtlasStandObject[] CopyModelRefs(
            IReadOnlyList<AtlasStandObject> source, int requiredLayer)
        {
            if (source == null || source.Count == 0)
                throw new InvalidOperationException("Empty comparison viewport.");
            var result = new AtlasStandObject[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                var model = source[i];
                if (model == null || model.gameObject.layer != requiredLayer)
                    throw new InvalidOperationException(
                        "Comparison model has the wrong viewport layer.");
                result[i] = model;
            }
            return result;
        }

        private static LineRenderer MakePlaneFrame(
            string name, Transform parent, int layer, Material material)
        {
            var obj = new GameObject(name, typeof(LineRenderer));
            obj.layer = layer;
            obj.transform.SetParent(parent, false);
            var renderer = obj.GetComponent<LineRenderer>();
            renderer.useWorldSpace = true;
            renderer.loop = true;
            renderer.positionCount = 4;
            renderer.startWidth = 0.018f;
            renderer.endWidth = 0.018f;
            renderer.numCornerVertices = 2;
            renderer.numCapVertices = 2;
            renderer.sharedMaterial = material;
            renderer.enabled = false;
            return renderer;
        }

        private static Material FindOrCreateFrameMaterial()
        {
            var asset =
                AssetDatabase.LoadAssetAtPath<Material>(FrameMaterialPath);
            if (asset != null) return asset;
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
                AssetDatabase.CreateFolder(
                    "Assets/Atlas/Clipping", "Materials");
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                throw new InvalidOperationException(
                    "URP Unlit shader not available for plane guides.");
            var material = new Material(shader);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor",
                    new Color(0.96f, 0.85f, 0.25f, 1f));
            AssetDatabase.CreateAsset(material, FrameMaterialPath);
            return material;
        }

        private static RectTransform RectObject(
            string name, Transform parent, float width,
            float height, float x, float y, bool topRight = false)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = topRight ? Vector2.one : new Vector2(0f, 1f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = topRight ? Vector2.one : new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        private static Text Label(
            string name, Transform parent, Font font,
            float width, float height, float x, float y, int size)
        {
            var rect = RectObject(name, parent, width, height, x, y);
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

        private static Button MakeButton(
            string name, Transform parent, Font font,
            string caption, float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.37f, 0.53f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            var text = Label("Caption", rect, font,
                width, height, 0f, 0f, 15);
            text.text = caption;
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private static Slider MakeSlider(
            string name, Transform parent,
            float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.20f, 0.30f, 1f);
            var slider = rect.gameObject.AddComponent<Slider>();

            var fillArea = RectObject("Fill Area", rect,
                width - 18f, height - 12f, 9f, -6f);
            var fill = RectObject("Fill", fillArea,
                width - 18f, height - 12f, 0f, 0f);
            fill.gameObject.AddComponent<Image>().color =
                new Color(0.28f, 0.68f, 0.89f, 1f);
            slider.fillRect = fill;

            var handleArea = RectObject("Handle Slide Area", rect,
                width - 18f, height, 9f, 0f);
            var handle = RectObject("Handle", handleArea,
                18f, height, (width - 18f) / 2f, -height / 2f);
            handle.anchorMin = new Vector2(0.5f, 0.5f);
            handle.anchorMax = new Vector2(0.5f, 0.5f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.anchoredPosition = Vector2.zero;
            var handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = new Color(0.98f, 0.90f, 0.58f, 1f);
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = -1f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.value = 0f;
            return slider;
        }
    }
}
