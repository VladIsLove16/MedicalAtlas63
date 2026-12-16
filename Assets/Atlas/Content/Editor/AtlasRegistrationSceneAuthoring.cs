using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Atlas.Clipping;
using Atlas.Content;
using Atlas.Content.Preview;
using Atlas.Core;
using Atlas.Stand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Atlas.Content.Editor
{
    /// <summary>
    /// Applies a manually authored RIGHT-to-LEFT rigid world pose to a COPY of
    /// the already authored synchronized-clipping comparison scene.
    ///
    /// The original scenes, input Mesh/Prefab/Materials, Registration asset and
    /// project settings are not changed. Nothing is built in runtime.
    /// </summary>
    public static class AtlasRegistrationSceneAuthoring
    {
        private const string SceneFolder = "Assets/Atlas/Content/Scenes";

        [MenuItem("Tools/Medical Atlas/Content/Validate Selected Landmark Registration")]
        public static void ValidateSelected()
        {
            var asset = Selection.activeObject as AtlasLandmarkRegistrationAsset;
            if (asset == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Landmark Registration (Draft) asset.", "OK");
                return;
            }
            var result = asset.Assess();
            foreach (var issue in result.Report.Issues)
                Debug.LogError("Atlas registration: " + issue, asset);
            if (result.IsAcceptable)
                Debug.Log("Atlas registration TECHNICAL checks accepted: " +
                    "controls RMS=" + result.ControlRmsMillimeters.ToString("F3") +
                    " mm; independent holdouts RMS=" +
                    result.HoldoutRmsMillimeters.ToString("F3") +
                    " mm; max=" + result.MaximumErrorMillimeters.ToString("F3") +
                    " mm. This is NOT a medical review.", asset);
        }

        [MenuItem("Tools/Medical Atlas/Content/Create Registered Comparison Scene From Selected Registration")]
        public static void CreateScene()
        {
            var asset = Selection.activeObject as AtlasLandmarkRegistrationAsset;
            if (asset == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Select a Landmark Registration (Draft) asset.", "OK");
                return;
            }
            var result = asset.Assess();
            if (!result.IsAcceptable)
            {
                var issues = new List<string>();
                foreach (var issue in result.Report.Issues)
                    issues.Add(issue.Code + ": " + issue.Message);
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Cannot register this study:\n" + string.Join("\n", issues), "OK");
                return;
            }
            var study = asset.Study;
            if (study == null || string.IsNullOrEmpty(study.StudyId) ||
                !Regex.IsMatch(study.StudyId, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
                throw new InvalidOperationException("VariationStudy ID is invalid.");
            foreach (var pack in new[] { study.LeftPack, study.RightPack })
            {
                var lines = AtlasContentValidation.Check(pack);
                if (AtlasContentValidation.HasErrors(lines))
                    throw new InvalidOperationException(
                        "Content source pack failed technical preflight:\n" +
                        string.Join("\n", lines));
            }

            var source = SceneFolder + "/" + study.StudyId +
                "-SynchronizedClipping.unity";
            var target = SceneFolder + "/" + study.StudyId +
                "-RegisteredClipping.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "First create the Synchronized Clipping scene for " +
                    "the same VariationStudy.", "OK");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(target) != null)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Registered scene exists and will NOT be overwritten:\n" +
                    target, "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.CopyAsset(source, target))
                throw new InvalidOperationException("Could not copy source scene.");

            try
            {
                AssetDatabase.ImportAsset(target);
                Scene scene = EditorSceneManager.OpenScene(target);
                AtlasVariationComparisonController viewer = null;
                AtlasSynchronizedClippingPanel clipping = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (viewer == null)
                        viewer = root.GetComponentInChildren<
                            AtlasVariationComparisonController>(true);
                    if (clipping == null)
                        clipping = root.GetComponentInChildren<
                            AtlasSynchronizedClippingPanel>(true);
                }
                if (viewer == null || viewer.Study != study || clipping == null)
                    throw new InvalidOperationException(
                        "The copied scene does not contain this Study and both viewers.");

                Transform rightGroup = null;
                foreach (var model in viewer.RightInstances)
                {
                    if (model == null || model.gameObject.layer != 30)
                        throw new InvalidOperationException(
                            "Right model is missing or has the wrong viewport layer.");
                    if (rightGroup == null) rightGroup = model.transform.parent;
                    if (rightGroup == null || model.transform.parent != rightGroup)
                        throw new InvalidOperationException(
                            "All right models must share ONE editable scene parent.");
                }
                if (rightGroup == null)
                    throw new InvalidOperationException("No right variant objects found.");
                var scale = rightGroup.lossyScale;
                if (Vector3.Distance(scale, Vector3.one) > 0.0001f)
                    throw new InvalidOperationException(
                        "Right group must have unit world scale (rigid rotation + translation only).");
                if (viewer.LeftInstances.Count == 0)
                    throw new InvalidOperationException(
                        "Left variant has no models.");
                // Parent Transform is owned by this scene, not a source Prefab.
                if (PrefabUtility.IsPartOfPrefabAsset(rightGroup.gameObject))
                    throw new InvalidOperationException(
                        "Cannot edit a source prefab asset in registration.");

                var sourcePosition = rightGroup.position;
                var sourceRotation = rightGroup.rotation;
                var rotation = Quaternion.Normalize(asset.Rotation);
                rightGroup.SetPositionAndRotation(
                    rotation * sourcePosition + asset.Translation,
                    rotation * sourceRotation);

                var canvas = viewer.GetComponentInChildren<Canvas>(true);
                if (canvas == null)
                    throw new InvalidOperationException(
                        "Comparison scene is missing its saved Canvas.");
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                    throw new InvalidOperationException(
                        "Built-in UI font unavailable.");

                var labelGO = new GameObject("Registration Evidence Footer",
                    typeof(RectTransform), typeof(Text));
                var rect = labelGO.GetComponent<RectTransform>();
                rect.SetParent(canvas.transform, false);
                rect.anchorMin = new Vector2(.5f, 0f);
                rect.anchorMax = new Vector2(.5f, 0f);
                rect.pivot = new Vector2(.5f, 0f);
                rect.anchoredPosition = new Vector2(0f, 18f);
                rect.sizeDelta = new Vector2(1300f, 96f);
                var text = labelGO.GetComponent<Text>();
                text.font = font;
                text.fontSize = 17;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                text.color = new Color(1f, 0.84f, 0.45f);
                text.text = "РЕГИСТРАЦИЯ — ЧЕРНОВИК, НЕ МЕДИЦИНСКОЕ ЗАКЛЮЧЕНИЕ\n" +
                    "Опорные RMS " + result.ControlRmsMillimeters.ToString("F2") +
                    " мм | независимые RMS " +
                    result.HoldoutRmsMillimeters.ToString("F2") + " мм";

                var evidenceGO = new GameObject("Authored Registration Evidence",
                    typeof(AtlasRegistrationSceneEvidence));
                evidenceGO.transform.SetParent(viewer.transform, false);
                evidenceGO.GetComponent<AtlasRegistrationSceneEvidence>().Bind(
                    asset, rightGroup, sourcePosition, sourceRotation,
                    viewer, clipping, text);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, target))
                    throw new InvalidOperationException("Could not save registered scene.");
                Selection.activeGameObject = evidenceGO;
                Debug.Log("Medical Atlas: NEW registered draft scene " + target +
                    ". The right variant has an author-declared rigid pose; " +
                    "source comparison/clip scenes and prefabs are unchanged.");
            }
            catch
            {
                // Refuse to leave a misleading half-registered scene.
                EditorSceneManager.NewScene(
                    NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(target);
                throw;
            }
        }
    }
}
