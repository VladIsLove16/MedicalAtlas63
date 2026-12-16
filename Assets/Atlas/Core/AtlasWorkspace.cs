using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Single application state for catalog navigation, favorites, visibility and training.
    /// GameObject/Canvas adapters are consumers; none live here.
    /// </summary>
    public sealed class AtlasWorkspace
    {
        private readonly HashSet<string> favorites = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, bool> isolatedVisibility =
            new Dictionary<string, bool>(StringComparer.Ordinal);
        private string query = string.Empty;
        private string group;
        private bool favoritesOnly;
        private bool isolated;

        public AtlasCatalog Catalog { get; }
        public AtlasSession Session { get; }
        public AtlasLearningSession Quiz { get; }
        public AtlasStudyJournal Journal { get; }
        public AtlasLearningMode Mode { get; private set; }
        public string Query => query;
        public string Group => group;
        public bool FavoritesOnly => favoritesOnly;
        public bool IsIsolated => isolated;
        public string SelectedId => Session.Selected?.Id;
        public AtlasCatalogEntry Selected => Catalog.Find(SelectedId);
        public IReadOnlyList<AtlasCatalogEntry> VisibleEntries =>
            Catalog.Filter(query, group, favoritesOnly, IsFavorite);
        public event Action Changed;

        public AtlasWorkspace(AtlasCatalog catalog, Func<double> timeSource)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Session = catalog.CreateSession();
            Quiz = new AtlasLearningSession(catalog, timeSource);
            Journal = new AtlasStudyJournal(catalog);
            Session.Changed += () => Changed?.Invoke();
            Journal.Changed += () => Changed?.Invoke();
        }

        public bool IsFavorite(string id) => id != null && favorites.Contains(id);

        public IReadOnlyList<string> ExportFavorites()
        {
            var result = new List<string>();
            foreach (var entry in Catalog.Entries)
                if (favorites.Contains(entry.Id)) result.Add(entry.Id);
            return result.AsReadOnly();
        }

        public void ImportFavorites(IEnumerable<string> ids)
        {
            if (ids == null) return;
            var before = ExportFavorites();
            favorites.Clear();
            foreach (var id in ids)
                if (Catalog.Contains(id)) favorites.Add(id);
            var after = ExportFavorites();
            if (before.Count != after.Count)
            {
                Changed?.Invoke();
                return;
            }
            for (int i = 0; i < after.Count; i++)
                if (before[i] != after[i]) { Changed?.Invoke(); return; }
        }

        public bool ToggleFavorite(string id)
        {
            if (!Catalog.Contains(id)) return false;
            if (!favorites.Add(id)) favorites.Remove(id);
            Changed?.Invoke();
            return true;
        }

        public void SetQuery(string text)
        {
            var next = (text ?? string.Empty).Trim();
            if (query == next) return;
            query = next;
            Changed?.Invoke();
        }

        public void CycleGroup()
        {
            var groups = Catalog.Groups;
            if (group == null) group = groups[0];
            else
            {
                int index = -1;
                for (int i = 0; i < groups.Count; i++)
                    if (groups[i] == group) { index = i; break; }
                group = index + 1 >= groups.Count ? null : groups[index + 1];
            }
            Changed?.Invoke();
        }

        public void ToggleFavoritesFilter()
        {
            favoritesOnly = !favoritesOnly;
            Changed?.Invoke();
        }

        public bool Select(string id)
        {
            if (!Catalog.Contains(id)) return false;
            if (Mode == AtlasLearningMode.Quiz)
            {
                var accepted = Quiz.TryAnswer(id);
                if (accepted)
                {
                    // Exactly one aggregate update per accepted answer.
                    // Failed clicks while AwaitingNext cannot increment stats.
                    Journal.ApplyAnswers(new[] { Quiz.LastAnswer });
                }
                return accepted;
            }

            if (!Session.TrySelect(id)) return false;
            if (isolated) ApplyIsolation(id);
            return true;
        }

        public bool ToggleSelectedVisibility()
        {
            if (Mode != AtlasLearningMode.Explore || SelectedId == null || isolated) return false;
            return Session.ToggleSelectedVisibility();
        }

        public bool ToggleIsolation()
        {
            if (Mode != AtlasLearningMode.Explore || SelectedId == null) return false;
            if (isolated)
            {
                RestoreIsolation();
            }
            else
            {
                isolatedVisibility.Clear();
                foreach (var entry in Catalog.Entries)
                    isolatedVisibility.Add(entry.Id, Session.IsVisible(entry.Id));
                isolated = true;
                ApplyIsolation(SelectedId);
            }
            Changed?.Invoke();
            return true;
        }

        private void ApplyIsolation(string selectedId)
        {
            foreach (var entry in Catalog.Entries)
                Session.TrySetVisibility(entry.Id, entry.Id == selectedId);
        }

        private void RestoreIsolation()
        {
            if (!isolated) return;
            isolated = false;
            foreach (var entry in Catalog.Entries)
                Session.TrySetVisibility(entry.Id, isolatedVisibility[entry.Id]);
            isolatedVisibility.Clear();
        }

        public void ShowAll()
        {
            isolated = false;
            isolatedVisibility.Clear();
            foreach (var entry in Catalog.Entries) Session.TrySetVisibility(entry.Id, true);
            Changed?.Invoke();
        }

        public void ResetView()
        {
            isolated = false;
            isolatedVisibility.Clear();
            Session.Reset();
            Changed?.Invoke();
        }

        public void StartQuiz()
        {
            StartQuiz(null);
        }

        public void StartQuiz(IEnumerable<string> targetIds)
        {
            // Validate before touching Mode, visibility or previous progress.
            Quiz.Begin(targetIds);
            Mode = AtlasLearningMode.Quiz;
            ShowAll();
            Session.Reset();
            Changed?.Invoke();
        }

        /// <summary>
        /// In catalog order, prioritize structures that have wrong answers or
        /// fewer than two consecutive successes. If none are known yet, use
        /// the complete catalog. No sorting on personal identifiers.
        /// </summary>
        public void StartWeakAreasQuiz(int maxQuestions)
        {
            if (maxQuestions < 1)
                throw new ArgumentOutOfRangeException(nameof(maxQuestions));
            var selected = new List<string>();
            foreach (var entry in Catalog.Entries)
            {
                var stats = Journal.GetStats(entry.Id);
                if (stats.Attempts > 0 &&
                    (stats.Correct < stats.Attempts || stats.Streak < 2))
                {
                    selected.Add(entry.Id);
                    if (selected.Count == maxQuestions) break;
                }
            }
            if (selected.Count > 0) StartQuiz(selected);
            else StartQuiz();
        }

        public bool SetSelectedNote(string value)
        {
            return Mode == AtlasLearningMode.Explore &&
                SelectedId != null && Journal.SetNote(SelectedId, value);
        }

        public void LeaveQuiz()
        {
            if (Mode == AtlasLearningMode.Explore) return;
            Mode = AtlasLearningMode.Explore;
            Changed?.Invoke();
        }

        public bool NextQuestion()
        {
            if (Mode != AtlasLearningMode.Quiz || !Quiz.Next()) return false;
            Changed?.Invoke();
            return true;
        }
    }
}
