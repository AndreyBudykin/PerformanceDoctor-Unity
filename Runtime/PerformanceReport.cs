using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace PerformanceDoctor
{
    /// <summary>A portable snapshot. Optional measurements use zero when unavailable.</summary>
    [Serializable]
    public sealed class PerformanceReport
    {
        public int Schema = 1;
        public string Utc, Platform, UnityVersion, Build, GraphicsApi;
        public int TargetFps;
        public FrameSummary Frames;
        public double CpuMs, GpuMs, AllocatedMiB;

        // Optional for reports saved with 0.1.0.
        public string CaptureMode;
        public int DurationSeconds;
        public FrameSpike[] Spikes;
        public double MemoryStartMiB, MemoryPeakMiB;

        internal PerformanceReport Copy()
        {
            var copy = (PerformanceReport)MemberwiseClone();
            if (Spikes != null) copy.Spikes = (FrameSpike[])Spikes.Clone();
            return copy;
        }

        public string Advice()
        {
            if (Frames.Count < 60) return "Collect at least 60 frames after warm-up.";
            double budget = 1000d / TargetFps;
            if (Frames.P95Ms > budget * 1.05)
            {
                if (CpuMs > 0 && GpuMs > budget && GpuMs > CpuMs * 1.1)
                    return "Check GPU work. Repeat at a lower render scale.";
                if (GpuMs > 0 && CpuMs > budget && CpuMs > GpuMs * 1.1)
                    return "Inspect the CPU timeline for scripts, waits and GC.";
                return "Check the frame cap, VSync and profiler timeline.";
            }
            if (Frames.WorstMs > budget * 2)
                return "Isolated spike. Inspect loading and GC near the stall.";
            return "P95 is near or below budget. Repeat on the target device.";
        }

        public string ToJson() => JsonUtility.ToJson(this, true);

        public string SaveTo(string directory)
        {
            if (!Valid()) throw new InvalidOperationException("Capture valid frames before saving.");
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Missing report directory.");
            Directory.CreateDirectory(directory);
            string file = "frames-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",
                System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json";
            string path = Path.Combine(directory, file);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(ToJson());
            return path;
        }

        public static bool TryParse(string json, out PerformanceReport report)
        {
            report = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > 65536) return false;
            try
            {
                var parsed = new PerformanceReport { Schema = 0 };
                JsonUtility.FromJsonOverwrite(json, parsed);
                if (!parsed.Valid()) return false;
                report = parsed;
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        private static bool ValidNumber(double value) => value >= 0 && !double.IsInfinity(value);
        private static bool Label(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
            value.IndexOfAny(new[] {'\n', '\r', '<', '>'}) < 0;

        private bool ValidDetails()
        {
            if (!ValidNumber(MemoryStartMiB) || !ValidNumber(MemoryPeakMiB) ||
                MemoryStartMiB > MemoryPeakMiB) return false;
            if (CaptureMode == "Timed")
            {
                double measured = Frames.MeanMs * Frames.Count;
                if (DurationSeconds < 1 || DurationSeconds > 30 || measured + 0.001 < DurationSeconds * 1000 ||
                    measured > DurationSeconds * 1000 + Frames.WorstMs + 0.001) return false;
            }
            else if (DurationSeconds != 0 || (!string.IsNullOrEmpty(CaptureMode) && CaptureMode != "Window"))
                return false;
            if (Spikes == null) return true;
            if (Spikes.Length > Math.Min(5, Frames.OverBudget)) return false;
            for (int i = 0; i < Spikes.Length; ++i)
            {
                var spike = Spikes[i];
                if (spike.Frame < 1 || spike.Frame > Frames.Count ||
                    !ValidNumber(spike.Milliseconds) || !ValidNumber(spike.ElapsedMs) ||
                    spike.Milliseconds <= 1000d / TargetFps || spike.Milliseconds > Frames.WorstMs + 0.001 ||
                    spike.ElapsedMs < spike.Milliseconds ||
                    spike.ElapsedMs > Frames.MeanMs * Frames.Count + 0.001) return false;
            }
            return true;
        }

        private bool Valid()
        {
            var f = Frames;
            return Schema == 1 && TargetFps > 0 && TargetFps <= 1000 && Label(Utc) && Label(Build) &&
                Label(Platform) && Label(UnityVersion) && Label(GraphicsApi) &&
                f.Count > 0 && f.OverBudget >= 0 && f.OverBudget <= f.Count &&
                f.MeanMs > 0 && f.MeanMs <= f.WorstMs + 1e-6 && f.P95Ms > 0 &&
                f.P99Ms >= f.P95Ms && f.WorstMs >= f.P99Ms && ValidNumber(f.WorstMs) &&
                Math.Abs(f.Fps * f.MeanMs - 1000d) < 0.001 &&
                Math.Abs(f.OverBudgetPercent - 100d * f.OverBudget / f.Count) < 0.001 &&
                ValidNumber(CpuMs) && ValidNumber(GpuMs) && ValidNumber(AllocatedMiB) && ValidDetails();
        }
    }
}
