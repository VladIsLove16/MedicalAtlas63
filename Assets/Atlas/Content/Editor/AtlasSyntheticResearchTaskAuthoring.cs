using System;
using Atlas.Content;
using Atlas.Core;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a clearly synthetic, deterministic research-task example only
    /// from the project's synthetic Variation Study. Never creates/approves
    /// medical test questions from real models or clinical claims.
    /// </summary>
    public static class AtlasSyntheticResearchTaskAuthoring
    {
        private const string Root = "Assets/Atlas/Content/Samples/Research";

        [MenuItem("Tools/Medical Atlas/Research/Create Synthetic Task Protocol From Selected Study")]
        public static void Create()
        {
            var study = Selection.activeObject as AtlasVariationStudyAsset;
            if (study == null || !study.IsSynthetic ||
                !study.Validate().IsValid)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a valid SYNTHETIC VariationStudy. Medical questions " +
                    "must be authored and reviewed separately.", "OK");
                return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Atlas/Content/Samples"))
                AssetDatabase.CreateFolder("Assets/Atlas/Content", "Samples");
            if (!AssetDatabase.IsValidFolder(Root))
                AssetDatabase.CreateFolder("Assets/Atlas/Content/Samples", "Research");
            var target = Root + "/" + study.StudyId + "-TaskProtocol.asset";
            if (AssetDatabase.LoadMainAssetAtPath(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Synthetic research protocol already exists; no overwrite:\n" +
                    target, "OK");
                return;
            }
            var mappings = study.BuildComparison().Mappings;
            if (mappings.Count == 0)
                throw new InvalidOperationException("Synthetic study has no mappings.");

            var asset = ScriptableObject.CreateInstance<AtlasResearchTaskProtocolAsset>();
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("protocolId").stringValue =
                "synthetic.demo.protocol";
            serialized.FindProperty("condition").stringValue = "comparison";
            serialized.FindProperty("study").objectReferenceValue = study;

            var tasks = serialized.FindProperty("tasks");
            // Include all mappings, not merely differences; make the
            // placeholder prompts explicit and non-clinical.
            tasks.arraySize = mappings.Count;
            for (int i = 0; i < mappings.Count; i++)
            {
                var mapping = mappings[i];
                var row = tasks.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("taskId").stringValue =
                    "synthetic.task." + (i + 1).ToString("D2");
                row.FindPropertyRelative("expectedLeftId").stringValue =
                    mapping.LeftId;
                row.FindPropertyRelative("expectedRightId").stringValue =
                    mapping.RightId;
                row.FindPropertyRelative("prompt").stringValue =
                    MakePrompt(mapping);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!asset.Validate().IsValid)
                throw new InvalidOperationException(
                    "Generated synthetic protocol failed validation.");
            AssetDatabase.CreateAsset(asset, target);
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            Debug.Log("Medical Atlas: new synthetic task protocol: " + target +
                ". Requires Unity Play Mode and manual task acceptance; " +
                "NOT medically validated or experimentally approved.");
        }

        private static string MakePrompt(AtlasVariationMapping mapping)
        {
            // Fixed demo-specific prompts. If a synthetic study with other
            // IDs is selected, the author MUST replace the placeholder before
            // real participant use.
            if (mapping.LeftId == "demo.anchor")
                return "Найдите СИНТЕТИЧЕСКИЙ куб-ориентир на любой стороне.";
            if (mapping.LeftId == "demo.route")
                return "Найдите СИНТЕТИЧЕСКУЮ капсулу (изменённый макет).";
            if (mapping.Kind == AtlasVariationKind.LeftOnly)
                return "Найдите единственный СИНТЕТИЧЕСКИЙ шар слева.";
            if (mapping.Kind == AtlasVariationKind.RightOnly)
                return "Найдите единственный СИНТЕТИЧЕСКИЙ цилиндр справа.";
            return "ЧЕРНОВИК: сформулируйте наблюдаемое синтетическое задание " +
                "для этой пары перед тестированием.";
        }
    }
}
