using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>Immutable per-structure study statistics.</summary>
    public sealed class AtlasStudyStats
    {
        public string StructureId { get; }
        public int Attempts { get; }
        public int Correct { get; }
        public int Streak { get; }
        public double LastReactionSeconds { get; }

        public AtlasStudyStats(string structureId, int attempts, int correct, int streak,
            double lastReactionSeconds)
        {
            StructureId = structureId;
            Attempts = attempts;
            Correct = correct;
            Streak = streak;
            LastReactionSeconds = lastReactionSeconds;
        }
    }

    /// <summary>Portable snapshot data; Unity JSON serialization lives outside Core.</summary>
    public sealed class AtlasStudyEntry
    {
        public string Id { get; }
        public string Note { get; }
        public int Attempts { get; }
        public int Correct { get; }
        public int Streak { get; }
        public double LastReactionSeconds { get; }

        public AtlasStudyEntry(string id, string note, int attempts, int correct,
            int streak, double lastReactionSeconds)
        {
            Id = id;
            Note = note ?? string.Empty;
            Attempts = attempts;
            Correct = correct;
            Streak = streak;
            LastReactionSeconds = lastReactionSeconds;
        }
    }

    /// <summary>
    /// Notes and aggregated practice statistics indexed by stable catalog IDs.
    /// No identifiers of people, Unity dependencies, or automatic remote upload.
    /// </summary>
    public sealed class AtlasStudyJournal
    {
        public const int MaximumNoteLength = 2048;
        private readonly AtlasCatalog catalog;
        private readonly Dictionary<string, string> notes =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, AtlasStudyStats> stats =
            new Dictionary<string, AtlasStudyStats>(StringComparer.Ordinal);

        public event Action Changed;

        public AtlasStudyJournal(AtlasCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public string GetNote(string id) =>
            id != null && notes.TryGetValue(id, out var note) ? note : string.Empty;

        public AtlasStudyStats GetStats(string id) =>
            id != null && stats.TryGetValue(id, out var current)
                ? current : new AtlasStudyStats(id, 0, 0, 0, 0d);

        public bool SetNote(string id, string text)
        {
            if (!catalog.Contains(id)) return false;
            var value = text ?? string.Empty;
            if (value.Length > MaximumNoteLength)
                throw new ArgumentException("Note exceeds the allowed length.", nameof(text));
            if (GetNote(id) == value) return true;
            if (value.Length == 0) notes.Remove(id);
            else notes[id] = value;
            Changed?.Invoke();
            return true;
        }

        public void ApplyAnswers(IEnumerable<AtlasQuizAnswer> answers)
        {
            if (answers == null) throw new ArgumentNullException(nameof(answers));
            var changed = false;
            foreach (var answer in answers)
            {
                if (answer == null || !catalog.Contains(answer.ExpectedId)) continue;
                var old = GetStats(answer.ExpectedId);
                var correct = old.Correct + (answer.Correct ? 1 : 0);
                var streak = answer.Correct ? old.Streak + 1 : 0;
                stats[answer.ExpectedId] = new AtlasStudyStats(answer.ExpectedId,
                    old.Attempts + 1, correct, streak,
                    SafeTime(answer.ReactionSeconds));
                changed = true;
            }
            if (changed) Changed?.Invoke();
        }

        public IReadOnlyList<AtlasStudyEntry> Export()
        {
            var result = new List<AtlasStudyEntry>();
            foreach (var entry in catalog.Entries)
            {
                var id = entry.Id;
                var s = GetStats(id);
                var note = GetNote(id);
                if (s.Attempts == 0 && note.Length == 0) continue;
                result.Add(new AtlasStudyEntry(id, note, s.Attempts, s.Correct,
                    s.Streak, s.LastReactionSeconds));
            }
            return result.AsReadOnly();
        }

        public void Import(IEnumerable<AtlasStudyEntry> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            var nextNotes = new Dictionary<string, string>(StringComparer.Ordinal);
            var nextStats = new Dictionary<string, AtlasStudyStats>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (entry == null || !catalog.Contains(entry.Id)) continue;
                if (nextNotes.ContainsKey(entry.Id) || nextStats.ContainsKey(entry.Id))
                    continue;
                var note = entry.Note ?? string.Empty;
                if (note.Length > MaximumNoteLength)
                    note = note.Substring(0, MaximumNoteLength);
                if (note.Length > 0) nextNotes.Add(entry.Id, note);
                var attempts = Math.Max(0, entry.Attempts);
                var correct = Math.Max(0, Math.Min(entry.Correct, attempts));
                var streak = Math.Max(0, Math.Min(entry.Streak, correct));
                if (attempts > 0)
                    nextStats.Add(entry.Id, new AtlasStudyStats(entry.Id,
                        attempts, correct, streak, SafeTime(entry.LastReactionSeconds)));
            }
            notes.Clear();
            foreach (var pair in nextNotes) notes.Add(pair.Key, pair.Value);
            stats.Clear();
            foreach (var pair in nextStats) stats.Add(pair.Key, pair.Value);
            Changed?.Invoke();
        }

        private static double SafeTime(double seconds) =>
            double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0d
                ? 0d : seconds;
    }
}
