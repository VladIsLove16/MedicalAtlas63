using System;
using System.Globalization;
using Atlas.Core;
using NUnit.Framework;

namespace Atlas.Tests
{
    /// <summary>
    /// Prepared only. These mathematical cases do not prove GPU accuracy,
    /// experimental validity, participant privacy or real Unity performance.
    /// </summary>
    public sealed class AtlasFrameBenchmarkTests
    {
        private static AtlasFrameBenchmark Filled(int frames = 60,
            double seconds = .02d, int warmup = 0)
        {
            var bench = new AtlasFrameBenchmark();
            bench.Start(warmup);
            for (int i = 0; i < warmup + frames; i++)
                bench.RecordFrame(seconds);
            bench.Stop();
            return bench;
        }

        [Test] public void ConstantTwentyMillisecondFramesGiveFiftyMeanFps()
        {
            var s = Filled().Summary();
            Assert.That(s.Frames, Is.EqualTo(60));
            Assert.That(s.MeanFrameMilliseconds, Is.EqualTo(20d).Within(1e-10));
            Assert.That(s.MedianFrameMilliseconds, Is.EqualTo(20d).Within(1e-10));
            Assert.That(s.P95FrameMilliseconds, Is.EqualTo(20d).Within(1e-10));
            Assert.That(s.MeanFps, Is.EqualTo(50d).Within(1e-10));
        }

        [Test] public void WarmupFramesAreExcludedFromStatistics()
        {
            var bench = new AtlasFrameBenchmark();
            bench.Start(5);
            for (int i = 0; i < 5; i++) bench.RecordFrame(.5d);
            for (int i = 0; i < 60; i++) bench.RecordFrame(.01d);
            bench.Stop();
            var s = bench.Summary();
            Assert.That(s.WarmupFrames, Is.EqualTo(5));
            Assert.That(s.Frames, Is.EqualTo(60));
            Assert.That(s.MeanFrameMilliseconds, Is.EqualTo(10d).Within(1e-9));
        }

        [Test] public void InvalidFramesNeverCreateFakeHighFps()
        {
            var bench = new AtlasFrameBenchmark();
            bench.Start(0);
            bench.RecordFrame(0d);
            bench.RecordFrame(-1d);
            bench.RecordFrame(double.NaN);
            bench.RecordFrame(double.PositiveInfinity);
            bench.RecordFrame(5.1d);
            for (int i = 0; i < 60; i++) bench.RecordFrame(.02d);
            bench.Stop();
            Assert.That(bench.Summary().InvalidFrames, Is.EqualTo(5));
            Assert.That(bench.Summary().Frames, Is.EqualTo(60));
        }

        [Test] public void P95NearestRankReflectsSlowestSixPercent()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            for (int i = 0; i < 94; i++) b.RecordFrame(.01);
            for (int i = 0; i < 6; i++) b.RecordFrame(.2);
            b.Stop();
            Assert.That(b.Summary().MedianFrameMilliseconds,
                Is.EqualTo(10d).Within(1e-9));
            Assert.That(b.Summary().P95FrameMilliseconds,
                Is.EqualTo(200d).Within(1e-9));
        }

        [Test] public void MedianOfEvenSizedSampleIsMeanOfMiddlePair()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            for (int i = 0; i < 30; i++) b.RecordFrame(.01);
            for (int i = 0; i < 30; i++) b.RecordFrame(.03);
            b.Stop();
            Assert.That(b.Summary().MedianFrameMilliseconds,
                Is.EqualTo(20d).Within(1e-9));
        }

        [Test] public void MinimumAndMaximumAreReportedSeparately()
        {
            var b = Filled();
            b.Start(0);
            b.RecordFrame(.005);
            for (int i = 0; i < 58; i++) b.RecordFrame(.01);
            b.RecordFrame(.2);
            b.Stop();
            Assert.That(b.Summary().MinFrameMilliseconds,
                Is.EqualTo(5d).Within(1e-9));
            Assert.That(b.Summary().MaxFrameMilliseconds,
                Is.EqualTo(200d).Within(1e-9));
        }

        [Test] public void AllocatedMemoryTracksPeakWithoutForcingCollection()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            b.ObserveAllocatedMemory(10L * 1048576);
            b.ObserveAllocatedMemory(15L * 1048576);
            b.ObserveAllocatedMemory(8L * 1048576);
            for (int i = 0; i < 60; i++) b.RecordFrame(.02);
            b.Stop();
            Assert.That(b.Summary().PeakAllocatedMegabytes,
                Is.EqualTo(15d));
        }

        [Test] public void NegativeAllocatedMemoryIsRejected()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            Assert.That(() => b.ObserveAllocatedMemory(-1L),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void MemoryObservationOutsideRecordingIsIgnored()
        {
            var b = Filled();
            b.ObserveAllocatedMemory(100L * 1048576);
            Assert.That(b.Summary().PeakAllocatedMegabytes,
                Is.Zero);
        }

        [Test] public void StopBeforeEnoughFramesDisablesExport()
        {
            var b = Filled(frames: 20);
            Assert.That(b.HasReport, Is.False);
            Assert.That(() => b.Summary(),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void SixtyFramesIsSufficient()
        {
            Assert.That(Filled().HasReport, Is.True);
        }

        [Test] public void SummaryCannotBeReadDuringRecording()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            for (int i = 0; i < 60; i++) b.RecordFrame(.02);
            Assert.That(b.HasReport, Is.False);
            Assert.That(() => b.Summary(),
                Throws.TypeOf<InvalidOperationException>());
        }

        [Test] public void BeginAgainResetsPreviousStatistics()
        {
            var b = Filled();
            b.Start(0);
            Assert.That(b.FramesRecorded, Is.Zero);
            Assert.That(b.HasReport, Is.False);
            for (int i = 0; i < 60; i++) b.RecordFrame(.01);
            b.Stop();
            Assert.That(b.Summary().MeanFps, Is.EqualTo(100d).Within(1e-8));
        }

        [Test] public void ResetClearsExportableReport()
        {
            var b = Filled();
            b.Reset();
            Assert.That(b.HasReport, Is.False);
            Assert.That(b.FramesRecorded, Is.Zero);
            Assert.That(b.InvalidFrames, Is.Zero);
        }

        [Test] public void RecordingWithoutExplicitStartDoesNothing()
        {
            var b = new AtlasFrameBenchmark();
            Assert.That(b.RecordFrame(.02d), Is.False);
            Assert.That(b.FramesRecorded, Is.Zero);
            b.Stop();
            Assert.That(b.HasReport, Is.False);
        }

        [Test] public void AdditionalSamplesAfterStopAreIgnored()
        {
            var b = Filled();
            Assert.That(b.RecordFrame(.001d), Is.False);
            Assert.That(b.FramesRecorded, Is.EqualTo(60));
        }

        [Test] public void MaximumSampleCapStopsRecording()
        {
            var b = new AtlasFrameBenchmark();
            b.Start(0);
            for (int i = 0; i < AtlasFrameBenchmark.MaximumSamples; i++)
                b.RecordFrame(.02d);
            Assert.That(b.IsRecording, Is.False);
            Assert.That(b.FramesRecorded,
                Is.EqualTo(AtlasFrameBenchmark.MaximumSamples));
            Assert.That(b.HasReport, Is.True);
        }

        [TestCase(-1)]
        [TestCase(6001)]
        public void InvalidWarmupFrameCountsAreRejected(int count)
        {
            var b = new AtlasFrameBenchmark();
            Assert.That(() => b.Start(count),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test] public void CsvExportHasFixedReproducibleNumericSchema()
        {
            var csv = Filled().ToSummaryCsv(
                "sample.synthetic.v1", "comparison");
            Assert.That(csv, Does.StartWith("schema_version,study_id,condition"));
            Assert.That(csv, Does.Contain("sample.synthetic.v1,comparison,60,0,0"));
            Assert.That(csv, Does.Contain("20.0000"));
            Assert.That(csv.Trim().Split('\n').Length, Is.EqualTo(2));
        }

        [Test] public void CsvUsesInvariantDecimalsUnderRussianLocale()
        {
            var old = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                var csv = Filled().ToSummaryCsv("sample.demo", "comparison");
                Assert.That(csv, Does.Contain("20.0000"));
                Assert.That(csv, Does.Not.Contain("20,0000"));
            }
            finally { CultureInfo.CurrentCulture = old; }
        }

        [Test] public void FormulaInjectionOrUnsafeCsvFieldsAreRejected()
        {
            var b = Filled();
            Assert.That(() => b.ToSummaryCsv("=SUM(1,1)", "comparison"),
                Throws.TypeOf<ArgumentException>());
            Assert.That(() => b.ToSummaryCsv("valid", "evil,newline"),
                Throws.TypeOf<ArgumentException>());
            Assert.That(() => b.ToSummaryCsv("valid", "../escape"),
                Throws.TypeOf<ArgumentException>());
        }

        [Test] public void NoPersonalDataOrHardwareIdHeadersAreExported()
        {
            var csv = Filled().ToSummaryCsv("sample.demo", "comparison");
            Assert.That(csv, Does.Not.Contain("participant"));
            Assert.That(csv, Does.Not.Contain("patient"));
            Assert.That(csv, Does.Not.Contain("device_id"));
            Assert.That(csv, Does.Not.Contain("email"));
            Assert.That(csv, Does.Not.Contain("timestamp"));
        }

        [Test] public void DistinctConditionsAppearInCsvAsSelected()
        {
            var b = Filled();
            var clip = b.ToSummaryCsv("sample.demo", "synchronized_clipping");
            var reg = b.ToSummaryCsv("sample.demo", "registered_clipping");
            Assert.That(clip, Does.Contain("synchronized_clipping"));
            Assert.That(reg, Does.Contain("registered_clipping"));
        }
    }
}
