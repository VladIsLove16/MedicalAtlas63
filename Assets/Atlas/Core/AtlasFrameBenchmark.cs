using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Atlas.Core
{
    /// <summary>
    /// CPU-side frame interval distribution from explicitly recorded frames.
    /// This is NOT a GPU profiler, VRAM measure, clinical efficacy statistic,
    /// or controlled clinical study. Samples come from Unity unscaledDeltaTime.
    /// </summary>
    public sealed class AtlasFrameBenchmarkSummary
    {
        public int Frames { get; }
        public int WarmupFrames { get; }
        public int InvalidFrames { get; }
        public double MeanFrameMilliseconds { get; }
        public double MedianFrameMilliseconds { get; }
        public double P95FrameMilliseconds { get; }
        public double MinFrameMilliseconds { get; }
        public double MaxFrameMilliseconds { get; }
        public double MeanFps { get; }
        public double PeakAllocatedMegabytes { get; }

        internal AtlasFrameBenchmarkSummary(int frames, int warmup, int invalid,
            double mean, double median, double p95, double min, double max,
            double peakAllocatedMb)
        {
            Frames = frames;
            WarmupFrames = warmup;
            InvalidFrames = invalid;
            MeanFrameMilliseconds = mean;
            MedianFrameMilliseconds = median;
            P95FrameMilliseconds = p95;
            MinFrameMilliseconds = min;
            MaxFrameMilliseconds = max;
            MeanFps = 1000d / mean;
            PeakAllocatedMegabytes = peakAllocatedMb;
        }
    }

    /// <summary>
    /// Deterministic opt-in benchmark aggregation, no Unity dependencies.
    /// One scene/mode per sample window, bounded data and no personal data.
    /// </summary>
    public sealed class AtlasFrameBenchmark
    {
        public const int MaximumSamples = 36000;
        public const int MinimumSamples = 60;
        private static readonly Regex SafeId =
            new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,79}$");
        private readonly List<double> milliseconds = new List<double>();
        private int warmupTarget;
        private int warmupConsumed;
        private int dropped;
        private long peakBytes;
        private bool started;

        public bool IsRecording { get; private set; }
        public int FramesRecorded => milliseconds.Count;
        public int WarmupFrames => warmupConsumed;
        public int InvalidFrames => dropped;
        public bool HasReport => started && !IsRecording &&
            milliseconds.Count >= MinimumSamples;

        public void Start(int warmupFrames = 120)
        {
            if (warmupFrames < 0 || warmupFrames > 6000)
                throw new ArgumentOutOfRangeException(nameof(warmupFrames));
            milliseconds.Clear();
            dropped = 0;
            peakBytes = 0;
            warmupTarget = warmupFrames;
            warmupConsumed = 0;
            started = true;
            IsRecording = true;
        }

        /// <summary>
        /// Called exactly once per rendered frame in Update. Rejects invalid
        /// samples and counts them; does not silently count them as fast frames.
        /// </summary>
        public bool RecordFrame(double unscaledDeltaTimeSeconds)
        {
            if (!IsRecording) return false;
            if (double.IsNaN(unscaledDeltaTimeSeconds) ||
                double.IsInfinity(unscaledDeltaTimeSeconds) ||
                unscaledDeltaTimeSeconds <= 0 ||
                unscaledDeltaTimeSeconds > 5d)
            {
                dropped++;
                return false;
            }
            if (warmupConsumed < warmupTarget)
            {
                warmupConsumed++;
                return false;
            }
            milliseconds.Add(unscaledDeltaTimeSeconds * 1000d);
            if (milliseconds.Count >= MaximumSamples)
                IsRecording = false; // hard cap, no background recording
            return true;
        }

        public void ObserveAllocatedMemory(long bytes)
        {
            if (!IsRecording) return;
            if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
            if (bytes > peakBytes) peakBytes = bytes;
        }

        public void Stop() { IsRecording = false; }

        public void Reset()
        {
            started = false;
            IsRecording = false;
            milliseconds.Clear();
            warmupConsumed = 0;
            warmupTarget = 0;
            peakBytes = 0;
            dropped = 0;
        }

        public AtlasFrameBenchmarkSummary Summary()
        {
            if (!HasReport)
                throw new InvalidOperationException(
                    "Stop recording after at least 60 valid frames.");
            var values = milliseconds.ToArray();
            Array.Sort(values);
            double sum = 0d;
            foreach (var value in values) sum += value;
            var count = values.Length;
            var mean = sum / count;
            var median = count % 2 == 0 ?
                (values[count / 2 - 1] + values[count / 2]) / 2d :
                values[count / 2];
            int p95Index = Math.Max(0, (int)Math.Ceiling(count * .95d) - 1);
            return new AtlasFrameBenchmarkSummary(count, warmupConsumed,
                dropped, mean, median, values[p95Index], values[0],
                values[count - 1], peakBytes / 1048576d);
        }

        /// <summary>
        /// One-line semicolon-free CSV, fixed schema and invariant decimals.
        /// No username, device ID, time of day, IP, path or participant ID.
        /// Study and condition IDs are constrained to avoid formula injection.
        /// </summary>
        public string ToSummaryCsv(string studyId, string condition)
        {
            if (!SafeId.IsMatch(studyId ?? "") ||
                !SafeId.IsMatch(condition ?? ""))
                throw new ArgumentException("Only safe ASCII identifiers are allowed.");
            var s = Summary();
            var inv = CultureInfo.InvariantCulture;
            var csv = new StringBuilder();
            csv.AppendLine(
                "schema_version,study_id,condition,frames,warmup_frames," +
                "invalid_frames,mean_frame_ms,median_frame_ms,p95_frame_ms," +
                "min_frame_ms,max_frame_ms,mean_fps,peak_allocated_mb");
            csv.Append("1,").Append(studyId).Append(",").Append(condition)
                .Append(",").Append(s.Frames)
                .Append(",").Append(s.WarmupFrames)
                .Append(",").Append(s.InvalidFrames)
                .Append(",").Append(s.MeanFrameMilliseconds.ToString("F4", inv))
                .Append(",").Append(s.MedianFrameMilliseconds.ToString("F4", inv))
                .Append(",").Append(s.P95FrameMilliseconds.ToString("F4", inv))
                .Append(",").Append(s.MinFrameMilliseconds.ToString("F4", inv))
                .Append(",").Append(s.MaxFrameMilliseconds.ToString("F4", inv))
                .Append(",").Append(s.MeanFps.ToString("F4", inv))
                .Append(",").Append(s.PeakAllocatedMegabytes.ToString("F4", inv))
                .AppendLine();
            return csv.ToString();
        }
    }
}
