using System;
using System.Collections.Generic;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// Two separately authored and reviewed content packs, linked with explicit
    /// correspondence/difference annotations. No geometry is transformed here.
    /// </summary>
    [CreateAssetMenu(fileName = "VariationStudy",
        menuName = "Medical Atlas/Content/Variation Comparison")]
    public sealed class AtlasVariationStudyAsset : ScriptableObject
    {
        public const int CurrentSchema = 1;

        [Serializable]
        public sealed class MappingData
        {
            public string leftId;
            public string rightId;
            public AtlasVariationKind kind = AtlasVariationKind.Corresponding;
            [TextArea(2, 5)] public string note;
        }

        [SerializeField] private string studyId = "variation.draft";
        [SerializeField] private int schemaVersion = CurrentSchema;
        [SerializeField] private string regionId;
        [SerializeField] private string leftTitle = "Typical (draft)";
        [SerializeField] private string rightTitle = "Variant (draft)";
        [SerializeField] private AtlasAnatomyPack leftPack;
        [SerializeField] private AtlasAnatomyPack rightPack;
        [SerializeField] private List<MappingData> mappings = new List<MappingData>();

        public string StudyId => studyId;
        public string RegionId => regionId;
        public string LeftTitle => leftTitle;
        public string RightTitle => rightTitle;
        public AtlasAnatomyPack LeftPack => leftPack;
        public AtlasAnatomyPack RightPack => rightPack;
        public IReadOnlyList<MappingData> MappingRows => mappings.AsReadOnly();
        public bool IsSynthetic => leftPack != null && rightPack != null &&
            leftPack.IsSynthetic && rightPack.IsSynthetic;

        public IReadOnlyList<AtlasVariationMapping> Mappings()
        {
            var result = new List<AtlasVariationMapping>();
            if (mappings != null)
                foreach (var row in mappings)
                    result.Add(row == null ? null : new AtlasVariationMapping(
                        row.leftId, row.rightId, row.kind, row.note));
            return result.AsReadOnly();
        }

        public AtlasContentReport Validate()
        {
            var issues = new List<AtlasContentIssue>();
            if (schemaVersion != CurrentSchema)
                Error(issues, "SCHEMA", "Unsupported variation schema.");
            if (string.IsNullOrWhiteSpace(studyId) ||
                studyId.Length > 80 ||
                !System.Text.RegularExpressions.Regex.IsMatch(studyId,
                    "^[a-zA-Z0-9][a-zA-Z0-9._-]*$"))
                Error(issues, "STUDY_ID", "Use a stable ASCII study identifier.");
            if (string.IsNullOrWhiteSpace(leftTitle) ||
                string.IsNullOrWhiteSpace(rightTitle))
                Error(issues, "TITLES", "Each variant needs an explicit title.");
            if (leftPack == null || rightPack == null)
            {
                Error(issues, "PACKS_MISSING", "Select both content packs.");
                return new AtlasContentReport(issues);
            }
            if (ReferenceEquals(leftPack, rightPack) ||
                string.Equals(leftPack.PackId, rightPack.PackId, StringComparison.Ordinal))
                Error(issues, "SAME_PACK", "Two independent packs with distinct IDs are required.");
            if (leftPack.IsSynthetic != rightPack.IsSynthetic)
                Error(issues, "MIXED_PROVENANCE",
                    "Do not compare synthetic and non-synthetic packs in one study.");

            // Validate both graphs before creating a comparison.
            // Avoid throwing from the Inspector while authoring incomplete data.
            var leftReport = leftPack.Validate();
            var rightReport = rightPack.Validate();
            foreach (var issue in leftReport.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    Error(issues, "LEFT_" + issue.Code, issue.Message);
            foreach (var issue in rightReport.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    Error(issues, "RIGHT_" + issue.Code, issue.Message);
            if (!leftReport.IsValid || !rightReport.IsValid)
                return new AtlasContentReport(issues);
            var report = AtlasVariationComparison.Validate(
                leftPack.BuildGraph(), rightPack.BuildGraph(), regionId, Mappings());
            foreach (var issue in report.Issues) issues.Add(issue);
            return new AtlasContentReport(issues);
        }

        public AtlasVariationComparison BuildComparison()
        {
            var report = Validate();
            if (!report.IsValid)
                throw new InvalidOperationException("Variation study is invalid: " +
                    report.Issues[0].Code);
            return AtlasVariationComparison.Create(
                leftPack.BuildGraph(), rightPack.BuildGraph(), regionId, Mappings());
        }

        private static void Error(List<AtlasContentIssue> issues, string code, string message)
        {
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error,
                code, "", message));
        }
    }
}
