using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PerformanceDoctor.Tests
{
    public class MonitorTests
    {
        [UnityTest]
        public IEnumerator TimedRunFreezesOnlyAfterWholeInterval()
        {
            var go = new GameObject("Timed run test");
            try
            {
                var monitor = go.AddComponent<PerformanceMonitor>();
                Assert.Throws<ArgumentOutOfRangeException>(() => monitor.StartTimedCapture(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => monitor.StartTimedCapture(31));
                monitor.StartTimedCapture();
                Assert.IsTrue(monitor.IsRecording);
                Assert.Throws<InvalidOperationException>(() => monitor.Capture());
                monitor.ResetCapture();
                Assert.IsFalse(monitor.IsRecording);
                monitor.ShowPanel = false;
                monitor.StartTimedCapture(1);
                double deadline = Time.realtimeSinceStartupAsDouble + 12;
                while (!monitor.Finished && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.IsTrue(monitor.Finished);
                Assert.IsFalse(monitor.IsRecording);
                var report = monitor.Capture();
                Assert.AreEqual("Timed", report.CaptureMode);
                Assert.AreEqual(1, report.DurationSeconds);
                Assert.GreaterOrEqual(report.Frames.MeanMs * report.Frames.Count, 999.999);
                Assert.GreaterOrEqual(report.MemoryPeakMiB, report.MemoryStartMiB);
                Assert.AreEqual(Math.Min(5, report.Frames.OverBudget), report.Spikes.Length);
                Assert.IsTrue(PerformanceReport.TryParse(report.ToJson(), out _));
                var json = report.ToJson();
                report.Frames.Count = 0;
                if (report.Spikes.Length > 0) report.Spikes[0].Frame = -1;
                for (int i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(json, monitor.Capture().ToJson());
                monitor.ResetCapture();
                Assert.IsFalse(monitor.Finished);
                Assert.AreEqual(0, monitor.SampleCount);
            }
            finally { UnityEngine.Object.Destroy(go); }
        }

        [UnityTest]
        public IEnumerator LiveCaptureCanResetAndRoundTrip()
        {
            var go = new GameObject("Performance Doctor test");
            try
            {
                var monitor = go.AddComponent<PerformanceMonitor>();
                Assert.Throws<InvalidOperationException>(() => monitor.Capture());
                for (int i = 0; i < 120 && monitor.SampleCount < 5; i++) yield return null;
                Assert.GreaterOrEqual(monitor.SampleCount, 5);
                var capture = monitor.Capture();
                Assert.IsTrue(PerformanceReport.TryParse(capture.ToJson(), out var decoded));
                Assert.AreEqual(monitor.SampleCount, decoded.Frames.Count);
                Assert.Greater(decoded.Frames.Fps, 0);
                Assert.IsNotEmpty(decoded.Platform);
                monitor.ResetCapture();
                Assert.AreEqual(0, monitor.SampleCount);
                monitor.ShowPanel = false;
                for (int i = 0; i < 120 && monitor.SampleCount < 2; i++) yield return null;
                Assert.GreaterOrEqual(monitor.SampleCount, 2);
            }
            finally { UnityEngine.Object.Destroy(go); }
        }
    }
}
