using System;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared, not executed. The benchmark of learning outcomes is a
    /// separate human-study question, NOT certified by these unit tests.
    /// </summary>
    public sealed class AtlasResearchTaskSessionTests
    {
        private static AtlasAnatomyRecord Group() =>
            new AtlasAnatomyRecord("demo.region", "", AtlasAnatomyKind.Group,
                "Demo", "", "", AtlasContentReview.Draft, "", "", null, null, null);

        private static AtlasAnatomyRecord Shape(string id) =>
            new AtlasAnatomyRecord(id, "demo.region", AtlasAnatomyKind.Structure,
                id, "Synthetic", "", AtlasContentReview.Draft, "", "",
                new AtlasContentSource("Synthetic", "Internal test", "",
                    "test only", "Medical Atlas"),
                new AtlasGeometryMetadata(AtlasSpatialUnit.Meter,
                    "Unity world", 1, "Synthetic", "1"), null);

        private static AtlasVariationComparison Comparison()
        {
            var left = AtlasAnatomyGraph.Create(new[] {
                Group(), Shape("demo.a"), Shape("demo.b"), Shape("demo.left")
            });
            var right = AtlasAnatomyGraph.Create(new[] {
                Group(), Shape("demo.a"), Shape("demo.b"), Shape("demo.right")
            });
            return AtlasVariationComparison.Create(left, right, "demo.region",
                new[] {
                    new AtlasVariationMapping("demo.a", "demo.a",
                        AtlasVariationKind.Corresponding, "Synthetic"),
                    new AtlasVariationMapping("demo.b", "demo.b",
                        AtlasVariationKind.Changed, "Explicit artificial difference"),
                    new AtlasVariationMapping("demo.left", "",
                        AtlasVariationKind.LeftOnly, "Synthetic"),
                    new AtlasVariationMapping("", "demo.right",
                        AtlasVariationKind.RightOnly, "Synthetic")
                });
        }

        private static AtlasResearchTask[] Tasks() => new[] {
            new AtlasResearchTask("task.one", "Find first synthetic shape",
                "demo.a", "demo.a"),
            new AtlasResearchTask("task.two", "Find one-sided left shape",
                "demo.left", "")
        };

        private static AtlasResearchTaskSession New(Func<double> clock = null) =>
            new AtlasResearchTaskSession(Comparison(), Tasks(), clock ?? (() => 10));

        [Test] public void NewSessionRequiresExplicitBegin()
        {
            var s = New();
            Assert.That(s.Started, Is.False);
            Assert.That(s.Submit("demo.a", "demo.a"), Is.False);
            Assert.That(s.Next(), Is.False);
            Assert.That(s.CanExport, Is.False);
        }

        [Test] public void BeginStartsAtFirstTaskWithoutAutoSubmission()
        {
            var s = New();
            s.Begin();
            Assert.That(s.CurrentTask.Id, Is.EqualTo("task.one"));
            Assert.That(s.CurrentNumber, Is.EqualTo(1));
            Assert.That(s.Responses.Count, Is.Zero);
        }

        [Test] public void CorrectResponseRecordedExactlyOnce()
        {
            var s = New();
            s.Begin();
            Assert.That(s.Submit("demo.a", "demo.a"), Is.True);
            Assert.That(s.Submit("demo.a", "demo.a"), Is.False);
            Assert.That(s.Responses.Count, Is.EqualTo(1));
            Assert.That(s.CorrectCount, Is.EqualTo(1));
        }

        [Test] public void OneSidedPairCanBeCorrect()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            Assert.That(s.Submit("demo.left", ""), Is.True);
            Assert.That(s.Responses[1].Correct, Is.True);
        }

        [Test] public void WrongPairIsNotSilentlyCorrected()
        {
            var s = New();
            s.Begin();
            Assert.That(s.Submit("demo.b", "demo.b"), Is.True);
            Assert.That(s.Responses[0].Correct, Is.False);
            Assert.That(s.CorrectCount, Is.Zero);
        }

        [Test] public void EmptySelectionCannotCountAsResponse()
        {
            var s = New();
            s.Begin();
            Assert.That(s.Submit(null, null), Is.False);
            Assert.That(s.Responses.Count, Is.Zero);
        }

        [Test] public void CorrectRightWithWrongLeftIsIncorrect()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.b", "demo.a");
            Assert.That(s.Responses[0].Correct, Is.False);
        }

        [Test] public void NextRequiresPriorResponse()
        {
            var s = New();
            s.Begin();
            Assert.That(s.Next(), Is.False);
            Assert.That(s.CurrentTask.Id, Is.EqualTo("task.one"));
        }

        [Test] public void ReproducibleSequenceKeepsAuthoredOrder()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            Assert.That(s.CurrentTask.Id, Is.EqualTo("task.two"));
            Assert.That(s.CurrentNumber, Is.EqualTo(2));
        }

        [Test] public void CompletingLastTaskAllowsExport()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            s.Submit("demo.left", "");
            Assert.That(s.Completed, Is.False);
            Assert.That(s.Next(), Is.True);
            Assert.That(s.Completed, Is.True);
            Assert.That(s.CanExport, Is.True);
            Assert.That(s.CorrectCount, Is.EqualTo(2));
        }

        [Test] public void PartialSequenceCannotBeExported()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            Assert.That(() => s.ToCsv("demo.study", "demo.protocol", "comparison"),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void AbortedSessionCannotSubmitOrExport()
        {
            var s = New();
            s.Begin();
            s.Abort();
            Assert.That(s.Submit("demo.a", "demo.a"), Is.False);
            Assert.That(s.Next(), Is.False);
            Assert.That(s.CanExport, Is.False);
        }

        [Test] public void AbortedSessionCanRestartCleanly()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.b", "demo.b");
            s.Abort();
            s.Begin();
            Assert.That(s.Aborted, Is.False);
            Assert.That(s.Responses.Count, Is.Zero);
            Assert.That(s.CorrectCount, Is.Zero);
        }

        [Test] public void OneSecondReactionTimeIsMeasuredMonotonically()
        {
            double now = 12;
            var s = New(() => now);
            s.Begin();
            now = 13.25;
            s.Submit("demo.a", "demo.a");
            Assert.That(s.Responses[0].ReactionSeconds,
                Is.EqualTo(1.25).Within(1e-10));
        }

        [Test] public void SecondQuestionHasOwnStartTime()
        {
            double now = 0;
            var s = New(() => now);
            s.Begin();
            now = 5;
            s.Submit("demo.a", "demo.a");
            now = 7;
            s.Next();
            now = 8.5;
            s.Submit("demo.left", "");
            Assert.That(s.Responses[1].ReactionSeconds, Is.EqualTo(1.5));
        }

        [Test] public void TimeReversalCannotProduceValidResearchResponse()
        {
            double now = 10;
            var s = New(() => now);
            s.Begin();
            now = 9;
            Assert.That(() => s.Submit("demo.a", "demo.a"),
                Throws.TypeOf<InvalidOperationException>());
            Assert.That(s.Responses.Count, Is.Zero);
        }

        [Test] public void NonfiniteTimeCannotStart()
        {
            var s = New(() => double.NaN);
            Assert.That(() => s.Begin(), Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void DuplicateTaskIdentifiersAreRejected()
        {
            Assert.That(() => new AtlasResearchTaskSession(
                Comparison(), new[] {
                    new AtlasResearchTask("same", "First", "demo.a", "demo.a"),
                    new AtlasResearchTask("same", "Second", "demo.b", "demo.b")
                }, () => 0d), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void UnknownExpectedMappingIsRejected()
        {
            Assert.That(() => new AtlasResearchTaskSession(
                Comparison(), new[] {
                    new AtlasResearchTask("task.x", "Invalid",
                        "demo.a", "demo.right")
                }, () => 0d), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void BlankPromptIsRejected()
        {
            Assert.That(() => new AtlasResearchTaskSession(
                Comparison(), new[] {
                    new AtlasResearchTask("task.x", " ", "demo.a", "demo.a")
                }, () => 0d), Throws.TypeOf<ArgumentException>());
        }

        [Test] public void EmptySequenceIsRejected()
        {
            Assert.That(() => new AtlasResearchTaskSession(
                Comparison(), Array.Empty<AtlasResearchTask>(), () => 0d),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void DuplicateTargetMappingsAreAllowedWithDifferentTaskIds()
        {
            var s = new AtlasResearchTaskSession(Comparison(), new[] {
                new AtlasResearchTask("first", "First view", "demo.a", "demo.a"),
                new AtlasResearchTask("second", "Repeat view", "demo.a", "demo.a")
            }, () => 0d);
            Assert.That(s.TotalTasks, Is.EqualTo(2));
        }

        [Test] public void CsvContainsOnlyAnonymousResearchFields()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            s.Submit("demo.left", "");
            s.Next();
            var csv = s.ToCsv("synthetic.study", "protocol.one", "comparison");
            Assert.That(csv, Does.StartWith("schema_version,study_id,protocol_id"));
            Assert.That(csv, Does.Contain("task.one"));
            Assert.That(csv, Does.Contain("task.two"));
            Assert.That(csv, Does.Not.Contain("participant"));
            Assert.That(csv, Does.Not.Contain("patient"));
            Assert.That(csv, Does.Not.Contain("timestamp"));
        }

        [Test] public void CsvRejectsFormulaLikeStudyIdentifiers()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            s.Submit("demo.left", "");
            s.Next();
            Assert.That(() => s.ToCsv("=HYPERLINK", "protocol", "comparison"),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void CsvUsesInvariantDecimalPoint()
        {
            var t = 0d;
            var s = New(() => t);
            s.Begin();
            t = 1.25;
            s.Submit("demo.a", "demo.a");
            s.Next();
            t = 3.5;
            s.Submit("demo.left", "");
            s.Next();
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture =
                    System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
                Assert.That(s.ToCsv("study", "protocol", "condition"),
                    Does.Contain("1.250"));
            }
            finally {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        [Test] public void SessionRestartAfterCompletionClearsAnswers()
        {
            var s = New();
            s.Begin();
            s.Submit("demo.a", "demo.a");
            s.Next();
            s.Submit("demo.left", "");
            s.Next();
            s.Begin();
            Assert.That(s.Completed, Is.False);
            Assert.That(s.Responses.Count, Is.Zero);
            Assert.That(s.CanExport, Is.False);
        }
    }
}
