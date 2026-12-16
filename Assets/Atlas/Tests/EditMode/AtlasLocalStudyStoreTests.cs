using System;
using System.IO;
using Atlas.Core;
using Atlas.Study;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Deferred Unity EditMode tests of private filesystem persistence.
    /// Uses an isolated temporary directory, never user PlayerPrefs/files.
    /// </summary>
    public sealed class AtlasLocalStudyStoreTests
    {
        private string tempRoot;
        private const string Profile = "sample.synthetic.v1";

        [SetUp]
        public void Before()
        {
            tempRoot = Path.Combine(Path.GetTempPath(),
                "AtlasStudyTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [TearDown]
        public void After()
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }

        private AtlasWorkspace Workspace() =>
            new AtlasWorkspace(AtlasCatalog.CreateSyntheticDemo(), () => 0d);

        private AtlasLocalStudyStore Store(string profile = Profile) =>
            new AtlasLocalStudyStore(tempRoot, profile);

        [Test] public void MissingFileReturnsFalseAndDoesNotMutateWorkspace()
        {
            var ws = Workspace();
            bool restored;
            Assert.That(Store().Load(ws, out restored), Is.False);
            Assert.That(restored, Is.False);
            Assert.That(ws.Journal.Export(), Is.Empty);
        }

        [Test] public void NotesFavoritesAndStatisticsRoundTrip()
        {
            var first = Workspace();
            first.Select("demo.object-a");
            first.SetSelectedNote("заметка\nс двумя строками");
            first.ToggleFavorite("demo.sphere");
            first.StartQuiz(new[] { "demo.object-a" });
            first.Select("demo.object-b");
            Store().Save(first);

            var second = Workspace();
            bool restored;
            Assert.That(Store().Load(second, out restored), Is.True);
            Assert.That(restored, Is.False);
            Assert.That(second.IsFavorite("demo.sphere"), Is.True);
            Assert.That(second.Journal.GetNote("demo.object-a"),
                Is.EqualTo("заметка\nс двумя строками"));
            Assert.That(second.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
            Assert.That(second.Journal.GetStats("demo.object-a").Correct, Is.Zero);
        }

        [Test] public void ProfileIdSeparatesUnrelatedContentPacks()
        {
            var first = Workspace();
            first.Select("demo.object-a");
            first.SetSelectedNote("from one profile");
            Store("pack.left").Save(first);
            bool restored;
            var right = Workspace();
            Assert.That(Store("pack.right").Load(right, out restored), Is.False);
            Assert.That(right.Journal.GetNote("demo.object-a"), Is.Empty);
            Assert.That(Store("pack.left").SavePath,
                Is.Not.EqualTo(Store("pack.right").SavePath));
        }

        [Test] public void BackupRecoveryPreservesPreviousValidSnapshot()
        {
            var workspace = Workspace();
            workspace.Select("demo.object-a");
            workspace.SetSelectedNote("FIRST");
            Store().Save(workspace);
            workspace.SetSelectedNote("SECOND");
            Store().Save(workspace);
            File.WriteAllText(Store().SavePath, "CORRUPTED");

            var restoredWorkspace = Workspace();
            bool backupRecovered;
            Assert.That(Store().Load(restoredWorkspace, out backupRecovered), Is.True);
            Assert.That(backupRecovered, Is.True);
            Assert.That(restoredWorkspace.Journal.GetNote("demo.object-a"),
                Is.EqualTo("FIRST"));
            Assert.That(File.Exists(Store().SavePath + ".bad"), Is.True);
        }

        [Test] public void CorruptSnapshotWithoutBackupDoesNotDestroyExistingJournal()
        {
            var workspace = Workspace();
            workspace.Select("demo.object-a");
            workspace.SetSelectedNote("in-memory note");
            var store = Store();
            Directory.CreateDirectory(Path.GetDirectoryName(store.SavePath));
            File.WriteAllText(store.SavePath, "INVALID JSON");
            bool restored;
            Assert.That(() => store.Load(workspace, out restored),
                Throws.TypeOf<InvalidDataException>());
            Assert.That(workspace.Journal.GetNote("demo.object-a"),
                Is.EqualTo("in-memory note"));
        }

        [Test] public void InvalidSchemaOrForeignProfileCannotBeSilentlyImported()
        {
            var store = Store();
            Directory.CreateDirectory(Path.GetDirectoryName(store.SavePath));
            File.WriteAllText(store.SavePath,
                "{\"schemaVersion\":999,\"profileId\":\"" + Profile +
                "\",\"favorites\":[],\"entries\":[]}");
            var workspace = Workspace();
            bool restored;
            Assert.That(() => store.Load(workspace, out restored),
                Throws.TypeOf<InvalidDataException>());
        }

        [Test] public void InvalidProfileCannotEscapeApplicationDataDirectory()
        {
            Assert.That(() => Store("../outside"), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Store("a/b"), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Store(""), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void SameProfileHasStablePathAcrossInstances()
        {
            var a = Store();
            var b = Store();
            Assert.That(a.SavePath, Is.EqualTo(b.SavePath));
            Assert.That(a.SavePath, Does.Contain("MedicalAtlas"));
            Assert.That(a.SavePath, Does.EndWith(".json"));
        }

        [Test] public void CsvExportRequiresCompletedQuiz()
        {
            var workspace = Workspace();
            Assert.That(() => Store().ExportLastQuizCsv(workspace.Quiz),
                Throws.TypeOf<InvalidOperationException>());
            workspace.StartQuiz(new[] { "demo.object-a" });
            workspace.Select("demo.object-a");
            Assert.That(() => Store().ExportLastQuizCsv(workspace.Quiz),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void CsvExportIsAnonymousAndHasExpectedRows()
        {
            var workspace = Workspace();
            workspace.StartQuiz(new[] { "demo.object-a" });
            workspace.Select("demo.object-b");
            workspace.NextQuestion();
            var path = Store().ExportLastQuizCsv(workspace.Quiz);
            var contents = File.ReadAllText(path);
            Assert.That(contents, Does.Contain("question_id,answer_id,correct,reaction_seconds"));
            Assert.That(contents, Does.Contain("demo.object-a"));
            Assert.That(contents, Does.Contain("demo.object-b"));
            Assert.That(contents, Does.Not.Contain("patient_id"));
            Assert.That(contents, Does.Not.Contain("device_id"));
            Assert.That(Path.GetDirectoryName(path),
                Is.EqualTo(Path.GetDirectoryName(Store().SavePath)));
        }

        [Test] public void BackupSnapshotDoesNotStoreRawProfileAsFileName()
        {
            var store = Store("practice.demo.v1");
            var workspace = Workspace();
            store.Save(workspace);
            Assert.That(Path.GetFileName(store.SavePath), Does.Not.Contain("practice.demo.v1"));
            Assert.That(File.Exists(store.SavePath), Is.True);
        }
    }
}
