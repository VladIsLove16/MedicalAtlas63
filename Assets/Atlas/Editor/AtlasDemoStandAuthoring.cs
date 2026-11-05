using System;
using System.Collections.Generic;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Atlas.Stand.Editor
{
    /// <summary>
    /// One-time Editor authoring of a normal, editable Canvas scene and prefabs.
    /// Never runs in an Android build or assembles an interface at runtime.
    /// The tool does not overwrite existing scenes or prefabs.
    /// </summary>
    public static class AtlasDemoStandAuthoring
    {
        private const string ScenePath = "Assets/Atlas/Scenes/DemoStand.unity";
        private const string APath = "Assets/Atlas/Prefabs/DemoObjectA.prefab";
        private const string BPath = "Assets/Atlas/Prefabs/DemoObjectB.prefab";
        private const string MaterialsPath = "Assets/Atlas/Materials";

        private static readonly Color PanelColor = new Color(0.08f, 0.15f, 0.23f, 0.95f);
        private static readonly Color PrimaryText = new Color(0.96f, 0.98f, 1f);
        private static readonly Color SecondaryText = new Color(0.70f, 0.83f, 0.91f);
        private static readonly Color ButtonColor = new Color(0.18f, 0.29f, 0.39f);

        [MenuItem("Tools/Medical Atlas/Create Demo Stand Assets")]
        public static void CreateAssets()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "DemoStand.unity already exists. It was not overwritten.", "OK");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Unity legacy runtime font is unavailable.");

            EnsureFolder("Assets/Atlas", "Prefabs");
            EnsureFolder("Assets/Atlas", "Materials");
            EnsureFolder("Assets/Atlas", "Scenes");

            var prefabA = GetOrCreatePrefab(APath, PrimitiveType.Cube,
                DemoCatalog.ObjectAId, "Demo A Material", new Color(0.25f, 0.75f, 0.95f));
            var prefabB = GetOrCreatePrefab(BPath, PrimitiveType.Capsule,
                DemoCatalog.ObjectBId, "Demo B Material", new Color(0.35f, 0.83f, 0.64f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Stand Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.12f, 0.18f);
            camera.fieldOfView = 45f;
            cameraObject.AddComponent<AudioListener>();
            var orbit = cameraObject.AddComponent<AtlasOrbitCamera>();
            var controller = cameraObject.AddComponent<AtlasStandController>();
            var input = cameraObject.AddComponent<AtlasStandInput>();

            var lightObject = new GameObject("Directional Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.7f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -25f, 0f);

            var first = (GameObject)PrefabUtility.InstantiatePrefab(prefabA);
            first.name = "Demo Object A";
            first.transform.position = new Vector3(-0.8f, 0f, 0f);

            var second = (GameObject)PrefabUtility.InstantiatePrefab(prefabB);
            second.name = "Demo Object B";
            second.transform.position = new Vector3(0.8f, 0f, 0f);

            var canvasObject = new GameObject("Medical Atlas Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var leftPanel = CreatePanel(canvas.transform, "Object List",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -24f), new Vector2(345f, 425f));
            CreateLabel(leftPanel, "App Title", "МЕДИЦИНСКИЙ АТЛАС",
                22f, 40f, 24, PrimaryText, font);
            CreateLabel(leftPanel, "Demo Notice", "СИНТЕТИЧЕСКИЙ СТЕНД",
                68f, 26f, 13, SecondaryText, font);
            CreateLabel(leftPanel, "List Heading", "Тестовые объекты",
                110f, 29f, 18, PrimaryText, font);
            var selectA = CreateButton(leftPanel, "Select Object A", "Объект A",
                154f, 52f, font, ButtonColor);
            var selectB = CreateButton(leftPanel, "Select Object B", "Объект B",
                218f, 52f, font, ButtonColor);
            CreateLabel(leftPanel, "Usage Hint",
                "Нажмите на объект или выберите его из списка.",
                302f, 80f, 15, SecondaryText, font);

            var rightPanel = CreatePanel(canvas.transform, "Object Card",
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -24f), new Vector2(360f, 425f));
            CreateLabel(rightPanel, "Card Heading", "КАРТОЧКА ОБЪЕКТА",
                22f, 30f, 13, SecondaryText, font);
            var title = CreateLabel(rightPanel, "Selection Title",
                "Выберите структуру", 65f, 56f, 23, PrimaryText, font);
            var description = CreateLabel(rightPanel, "Selection Description",
                "", 132f, 94f, 16, SecondaryText, font);
            var stateLabel = CreateLabel(rightPanel, "Selection State",
                "Не выбрано", 239f, 30f, 17, SecondaryText, font);
            var visibility = CreateButton(rightPanel, "Visibility",
                "Выберите объект", 290f, 52f, font, new Color(0.09f, 0.44f, 0.63f));
            var reset = CreateButton(rightPanel, "Reset",
                "Сбросить", 355f, 45f, font, new Color(0.24f, 0.30f, 0.39f));

            var screen = canvasObject.AddComponent<AtlasStandScreen>();

            // uGUI requires an EventSystem with an Input System UI module for touch.
            var events = new GameObject("EventSystem", typeof(EventSystem));
            events.AddComponent<InputSystemUIInputModule>();

            var controllerSerialized = new SerializedObject(controller);
            var bindings = controllerSerialized.FindProperty("objects");
            bindings.arraySize = 2;
            bindings.GetArrayElementAtIndex(0).objectReferenceValue =
                first.GetComponent<AtlasStandObject>();
            bindings.GetArrayElementAtIndex(1).objectReferenceValue =
                second.GetComponent<AtlasStandObject>();
            controllerSerialized.ApplyModifiedPropertiesWithoutUndo();

            SetReference(screen, "canvas", canvas);
            SetReference(screen, "leftPanel", leftPanel);
            SetReference(screen, "rightPanel", rightPanel);
            SetReference(screen, "selectA", selectA);
            SetReference(screen, "selectB", selectB);
            SetReference(screen, "toggleVisibility", visibility);
            SetReference(screen, "reset", reset);
            SetReference(screen, "title", title);
            SetReference(screen, "description", description);
            SetReference(screen, "stateLabel", stateLabel);
            SetReference(screen, "visibilityLabel", visibility.GetComponentInChildren<Text>());
            SetReference(screen, "stand", controller);
            SetReference(screen, "orbitCamera", orbit);

            SetReference(input, "sceneCamera", camera);
            SetReference(input, "orbitCamera", orbit);
            SetReference(input, "stand", controller);
            SetReference(input, "screen", screen);

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save DemoStand scene.");

            AssetDatabase.SaveAssets();
            var buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!buildScenes.Exists(item => item.path == ScenePath))
                buildScenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();

            Debug.Log("Medical Atlas: saved Canvas stand scene and two prefabs. " +
                      "Inspect Inspector references and Play Mode before Android build.");
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
        }

        private static RectTransform CreatePanel(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
        {
            var rect = CreateUiRect(parent, name);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = anchorMin;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var background = rect.gameObject.AddComponent<Image>();
            background.color = PanelColor;
            background.raycastTarget = true;
            return rect;
        }

        private static Text CreateLabel(Transform parent, string name, string text,
            float top, float height, int fontSize, Color color, Font font)
        {
            var rect = CreateUiRect(parent, name);
            SetPanelRowRect(rect, top, height);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.color = color;
            label.text = text;
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        private static Button CreateButton(Transform parent, string name,
            string caption, float top, float height, Font font, Color background)
        {
            var rect = CreateUiRect(parent, name);
            SetPanelRowRect(rect, top, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = background;
            colors.highlightedColor = new Color(
                Mathf.Min(1f, background.r + 0.09f),
                Mathf.Min(1f, background.g + 0.09f),
                Mathf.Min(1f, background.b + 0.09f));
            colors.pressedColor = new Color(0.08f, 0.35f, 0.49f);
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            var labelRect = CreateUiRect(rect, "Label");
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(15f, 0f);
            labelRect.offsetMax = new Vector2(-15f, 0f);
            var label = labelRect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = 17;
            label.text = caption;
            label.color = PrimaryText;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return button;
        }

        private static RectTransform CreateUiRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform))
                .GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        private static void SetPanelRowRect(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(-44f, height);
        }

        private static GameObject GetOrCreatePrefab(string path, PrimitiveType type,
            string id, string materialName, Color color)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                var binding = existing.GetComponent<AtlasStandObject>();
                if (binding == null || binding.StructureId != id)
                    throw new InvalidOperationException("Existing prefab has invalid ID: " + path);
                return existing;
            }

            var go = GameObject.CreatePrimitive(type);
            go.name = id;
            var component = go.AddComponent<AtlasStandObject>();
            var serialized = new SerializedObject(component);
            serialized.FindProperty("structureId").stringValue = id;
            serialized.FindProperty("normalColor").colorValue = color;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            go.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial(materialName, color);
            var result = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            if (result == null)
                throw new InvalidOperationException("Could not create prefab: " + path);
            return result;
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            var path = MaterialsPath + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException(
                "URP Lit shader was not found. Create a clean Unity 6.3 URP project.");

            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
                AssetDatabase.CreateFolder(parent, name);
        }

        private static void SetReference(UnityEngine.Object target, string field,
            UnityEngine.Object reference)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            if (property == null)
                throw new InvalidOperationException("Missing serialized field: " + field);
            property.objectReferenceValue = reference;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
