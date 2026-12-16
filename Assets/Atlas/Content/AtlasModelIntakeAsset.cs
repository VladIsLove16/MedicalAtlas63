using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// An EDITOR-ONLY source intake plan for existing, separately licensed FBX,
    /// OBJ or Prefab assets. No medical model is bundled or fetched by this
    /// class. All clinical/rights attestations are human declarations, not
    /// automated certifications.
    /// </summary>
    [CreateAssetMenu(fileName = "CardiovascularModelIntake",
        menuName = "Medical Atlas/Content/Model Intake (Draft)")]
    public sealed class AtlasModelIntakeAsset : ScriptableObject
    {
        [Serializable]
        public sealed class ModelRow
        {
            public string stableId;
            public string displayName;
            [TextArea(2, 4)] public string description;
            public string keywords;
            [Tooltip("An already imported FBX, OBJ or model Prefab asset.")]
            public GameObject sourceModel;
            public string sourceTitle;
            [TextArea(2, 5)] public string citation;
            public string sourceUrl;
            public string license;
            public string attribution;
            public string rightsCheckedDate;
            [Tooltip("Human checked that this PARTICULAR licence permits this use and redistribution.")]
            public bool rightsAttested;
            [Tooltip("Human checked for identifiable patient data and confirmed none are present.")]
            public bool noPatientIdentifiersAttested;
            public string modelRevision;
            [TextArea(2, 4)] public string acquisitionMethod;
            [Tooltip("Additional position offset AFTER author-calibrated source import.")]
            public Vector3 editorPlacement;
        }

        [SerializeField] private int schemaVersion =
            AtlasModelIntakeValidation.CurrentSchema;
        [SerializeField] private string intakeId = "cardiovascular.draft";
        [SerializeField] private string regionId = "heart.region";
        [SerializeField] private string regionName = "Region awaiting expert review";
        [SerializeField] private AtlasSpatialUnit sourceUnit =
            AtlasSpatialUnit.Unknown;
        [SerializeField] private string coordinateFrame = "";
        [SerializeField] private float metersPerUnityUnit;
        [SerializeField] private List<ModelRow> models = new List<ModelRow>();

        public int SchemaVersion => schemaVersion;
        public string IntakeId => intakeId;
        public string RegionId => regionId;
        public string RegionName => regionName;
        public AtlasSpatialUnit SourceUnit => sourceUnit;
        public string CoordinateFrame => coordinateFrame;
        public float MetersPerUnityUnit => metersPerUnityUnit;
        public IReadOnlyList<ModelRow> Models => models.AsReadOnly();

        public AtlasContentReport ValidateMetadata(
            Func<GameObject, string> unityAssetPath)
        {
            if (unityAssetPath == null)
                throw new ArgumentNullException(nameof(unityAssetPath));
            var converted = new List<AtlasModelIntakeRecord>();
            if (models != null)
                foreach (var model in models)
                    converted.Add(model == null ? null : new AtlasModelIntakeRecord(
                        model.stableId, model.displayName,
                        model.sourceModel == null ? "" : unityAssetPath(model.sourceModel),
                        model.sourceTitle, model.citation, model.sourceUrl,
                        model.license, model.attribution, model.rightsCheckedDate,
                        model.rightsAttested, model.noPatientIdentifiersAttested,
                        model.modelRevision, model.acquisitionMethod));
            return AtlasModelIntakeValidation.Validate(
                schemaVersion, intakeId, regionId, regionName,
                sourceUnit, coordinateFrame, metersPerUnityUnit, converted);
        }
    }
}
