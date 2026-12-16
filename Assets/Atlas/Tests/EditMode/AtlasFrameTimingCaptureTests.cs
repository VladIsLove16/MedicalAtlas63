using System;
using System.Globalization;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared CPU frame-time determinism tests; deferred execution as agreed.
    /// No test simulates actual Unity rendering or GPU behavior.
    /// </summary>
    public sealed class AtlasFrameTimingCaptureTests
    {
        private static AtlasFrameTimingCapture FiveFrames()
        {
            var c = new AtlasFrameTimingCapture(0d);
            c.Start();
            foreach (var ms in new[] { 10d, 20d, 30d, 40d, 50d })
                Assert.That(c.Record(ms / 1000d), Is.True);
            c.Stop();
            return c;
        }

        [Test] public void SamplesBeforeStartAreNotAccepted()
        {
            var c = new AtlasFrameTimingCapture(0d);
            Assert.That(c.Record(.01d), Is.False);
            Assert.That(c.RecordedFrameCount, Is.Zero);
        }

        [Test] public void WarmupFramesAreExcluded()
        {
            var c = new AtlasFrameTimingCapture(.1d);
            c.Start();
            Assert.That(c.Record(.05d), Is.False);
            Assert.That(c.Record(.05d), Is.False);
            Assert.That(c.Record(.05d), Is.True);
            Assert.That(c.RecordedFrameCount, Is.EqualTo(1));
        }

        [Test] public void KnownSampleSetHasReproduciblePercentiles()
        {
            var stats = FiveFrames().Summarize();
            Assert.That(stats.Frames, Is.EqualTo(5));
            Assert.That(stats.MeanMilliseconds, Is.EqualTo(30d).Within(1e-10));
            Assert.That(stats.MedianMilliseconds, Is.EqualTo(30d).Within(1e-10));
            Assert.That(stats.P95Milliseconds, Is.EqualTo(50d).Within(1e-10));
            Assert.That(stats.P99Milliseconds, Is.EqualTo(50d).Within(1e-10));
            Assert.That(stats.WorstMilliseconds, Is.EqualTo(50d).Within(1e-10));
        }

        [Test] public void AverageFpsUsesTotalFrameTime()
        {
            var stats = FiveFrames().Summarize();
            Assert.That(stats.MeanFps, Is.EqualTo(1000d / 30d).Within(1e-8));
            Assert.That(stats.DurationSeconds, Is.EqualTo(.15d).Within(1e-8));
        }

        [Test] public void FramesLongerThanThirtyFpsThresholdAreCounted()
        {
            var stats = FiveFrames().Summarize();
            Assert.That(stats.Below30FpsPercentage, Is.EqualTo(40d).Within(1e-8));
        }

        [Test] public void CannotSummarizeWhileRecording()
        {
            var c = FiveFrames();
            c.Start();
            Assert.That(() => c.Summarize(),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void RequiresAtLeastFivePostWarmupFrames()
        {
            var c = new AtlasFrameTimingCapture(0d);
            c.Start();
            for (int i = 0; i < 4; i++) c.Record(.01d);
            c.Stop();
            Assert.That(() => c.Summarize(),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void RestartClearsOldFramesAndStatistics()
        {
            var c = FiveFrames();
            c.Start();
            Assert.That(c.RecordedFrameCount, Is.Zero);
            for (int i = 0; i < 5; i++) c.Record(.01d);
            c.Stop();
            Assert.That(c.Summarize().MeanMilliseconds,
                Is.EqualTo(10d).Within(1e-10));
        }

        [Test] public void MaximumSampleLimitStopsCaptureAutomatically()
        {
            var c = new AtlasFrameTimingCapture(0d, 5);
            c.Start();
            for (int i = 0; i < 5; i++) c.Record(.01d);
            Assert.That(c.Recording, Is.False);
            Assert.That(c.RecordedFrameCount, Is.EqualTo(5));
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(11d)]
        public void InvalidFrameIntervalsAreRejected(double seconds)
        {
            var c = new AtlasFrameTimingCapture(0d);
            c.Start();
            Assert.That(() => c.Record(seconds),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(c.RecordedFrameCount, Is.Zero);
        }

        [Test] public void InvalidWarmupOrCapIsRejected()
        {
            Assert.That(() => new AtlasFrameTimingCapture(-.1d),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => new AtlasFrameTimingCapture(121d),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => new AtlasFrameTimingCapture(0d, 4),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void ExportIsInvariantInNonEnglishLocale()
        {
            var c = FiveFrames();
            var old = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                var csv = c.ExportCsv("sample.preview");
                Assert.That(csv, Does.Contain("1,\"sample.preview\",0,10"));
                Assert.That(csv, Does.Contain("mean_ms,30"));
                Assert.That(csv, Does.Contain("percentile_method,nearest_rank"));
            }
            finally { CultureInfo.CurrentCulture = old; }
        }

        [Test] public void CsvEscapesPotentiallyUnsafeScenarioNames()
        {
            var csv = FiveFrames().ExportCsv("demo,\"quoted\"");
            Assert.That(csv, Does.Contain("\"demo,\"\"quoted\"\"\""));
        }

        [Test] public void EmptyScenarioIdCannotBeExported()
        {
            Assert.That(() => FiveFrames().ExportCsv(" "),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void StopWithoutSamplesDoesNotClaimSuccess()
        {
            var c = new AtlasFrameTimingCapture();
            c.Start();
            c.Stop();
            Assert.That(() => c.Summarize(),
                Throws.TypeOf<InvalidOperationException>());
        }
    }
}
