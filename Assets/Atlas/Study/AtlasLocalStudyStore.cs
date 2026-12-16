using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Atlas.Core;
using UnityEngine;

namespace Atlas.Study
{
    /// <summary>
    /// Explicit opt-in local-only snapshots. Never uploads, uses no user/device
    /// identifiers, and does not serialize the quiz question text or any models.
    /// Notes are written verbatim, so prohibit patient data in teaching use.
    /// </summary>
    public sealed class AtlasLocalStudyStore
    {
        public const int CurrentSchema = 1;
        public const int MaxBytes = 512 * 1024;
        public const int MaxEntries = 10000;
        private readonly string profileId;
        private readonly string directory;
        public string SavePath { get; }

        [Serializable]
        private sealed class Snapshot
        {
            public int schemaVersion = CurrentSchema;
            public string profileId;
            public string[] favorites = Array.Empty<string>();
            public Entry[] entries = Array.Empty<Entry>();
        }

        [Serializable]
        private sealed class Entry
        {
            public string id;
            public string note;
            public int attempts;
            public int correct;
            public int streak;
            public double lastReactionSeconds;
        }

        public AtlasLocalStudyStore(string persistentDataPath, string stableProfileId)
        {
            if (string.IsNullOrWhiteSpace(persistentDataPath))
                throw new ArgumentException("Application data folder required.",
                    nameof(persistentDataPath));
            if (string.IsNullOrWhiteSpace(stableProfileId) ||
                stableProfileId.Length > 128 ||
                !Regex.IsMatch(stableProfileId, @"^[A-Za-z0-9][A-Za-z0-9._-]*$"))
                throw new ArgumentException("Profile needs a stable ASCII pack ID.",
                    nameof(stableProfileId));
            profileId = stableProfileId;
            directory = Path.Combine(persistentDataPath, "MedicalAtlas", "Study", "v1");
            byte[] digest;
            using (var sha = SHA256.Create())
                digest = sha.ComputeHash(Encoding.UTF8.GetBytes(stableProfileId));
            var hex = BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
            SavePath = Path.Combine(directory, "study-" + hex.Substring(0, 24) + ".json");
        }

        public void Save(AtlasWorkspace workspace)
        {
            if (workspace == null) throw new ArgumentNullException(nameof(workspace));
            var entries = workspace.Journal.Export();
            if (entries.Count > MaxEntries)
                throw new InvalidOperationException("Too many journal rows.");
            var rows = new Entry[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                rows[i] = new Entry
                {
                    id = e.Id,
                    note = e.Note,
                    attempts = e.Attempts,
                    correct = e.Correct,
                    streak = e.Streak,
                    lastReactionSeconds = e.LastReactionSeconds
                };
            }
            var favorites = workspace.ExportFavorites();
            var payload = new Snapshot
            {
                schemaVersion = CurrentSchema,
                profileId = profileId,
                favorites = Copy(favorites),
                entries = rows
            };
            var json = JsonUtility.ToJson(payload, false);
            var byteCount = Encoding.UTF8.GetByteCount(json);
            if (byteCount > MaxBytes)
                throw new InvalidOperationException(
                    "Study snapshot exceeded local size limit; shorten notes.");

            Directory.CreateDirectory(directory);
            var tmp = SavePath + ".tmp";
            var backup = SavePath + ".bak";
            try
            {
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(SavePath))
                {
                    // Atomic replacement on supported desktop filesystems.
                    File.Replace(tmp, SavePath, backup);
                }
                else File.Move(tmp, SavePath);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        /// <summary>
        /// True means data existed and was loaded. The backup is used only if
        /// the main file is unreadable; before recovery it is preserved as .bad.
        /// Invalid foreign profiles/schema are never imported silently.
        /// </summary>
        public bool Load(AtlasWorkspace workspace, out bool restoredBackup)
        {
            if (workspace == null) throw new ArgumentNullException(nameof(workspace));
            restoredBackup = false;
            if (!File.Exists(SavePath))
            {
                // Initial startup may have no file but an interrupted replace
                // could have left a backup; support that recovery too.
                if (!File.Exists(SavePath + ".bak")) return false;
                var restored = Decode(SavePath + ".bak");
                Apply(workspace, restored);
                Directory.CreateDirectory(directory);
                File.Copy(SavePath + ".bak", SavePath, true);
                restoredBackup = true;
                return true;
            }

            try
            {
                var loaded = Decode(SavePath);
                Apply(workspace, loaded);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException ||
                                      ex is InvalidDataException)
            {
                if (!File.Exists(SavePath + ".bak"))
                    throw new InvalidDataException(
                        "Study file is invalid and has no recoverable backup.", ex);
                var backup = Decode(SavePath + ".bak");
                // Never overwrite the only corrupted evidence with new state.
                var damaged = SavePath + ".bad";
                if (!File.Exists(damaged)) File.Copy(SavePath, damaged);
                Apply(workspace, backup);
                File.Copy(SavePath + ".bak", SavePath, true);
                restoredBackup = true;
                return true;
            }
        }

        public string ExportLastQuizCsv(AtlasLearningSession quiz)
        {
            if (quiz == null || !quiz.Completed)
                throw new InvalidOperationException(
                    "Complete a quiz before exporting anonymous results.");
            var text = AtlasQuizCsv.Serialize(quiz);
            Directory.CreateDirectory(directory);
            var name = "AtlasQuiz-" + DateTime.UtcNow.ToString(
                "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) +
                "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".csv";
            var path = Path.Combine(directory, name);
            File.WriteAllText(path, text, new UTF8Encoding(true));
            return path;
        }

        private Snapshot Decode(string path)
        {
            var info = new FileInfo(path);
            if (info.Length < 2 || info.Length > MaxBytes)
                throw new InvalidDataException("Invalid snapshot length.");
            var json = File.ReadAllText(path, new UTF8Encoding(false, true));
            Snapshot data;
            try { data = JsonUtility.FromJson<Snapshot>(json); }
            catch (Exception ex) { throw new InvalidDataException("Invalid study JSON.", ex); }
            if (data == null || data.schemaVersion != CurrentSchema ||
                !string.Equals(data.profileId, profileId, StringComparison.Ordinal) ||
                data.entries == null || data.favorites == null ||
                data.entries.Length > MaxEntries || data.favorites.Length > MaxEntries)
                throw new InvalidDataException("Study snapshot schema/profile is invalid.");
            foreach (var e in data.entries)
                if (e == null || e.note != null && e.note.Length > AtlasStudyJournal.MaximumNoteLength)
                    throw new InvalidDataException("Corrupted study entry.");
            return data;
        }

        private static void Apply(AtlasWorkspace workspace, Snapshot data)
        {
            var entries = new List<AtlasStudyEntry>();
            foreach (var e in data.entries)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.id)) continue;
                entries.Add(new AtlasStudyEntry(e.id, e.note,
                    e.attempts, e.correct, e.streak, e.lastReactionSeconds));
            }
            // Existing catalog filters unknown/removed IDs during import.
            workspace.Journal.Import(entries);
            workspace.ImportFavorites(data.favorites);
        }

        private static string[] Copy(IReadOnlyList<string> values)
        {
            var array = new string[values.Count];
            for (int i = 0; i < values.Count; i++) array[i] = values[i];
            return array;
        }
    }
}
