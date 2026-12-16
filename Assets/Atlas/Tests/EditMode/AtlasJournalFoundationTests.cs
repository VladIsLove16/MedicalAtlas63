using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Journal-only regression tests from old experimental source. Tests of the
    /// advanced Workspace UI are deferred until the prototype is integrated.
    /// </summary>
    public sealed class AtlasJournalFoundationTests
    {
        private static AtlasCatalog Catalog() => AtlasCatalog.CreateSyntheticDemo();

        [Test] public void EmptyJournalHasNoProgressOrNote()
        {
            var journal = new AtlasStudyJournal(Catalog());
            Assert.That(journal.GetNote("demo.object-a"), Is.Empty);
            Assert.That(journal.GetStats("demo.object-a").Attempts, Is.Zero);
            Assert.That(journal.Export().Count, Is.Zero);
        }

        [Test] public void NoteCanBeStoredAndRemoved()
        {
            var journal = new AtlasStudyJournal(Catalog());
            Assert.That(journal.SetNote("demo.object-a", "Моя заметка\nВторая строка"), Is.True);
            Assert.That(journal.GetNote("demo.object-a"), Is.EqualTo("Моя заметка\nВторая строка"));
            Assert.That(journal.SetNote("demo.object-a", ""), Is.True);
            Assert.That(journal.Export().Count, Is.Zero);
        }

        [Test] public void RejectUnknownNoteWithoutNotification()
        {
            var journal = new AtlasStudyJournal(Catalog());
            var events = 0;
            journal.Changed += () => events++;
            Assert.That(journal.SetNote("unknown", "test"), Is.False);
            Assert.That(events, Is.Zero);
        }

        [Test] public void SameNoteDoesNotRaiseDuplicateEvent()
        {
            var journal = new AtlasStudyJournal(Catalog());
            var events = 0;
            journal.Changed += () => events++;
            journal.SetNote("demo.object-a", "first");
            journal.SetNote("demo.object-a", "first");
            Assert.That(events, Is.EqualTo(1));
        }

        [Test] public void OversizedNoteIsRejected()
        {
            var journal = new AtlasStudyJournal(Catalog());
            Assert.That(() => journal.SetNote("demo.object-a",
                new string('x', AtlasStudyJournal.MaximumNoteLength + 1)),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void JournalRoundTripPreservesNotesAndStatistics()
        {
            var original = new AtlasStudyJournal(Catalog());
            original.SetNote("demo.object-a", "Повторить");
            original.ApplyAnswers(new[]
            {
                new AtlasQuizAnswer("demo.object-a", "demo.object-b", 3.5d),
                new AtlasQuizAnswer("demo.object-a", "demo.object-a", 1.25d)
            });
            var restored = new AtlasStudyJournal(Catalog());
            restored.Import(original.Export());
            Assert.That(restored.GetNote("demo.object-a"), Is.EqualTo("Повторить"));
            Assert.That(restored.GetStats("demo.object-a").Attempts, Is.EqualTo(2));
            Assert.That(restored.GetStats("demo.object-a").Correct, Is.EqualTo(1));
            Assert.That(restored.GetStats("demo.object-a").Streak, Is.EqualTo(1));
            Assert.That(restored.GetStats("demo.object-a").LastReactionSeconds, Is.EqualTo(1.25d));
        }

        [Test] public void ImportSkipsRemovedIdsAndClampsMalformedCounts()
        {
            var journal = new AtlasStudyJournal(Catalog());
            journal.Import(new[]
            {
                new AtlasStudyEntry("unknown", "unknown", 10, 10, 10, 1d),
                new AtlasStudyEntry("demo.object-a", "note", 2, 20, 8, double.NaN)
            });
            Assert.That(journal.Export().Count, Is.EqualTo(1));
            Assert.That(journal.GetStats("demo.object-a").Correct, Is.EqualTo(2));
            Assert.That(journal.GetStats("demo.object-a").Streak, Is.EqualTo(2));
            Assert.That(journal.GetStats("demo.object-a").LastReactionSeconds, Is.Zero);
        }

        [Test] public void ExportUsesCatalogOrder()
        {
            var journal = new AtlasStudyJournal(Catalog());
            journal.SetNote("demo.sphere", "D");
            journal.SetNote("demo.object-a", "A");
            var exported = journal.Export();
            Assert.That(exported[0].Id, Is.EqualTo("demo.object-a"));
            Assert.That(exported[1].Id, Is.EqualTo("demo.sphere"));
        }

    }
}
