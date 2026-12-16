using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// Editor-authored registration for ONE explicit VariationStudy. Coordinates
    /// are points picked/entered in the ORIGINAL, unregistered Comparison scene.
    ///
    /// The right variant is manually mapped to the left world coordinate frame
    /// by quaternion rotation + translation (no scaling, warp, or reflection).
    /// Source registration is not inferred automatically from the model name.
    /// </summary>
    [CreateAssetMenu(fileName = "LandmarkRegistration",
        menuName = "Medical Atlas/Content/Landmark Registration (Draft)")]
    public sealed class AtlasLandmarkRegistrationAsset : ScriptableObject
    {
        [Serializable]
        public sealed class LandmarkRow
        {
            public string id;
            public string leftStructureId;
            public string rightStructureId;
            public Vector3 leftWorldPoint;
            public Vector3 rightOriginalWorldPoint;
            public bool independentHoldout;
            [TextArea(2, 4)] public string anatomicalJustification;
        }

        [SerializeField] private AtlasVariationStudyAsset variationStudy;
        [SerializeField] private Quaternion rightToLeftRotation =
            Quaternion.identity;
        [SerializeField] private Vector3 rightToLeftTranslation = Vector3.zero;
        [Tooltip("Author-chosen, NOT a medically established threshold.")]
        [SerializeField] private float maximumResidualMillimeters = 5f;
        [SerializeField] private List<LandmarkRow> landmarks =
            new List<LandmarkRow>();

        public AtlasVariationStudyAsset Study => variationStudy;
        public Quaternion Rotation => rightToLeftRotation;
        public Vector3 Translation => rightToLeftTranslation;
        public float MaximumResidualMillimeters => maximumResidualMillimeters;
        public IReadOnlyList<LandmarkRow> Landmarks => landmarks.AsReadOnly();

        /// <summary>Validation is read-only and never creates/changes Assets.</summary>
        public AtlasRegistrationAssessment Assess()
        {
            if (variationStudy == null)
                return Invalid("REG_STUDY", "Choose a VariationStudy first.");
            var report = variationStudy.Validate();
            if (!report.IsValid)
                return Invalid("REG_STUDY_INVALID",
                    "Both source packs and the mapping must validate.");

            AtlasRigidRegistrationTransform transform;
            var pairs = new List<AtlasRegistrationLandmark>();
            try
            {
                transform = BuildTransform();
                foreach (var row in landmarks)
                {
                    if (row == null) { pairs.Add(null); continue; }
                    pairs.Add(new AtlasRegistrationLandmark(
                        row.id, row.leftStructureId, row.rightStructureId,
                        Point(row.leftWorldPoint),
                        Point(row.rightOriginalWorldPoint),
                        row.independentHoldout,
                        row.anatomicalJustification));
                }
            }
            catch (Exception ex) when (ex is ArgumentException ||
                                      ex is ArgumentOutOfRangeException)
            {
                return Invalid("REG_TRANSFORM",
                    "Invalid registration rotation, translation or landmark position.");
            }
            return AtlasLandmarkRegistration.Assess(
                variationStudy.LeftPack.BuildGraph(),
                variationStudy.RightPack.BuildGraph(),
                variationStudy.BuildComparison(),
                variationStudy.RegionId, transform, pairs,
                maximumResidualMillimeters);
        }

        public AtlasRigidRegistrationTransform BuildTransform()
        {
            var q = rightToLeftRotation;
            return new AtlasRigidRegistrationTransform(
                new AtlasUnitQuaternion(q.w, q.x, q.y, q.z),
                Point(rightToLeftTranslation));
        }

        private static AtlasPoint3 Point(Vector3 value) =>
            new AtlasPoint3(value.x, value.y, value.z);

        private static AtlasRegistrationAssessment Invalid(
            string code, string message) =>
            new AtlasRegistrationAssessment(new AtlasContentReport(new[]
            {
                new AtlasContentIssue(AtlasContentSeverity.Error, code,
                    "", message)
            }), 0, 0, double.NaN, double.NaN, double.NaN);
    }
}
