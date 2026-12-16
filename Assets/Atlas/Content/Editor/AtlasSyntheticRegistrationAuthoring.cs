using System;
using Atlas.Content;
using Atlas.Core;
using UnityEditor;
using UnityEngine;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Creates a clearly SYNTHETIC registration exercise for the generated
    /// variation study. Points are artificial numeric test anchors, NOT
    /// certified points on any real heart or vessel mesh.
    /// </summary>
    public static class AtlasSyntheticRegistrationAuthoring
    {
        [MenuItem("Tools/Medical Atlas/Content/Create Synthetic Registration Draft From Selected Study")]
        public static void Create()
        {
            var study = Selection.activeObject as AtlasVariationStudyAsset;
            if (study == null || !study.IsSynthetic || !study.Validate().IsValid)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a valid SYNTHETIC VariationStudy in Project.", "OK");
                return;
            }
            if (study.BuildComparison().ForLeft("demo.anchor") == null ||
                study.BuildComparison().ForLeft("demo.route") == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "This template works only with Create Synthetic Variation Demo.", "OK");
                return;
            }
            var directory = System.IO.Path.GetDirectoryName(
                AssetDatabase.GetAssetPath(study))?.Replace('\\', '/');
            if (string.IsNullOrEmpty(directory))
                throw new InvalidOperationException("The selected Study must be a saved asset.");
            var path = directory + "/SyntheticLandmarkRegistration.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Synthetic registration already exists; nothing overwritten:\n" +
                    path, "OK");
                return;
            }

            var asset =
                ScriptableObject.CreateInstance<AtlasLandmarkRegistrationAsset>();
            var serial = new SerializedObject(asset);
            serial.FindProperty("variationStudy").objectReferenceValue = study;
            serial.FindProperty("rightToLeftRotation").quaternionValue =
                Quaternion.identity;
            serial.FindProperty("rightToLeftTranslation").vector3Value =
                Vector3.zero;
            serial.FindProperty("maximumResidualMillimeters").floatValue = 5f;
            var rows = serial.FindProperty("landmarks");
            rows.arraySize = 4;
            Add(rows.GetArrayElementAtIndex(0), "synthetic.control.a",
                "demo.anchor", new Vector3(-1.6f, 0f, 0f), false);
            Add(rows.GetArrayElementAtIndex(1), "synthetic.control.b",
                "demo.route", new Vector3(1.2f, 0f, 0f), false);
            Add(rows.GetArrayElementAtIndex(2), "synthetic.control.c",
                "demo.anchor", new Vector3(-1.6f, .5f, 0f), false);
            Add(rows.GetArrayElementAtIndex(3), "synthetic.holdout",
                "demo.route", new Vector3(1.2f, .5f, .5f), true);
            serial.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            var result = asset.Assess();
            if (!result.IsAcceptable)
            {
                AssetDatabase.DeleteAsset(path);
                throw new InvalidOperationException(
                    "Generated synthetic registration failed technical validation.");
            }
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            Debug.Log("Medical Atlas: created identity pose synthetic registration: " +
                path + ". Fake landmarks; NO MEDICAL CLAIMS.");
        }

        private static void Add(SerializedProperty entry,
            string id, string structureId, Vector3 point, bool holdout)
        {
            entry.FindPropertyRelative("id").stringValue = id;
            entry.FindPropertyRelative("leftStructureId").stringValue =
                structureId;
            entry.FindPropertyRelative("rightStructureId").stringValue =
                structureId;
            entry.FindPropertyRelative("leftWorldPoint").vector3Value =
                point;
            entry.FindPropertyRelative("rightOriginalWorldPoint").vector3Value =
                point;
            entry.FindPropertyRelative("independentHoldout").boolValue =
                holdout;
            entry.FindPropertyRelative("anatomicalJustification").stringValue =
                "SYNTHETIC numeric test anchor. NOT a real anatomical landmark.";
        }
    }
}
