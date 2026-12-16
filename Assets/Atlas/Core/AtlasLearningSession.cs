using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    public enum AtlasLearningMode { Explore, Quiz }

    /// <summary>Immutable answer record for future reproducible research export.</summary>
    public sealed class AtlasQuizAnswer
    {
        public string ExpectedId { get; }
        public string ActualId { get; }
        public bool Correct => string.Equals(ExpectedId, ActualId, StringComparison.Ordinal);
        public double ReactionSeconds { get; }

        public AtlasQuizAnswer(string expectedId, string actualId, double reactionSeconds)
        {
            ExpectedId = expectedId;
            ActualId = actualId;
            ReactionSeconds = Math.Max(0d, reactionSeconds);
        }
    }

    /// <summary>
    /// Deterministic quiz over stable IDs. Caller supplies a monotonic time source.
    /// No Unity APIs, personal data or automatic network transfer.
    /// </summary>
    public sealed class AtlasLearningSession
    {
        private readonly AtlasCatalog catalog;
        private readonly Func<double> now;
        private readonly List<string> questions = new List<string>();
        private readonly List<AtlasQuizAnswer> answers = new List<AtlasQuizAnswer>();
        private int index;
        private double questionStart;

        public bool Started { get; private set; }
        public bool Completed { get; private set; }
        public bool AwaitingNext { get; private set; }
        public int CurrentNumber => Started ? Math.Min(index + 1, questions.Count) : 0;
        public int TotalQuestions => questions.Count;
        public int CorrectCount { get; private set; }
        public string CurrentTargetId => Started && !Completed ? questions[index] : null;
        public string CurrentTargetName => catalog.Find(CurrentTargetId)?.Name ?? string.Empty;
        public AtlasQuizAnswer LastAnswer => answers.Count > 0 ? answers[answers.Count - 1] : null;
        public IReadOnlyList<AtlasQuizAnswer> Answers => answers.AsReadOnly();

        public AtlasLearningSession(AtlasCatalog catalog, Func<double> now)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.now = now ?? throw new ArgumentNullException(nameof(now));
        }

        public void Begin()
        {
            Begin(null);
        }

        /// <summary>
        /// Begin a deterministic practice set in the explicitly provided order.
        /// Null means the complete catalog. No randomization, skipped IDs, or
        /// hidden reordering: research sessions remain reproducible.
        /// The subset is validated before replacing an active session.
        /// </summary>
        public void Begin(IEnumerable<string> targetIds)
        {
            var nextQuestions = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (targetIds == null)
            {
                foreach (var entry in catalog.Entries)
                    nextQuestions.Add(entry.Id);
            }
            else
            {
                foreach (var id in targetIds)
                {
                    if (!catalog.Contains(id))
                        throw new ArgumentException(
                            "Quiz references an unknown catalog ID.", nameof(targetIds));
                    if (!seen.Add(id))
                        throw new ArgumentException(
                            "Quiz contains a duplicate target ID.", nameof(targetIds));
                    nextQuestions.Add(id);
                }
            }
            if (nextQuestions.Count == 0)
                throw new ArgumentException("Quiz needs at least one target.", nameof(targetIds));

            questions.Clear();
            questions.AddRange(nextQuestions);
            answers.Clear();
            index = 0;
            CorrectCount = 0;
            Started = true;
            Completed = false;
            AwaitingNext = false;
            questionStart = now();
        }

        public bool TryAnswer(string id)
        {
            if (!Started || Completed || AwaitingNext || !catalog.Contains(id)) return false;
            var elapsed = Math.Max(0d, now() - questionStart);
            var answer = new AtlasQuizAnswer(questions[index], id, elapsed);
            answers.Add(answer);
            if (answer.Correct) CorrectCount++;
            AwaitingNext = true;
            return true;
        }

        public bool Next()
        {
            if (!Started || Completed || !AwaitingNext) return false;
            if (index + 1 == questions.Count)
            {
                Completed = true;
                AwaitingNext = false;
                return true;
            }
            index++;
            AwaitingNext = false;
            questionStart = now();
            return true;
        }
    }
}
