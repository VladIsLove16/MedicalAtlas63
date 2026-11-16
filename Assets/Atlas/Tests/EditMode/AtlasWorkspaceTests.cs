using System;
using System.Globalization;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    public sealed class AtlasWorkspaceTests
    {
        private static AtlasWorkspace NewWorkspace(Func<double> time = null) =>
            new AtlasWorkspace(AtlasCatalog.CreateSyntheticDemo(), time ?? (() => 0));

        [Test] public void CatalogIsNotEmptyAndHasStableUniqueIds()
        {
            var catalog = AtlasCatalog.CreateSyntheticDemo();
            Assert.That(catalog.Entries.Count, Is.EqualTo(8));
            Assert.That(catalog.Groups.Count, Is.EqualTo(4));
            foreach (var item in catalog.Entries)
                Assert.That(catalog.Find(item.Id), Is.SameAs(item));
        }

        [Test] public void SearchMatchesNameKeywordsGroupAndDescription()
        {
            var catalog = AtlasCatalog.CreateSyntheticDemo();
            Assert.That(catalog.Filter("куб", null, false, null).Count, Is.EqualTo(1));
            Assert.That(catalog.Filter("ПРИЗМА", null, false, null).Count, Is.EqualTo(1));
            Assert.That(catalog.Filter("Ориентиры", null, false, null).Count, Is.EqualTo(2));
        }

        [Test] public void GroupCycleTraversesAllGroupsAndBackToAll()
        {
            var ws = NewWorkspace();
            for (var i = 0; i < 4; i++)
            {
                ws.CycleGroup();
                Assert.That(ws.Group, Is.Not.Null);
            }
            ws.CycleGroup();
            Assert.That(ws.Group, Is.Null);
        }

        [Test] public void FavoritesFilterOnlyShowsSavedEntries()
        {
            var ws = NewWorkspace();
            ws.ToggleFavorite("demo.object-a");
            ws.ToggleFavoritesFilter();
            Assert.That(ws.VisibleEntries.Count, Is.EqualTo(1));
            Assert.That(ws.VisibleEntries[0].Id, Is.EqualTo("demo.object-a"));
        }

        [Test] public void FavoritesImportIgnoresRemovedUnknownStructure()
        {
            var ws = NewWorkspace();
            ws.ImportFavorites(new[] { "demo.object-a", "missing" });
            Assert.That(ws.ExportFavorites().Count, Is.EqualTo(1));
            Assert.That(ws.IsFavorite("missing"), Is.False);
        }

        [Test] public void IsolationRestoresIndividualVisibilityStates()
        {
            var ws = NewWorkspace();
            ws.Session.TrySetVisibility("demo.object-b", false);
            ws.Select("demo.object-a");
            Assert.That(ws.ToggleIsolation(), Is.True);
            Assert.That(ws.Session.IsVisible("demo.object-a"), Is.True);
            Assert.That(ws.Session.IsVisible("demo.prism"), Is.False);
            ws.ToggleIsolation();
            Assert.That(ws.Session.IsVisible("demo.object-b"), Is.False);
            Assert.That(ws.Session.IsVisible("demo.prism"), Is.True);
        }

        [Test] public void ChangingSelectionDuringIsolationShowsNewSelection()
        {
            var ws = NewWorkspace();
            ws.Select("demo.object-a");
            ws.ToggleIsolation();
            ws.Select("demo.sphere");
            Assert.That(ws.Session.IsVisible("demo.sphere"), Is.True);
            Assert.That(ws.Session.IsVisible("demo.object-a"), Is.False);
            ws.ToggleIsolation();
            Assert.That(ws.Session.IsVisible("demo.object-a"), Is.True);
        }

        [Test] public void ShowAllExitsIsolationAndMakesEveryItemVisible()
        {
            var ws = NewWorkspace();
            ws.Select("demo.object-a");
            ws.ToggleIsolation();
            ws.ShowAll();
            Assert.That(ws.IsIsolated, Is.False);
            foreach (var entry in ws.Catalog.Entries)
                Assert.That(ws.Session.IsVisible(entry.Id), Is.True);
        }

        [Test] public void QuizHasDeterministicOrderAndCannotDoubleAnswer()
        {
            var seconds = 0d;
            var ws = NewWorkspace(() => seconds);
            ws.StartQuiz();
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-a"));
            seconds = 1.25;
            Assert.That(ws.Select("demo.object-a"), Is.True);
            Assert.That(ws.Select("demo.object-a"), Is.False);
            Assert.That(ws.Quiz.CorrectCount, Is.EqualTo(1));
            Assert.That(ws.Quiz.LastAnswer.ReactionSeconds, Is.EqualTo(1.25).Within(0.001));
            Assert.That(ws.NextQuestion(), Is.True);
            Assert.That(ws.Quiz.CurrentTargetId, Is.EqualTo("demo.object-b"));
        }

        [Test] public void QuizRejectsUnknownAnswerAndPrematureNext()
        {
            var ws = NewWorkspace();
            ws.StartQuiz();
            Assert.That(ws.Select("not-in-catalog"), Is.False);
            Assert.That(ws.NextQuestion(), Is.False);
            Assert.That(ws.Quiz.Answers.Count, Is.Zero);
        }

        [Test] public void QuizCompletesWithResultsAfterEightAnswers()
        {
            var ws = NewWorkspace();
            ws.StartQuiz();
            for (int i = 0; i < 8; i++)
            {
                Assert.That(ws.Select(ws.Quiz.CurrentTargetId), Is.True);
                Assert.That(ws.NextQuestion(), Is.True);
            }
            Assert.That(ws.Quiz.Completed, Is.True);
            Assert.That(ws.Quiz.CorrectCount, Is.EqualTo(8));
            Assert.That(ws.Quiz.Answers.Count, Is.EqualTo(8));
        }

        [Test] public void StartingQuizUnhidesEverythingAndPreservesFavorites()
        {
            var ws = NewWorkspace();
            ws.ToggleFavorite("demo.object-b");
            ws.Select("demo.object-a");
            ws.ToggleIsolation();
            ws.StartQuiz();
            Assert.That(ws.Mode, Is.EqualTo(AtlasLearningMode.Quiz));
            Assert.That(ws.IsFavorite("demo.object-b"), Is.True);
            foreach (var entry in ws.Catalog.Entries)
                Assert.That(ws.Session.IsVisible(entry.Id), Is.True);
        }

        [Test] public void CsvExportsAnonymousResultsWithInvariantDecimals()
        {
            var seconds = 0d;
            var ws = NewWorkspace(() => seconds);
            ws.StartQuiz();
            seconds = 1.5d;
            ws.Select("demo.object-b");
            var csv = AtlasQuizCsv.Serialize(ws.Quiz);
            Assert.That(csv, Does.Contain("question_id,answer_id,correct,reaction_seconds"));
            Assert.That(csv, Does.Contain("\"demo.object-a\",\"demo.object-b\",0,1.500"));
            Assert.That(csv, Does.Not.Contain("device_id"));
        }

        [Test] public void CsvHeaderExistsBeforeAnyAnswer()
        {
            var ws = NewWorkspace();
            Assert.That(AtlasQuizCsv.Serialize(ws.Quiz), Does.StartWith("question_id"));
            Assert.That(ws.Quiz.Answers.Count, Is.Zero);
        }

        [Test] public void ResetViewDoesNotEraseFavorites()
        {
            var ws = NewWorkspace();
            ws.ToggleFavorite("demo.node");
            ws.Select("demo.object-b");
            ws.ToggleSelectedVisibility();
            ws.ResetView();
            Assert.That(ws.SelectedId, Is.Null);
            Assert.That(ws.Session.IsVisible("demo.object-b"), Is.True);
            Assert.That(ws.IsFavorite("demo.node"), Is.True);
        }
    }
}
