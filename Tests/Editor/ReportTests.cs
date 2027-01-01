using System;
using System.IO;
using NUnit.Framework;

namespace PerformanceDoctor.Tests
{
    public class ReportTests
    {
        private static PerformanceReport Fixture()
        {
            var w = new FrameWindow(100);
            for (int i = 0; i < 100; ++i) w.Add(i == 99 ? 80 : 15);
            return new PerformanceReport {
                Utc = "2027-01-01T00:00:00Z", Platform = "Test", Build = "Editor",
                GraphicsApi = "Null", TargetFps = 60, UnityVersion = "Test",
                Frames = w.Summarize(60)
            };
        }

        [Test]
        public void ExportDoesNotOverwriteFilesAndCanBeReadBack()
        {
            string temp = Path.Combine(Path.GetTempPath(), "PD-" + Guid.NewGuid().ToString("N"));
            try
            {
                var report = Fixture();
                var first = report.SaveTo(temp);
                var second = report.SaveTo(temp);
                Assert.AreNotEqual(first, second);
                Assert.IsTrue(PerformanceReport.TryParse(File.ReadAllText(first), out var result));
                Assert.AreEqual(100, result.Frames.Count);
                Assert.AreEqual(80d, result.Frames.WorstMs);
                Assert.AreEqual(1d, result.Frames.OverBudgetPercent);
                Assert.AreEqual(0, result.GpuMs);
                StringAssert.Contains("spike", result.Advice());
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }

        [TestCase("")]
        [TestCase("x")]
        [TestCase("{}")]
        [TestCase("{\"Schema\":1}")]
        public void MalformedReportIsRejected(string json)
        {
            Assert.IsFalse(PerformanceReport.TryParse(json, out var output));
            Assert.IsNull(output);
        }

        [Test]
        public void UnsupportedOrInconsistentDataRejected()
        {
            var report = Fixture();
            report.Schema = 2;
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
            report.Schema = 1;
            report.Frames.OverBudget = 99;
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
            Assert.IsFalse(PerformanceReport.TryParse(new string(' ', 65537) + Fixture().ToJson(), out _));
        }

        [Test]
        public void VersionOneReportWithoutNewFieldsStillLoads()
        {
            const string old = @"{""Schema"":1,""Utc"":""2027-01-01T00:00:00Z"",""Build"":""Editor"",
                ""Platform"":""WindowsEditor"",""UnityVersion"":""6000.3"",""GraphicsApi"":""Null"",
                ""TargetFps"":60,""Frames"":{""Count"":5,""OverBudget"":5,""MeanMs"":20,
                ""Fps"":50,""P95Ms"":20,""P99Ms"":20,""WorstMs"":20,""OverBudgetPercent"":100}}";
            Assert.IsTrue(PerformanceReport.TryParse(old, out var read));
            Assert.AreEqual(5, read.Frames.Count);
            Assert.AreEqual(0, read.MemoryPeakMiB);
        }

        [Test]
        public void TimedDetailsRoundTripWithBoundedSpikes()
        {
            var report = Fixture();
            report.CaptureMode = "Timed";
            report.DurationSeconds = 1;
            var frames = new FrameWindow(51);
            for (int i = 0; i < 50; i++) frames.Add(20);
            report.Frames = frames.Summarize(60);
            report.Spikes = frames.Slowest(5, 60);
            report.MemoryStartMiB = 11;
            report.MemoryPeakMiB = 22;
            Assert.IsTrue(PerformanceReport.TryParse(report.ToJson(), out var read));
            Assert.AreEqual(5, read.Spikes.Length);
            Assert.AreEqual(100, read.Spikes[4].ElapsedMs);
            Assert.AreEqual("Timed", read.CaptureMode);
            Assert.AreEqual(22, read.MemoryPeakMiB);
            report.Spikes[0].Frame = 51;
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
            report.Spikes = frames.Slowest(6, 60);
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
            report.Spikes = frames.Slowest(5, 60);
            report.DurationSeconds = 2;
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
            report.DurationSeconds = 1;
            report.MemoryPeakMiB = 10;
            Assert.IsFalse(PerformanceReport.TryParse(report.ToJson(), out _));
        }

        [Test]
        public void ComparisonRequiresValidFrames()
        {
            Assert.Throws<InvalidOperationException>(() => new PerformanceReport().SaveTo("."));
        }
    }
}
