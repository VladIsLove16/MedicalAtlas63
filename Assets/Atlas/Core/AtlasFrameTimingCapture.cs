using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Atlas.Core
{
    /// <summary>
    /// Deterministic analysis of main-thread frame intervals. Delta seconds
    /// are supplied by the caller, no Unity API, no names/identifiers.
    /// This is NOT a GPU profiler, VR latency report or medical metric.
    /// </summary>
    public sealed class AtlasFrameTimingSummary
    {
        public int Frames { get; }
        public double MeanMilliseconds { get; }
        public double MedianMilliseconds { get; }
        public double P95Milliseconds { get; }
        public double P99Milliseconds { get; }
        public double WorstMilliseconds { get; }
        public double MeanFps { get; }
        public double Below30FpsPercentage { get; }
        public double DurationSeconds { get; }

        internal AtlasFrameTimingSummary(int frames, double mean,
            double median, double p95, double p99, double worst,
            double duration, double belowThirty)
        {
            Frames = frames;
            MeanMilliseconds = mean;
            MedianMilliseconds = median;
            P95Milliseconds = p95;
            P99Milliseconds = p99;
            WorstMilliseconds = worst;
            DurationSeconds = duration;
            MeanFps = 1000d / mean;
            Below30FpsPercentage = belowThirty * 100d / frames;
        }
    }

    /// <summary>
    /// Explicit capture session with a discarded warm-up interval and bounded
    /// sample memory. Percentiles use nearest-rank sorted frame times, a
    /// reproducible choice documented in the exported CSV.
    /// </summary>
    public sealed class AtlasFrameTimingCapture
    {
        public const int DefaultSampleLimit = 36000;
        private readonly List<double> samples = new List<double>();
        private readonly double warmupSeconds;
        private readonly int maxSamples;
        private double elapsed;
        private bool started;

        public bool Recording => started;
        public int RecordedFrameCount => samples.Count;
        public double ElapsedSeconds => elapsed;
        public int MaxSamples => maxSamples;

        public AtlasFrameTimingCapture(double warmupSeconds = 2d,
            int maxSamples = DefaultSampleLimit)
        {
            if (!Finite(warmupSeconds) || warmupSeconds < 0 ||
                warmupSeconds > 120d)
                throw new ArgumentOutOfRangeException(nameof(warmupSeconds));
            if (maxSamples < 5 || maxSamples > 100000)
                throw new ArgumentOutOfRangeException(nameof(maxSamples));
            this.warmupSeconds = warmupSeconds;
            this.maxSamples = maxSamples;
        }

        public void Start()
        {
            elapsed = 0d;
            samples.Clear();
            started = true;
        }

        /// <summary>Returns true if a sample was accepted after warm-up.</summary>
        public bool Record(double unscaledDeltaSeconds)
        {
            if (!started) return false;
            if (!Finite(unscaledDeltaSeconds) || unscaledDeltaSeconds <= 0 ||
                unscaledDeltaSeconds > 10d)
                throw new ArgumentOutOfRangeException(nameof(unscaledDeltaSeconds));
            if (elapsed + unscaledDeltaSeconds > 3600d)
                throw new InvalidOperationException("Capture cannot exceed one hour.");
            elapsed += unscaledDeltaSeconds;
            if (elapsed <= warmupSeconds) return false;
            if (samples.Count == maxSamples)
            {
                started = false;
                return false;
            }
            samples.Add(unscaledDeltaSeconds * 1000d);
            if (samples.Count == maxSamples) started = false;
            return true;
        }

        public void Stop() { started = false; }

        public AtlasFrameTimingSummary Summarize()
        {
            if (started)
                throw new InvalidOperationException("Stop the capture first.");
            if (samples.Count < 5)
                throw new InvalidOperationException(
                    "At least five post-warmup frames are required.");
            var sorted = new List<double>(samples);
            sorted.Sort();
            double sum = 0d, totalSeconds = 0d;
            int below30 = 0;
            foreach (var ms in samples)
            {
                sum += ms;
                totalSeconds += ms / 1000d;
                if (ms > 1000d / 30d) below30++;
            }
            var mean = sum / samples.Count;
            return new AtlasFrameTimingSummary(samples.Count, mean,
                Rank(sorted, 0.50d), Rank(sorted, 0.95d),
                Rank(sorted, 0.99d), sorted[sorted.Count - 1],
                totalSeconds, below30);
        }

        private static double Rank(List<double> sorted, double percentile)
        {
            int index = Math.Max(0,
                (int)Math.Ceiling(sorted.Count * percentile) - 1);
            return sorted[index];
        }

        public string ExportCsv(string scenarioId)
        {
            if (string.IsNullOrWhiteSpace(scenarioId) ||
                scenarioId.Length > 100)
                throw new ArgumentException("A short scenario ID is required.",
                    nameof(scenarioId));
            var summary = Summarize();
            var output = new StringBuilder();
            output.AppendLine("schema,scenario_id,frame_index,frame_ms");
            for (int i = 0; i < samples.Count; i++)
            {
                output.Append("1,");
                output.Append(Escape(scenarioId));
                output.Append(',');
                output.Append(i.ToString(CultureInfo.InvariantCulture));
                output.Append(',');
                output.AppendLine(samples[i].ToString("R",
                    CultureInfo.InvariantCulture));
            }
            output.AppendLine();
            output.AppendLine("metric,value");
            Metric(output, "frames", summary.Frames);
            Metric(output, "mean_ms", summary.MeanMilliseconds);
            Metric(output, "median_ms", summary.MedianMilliseconds);
            Metric(output, "p95_ms", summary.P95Milliseconds);
            Metric(output, "p99_ms", summary.P99Milliseconds);
            Metric(output, "worst_ms", summary.WorstMilliseconds);
            Metric(output, "mean_fps", summary.MeanFps);
            Metric(output, "below_30_fps_percent",
                summary.Below30FpsPercentage);
            Metric(output, "measured_duration_seconds",
                summary.DurationSeconds);
            output.AppendLine("percentile_method,nearest_rank");
            output.AppendLine("timing_source,Unity_Time.unscaledDeltaTime");
            output.AppendLine("warmup_seconds," +
                warmupSeconds.ToString("R", CultureInfo.InvariantCulture));
            return output.ToString();
        }

        private static string Escape(string value) =>
            "\"" + value.Replace("\"", "\"\"") + "\"";

        private static void Metric(StringBuilder builder, string key, double value)
        {
            builder.Append(key);
            builder.Append(',');
            builder.AppendLine(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static bool Finite(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
