using System;
using System.Text.RegularExpressions;
using Atlas.Clipping;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a NEW, version-controlled clipping scene from the selected
    /// Content Pack's Preview scene. Runtime does not instantiate any UI,
    /// cameras, materials, frames or model prefabs.
    /// </summary>
    public static class AtlasClippingSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";
        private const string MaterialsFolder = "Assets/Atlas/Clipping/Materials";
        private const string FrameMaterialPath =
            MaterialsFolder + "/ClippingPlaneFrame.mat";

        [MenuItem("Tools/Medical Atlas/Content/Create Clipping Scene From Selected Pack")]
        public static void CreateScene()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select an AtlasAnatomyPack asset first.", "OK");
                return;
            }
            if (string.IsNullOrEmpty(pack.PackId) ||
                !Regex.IsMatch(pack.PackId, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Pack needs a stable filename-safe ID.", "OK");
                return;
            }
            var diagnostics = AtlasContentValidation.Check(pack);
            if (AtlasContentValidation.HasErrors(diagnostics))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Content Pack must pass validation before creating a scene:\n" +
                    string.Join("\n", diagnostics), "OK");
                return;
            }

            var source = SceneFolder + "/" + pack.PackId + "-Preview.unity";
            var target = SceneFolder + "/" + pack.PackId + "-Clipping.unity";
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
                    "Clipping scene already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            var shader = Shader.Find("MedicalAtlas/URP/ClippedSurface");
            if (shader == null || !shader.isSupported)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "ClippedSurface URP shader is not available on this platform. " +
                    "Review Console shader import errors before creating a scene.",
                    "OK");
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

            var canvas = viewer.GetComponentInChildren<Canvas>(true);
            var models = viewer.GetComponentsInChildren<AtlasStandObject>(true);
            if (canvas == null || models.Length == 0)
                throw new InvalidOperationException(
                    "Preview scene is missing Canvas or 3D model bindings.");

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Built-in uGUI font unavailable.");
            var material = FindOrCreateFrameMaterial();

            var root = new GameObject("Clipping Tools",
                typeof(AtlasClippingPanel));
            root.transform.SetParent(viewer.transform, false);

            var frameGo = new GameObject(
                "Authored Clipping Plane Frame", typeof(LineRenderer));
            frameGo.transform.SetParent(root.transform, false);
            var frame = frameGo.GetComponent<LineRenderer>();
            frame.useWorldSpace = true;
            frame.loop = true;
            frame.positionCount = 4;
            frame.startWidth = 0.020f;
            frame.endWidth = 0.020f;
            frame.numCornerVertices = 2;
            frame.numCapVertices = 2;
            frame.sharedMaterial = material;
            frame.enabled = false;

            var card = RectObject("Plane Cutting Panel", canvas.transform,
                640, 386, -20, -20, topRight: true);
            card.gameObject.AddComponent<Image>().color =
                new Color(0.055f, 0.095f, 0.145f, 0.965f);
            Label("Heading", card, font, 608, 40, 16, -12, 21).text =
                "3D-сечение · плоскость отсечения";
            var status = Label("Plane State", card, font, 608, 96, 16, -60, 16);
            var warning = Label("Safety Warning", card, font,
                608, 90, 16, -160, 14);
            warning.color = new Color(1f, 0.82f, 0.46f, 1f);

            var x = MakeButton("Axis X", card, font,
                "X", 16, -249, 86, 40);
            var y = MakeButton("Axis Y", card, font,
                "Y", 114, -249, 86, 40);
            var z = MakeButton("Axis Z", card, font,
                "Z", 212, -249, 86, 40);
            var flip = MakeButton("Invert Side", card, font,
                "Сторона ↔", 312, -249, 145, 40);
            var toggle = MakeButton("Enable Clipping", card, font,
                "Вкл./выкл.", 470, -249, 152, 40);

            Label("Offset Caption", card, font, 185, 32, 16, -300, 15).text =
                "Сдвиг плоскости:";
            var slider = MakeSlider("Plane Offset", card, 390, -305, 230, 32);
            var reset = MakeButton("Reset Plane", card, font,
                "Сброс / исходный вид", 16, -342, 255, 35);

            root.GetComponent<AtlasClippingPanel>().Bind(
                viewer, models, shader, frame, status, warning,
                x, y, z, flip, toggle, reset, slider);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, target))
                throw new InvalidOperationException("Could not save Clipping scene.");
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            Debug.Log("Medical Atlas: NEW clipping scene created at " + target +
                ". Source Preview/Prefabs/Materials were not overwritten. " +
                "This is open-surface clipping, not closed mesh slicing.");
        }

        private static Material FindOrCreateFrameMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(FrameMaterialPath);
            if (material != null) return material;
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
                AssetDatabase.CreateFolder("Assets/Atlas/Clipping", "Materials");
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                throw new InvalidOperationException(
                    "URP Unlit shader required for the plane outline.");
            material = new Material(shader);
            var color = new Color(0.95f, 0.82f, 0.19f, 1f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, FrameMaterialPath);
            return material;
        }

        private static RectTransform RectObject(string name, Transform parent,
            float width, float height, float x, float y, bool topRight = false)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            var anchor = topRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = topRight ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font,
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

        private static Button MakeButton(string name, Transform parent, Font font,
            string caption, float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.37f, 0.53f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Caption", rect, font, width, height,
                0f, 0f, 14);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private static Slider MakeSlider(string name, Transform parent,
            float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.10f, 0.20f, 0.30f);
            var slider = rect.gameObject.AddComponent<Slider>();
            var fill = RectObject("Fill", rect,
                width - 12, height - 12, 6, -6);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.pivot = new Vector2(0.5f, 0.5f);
            fill.offsetMin = new Vector2(6f, 6f);
            fill.offsetMax = new Vector2(-6f, -6f);
            fill.gameObject.AddComponent<Image>().color =
                new Color(0.38f, 0.78f, 0.89f);
            slider.fillRect = fill;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = -1f;
            slider.maxValue = 1f;
            slider.value = 0f;
            return slider;
        }
    }
}
