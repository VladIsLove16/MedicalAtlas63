using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// A locally auditable import manifest, not an approved anatomical pack.
    /// The official dataset is not bundled. The user must supply the original
    /// ZIP/OBJ bytes and manually verify coordinate scaling before authoring.
    /// This asset contains no patient or device identifiers.
    /// </summary>
    [CreateAssetMenu(fileName = "BodyParts3D_Aorta_Intake",
        menuName = "Medical Atlas/Medical Sources/BodyParts3D Aortic Intake")]
    public sealed class AtlasBodyParts3DSourceAsset : ScriptableObject
    {
        public const int CurrentSchema = 1;

        [Serializable]
        public sealed class Element
        {
            public string stableId;
            public string fmaId;
            public string fjElementId;
            [Tooltip("Imported original Wavefront OBJ from the official ZIP")]
            public GameObject importedModel;
            public string objSha256;
            public AtlasSpatialUnit declaredUnit = AtlasSpatialUnit.Unknown;
            [Tooltip("Explicit WORLD-SPACE import coordinate frame, axes and origin")]
            public string coordinateFrame;
            [Tooltip("Independently checked scaling, not automatically inferred from OBJ")]
            public float metersPerUnityUnit;
            [TextArea(3, 5)] public string calibrationEvidence;
        }

        [SerializeField] private int schemaVersion = CurrentSchema;
        [SerializeField] private string dataset = AtlasBodyParts3DIntakePolicy.Dataset;
        [SerializeField] private string sourceArchive =
            AtlasBodyParts3DIntakePolicy.ArchiveName;
        [SerializeField] private string sourceArchiveSha256;
        [SerializeField] private string localSourceEvidence =
            "Not yet downloaded or independently verified.";
        [SerializeField] private List<Element> elements = new List<Element>();

        public int SchemaVersion => schemaVersion;
        public string Dataset => dataset;
        public string SourceArchive => sourceArchive;
        public string ArchiveSha256 => sourceArchiveSha256;
        public string SourceEvidence => localSourceEvidence;
        public IReadOnlyList<Element> Elements => elements.AsReadOnly();

        /// <summary>
        /// Metadata gate only. Editor gate ALSO verifies actual imported OBJ
        /// file hashes and that all referenced model assets are real OBJ imports.
        /// </summary>
        public AtlasContentReport ValidateMetadata(
            Func<GameObject, string> unityAssetPath)
        {
            if (unityAssetPath == null)
                throw new ArgumentNullException(nameof(unityAssetPath));
            var evidence = new List<AtlasBodyParts3DEvidence>();
            foreach (var e in elements)
                evidence.Add(e == null ? null : new AtlasBodyParts3DEvidence(
                    e.stableId, e.fmaId, e.fjElementId,
                    e.importedModel != null
                        ? unityAssetPath(e.importedModel) : string.Empty,
                    e.objSha256, e.declaredUnit, e.coordinateFrame,
                    e.metersPerUnityUnit, e.calibrationEvidence));
            var issues = new List<AtlasContentIssue>();
            if (schemaVersion != CurrentSchema ||
                dataset != AtlasBodyParts3DIntakePolicy.Dataset ||
                sourceArchive != AtlasBodyParts3DIntakePolicy.ArchiveName)
                issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error,
                    "SOURCE_SCHEMA", "", "Wrong dataset/schema/archive binding."));
            var report = AtlasBodyParts3DIntakePolicy.Validate(
                sourceArchiveSha256, evidence);
            foreach (var issue in report.Issues) issues.Add(issue);
            return new AtlasContentReport(issues);
        }
    }
}
