using System;

namespace PerformanceDoctor
{
    /// <summary>A slow frame relative to the oldest sample in the current window.</summary>
    [Serializable]
    public struct FrameSpike
    {
        public int Frame;
        public double Milliseconds;
        public double ElapsedMs;
    }

    /// <summary>Statistics for the valid frames in one window. Times are milliseconds.</summary>
    [Serializable]
    public struct FrameSummary
    {
        public int Count;
        public int OverBudget;
        public double Fps;
        public double MeanMs;
        public double P95Ms;
        public double P99Ms;
        public double WorstMs;
        public double OverBudgetPercent;
    }

    /// <summary>
    /// Fixed-size, single-threaded window of the most recent valid frame durations.
    /// Appending is O(1). Summarizing sorts a reusable copy, so sample at a lower
    /// frequency than the game loop when recording large windows.
    /// </summary>
    public sealed class FrameWindow
    {
        private readonly double[] samples;
        private readonly double[] sorted;
        private int next;

        public int Count { get; private set; }
        public int Capacity => samples.Length;

        public FrameWindow(int capacity)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));

            samples = new double[capacity];
            sorted = new double[capacity];
        }

        /// <summary>Invalid readings never consume a slot or displace a valid frame.</summary>
        public void Add(double milliseconds)
        {
            if (milliseconds <= 0d || double.IsNaN(milliseconds) || double.IsInfinity(milliseconds))
                return;

            samples[next] = milliseconds;
            if (++next == Capacity)
                next = 0;
            if (Count < Capacity)
                Count++;
        }

        public void Clear()
        {
            Count = 0;
            next = 0;
        }

        /// <summary>
        /// Copies the newest samples that fit, in chronological order starting at
        /// index zero. Entries beyond the returned count remain unchanged.
        /// </summary>
        public int CopyLatest(double[] destination)
        {
            if (destination == null)
                throw new ArgumentNullException(nameof(destination));
            int count = Math.Min(Count, destination.Length);
            if (count == 0)
                return 0;
            int start = next - count;
            if (start < 0)
                start += Capacity;
            int first = Math.Min(count, Capacity - start);
            Array.Copy(samples, start, destination, 0, first);
            if (first < count)
                Array.Copy(samples, 0, destination, first, count - first);
            return count;
        }

        private static double BudgetThreshold(int targetFps)
        {
            double budget = 1000d / targetFps;
            // Tolerate a microsecond of timer rounding, capped at 0.1% of the budget.
            return budget + Math.Min(0.001d, budget * 0.001d);
        }

        /// <summary>
        /// Returns up to limit over-budget frames, slowest first and oldest first for
        /// ties. Frame starts at 1. ElapsedMs includes the duration of that frame.
        /// Both restart at the oldest retained sample. Use this for report snapshots.
        /// </summary>
        public FrameSpike[] Slowest(int limit, int targetFps)
        {
            if (limit < 0)
                throw new ArgumentOutOfRangeException(nameof(limit));
            if (targetFps <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetFps));
            double threshold = BudgetThreshold(targetFps);
            int size = 0;
            for (int i = 0; i < Count && size < limit; ++i)
                if (samples[i] > threshold)
                    ++size;
            if (size == 0)
                return Array.Empty<FrameSpike>();

            // Reports keep at most five entries. Stable insertion preserves earlier ties.
            var spikes = new FrameSpike[size];
            int slot = Count == Capacity ? next : 0;
            double elapsed = 0d;
            for (int frame = 1; frame <= Count; ++frame)
            {
                double ms = samples[slot];
                if (++slot == Capacity) slot = 0;
                elapsed += ms;
                if (ms <= threshold || ms <= spikes[size - 1].Milliseconds) continue;
                int i = size - 1;
                while (i > 0 && ms > spikes[i - 1].Milliseconds)
                {
                    spikes[i] = spikes[i - 1];
                    --i;
                }
                spikes[i] = new FrameSpike { Frame = frame, Milliseconds = ms, ElapsedMs = elapsed };
            }
            return spikes;
        }

        /// <summary>
        /// FPS is the number of frames divided by elapsed seconds. Percentiles use
        /// nearest rank. An empty window produces an all-zero summary.
        /// </summary>
        public FrameSummary Summarize(int targetFps)
        {
            if (targetFps <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetFps));
            if (Count == 0)
                return default(FrameSummary);

            double threshold = BudgetThreshold(targetFps);
            int overBudget = 0;
            double mean = 0d;
            for (int i = 0; i < Count; ++i)
            {
                double ms = samples[i];
                sorted[i] = ms;
                if (ms > threshold)
                    overBudget++;
                // Running mean avoids overflow when summing large finite durations.
                mean += (ms - mean) / (i + 1);
            }

            SortCopy();
            return new FrameSummary
            {
                Count = Count,
                OverBudget = overBudget,
                Fps = 1000d / mean,
                MeanMs = mean,
                P95Ms = NearestRank(95),
                P99Ms = NearestRank(99),
                WorstMs = sorted[Count - 1],
                OverBudgetPercent = 100d * overBudget / Count
            };
        }

        // Heap sort keeps scratch space fixed and avoids per-call comparer/delegate
        // allocations on runtimes that implement generic Array.Sort with delegates.
        private void SortCopy()
        {
            for (int root = Count / 2 - 1; root >= 0; --root)
                SiftDown(root, Count);

            for (int end = Count - 1; end > 0; --end)
            {
                double largest = sorted[0];
                sorted[0] = sorted[end];
                sorted[end] = largest;
                SiftDown(0, end);
            }
        }

        private void SiftDown(int root, int length)
        {
            double value = sorted[root];
            while (root < length / 2)
            {
                int child = root * 2 + 1;
                if (child + 1 < length && sorted[child + 1] > sorted[child])
                    child++;
                if (value >= sorted[child])
                    break;
                sorted[root] = sorted[child];
                root = child;
            }
            sorted[root] = value;
        }

        private double NearestRank(int percent)
        {
            // Zero-based index of ceil(Count * percent / 100), using integer math.
            int index = (int)(((long)Count * percent - 1L) / 100L);
            return sorted[index];
        }
    }
}
