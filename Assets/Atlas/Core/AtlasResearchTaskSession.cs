using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Atlas.Core
{
    /// <summary>
    /// A fixed, author-reviewed research task. The answer is the EXPLICIT
    /// mapping pair; no mesh classification or medical conclusion is inferred.
    /// </summary>
    public sealed class AtlasResearchTask
    {
        public string Id { get; }
        public string Prompt { get; }
        public string ExpectedLeftId { get; }
        public string ExpectedRightId { get; }

        public AtlasResearchTask(string id, string prompt, string leftId, string rightId)
        {
            Id = id ?? "";
            Prompt = prompt ?? "";
            ExpectedLeftId = leftId ?? "";
            ExpectedRightId = rightId ?? "";
        }
    }

    public sealed class AtlasResearchResponse
    {
        public string TaskId { get; }
        public string ExpectedLeftId { get; }
        public string ExpectedRightId { get; }
        public string SelectedLeftId { get; }
        public string SelectedRightId { get; }
        public double ReactionSeconds { get; }
        public bool Correct =>
            string.Equals(ExpectedLeftId, SelectedLeftId, StringComparison.Ordinal) &&
            string.Equals(ExpectedRightId, SelectedRightId, StringComparison.Ordinal);

        public AtlasResearchResponse(AtlasResearchTask task,
            string selectedLeft, string selectedRight, double seconds)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            TaskId = task.Id;
            ExpectedLeftId = task.ExpectedLeftId;
            ExpectedRightId = task.ExpectedRightId;
            SelectedLeftId = selectedLeft ?? "";
            SelectedRightId = selectedRight ?? "";
            ReactionSeconds = seconds;
        }
    }

    /// <summary>
    /// A fully deterministic opt-in task sequence for synthetic demonstrations
    /// or later approved investigations. Does not identify participants,
    /// store personal information or claim experimental validity.
    /// Time source is injected, so tests can reproduce the exact results.
    /// </summary>
    public sealed class AtlasResearchTaskSession
    {
        public const int MaxTasks = 100;
        private static readonly Regex SafeId =
            new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$");
        private readonly Func<double> clock;
        private readonly List<AtlasResearchTask> tasks;
        private readonly List<AtlasResearchResponse> responses =
            new List<AtlasResearchResponse>();
        private int index;
        private double startOfTask;

        public bool Started { get; private set; }
        public bool Completed { get; private set; }
        public bool AwaitingNext { get; private set; }
        public bool Aborted { get; private set; }
        public int CurrentNumber => Started ? Math.Min(index + 1, tasks.Count) : 0;
        public int TotalTasks => tasks.Count;
        public int CorrectCount { get; private set; }
        public AtlasResearchTask CurrentTask =>
            Started && !Completed && !Aborted ? tasks[index] : null;
        public IReadOnlyList<AtlasResearchResponse> Responses => responses.AsReadOnly();
        public bool CanExport => Completed && !Aborted &&
            responses.Count == tasks.Count;

        public AtlasResearchTaskSession(AtlasVariationComparison comparison,
            IEnumerable<AtlasResearchTask> sequence, Func<double> now)
        {
            if (comparison == null) throw new ArgumentNullException(nameof(comparison));
            clock = now ?? throw new ArgumentNullException(nameof(now));
            if (sequence == null) throw new ArgumentNullException(nameof(sequence));
            tasks = new List<AtlasResearchTask>(sequence);
            if (tasks.Count == 0 || tasks.Count > MaxTasks)
                throw new ArgumentException("Task count must be 1..100.", nameof(sequence));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var task in tasks)
            {
                if (task == null || !SafeId.IsMatch(task.Id) ||
                    string.IsNullOrWhiteSpace(task.Prompt) ||
                    task.Prompt.Length > 500 || !ids.Add(task.Id))
                    throw new ArgumentException("Invalid or repeated research task.", nameof(sequence));
                bool found = false;
                foreach (var mapping in comparison.Mappings)
                    if (string.Equals(mapping.LeftId, task.ExpectedLeftId,
                            StringComparison.Ordinal) &&
                        string.Equals(mapping.RightId, task.ExpectedRightId,
                            StringComparison.Ordinal))
                    {
                        found = true;
                        break;
                    }
                if (!found)
                    throw new ArgumentException(
                        "Expected answer must name an exact reviewed mapping.", nameof(sequence));
            }
        }

        public void Begin()
        {
            var t = clock();
            if (!Finite(t)) throw new InvalidOperationException("Invalid timer.");
            responses.Clear();
            index = 0;
            CorrectCount = 0;
            Started = true;
            Completed = false;
            AwaitingNext = false;
            Aborted = false;
            startOfTask = t;
        }

        /// <summary>One submitted answer per task. Null selection is rejected.</summary>
        public bool Submit(string selectedLeftId, string selectedRightId)
        {
            if (!Started || Aborted || Completed || AwaitingNext ||
                (string.IsNullOrEmpty(selectedLeftId) &&
                 string.IsNullOrEmpty(selectedRightId)))
                return false;
            var t = clock();
            if (!Finite(t) || t < startOfTask)
                throw new InvalidOperationException("Research timer moved backwards.");
            var response = new AtlasResearchResponse(
                tasks[index], selectedLeftId, selectedRightId, t - startOfTask);
            responses.Add(response);
            if (response.Correct) CorrectCount++;
            AwaitingNext = true;
            return true;
        }

        public bool Next()
        {
            if (!Started || Aborted || Completed || !AwaitingNext) return false;
            if (index + 1 == tasks.Count)
            {
                Completed = true;
                AwaitingNext = false;
                return true;
            }
            var t = clock();
            if (!Finite(t)) throw new InvalidOperationException("Invalid timer.");
            index++;
            startOfTask = t;
            AwaitingNext = false;
            return true;
        }

        public void Abort()
        {
            if (!Started || Completed) return;
            Aborted = true;
            AwaitingNext = false;
        }

        /// <summary>
        /// Local anonymous data export. No username, device/session ID, IP,
        /// timestamp, personally identifying field, or study prompt text.
        /// Not a participant-level statistical dataset.
        /// </summary>
        public string ToCsv(string studyId, string protocolId, string condition)
        {
            if (!CanExport) throw new InvalidOperationException(
                "Complete the task sequence before export.");
            if (!SafeId.IsMatch(studyId ?? "") ||
                !SafeId.IsMatch(protocolId ?? "") ||
                !SafeId.IsMatch(condition ?? ""))
                throw new ArgumentException("Only bounded safe ASCII study identifiers.");
            var sb = new StringBuilder();
            sb.Append("schema_version,study_id,protocol_id,condition,task_id,")
                .Append("expected_left_id,expected_right_id,selected_left_id,")
                .Append("selected_right_id,correct,reaction_seconds\r\n");
            foreach (var response in responses)
                sb.Append("1,").Append(studyId).Append(',')
                    .Append(protocolId).Append(',').Append(condition).Append(',')
                    .Append(response.TaskId).Append(',')
                    .Append(Quote(response.ExpectedLeftId)).Append(',')
                    .Append(Quote(response.ExpectedRightId)).Append(',')
                    .Append(Quote(response.SelectedLeftId)).Append(',')
                    .Append(Quote(response.SelectedRightId)).Append(',')
                    .Append(response.Correct ? "1" : "0").Append(',')
                    .Append(response.ReactionSeconds.ToString("F3",
                        CultureInfo.InvariantCulture)).Append("\r\n");
            return sb.ToString();
        }

        private static string Quote(string value) =>
            "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";

        private static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
