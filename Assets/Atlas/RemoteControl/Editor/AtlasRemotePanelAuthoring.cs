using Atlas.RemoteControl.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Atlas.RemoteControl.Editor
{
    /// <summary>
    /// Authors serialized Canvas GameObjects in the OPEN scene. Never edits old
    /// anatomy prefabs, never creates a runtime-generated UI hierarchy.
    /// </summary>
    public static class AtlasRemotePanelAuthoring
    {
        [MenuItem("Tools/Medical Atlas/Remote Control/Create Debug Panel in Open Scene")]
        public static void AddPanel()
        {
            if (Object.FindFirstObjectByType<AtlasRemoteControlHost>(
                    FindObjectsInactive.Include) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "RemoteControlHost already exists in this scene. No objects changed.", "OK");
                return;
            }

            var root = new GameObject("Medical Atlas Control (LAN Demo)",
                typeof(AtlasRemoteControlHost));
            Undo.RegisterCreatedObjectUndo(root, "Add Medical Atlas Control");
            var canvasObject = new GameObject("Remote Debug Canvas", typeof(RectTransform),
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(root.transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5000;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.25f;

            var panel = Element("Control Panel", canvasObject.transform, 600, 485, 20, -20);
            var background = panel.gameObject.AddComponent<Image>();
            background.color = new Color(0.055f, 0.085f, 0.13f, 0.96f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                Debug.LogWarning("LegacyRuntime.ttf missing; assign a font to debug Text.", root);

            var status = Label("Room, pairing and last event", panel, font,
                568, 210, 16, -14, 18, new Color(0.94f, 0.97f, 1f));
            var history = Label("Recent accepted commands", panel, font,
                568, 180, 16, -235, 16, new Color(0.74f, 0.89f, 1f));

            var buttonRect = Element("Rotate Pairing Code", panel, 225, 42, 16, -430);
            var buttonBg = buttonRect.gameObject.AddComponent<Image>();
            buttonBg.color = new Color(0.08f, 0.39f, 0.58f, 1f);
            var button = buttonRect.gameObject.AddComponent<Button>();
            var buttonLabel = Label("Button Text", buttonRect, font, 225, 42, 0, 0, 17,
                Color.white);
            buttonLabel.text = "Regenerate pairing code";
            buttonLabel.alignment = TextAnchor.MiddleCenter;
            var childRect = buttonLabel.rectTransform;
            childRect.anchorMin = Vector2.zero;
            childRect.anchorMax = Vector2.one;
            childRect.offsetMin = Vector2.zero;
            childRect.offsetMax = Vector2.zero;

            root.GetComponent<AtlasRemoteControlHost>().BindDebugPanel(status, history, button);

            if (Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
            {
                var eventSystem = new GameObject("EventSystem",
                    typeof(EventSystem), typeof(InputSystemUIInputModule));
                Undo.RegisterCreatedObjectUndo(eventSystem, "Add EventSystem for control panel");
            }

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log("Medical Atlas Control Canvas added to open scene. Save the scene to keep it.");
        }

        private static RectTransform Element(string name, Transform parent, float width,
            float height, float left, float top)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(left, top);
            return rect;
        }

        private static Text Label(string name, Transform parent, Font font, float width,
            float height, float left, float top, int size, Color color)
        {
            var rect = Element(name, parent, width, height, left, top);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
