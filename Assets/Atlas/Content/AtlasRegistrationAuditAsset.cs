using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// Editable audit evidence, not an automatic alignment solver or a
    /// clinically validated geometric registration. All coordinates refer
    /// to the corresponding variant's AUTHORED world scene coordinates.
    /// No source meshes/prefabs/scenes are modified by this asset.
    /// </summary>
    [CreateAssetMenu(fileName = "RegistrationAudit",
        menuName = "Medical Atlas/Content/Registration Audit (Draft)")]
    public sealed class AtlasRegistrationAuditAsset : ScriptableObject
    {
        [Serializable]
        public sealed class LandmarkRow
        {
            public string label;
            public string leftStructureId;
            public string rightStructureId;
            public Vector3 leftWorld;
            public Vector3 rightWorld;
            [TextArea(2, 4)]
            public string methodNote;
        }

        [SerializeField] private string auditId = "registration.draft";
        [SerializeField] private AtlasVariationStudyAsset study;
        [SerializeField] private Quaternion rightToLeftRotation =
            Quaternion.identity;
        [SerializeField] private Vector3 rightToLeftTranslation = Vector3.zero;
        [SerializeField, Min(0.001f)]
        private float toleranceMillimeters = 5f;
        [SerializeField] private List<LandmarkRow> landmarks =
            new List<LandmarkRow>();
        [SerializeField, TextArea(2, 5)]
        private string registrationProtocol;
        [SerializeField, TextArea(2, 5)]
        private string reviewerNotes;

        public string AuditId => auditId;
        public AtlasVariationStudyAsset Study => study;
        public Quaternion RightToLeftRotation => rightToLeftRotation;
        public Vector3 RightToLeftTranslation => rightToLeftTranslation;
        public float ToleranceMillimeters => toleranceMillimeters;
        public IReadOnlyList<LandmarkRow> Landmarks => landmarks.AsReadOnly();
        public string Protocol => registrationProtocol;
        public string ReviewerNotes => reviewerNotes;

        public AtlasRegistrationAudit Evaluate()
        {
            if (study == null)
                throw new InvalidOperationException("Assign a VariationStudy.");
            if (!study.Validate().IsValid)
                throw new InvalidOperationException(
                    "VariationStudy and two source packs must be valid first.");
            if (string.IsNullOrWhiteSpace(registrationProtocol))
                throw new InvalidOperationException(
                    "Describe how the manual points and pose were obtained.");
            var left = study.LeftPack.BuildGraph();
            var right = study.RightPack.BuildGraph();
            var mapping = study.BuildComparison();
            var rotation = rightToLeftRotation;
            var translation = rightToLeftTranslation;
            var pose = new AtlasRigidRegistrationPose(
                rotation.x, rotation.y, rotation.z, rotation.w,
                new AtlasPoint3(translation.x, translation.y, translation.z));
            var converted = new List<AtlasRegistrationLandmark>();
            foreach (var row in landmarks)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.methodNote))
                    throw new InvalidOperationException(
                        "Every landmark needs a method note identifying its origin.");
                converted.Add(new AtlasRegistrationLandmark(
                    row.label, row.leftStructureId, row.rightStructureId,
                    new AtlasPoint3(row.leftWorld.x,
                        row.leftWorld.y, row.leftWorld.z),
                    new AtlasPoint3(row.rightWorld.x,
                        row.rightWorld.y, row.rightWorld.z)));
            }
            return AtlasRegistrationAudit.Evaluate(left, right, mapping,
                pose, converted, toleranceMillimeters);
        }
    }
}
