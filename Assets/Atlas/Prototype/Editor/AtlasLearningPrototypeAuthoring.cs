using System;
using System.Collections.Generic;
using Atlas.Core;
using Atlas.Prototype;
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
    /// Authors the second, larger prototype as serialized Unity assets. Never overwrites
    /// the original two-object demo scene or generates screen hierarchy at runtime.
    /// </summary>
    public static class AtlasLearningPrototypeAuthoring
    {
        private const string Root = "Assets/Atlas/Prototype";
        private const string ScenePath = Root + "/Scenes/LearningPrototype.unity";
        private const string PrefabDirectory = Root + "/Prefabs";
        private const string MaterialDirectory = Root + "/Materials";
        private const string RowPrefabPath = PrefabDirectory + "/CatalogRow.prefab";

        private static readonly Color PanelColor = new Color(0.065f, 0.115f, 0.18f, 0.95f);
        private static readonly Color TextMain = new Color(0.96f, 0.98f, 1f);
        private static readonly Color TextMuted = new Color(0.69f, 0.83f, 0.92f);
        private static readonly Color SecondaryButton = new Color(0.15f, 0.27f, 0.37f);
        private static readonly Color PrimaryButton = new Color(0.06f, 0.43f, 0.65f);
        private static readonly PrimitiveType[] Shapes =
        {
            PrimitiveType.Cube, PrimitiveType.Capsule, PrimitiveType.Cylinder,
            PrimitiveType.Sphere, PrimitiveType.Sphere, PrimitiveType.Cylinder,
            PrimitiveType.Sphere, PrimitiveType.Cube
        };

        [MenuItem("Tools/Medical Atlas/Create Learning Prototype")]
        public static void CreateLearningPrototype()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "LearningPrototype.unity already exists. It was not overwritten.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) throw new InvalidOperationException("Unity's legacy font was not found.");

            EnsureFolder(Root, "Scenes");
            EnsureFolder(Root, "Prefabs");
            EnsureFolder(Root, "Materials");

            var rowPrefab = GetOrCreateRowPrefab(font);
            var catalog = AtlasCatalog.CreateSyntheticDemo();
            if (catalog.Entries.Count != Shapes.Length)
                throw new InvalidOperationException("Demo shape count must match catalog entries.");

            var prefabs = new GameObject[Shapes.Length];
            for (int i = 0; i < prefabs.Length; i++)
                prefabs[i] = GetOrCreateStructurePrefab(
                    i, catalog.Entries[i].Id, Shapes[i], Color.HSVToRGB((i * 0.11f + 0.52f) % 1f, 0.54f, 0.91f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("Learning Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.04f, 0.08f, 0.13f);
            camera.fieldOfView = 45f;
            cameraObject.AddComponent<AudioListener>();
            var orbit = cameraObject.AddComponent<AtlasOrbitCamera>();
            var controller = cameraObject.AddComponent<AtlasPrototypeController>();
            var input = cameraObject.AddComponent<AtlasPrototypeInput>();

            var lightObject = new GameObject("Key Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.7f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

            var objects = new AtlasStandObject[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);
                instance.name = catalog.Entries[i].Name;
                instance.transform.position =
                    new Vector3(((i % 4) - 1.5f) * 1.25f, (i / 4 == 0 ? 0.78f : -0.78f), 0f);
                instance.transform.localScale = Vector3.one * 0.85f;
                objects[i] = instance.GetComponent<AtlasStandObject>();
            }
            var serializedController = new SerializedObject(controller);
            var boundObjects = serializedController.FindProperty("objects");
            boundObjects.arraySize = objects.Length;
            for (int i = 0; i < objects.Length; i++)
                boundObjects.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
            serializedController.ApplyModifiedPropertiesWithoutUndo();

            var canvasObject = new GameObject("Learning Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Top mode bar.
            var modeBar = Panel(canvas.transform, "Mode Bar",
                new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(570f, 73f));
            Label(modeBar, "Application Title", "MEDICAL ATLAS • ПРОТОТИП",
                16f, 14f, 250f, 40f, 16, TextMain, font);
            var explore = Button(modeBar, "Explore Mode", "Изучение",
                280f, 15f, 128f, 42f, font, PrimaryButton);
            var quizMode = Button(modeBar, "Quiz Mode", "Тренировка",
                420f, 15f, 135f, 42f, font, SecondaryButton);

            // Left catalog: authored shell + reusable row prefab instances.
            var left = Panel(canvas.transform, "Catalog Panel",
                new Vector2(0f, 1f), new Vector2(18f, -104f), new Vector2(350f, 840f));
            Label(left, "Catalog Title", "КАТАЛОГ СТРУКТУР",
                17f, 17f, 315f, 35f, 22, TextMain, font);
            Label(left, "Catalog Note", "8 синтетических объектов • не анатомия",
                17f, 60f, 310f, 28f, 13, TextMuted, font);
            var search = SearchField(left, font, 17f, 107f, 316f, 47f);
            var groupButton = Button(left, "Group Filter", "Группа: все",
                17f, 173f, 316f, 49f, font, SecondaryButton);
            var favoritesFilter = Button(left, "Favorites Filter", "☆ Избранное",
                17f, 231f, 316f, 48f, font, SecondaryButton);
            Label(left, "List Heading", "ОБЪЕКТЫ",
                17f, 299f, 310f, 26f, 14, TextMuted, font);
            var listContent = ScrollList(left, 17f, 339f, 316f, 480f);

            // Right details panel.
            var right = Panel(canvas.transform, "Structure Details",
                new Vector2(1f, 1f), new Vector2(-18f, -104f), new Vector2(370f, 663f));
            Label(right, "Details Heading", "КАРТОЧКА ОБЪЕКТА",
                17f, 18f, 336f, 30f, 15, TextMuted, font);
            var name = Label(right, "Structure Name", "Выберите структуру",
                17f, 60f, 334f, 66f, 23, TextMain, font);
            var group = Label(right, "Structure Group", "Каталог",
                17f, 129f, 333f, 31f, 14, TextMuted, font);
            var desc = Label(right, "Description",
                "Выберите форму из списка или нажмите на объект в 3D.",
                17f, 173f, 333f, 96f, 16, TextMain, font);
            var status = Label(right, "Visibility Status", "Не выбрано",
                17f, 280f, 335f, 29f, 15, TextMuted, font);
            var favorite = Button(right, "Favorite Selected", "☆ В избранное",
                17f, 322f, 335f, 50f, font, SecondaryButton);
            var visibility = Button(right, "Visibility", "Выберите объект",
                17f, 385f, 335f, 50f, font, PrimaryButton);
            var isolate = Button(right, "Isolate", "Изолировать",
                17f, 448f, 335f, 50f, font, SecondaryButton);
            var showAll = Button(right, "Show All", "Показать всё",
                17f, 511f, 335f, 50f, font, SecondaryButton);
            var reset = Button(right, "Reset View", "Сбросить вид и выбор",
                17f, 574f, 335f, 50f, font, SecondaryButton);

            // Bottom quiz HUD, disabled by presenter outside quiz mode.
            var quizPanel = Panel(canvas.transform, "Quiz Bar",
                new Vector2(0.5f, 0f), new Vector2(0f, 16f), new Vector2(755f, 176f));
            var quizPrompt = Label(quizPanel, "Quiz Prompt", "Найдите объект",
                19f, 14f, 498f, 43f, 23, TextMain, font);
            var quizProgress = Label(quizPanel, "Quiz Progress", "Задание 1 / 8",
                19f, 61f, 495f, 30f, 15, TextMuted, font);
            var quizFeedback = Label(quizPanel, "Quiz Feedback", "Выберите объект в 3D",
                19f, 107f, 510f, 45f, 16, TextMain, font);
            var nextQuestion = Button(quizPanel, "Next Question", "Следующий",
                550f, 98f, 188f, 60f, font, PrimaryButton);
            var saveQuiz = Button(quizPanel, "Save Quiz CSV", "Сохранить CSV",
                550f, 20f, 188f, 60f, font, SecondaryButton);

            var presenter = canvasObject.AddComponent<AtlasPrototypeScreen>();
            Set(presenter, "canvas", canvas);
            Set(presenter, "catalogPanel", left);
            Set(presenter, "detailsPanel", right);
            Set(presenter, "modeBar", modeBar);
            Set(presenter, "quizBar", quizPanel);
            Set(presenter, "searchField", search);
            Set(presenter, "groupFilter", groupButton);
            Set(presenter, "groupFilterLabel", groupButton.GetComponentInChildren<Text>());
            Set(presenter, "favoritesFilter", favoritesFilter);
            Set(presenter, "favoritesFilterLabel", favoritesFilter.GetComponentInChildren<Text>());
            Set(presenter, "listContent", listContent);
            Set(presenter, "rowPrefab", rowPrefab.GetComponent<AtlasCatalogRow>());
            Set(presenter, "selectedName", name);
            Set(presenter, "selectedGroup", group);
            Set(presenter, "selectedDescription", desc);
            Set(presenter, "selectedStatus", status);
            Set(presenter, "favoriteSelected", favorite);
            Set(presenter, "favoriteSelectedLabel", favorite.GetComponentInChildren<Text>());
            Set(presenter, "visibility", visibility);
            Set(presenter, "visibilityLabel", visibility.GetComponentInChildren<Text>());
            Set(presenter, "isolation", isolate);
            Set(presenter, "isolationLabel", isolate.GetComponentInChildren<Text>());
            Set(presenter, "showAll", showAll);
            Set(presenter, "resetView", reset);
            Set(presenter, "exploreMode", explore);
            Set(presenter, "quizMode", quizMode);
            Set(presenter, "quizPrompt", quizPrompt);
            Set(presenter, "quizFeedback", quizFeedback);
            Set(presenter, "quizProgress", quizProgress);
            Set(presenter, "nextQuestion", nextQuestion);
            Set(presenter, "nextQuestionLabel", nextQuestion.GetComponentInChildren<Text>());
            Set(presenter, "saveQuiz", saveQuiz);
            Set(presenter, "saveQuizLabel", saveQuiz.GetComponentInChildren<Text>());
            Set(presenter, "controller", controller);
            Set(presenter, "orbitCamera", orbit);

            Set(input, "sceneCamera", camera);
            Set(input, "orbitCamera", orbit);
            Set(input, "controller", controller);
            Set(input, "screen", presenter);

            var events = new GameObject("EventSystem", typeof(EventSystem));
            events.AddComponent<InputSystemUIInputModule>();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save LearningPrototype scene.");

            AssetDatabase.SaveAssets();
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(item => item.path == ScenePath))
                scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Debug.Log("Learning Prototype authored in " + ScenePath +
                ". All Canvas panels and 3D prefabs are editable assets. Test PlayMode before Android.");
        }

        private static GameObject GetOrCreateStructurePrefab(int index, string id,
            PrimitiveType primitive, Color color)
        {
            var path = PrefabDirectory + "/DemoStructure-" + index.ToString("00") + ".prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                var binding = existing.GetComponent<AtlasStandObject>();
                if (binding == null || binding.StructureId != id)
                    throw new InvalidOperationException("Prefab has an unexpected ID: " + path);
                return existing;
            }

            var instance = GameObject.CreatePrimitive(primitive);
            instance.name = id;
            var bindingComponent = instance.AddComponent<AtlasStandObject>();
            SetString(bindingComponent, "structureId", id);
            SetColor(bindingComponent, "normalColor", color);
            instance.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial(index, color);
            var saved = PrefabUtility.SaveAsPrefabAsset(instance, path);
            UnityEngine.Object.DestroyImmediate(instance);
            if (saved == null) throw new InvalidOperationException("Failed to save: " + path);
            return saved;
        }

        private static Material GetOrCreateMaterial(int index, Color color)
        {
            var path = MaterialDirectory + "/Demo-" + index.ToString("00") + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader was not found.");
            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject GetOrCreateRowPrefab(Font font)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(RowPrefabPath);
            if (existing != null)
            {
                if (existing.GetComponent<AtlasCatalogRow>() == null)
                    throw new InvalidOperationException("CatalogRow prefab is missing AtlasCatalogRow.");
                return existing;
            }

            var root = new GameObject("Catalog Row",
                typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            var rect = root.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(285f, 72f);
            var image = root.GetComponent<Image>();
            image.color = Color.white;
            var button = root.GetComponent<Button>();
            button.targetGraphic = image;
            SetButtonColor(button, SecondaryButton);
            root.GetComponent<LayoutElement>().preferredHeight = 72f;

            var label = Label(rect, "Name", "Структура",
                14f, 8f, 220f, 30f, 17, TextMain, font);
            var group = Label(rect, "Group", "Группа",
                14f, 39f, 220f, 26f, 12, TextMuted, font);
            var star = Button(rect, "Favorite", "☆",
                252f, 10f, 50f, 52f, font, PrimaryButton);

            var row = root.AddComponent<AtlasCatalogRow>();
            Set(row, "selectButton", button);
            Set(row, "favoriteButton", star);
            Set(row, "nameLabel", label);
            Set(row, "groupLabel", group);
            Set(row, "favoriteLabel", star.GetComponentInChildren<Text>());
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, RowPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            if (prefab == null) throw new InvalidOperationException("Could not save CatalogRow prefab.");
            return prefab;
        }

        private static RectTransform ScrollList(RectTransform parent,
            float x, float y, float width, float height)
        {
            var frame = UiRect(parent, "Catalog Scroll");
            Place(frame, x, y, width, height);
            var background = frame.gameObject.AddComponent<Image>();
            background.color = new Color(0.075f, 0.145f, 0.22f, 0.80f);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewport = UiRect(frame, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(0f, 0f);
            viewport.offsetMax = new Vector2(0f, 0f);
            var viewportGraphic = viewport.gameObject.AddComponent<Image>();
            viewportGraphic.color = Color.white;
            viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;

            var content = UiRect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 7f;
            layout.padding = new RectOffset(4, 4, 6, 6);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit =
                ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        private static InputField SearchField(RectTransform parent, Font font,
            float x, float y, float width, float height)
        {
            var rect = UiRect(parent, "Search Input");
            Place(rect, x, y, width, height);
            var background = rect.gameObject.AddComponent<Image>();
            background.color = new Color(0.14f, 0.24f, 0.32f);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = background;
            input.lineType = InputField.LineType.SingleLine;

            var text = Label(rect, "Input Text", "",
                12f, 9f, width - 24f, height - 15f, 17, TextMain, font);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var placeholder = Label(rect, "Placeholder", "Поиск структур...",
                12f, 9f, width - 24f, height - 15f, 17, TextMuted, font);
            placeholder.fontStyle = FontStyle.Italic;
            input.textComponent = text;
            input.placeholder = placeholder;
            return input;
        }

        private static RectTransform Panel(Transform parent, string name,
            Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var rect = UiRect(parent, name);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = PanelColor;
            image.raycastTarget = true;
            return rect;
        }

        private static Text Label(Transform parent, string name, string caption,
            float x, float y, float width, float height, int fontSize, Color color, Font font)
        {
            var rect = UiRect(parent, name);
            Place(rect, x, y, width, height);
            var label = rect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.color = color;
            label.text = caption;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        private static Button Button(Transform parent, string name, string caption,
            float x, float y, float width, float height, Font font, Color color)
        {
            var rect = UiRect(parent, name);
            Place(rect, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            SetButtonColor(button, color);
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            var text = UiRect(rect, "Caption");
            text.anchorMin = Vector2.zero;
            text.anchorMax = Vector2.one;
            text.offsetMin = new Vector2(7f, 0f);
            text.offsetMax = new Vector2(-7f, 0f);
            var label = text.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = 17;
            label.text = caption;
            label.color = TextMain;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return button;
        }

        private static void SetButtonColor(Button button, Color color)
        {
            var colors = button.colors;
            colors.normalColor = color;
            colors.selectedColor = color;
            colors.highlightedColor = new Color(
                Mathf.Min(1f, color.r + 0.08f),
                Mathf.Min(1f, color.g + 0.08f),
                Mathf.Min(1f, color.b + 0.08f));
            colors.pressedColor = new Color(0.08f, 0.38f, 0.55f);
            button.colors = colors;
        }

        private static RectTransform UiRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        private static void Place(RectTransform rect,
            float x, float top, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static void EnsureFolder(string parent, string folder)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + folder))
                AssetDatabase.CreateFolder(parent, folder);
        }

        private static void Set(UnityEngine.Object component, string field,
            UnityEngine.Object value)
        {
            var serialized = new SerializedObject(component);
            var property = serialized.FindProperty(field);
            if (property == null)
                throw new InvalidOperationException("Missing serialized property: " +
                    component.GetType().Name + "." + field);
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(UnityEngine.Object component, string field, string value)
        {
            var s = new SerializedObject(component);
            s.FindProperty(field).stringValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetColor(UnityEngine.Object component, string field, Color value)
        {
            var s = new SerializedObject(component);
            s.FindProperty(field).colorValue = value;
            s.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
