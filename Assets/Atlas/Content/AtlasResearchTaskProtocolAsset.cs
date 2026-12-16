using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Content
{
    /// <summary>
    /// An authored deterministic sequence of recognition questions about
    /// existing explicit variation mappings. For research methodology review.
    /// No participant identifiers, randomized trials or medical assessment.
    /// </summary>
    [CreateAssetMenu(fileName = "ResearchTaskProtocol",
        menuName = "Medical Atlas/Research/Comparison Task Protocol")]
    public sealed class AtlasResearchTaskProtocolAsset : ScriptableObject
    {
        [Serializable]
        public sealed class TaskData
        {
            public string taskId;
            [TextArea(2, 5)] public string prompt;
            public string expectedLeftId;
            public string expectedRightId;
        }

        [SerializeField] private string protocolId = "synthetic.demo.protocol";
        [SerializeField] private AtlasVariationStudyAsset study;
        [SerializeField] private string condition = "comparison";
        [SerializeField] private List<TaskData> tasks = new List<TaskData>();

        public string ProtocolId => protocolId;
        public AtlasVariationStudyAsset Study => study;
        public string Condition => condition;
        public IReadOnlyList<TaskData> Tasks => tasks.AsReadOnly();

        public AtlasContentReport Validate()
        {
            var issues = new List<AtlasContentIssue>();
            if (!Regex.IsMatch(protocolId ?? "",
                @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
                Add(issues, "PROTOCOL_ID",
                    "Protocol ID must be stable bounded ASCII.");
            if (!Regex.IsMatch(condition ?? "",
                @"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$"))
                Add(issues, "CONDITION_ID",
                    "Condition ID must be stable bounded ASCII.");
            if (study == null)
            {
                Add(issues, "PROTOCOL_STUDY", "A VariationStudy is required.");
                return new AtlasContentReport(issues);
            }
            var report = study.Validate();
            foreach (var issue in report.Issues)
                if (issue.Severity == AtlasContentSeverity.Error)
                    Add(issues, "STUDY_" + issue.Code, issue.Message);
            if (!report.IsValid) return new AtlasContentReport(issues);
            try
            {
                var session = new AtlasResearchTaskSession(
                    study.BuildComparison(), BuildTasks(), () => 0d);
            }
            catch (Exception ex) when (ex is ArgumentException ||
                                       ex is InvalidOperationException)
            {
                Add(issues, "PROTOCOL_TASKS", ex.Message);
            }
            return new AtlasContentReport(issues);
        }

        public IReadOnlyList<AtlasResearchTask> BuildTasks()
        {
            var result = new List<AtlasResearchTask>();
            foreach (var row in tasks)
                result.Add(row == null ? null : new AtlasResearchTask(
                    row.taskId, row.prompt, row.expectedLeftId,
                    row.expectedRightId));
            return result.AsReadOnly();
        }

        private static void Add(List<AtlasContentIssue> issues,
            string code, string message)
        {
            issues.Add(new AtlasContentIssue(AtlasContentSeverity.Error,
                code, "", message));
        }
    }
}
