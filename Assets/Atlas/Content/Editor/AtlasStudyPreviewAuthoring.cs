using System;
using System.Text.RegularExpressions;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Study;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Copies a content preview scene once and extends the COPY with serialized
    /// uGUI study controls. Never modifies source scenes or creates runtime UI.
    /// </summary>
    public static class AtlasStudyPreviewAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";

        [MenuItem("Tools/Medical Atlas/Content/Create Study Preview From Selected Pack")]
        public static void Create()
        {
            var pack = Selection.activeObject as AtlasAnatomyPack;
            if (pack == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Content Pack in the Project window.", "OK");
                return;
            }
            if (string.IsNullOrEmpty(pack.PackId) ||
                !Regex.IsMatch(pack.PackId, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Content Pack must have a stable filename-safe ID.", "OK");
                return;
            }
            var source = SceneFolder + "/" + pack.PackId + "-Preview.unity";
            var target = SceneFolder + "/" + pack.PackId + "-Study.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "First use Tools > Medical Atlas > Content > " +
                    "Create Preview Scene From Selected Pack. Then repeat this step.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Study scene already exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException("Could not copy preview scene.");
            AssetDatabase.ImportAsset(target);
            var scene = EditorSceneManager.OpenScene(target);
            var viewer = UnityEngine.Object.FindObjectOfType<AtlasContentPreviewController>();
            if (viewer == null || viewer.ContentPack != pack)
                throw new InvalidOperationException(
                    "Copied preview scene does not reference the selected Content Pack.");
            var canvas = viewer.GetComponentInChildren<Canvas>();
            if (canvas == null)
                throw new InvalidOperationException("Preview has no serialized Canvas.");

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                throw new InvalidOperationException("Unity built-in UI font not found.");

            var panel = RectObject("Learning / Study Panel", canvas.transform,
                535, 760, -20, -20, true);
            panel.gameObject.AddComponent<Image>().color =
                new Color(0.055f, 0.095f, 0.145f, 0.96f);
            var study = panel.gameObject.AddComponent<AtlasStudyPanel>();

            var title = Label("Title", panel, font, 490, 50, 20, -15, 23);
            var status = Label("Save Status", panel, font, 490, 42, 20, -65, 14);
            var progress = Label("Learning Progress", panel, font,
                490, 88, 20, -116, 17);

            Label("Note Label", panel, font, 490, 35, 20, -205, 18)
                .text = "Заметка о выбранной структуре:";
            var notes = Input("Note Input", panel, font, 492, 132, 20, -242);
            var saveNote = Button("Save Note", panel, font, "Сохранить",
                20, -384, 150, 43);
            var clearNote = Button("Clear Note", panel, font, "Очистить",
                180, -384, 150, 43);

            var prompt = Label("Quiz Prompt", panel, font, 490, 78, 20, -442, 18);
            var feedback = Label("Quiz Feedback", panel, font, 490, 67, 20, -518, 16);

            var practice = Button("All Practice", panel, font, "Все структуры",
                20, -593, 230, 43);
            var weak = Button("Weak Practice", panel, font, "Повторить сложные",
                265, -593, 242, 43);
            var next = Button("Next Question", panel, font, "Следующее",
                20, -650, 140, 43);
            var exit = Button("Exit Practice", panel, font, "Завершить",
                175, -650, 140, 43);
            var export = Button("Export CSV", panel, font, "Экспорт CSV",
                332, -650, 175, 43);

            study.Bind(viewer, title, progress, prompt, feedback, status, notes,
                saveNote, clearNote, practice, weak, next, exit, export);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, target))
                throw new InvalidOperationException("Study scene could not be saved.");
            Selection.activeGameObject = panel.gameObject;
            Debug.Log("Medical Atlas: study preview created as a separate scene at " +
                target + ". Original preview scene untouched.");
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
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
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

        private static InputField Input(string name, Transform parent, Font font,
            float width, float height, float x, float y)
        {
            var root = RectObject(name, parent, width, height, x, y);
            root.gameObject.AddComponent<Image>().color =
                new Color(0.15f, 0.20f, 0.27f);
            var field = root.gameObject.AddComponent<InputField>();
            var value = Label("Text", root, font, width - 18, height - 12, 9, -6, 16);
            var hint = Label("Placeholder", root, font, width - 18,
                50, 9, -6, 15);
            hint.text = "Введите краткую учебную заметку (без данных пациента)";
            hint.color = new Color(0.67f, 0.75f, 0.83f);
            field.textComponent = value;
            field.placeholder = hint;
            field.lineType = InputField.LineType.MultiLineNewline;
            field.characterLimit = Atlas.Core.AtlasStudyJournal.MaximumNoteLength;
            return field;
        }

        private static Button Button(string name, Transform parent, Font font,
            string caption, float x, float y, float width, float height)
        {
            var rect = RectObject(name, parent, width, height, x, y);
            rect.gameObject.AddComponent<Image>().color =
                new Color(0.11f, 0.37f, 0.53f);
            var button = rect.gameObject.AddComponent<Button>();
            var label = Label("Label", rect, font, width, height, 0f, 0f, 15);
            label.text = caption;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }
    }
}
