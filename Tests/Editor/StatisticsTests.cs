using System;
using NUnit.Framework;

namespace PerformanceDoctor.Tests
{
    public class StatisticsTests
    {
        [TestCase(0)]
        [TestCase(-1)]
        public void InvalidCapacityThrows(int capacity)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FrameWindow(capacity));
        }

        [TestCase(0)]
        [TestCase(-60)]
        public void InvalidTargetThrowsEvenWhenEmpty(int target)
        {
            var window = new FrameWindow(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => window.Summarize(target));
        }

        [Test]
        public void FpsUsesTotalTimeAndBudgetCanChangeWithoutResampling()
        {
            var window = new FrameWindow(4);
            window.Add(10);
            window.Add(30);
            var summary = window.Summarize(60);

            Assert.AreEqual(2, summary.Count);
            Assert.AreEqual(20d, summary.MeanMs, 1e-9);
            Assert.AreEqual(50d, summary.Fps, 1e-9);
            Assert.AreEqual(1, summary.OverBudget);
            Assert.AreEqual(50d, summary.OverBudgetPercent, 1e-9);
            Assert.AreEqual(0, window.Summarize(30).OverBudget);
            Assert.AreEqual(2, window.Summarize(120).OverBudget);
        }

        [Test]
        public void RoundingNearFrameBudgetDoesNotFlagFrames()
        {
            var window = new FrameWindow(3);
            window.Add(1000d / 60);
            window.Add(16.667);
            window.Add(16.670);
            var summary = window.Summarize(60);

            Assert.AreEqual(1, summary.OverBudget);
            Assert.AreEqual(100d / 3, summary.OverBudgetPercent, 1e-9);
        }

        [Test]
        public void NonFiniteAndNonPositiveSamplesDoNotEvictValidFrames()
        {
            var window = new FrameWindow(2);
            window.Add(15);
            window.Add(20);
            window.Add(0);
            window.Add(-1);
            window.Add(double.NaN);
            window.Add(double.NegativeInfinity);
            window.Add(double.PositiveInfinity);

            Assert.AreEqual(2, window.Count);
            Assert.AreEqual(17.5d, window.Summarize(60).MeanMs, 1e-9);
            window.Add(30);
            Assert.AreEqual(25d, window.Summarize(60).MeanMs, 1e-9);
        }

        [Test]
        public void NearestRankSeparatesTopPercentilesFromASingleSpike()
        {
            var window = new FrameWindow(100);
            window.Add(500);
            for (int i = 99; i >= 1; --i)
                window.Add(i);

            var summary = window.Summarize(60);
            Assert.AreEqual(95d, summary.P95Ms);
            Assert.AreEqual(99d, summary.P99Ms);
            Assert.AreEqual(500d, summary.WorstMs);
        }

        [Test]
        public void FractionalRanksRoundUpInPartiallyFilledWindow()
        {
            var window = new FrameWindow(100);
            for (int i = 1; i <= 21; ++i)
                window.Add(i);

            var summary = window.Summarize(60);
            Assert.AreEqual(20d, summary.P95Ms);
            Assert.AreEqual(21d, summary.P99Ms);
        }

        [Test]
        public void SummarizingBetweenWritesPreservesEvictionOrderAcrossWraps()
        {
            var window = new FrameWindow(3);
            window.Add(60);
            window.Add(10);
            window.Add(20);
            Assert.AreEqual(60d, window.Summarize(60).WorstMs);
            window.Add(30);
            Assert.AreEqual(30d, window.Summarize(60).WorstMs);
            window.Add(40);
            Assert.AreEqual(30d, window.Summarize(60).MeanMs, 1e-9);
            window.Add(50);
            window.Add(90);
            Assert.AreEqual(60d, window.Summarize(60).MeanMs, 1e-9);
            Assert.AreEqual(3, window.Count);
        }

        [Test]
        public void SingleSlotWindowReplacesEveryFrame()
        {
            var window = new FrameWindow(1);
            window.Add(75);
            window.Add(8);
            var summary = window.Summarize(60);
            Assert.AreEqual(1, summary.Count);
            Assert.AreEqual(8d, summary.P95Ms);
            Assert.AreEqual(8d, summary.P99Ms);
            Assert.AreEqual(125d, summary.Fps, 1e-9);
        }

        [Test]
        public void ClearResetsSummaryAndReusesOriginalCapacity()
        {
            var window = new FrameWindow(3);
            Assert.AreEqual(default(FrameSummary), window.Summarize(60));
            window.Add(100);
            window.Add(200);
            window.Summarize(60);
            window.Clear();
            Assert.AreEqual(0, window.Count);
            Assert.AreEqual(3, window.Capacity);
            Assert.AreEqual(default(FrameSummary), window.Summarize(60));
            window.Add(5);
            Assert.AreEqual(5d, window.Summarize(60).WorstMs);
        }

        [Test]
        public void CopyLatestReadsChronologicallyAndPreservesUnusedSlots()
        {
            var window = new FrameWindow(4);
            var buffer = new double[] { -1, -1, -1, -1, -1 };
            Assert.Throws<ArgumentNullException>(() => window.CopyLatest(null));
            Assert.AreEqual(0, window.CopyLatest(buffer));
            window.Add(8);
            window.Add(9);
            Assert.AreEqual(2, window.CopyLatest(buffer));
            CollectionAssert.AreEqual(new double[] { 8, 9, -1, -1, -1 }, buffer);
            foreach (int ms in new[] { 10, 11, 12, 13 })
                window.Add(ms);
            Assert.AreEqual(4, window.CopyLatest(buffer));
            CollectionAssert.AreEqual(new double[] { 10, 11, 12, 13, -1 }, buffer);
            var tail = new double[3];
            Assert.AreEqual(3, window.CopyLatest(tail));
            CollectionAssert.AreEqual(new double[] { 11, 12, 13 }, tail);
            Assert.AreEqual(0, window.CopyLatest(Array.Empty<double>()));
            window.Clear();
            Assert.AreEqual(0, window.CopyLatest(tail));
            CollectionAssert.AreEqual(new double[] { 11, 12, 13 }, tail);
        }

        [Test]
        public void SlowestRejectsInvalidArgumentsEvenBeforeSampling()
        {
            var window = new FrameWindow(2);
            Assert.Throws<ArgumentOutOfRangeException>(() => window.Slowest(-1, 60));
            Assert.Throws<ArgumentOutOfRangeException>(() => window.Slowest(1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => window.Slowest(0, -1));
        }

        [Test]
        public void SlowestHandlesEmptyWindowZeroLimitAndReset()
        {
            var window = new FrameWindow(2);
            Assert.IsEmpty(window.Slowest(1, 60));
            window.Add(50);
            Assert.IsEmpty(window.Slowest(0, 60));
            var saved = window.Slowest(int.MaxValue, 60);
            window.Clear();
            Assert.IsEmpty(window.Slowest(5, 60));
            window.Add(7);
            Assert.IsEmpty(window.Slowest(5, 60));
            window.Add(22);
            var current = window.Slowest(5, 60);
            Assert.AreEqual(1, current.Length);
            Assert.AreEqual(29, current[0].ElapsedMs);
            Assert.AreEqual(50, saved[0].ElapsedMs);
        }

        [Test]
        public void SlowestRetainsEarliestTiesEvenAtLimit()
        {
            var window = new FrameWindow(8);
            foreach (int ms in new[] { 25, 40, 40, 45, 40, 55, 20 })
                window.Add(ms);
            var spikes = window.Slowest(4, 60);
            Assert.AreEqual(4, spikes.Length);
            Assert.AreEqual(55, spikes[0].Milliseconds);
            Assert.AreEqual(45, spikes[1].Milliseconds);
            Assert.AreEqual(2, spikes[2].Frame);
            Assert.AreEqual(3, spikes[3].Frame);
            Assert.AreEqual(105, spikes[3].ElapsedMs);
            Assert.AreEqual(6, window.Slowest(1, 60)[0].Frame);
        }

        [Test]
        public void WrappedSpikesUseLocalFrameNumbersAndEndTimes()
        {
            var window = new FrameWindow(4);
            foreach (int ms in new[] { 500, 700, 8, 32, 5, 51 })
                window.Add(ms);
            var summary = window.Summarize(60);
            var spikes = window.Slowest(20, 60);
            Assert.AreEqual(2, spikes.Length);
            Assert.AreEqual(4, spikes[0].Frame);
            Assert.AreEqual(96, spikes[0].ElapsedMs);
            Assert.AreEqual(2, spikes[1].Frame);
            Assert.AreEqual(40, spikes[1].ElapsedMs);
            Assert.AreEqual(summary, window.Summarize(60));
            window.Add(10);
            Assert.AreEqual(88, window.Slowest(1, 60)[0].ElapsedMs);
        }

        [Test]
        public void SlowestMatchesSummaryThresholdAndSkipsInvalidReadings()
        {
            var window = new FrameWindow(8);
            window.Add(10);
            window.Add(double.NaN);
            window.Add(-2);
            window.Add(double.PositiveInfinity);
            window.Add(10d + 0.001d);
            window.Add(10.002);
            var spikes = window.Slowest(5, 100);
            Assert.AreEqual(1, spikes.Length);
            Assert.AreEqual(window.Summarize(100).OverBudget, spikes.Length);
            Assert.AreEqual(3, spikes[0].Frame);
            Assert.AreEqual(30.003d, spikes[0].ElapsedMs, 1e-9);
            Assert.IsEmpty(window.Slowest(2, 60));
        }

        [Test]
        public void SlowestMatchesReferenceAcrossManyWindowSizesAndLimits()
        {
            var rng = new Random(317);
            for (int n = 1; n <= 40; ++n)
            {
                var window = new FrameWindow(n);
                var frames = new int[n * 3 + n / 2];
                for (int i = 0; i < frames.Length; ++i)
                    window.Add(frames[i] = rng.Next(12, 24));

                var ranked = new System.Collections.Generic.List<FrameSpike>();
                int elapsed = 0;
                for (int i = 0; i < n; ++i)
                {
                    int ms = frames[frames.Length - n + i];
                    elapsed += ms;
                    if (ms >= 17)
                        ranked.Add(new FrameSpike { Frame = i + 1, Milliseconds = ms, ElapsedMs = elapsed });
                }
                ranked.Sort((a, b) => a.Milliseconds == b.Milliseconds
                    ? a.Frame.CompareTo(b.Frame) : b.Milliseconds.CompareTo(a.Milliseconds));
                foreach (int limit in new[] { 1, 3, 8, n })
                {
                    var actual = window.Slowest(limit, 60);
                    Assert.AreEqual(Math.Min(limit, ranked.Count), actual.Length);
                    for (int i = 0; i < actual.Length; ++i)
                        Assert.AreEqual(ranked[i], actual[i]);
                }
            }
        }
    }
}
