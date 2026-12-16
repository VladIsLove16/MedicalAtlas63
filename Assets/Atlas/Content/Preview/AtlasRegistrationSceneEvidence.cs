using System;
using Atlas.Content;
using Atlas.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Atlas.Content.Preview
{
    /// <summary>
    /// Serialized evidence for an independently authored registered comparison
    /// scene. Detects stale registration assets or an edited group transform.
    /// On any inconsistency, disables both comparison and clipping controllers.
    /// No runtime UI generation or model changes.
    /// </summary>
    [DefaultExecutionOrder(-250)]
    [DisallowMultipleComponent]
    public sealed class AtlasRegistrationSceneEvidence : MonoBehaviour
    {
        [SerializeField] private AtlasLandmarkRegistrationAsset registration;
        [SerializeField] private Transform transformedRightGroup;
        [SerializeField] private Vector3 originalRightPosition;
        [SerializeField] private Quaternion originalRightRotation =
            Quaternion.identity;
        [SerializeField] private MonoBehaviour comparisonController;
        [SerializeField] private MonoBehaviour clippingController;
        [SerializeField] private Text evidenceLabel;

        public void Bind(AtlasLandmarkRegistrationAsset source,
            Transform rightGroup, Vector3 originalPosition,
            Quaternion originalRotation, MonoBehaviour compare,
            MonoBehaviour clip, Text label)
        {
            registration = source;
            transformedRightGroup = rightGroup;
            originalRightPosition = originalPosition;
            originalRightRotation = originalRotation;
            comparisonController = compare;
            clippingController = clip;
            evidenceLabel = label;
        }

        private void Awake()
        {
            if (evidenceLabel == null) return;
            try
            {
                if (registration == null || transformedRightGroup == null ||
                    comparisonController == null || clippingController == null ||
                    registration.Study == null)
                    throw new InvalidOperationException("Missing registration scene references.");
                var result = registration.Assess();
                if (!result.IsAcceptable)
                    throw new InvalidOperationException(
                        result.Report.Issues[0].Code);
                var rotation = Quaternion.Normalize(registration.Rotation);
                var expectedPosition = rotation * originalRightPosition +
                    registration.Translation;
                var expectedRotation = rotation * originalRightRotation;
                if (Vector3.Distance(transformedRightGroup.position,
                        expectedPosition) > 0.0001f ||
                    Quaternion.Angle(transformedRightGroup.rotation,
                        expectedRotation) > 0.01f)
                    throw new InvalidOperationException(
                        "Scene group pose no longer matches approved draft transform.");

                evidenceLabel.color = new Color(1f, 0.84f, 0.45f);
                evidenceLabel.text = "РЕГИСТРАЦИЯ — ТЕХНИЧЕСКИЙ ЧЕРНОВИК, НЕ " +
                    "МЕДИЦИНСКОЕ ПОДТВЕРЖДЕНИЕ\n" +
                    "RMS опорных: " +
                    result.ControlRmsMillimeters.ToString("F2") +
                    " мм  |  RMS независимых: " +
                    result.HoldoutRmsMillimeters.ToString("F2") +
                    " мм  |  максимум: " +
                    result.MaximumErrorMillimeters.ToString("F2") + " мм";
            }
            catch (Exception ex)
            {
                // Refuse to show a misleading comparison/clipped scene when
                // the referenced evidence or authored right-side pose has drifted.
                if (comparisonController != null) comparisonController.enabled = false;
                if (clippingController != null) clippingController.enabled = false;
                // Do not leave an invalid anatomical overlay visible. The
                // ScreenSpaceOverlay Canvas remains visible with the error.
                var viewer = comparisonController as AtlasVariationComparisonController;
                if (viewer != null)
                {
                    if (viewer.LeftCamera != null) viewer.LeftCamera.enabled = false;
                    if (viewer.RightCamera != null) viewer.RightCamera.enabled = false;
                }
                evidenceLabel.color = Color.red;
                evidenceLabel.text = "СРАВНЕНИЕ ЗАБЛОКИРОВАНО: ошибка " +
                    "пространственной регистрации. Проверьте Editor Console.";
                Debug.LogError("Atlas registration scene invalid (" +
                    ex.GetType().Name + "): " + ex.Message, this);
            }
        }
    }
}
