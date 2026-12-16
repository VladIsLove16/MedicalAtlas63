using System;
using System.Collections.Generic;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Deferred Unity EditMode regression cases for the P1 study workflow.
    /// No test execution in this development batch.
    /// </summary>
    public sealed class AtlasStudyWorkflowTests
    {
        private static AtlasWorkspace New(Func<double> time = null)
        {
            return new AtlasWorkspace(AtlasCatalog.CreateSyntheticDemo(),
                time ?? (() => 0d));
        }

        [Test] public void AcceptedAnswerAddsExactlyOneJournalAttempt()
        {
            var ws = New();
            ws.StartQuiz();
            Assert.That(ws.Select("demo.object-a"), Is.True);
            Assert.That(ws.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
            Assert.That(ws.Journal.GetStats("demo.object-a").Correct, Is.EqualTo(1));
            Assert.That(ws.Select("demo.object-a"), Is.False);
            Assert.That(ws.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
        }

        [Test] public void WrongSelectionIsRecordedAgainstExpectedStructure()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            Assert.That(ws.Select("demo.object-b"), Is.True);
            Assert.That(ws.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
            Assert.That(ws.Journal.GetStats("demo.object-a").Correct, Is.Zero);
            Assert.That(ws.Journal.GetStats("demo.object-b").Attempts, Is.Zero);
        }

        [Test] public void QuizRestartDoesNotEraseAggregateLearningHistory()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            ws.Select("demo.object-a");
            ws.NextQuestion();
            ws.StartQuiz(new[] { "demo.object-a" });
            ws.Select("demo.object-b");
            var stats = ws.Journal.GetStats("demo.object-a");
            Assert.That(stats.Attempts, Is.EqualTo(2));
            Assert.That(stats.Correct, Is.EqualTo(1));
            Assert.That(stats.Streak, Is.Zero);
        }

        [Test] public void ReproducibleSubsetPreservesGivenOrder()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.sphere", "demo.object-a" });
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.sphere"));
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(2));
            ws.Select("demo.sphere");
            ws.NextQuestion();
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-a"));
        }

        [Test] public void DuplicateSubsetIsRejectedBeforeDestroyingCurrentQuiz()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            Assert.That(() => ws.StartQuiz(new[] { "demo.sphere", "demo.sphere" }),
                Throws.TypeOf<ArgumentException>());
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(1));
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-a"));
        }

        [Test] public void UnknownSubsetIsRejectedBeforeChangingMode()
        {
            var ws = New();
            Assert.That(() => ws.StartQuiz(new[] { "missing" }),
                Throws.TypeOf<ArgumentException>());
            Assert.That(ws.Mode, Is.EqualTo(AtlasLearningMode.Explore));
            Assert.That(ws.Quiz.Started, Is.False);
        }

        [Test] public void EmptySubsetIsRejected()
        {
            var ws = New();
            Assert.That(() => ws.StartQuiz(new string[0]),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void NullSubsetRetainsLegacyWholeCatalogBehavior()
        {
            var ws = New();
            ws.StartQuiz(null);
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(ws.Catalog.Entries.Count));
        }

        [Test] public void WeakQuizTargetsIncorrectlyAnsweredStructure()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            ws.Select("demo.object-b");
            ws.NextQuestion();
            ws.LeaveQuiz();
            ws.StartWeakAreasQuiz(10);
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(1));
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-a"));
        }

        [Test] public void WeakQuizUsesCatalogOrderAndQuestionCap()
        {
            var ws = New();
            ws.Journal.ApplyAnswers(new[]
            {
                new AtlasQuizAnswer("demo.object-b", "demo.sphere", 0.5),
                new AtlasQuizAnswer("demo.object-a", "demo.sphere", 0.5),
                new AtlasQuizAnswer("demo.prism", "demo.sphere", 0.5)
            });
            ws.StartWeakAreasQuiz(2);
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(2));
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-a"));
            ws.Select("demo.object-a");
            ws.NextQuestion();
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-b"));
        }

        [Test] public void WeakQuizFallsBackToAllIfNoAttemptsExist()
        {
            var ws = New();
            ws.StartWeakAreasQuiz(2);
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(ws.Catalog.Entries.Count));
        }

        [Test] public void WeakQuizRequiresPositiveLimit()
        {
            var ws = New();
            Assert.That(() => ws.StartWeakAreasQuiz(0),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void ConsecutiveCorrectResponsesRemoveItemFromWeakList()
        {
            var ws = New();
            ws.Journal.ApplyAnswers(new[]
            {
                new AtlasQuizAnswer("demo.object-a", "demo.object-a", 1.0d),
                new AtlasQuizAnswer("demo.object-a", "demo.object-a", 1.0d)
            });
            ws.Journal.ApplyAnswers(new[]
            {
                new AtlasQuizAnswer("demo.object-b", "demo.sphere", 1.0d)
            });
            ws.StartWeakAreasQuiz(4);
            Assert.That(ws.Quiz.TotalQuestions, Is.EqualTo(1));
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-b"));
        }

        [Test] public void NotesCanBeEditedOnlyForSelectedExplorationStructure()
        {
            var ws = New();
            Assert.That(ws.SetSelectedNote("x"), Is.False);
            ws.Select("demo.object-a");
            Assert.That(ws.SetSelectedNote("повторить"), Is.True);
            Assert.That(ws.Journal.GetNote("demo.object-a"), Is.EqualTo("повторить"));
            ws.StartQuiz(new[] { "demo.object-a" });
            Assert.That(ws.SetSelectedNote("скрытая подсказка"), Is.False);
            Assert.That(ws.Journal.GetNote("demo.object-a"), Is.EqualTo("повторить"));
        }

        [Test] public void QuizAnswerRaisesChangedForThePanel()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            int changed = 0;
            ws.Changed += () => changed++;
            ws.Select("demo.object-a");
            Assert.That(changed, Is.GreaterThan(0));
            Assert.That(ws.Journal.Export().Count, Is.EqualTo(1));
        }

        [Test] public void LeavingQuizKeepsNotesAndStats()
        {
            var ws = New();
            ws.Select("demo.object-a");
            ws.SetSelectedNote("draft");
            ws.StartQuiz(new[] { "demo.object-a" });
            ws.Select("demo.object-a");
            ws.LeaveQuiz();
            Assert.That(ws.Journal.GetNote("demo.object-a"), Is.EqualTo("draft"));
            Assert.That(ws.Journal.GetStats("demo.object-a").Correct, Is.EqualTo(1));
        }

        [Test] public void ReactionTimeIsStillMonotonicAndRecorded()
        {
            double t = 10d;
            var ws = New(() => t);
            ws.StartQuiz(new[] { "demo.object-a" });
            t = 12.75d;
            ws.Select("demo.object-b");
            Assert.That(ws.Journal.GetStats("demo.object-a").LastReactionSeconds,
                Is.EqualTo(2.75d));
        }

        [Test] public void QuizCsvContainsOnlyTheCurrentSessionNotLifetimeJournal()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            ws.Select("demo.object-a");
            ws.NextQuestion();
            ws.StartQuiz(new[] { "demo.sphere" });
            ws.Select("demo.sphere");
            ws.NextQuestion();
            var csv = AtlasQuizCsv.Serialize(ws.Quiz);
            Assert.That(csv, Does.Contain("demo.sphere"));
            Assert.That(csv, Does.Not.Contain("demo.object-a"));
            Assert.That(ws.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
            Assert.That(ws.Journal.GetStats("demo.sphere").Attempts, Is.EqualTo(1));
        }

        [Test] public void WrongClicksAndWaitingForNextNeverIncreaseAttempts()
        {
            var ws = New();
            ws.StartQuiz(new[] { "demo.object-a" });
            Assert.That(ws.Select("unknown"), Is.False);
            Assert.That(ws.Journal.Export().Count, Is.Zero);
            ws.Select("demo.object-b");
            Assert.That(ws.Select("demo.object-b"), Is.False);
            Assert.That(ws.Journal.GetStats("demo.object-a").Attempts, Is.EqualTo(1));
        }
    }
}
