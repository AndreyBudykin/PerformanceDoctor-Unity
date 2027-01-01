using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace PerformanceDoctor
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Performance Doctor/Performance Monitor")]
    public sealed class PerformanceMonitor : MonoBehaviour
    {
        [SerializeField, Range(15, 240)] private int targetFps = 60;
        [SerializeField, Range(60, 3600)] private int windowSize = 300;
        [SerializeField, Range(0, 300)] private int warmupFrames = 30;
        [SerializeField] private bool showPanel = true;
        [SerializeField] private bool collectTimings = true;

        public int SampleCount => Finished ? result.Frames.Count : window?.Count ?? 0;
        public bool IsRecording => duration > 0 && !Finished;
        public bool Finished => result != null;

        private FrameWindow timed;
        private PerformanceReport result;
        private int duration, runFps;
        private double elapsedMs, startMemory, peakMemory, nextMemory;
        private readonly double[] history = new double[60];
        private int bars;
        private double chartBudget;
        private string phase;
        private static readonly Color Mint = new Color(0.35f, 0.92f, 0.72f);
        private static readonly Color Amber = new Color(1f, 0.73f, 0.37f);
        public bool ShowPanel { get => showPanel; set => showPanel = value; }
        public string LastSavedPath { get; private set; }

        private readonly FrameTiming[] timing = new FrameTiming[1];
        private FrameWindow window;
        private int warmup;
        private double nextRefresh;
        private bool skipAfterPause;
        private string message;
        private double messageUntil;
        private string header, rate, times, late, optional, advice;
        private Color accent;
        private GUIStyle small, large, text, tip;

        private void OnEnable()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            useGUILayout = false;
            ResetCapture();
#else
            enabled = false;
#endif
        }

        public void ResetCapture()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            int capacity = Mathf.Clamp(windowSize, 60, 3600);
            if (window == null || window.Capacity != capacity) window = new FrameWindow(capacity);
            else window.Clear();
            warmup = Mathf.Clamp(warmupFrames, 0, 300);
            duration = bars = 0;
            elapsedMs = peakMemory = startMemory = nextMemory = 0;
            result = null;
            phase = "LIVE";
            skipAfterPause = true;
            nextRefresh = 0;
            header = "PERFORMANCE DOCTOR";
            rate = "Warming up";
            times = late = optional = advice = message = "";
            messageUntil = 0;
            accent = new Color(0.52f, 0.77f, 1f);
#endif
        }

        /// <summary>Start a measured, unscaled interval. Use ResetCapture to cancel.</summary>
        public void StartTimedCapture(int seconds = 10)
        {
            if (seconds < 1 || seconds > 30) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!isActiveAndEnabled || window == null) throw new InvalidOperationException("Monitor is inactive.");
            ResetCapture();
            if (timed == null) timed = new FrameWindow(65536);
            else timed.Clear();
            duration = seconds;
            runFps = Mathf.Clamp(targetFps, 15, 240);
            phase = "ARMED";
        }

        private void OnApplicationPause(bool paused) { skipAfterPause = true; }
        private void OnApplicationFocus(bool focused) { skipAfterPause = true; }

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Finished) return;
            if (skipAfterPause) { skipAfterPause = false; return; }
            if (collectTimings && FrameTimingManager.IsFeatureEnabled())
                FrameTimingManager.CaptureFrameTimings();
            if (warmup > 0) { --warmup; return; }
            var ms = Time.unscaledDeltaTime * 1000d;
            if (!(ms > 0) || double.IsInfinity(ms)) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextMemory)
            {
                ReadMemory();
                nextMemory = now + 0.25;
            }
            window.Add(ms);
            if (IsRecording)
            {
                timed.Add(ms);
                elapsedMs += ms;
                if (elapsedMs >= duration * 1000d)
                {
                    result = Snapshot(timed, runFps, true);
                    Refresh(result);
                    return;
                }
                if (timed.Count == timed.Capacity)
                {
                    ResetCapture();
                    Debug.LogWarning("Run exceeded 65,536 frames. Use a shorter capture.", this);
                    return;
                }
            }
            if (!showPanel || now < nextRefresh) return;
            nextRefresh = now + 0.5;
            Refresh(Snapshot(window, IsRecording ? runFps : Mathf.Clamp(targetFps, 15, 240), false));
#endif
        }

        public PerformanceReport Capture()
        {
            if (IsRecording) throw new InvalidOperationException("The timed capture is still running.");
            if (SampleCount == 0) throw new InvalidOperationException("No valid frames yet.");
            return Finished ? result.Copy() : Snapshot(window, Mathf.Clamp(targetFps, 15, 240), true);
        }

        private double ReadMemory()
        {
            double used = Math.Max(0, Profiler.GetTotalAllocatedMemoryLong()) / 1048576d;
            if (startMemory == 0) startMemory = used;
            peakMemory = Math.Max(peakMemory, used);
            return used;
        }

        private PerformanceReport Snapshot(FrameWindow data, int fps, bool details)
        {
            var current = ReadMemory();
            var report = new PerformanceReport
            {
                Utc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                Platform = Application.platform.ToString(),
                UnityVersion = Application.unityVersion,
                Build = Application.isEditor ? "Editor" : "Development",
                GraphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                TargetFps = fps, Frames = data.Summarize(fps),
                CaptureMode = duration > 0 && details ? "Timed" : "Window",
                DurationSeconds = details ? duration : 0,
                Spikes = details ? data.Slowest(5, fps) : null,
                AllocatedMiB = current, MemoryStartMiB = startMemory, MemoryPeakMiB = peakMemory
            };
            if (collectTimings && FrameTimingManager.IsFeatureEnabled() &&
                FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                report.CpuMs = Positive(timing[0].cpuFrameTime);
                report.GpuMs = Positive(timing[0].gpuFrameTime);
            }
            return report;
        }

        private static double Positive(double value) => value > 0 && !double.IsInfinity(value) ? value : 0;
        private static string Metric(double value) => value > 0 ? value.ToString("0.0") : "n/a";

        public string SaveReport()
        {
            if (string.IsNullOrEmpty(Application.persistentDataPath))
                throw new IOException("No persistent data directory on this platform.");
            LastSavedPath = Capture().SaveTo(Path.Combine(Application.persistentDataPath, "PerformanceDoctor"));
            return LastSavedPath;
        }

        private void Refresh(PerformanceReport r)
        {
            var f = r.Frames;
            bars = window.CopyLatest(history);
            chartBudget = 1000d / r.TargetFps;
            phase = Finished ? $"DONE   {duration}s" : IsRecording ? $"REC   {elapsedMs / 1000:0.0}/{duration}s" : "LIVE";
            header = $"TARGET   {r.TargetFps} fps   /   {chartBudget:0.00} ms";
            rate = $"{f.Fps:0.0} fps    {f.MeanMs:0.00} ms";
            times = $"P95  {f.P95Ms:0.0}     P99  {f.P99Ms:0.0}     Max  {f.WorstMs:0.0} ms";
            late = $"{f.OverBudget} / {f.Count} frames over budget    ({f.OverBudgetPercent:0.0}%)";
            optional = $"CPU {Metric(r.CpuMs)}   GPU {Metric(r.GpuMs)} ms    {Metric(r.AllocatedMiB)} MiB";
            advice = r.Advice();
            accent = f.P95Ms * r.TargetFps > 1050d ? Amber : Mint;
        }

        private static GUIStyle Label(int px, bool bold, Color ink)
        {
            var style = new GUIStyle(GUI.skin.label) {
                fontSize = px, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft, padding = new RectOffset(), wordWrap = false
            };
            style.normal.textColor = ink;
            return style;
        }

        private void DrawHistory()
        {
            if (Event.current.type != EventType.Repaint || bars == 0) return;
            const float bottom = 103;
            GUI.color = new Color(0.10f, 0.15f, 0.22f);
            GUI.DrawTexture(new Rect(14, bottom - 38, 300, 38), Texture2D.whiteTexture);
            for (int i = 0; i < bars; ++i)
            {
                float h = Mathf.Clamp((float)(19d * history[i] / chartBudget), 1, 38);
                GUI.color = history[i] > chartBudget + 0.001 ? Amber : Mint;
                GUI.DrawTexture(new Rect(14 + (60 - bars + i) * 5, bottom - h, 4, h), Texture2D.whiteTexture);
            }
            GUI.color = new Color(0.9f, 0.95f, 1, 0.7f);
            GUI.DrawTexture(new Rect(14, bottom - 19, 300, 1), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void OnGUI()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!showPanel) return;
            const float width = 328f, height = 266f;
            Rect safe = Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) return;
            float scale = Mathf.Min(Mathf.Clamp(Mathf.Min(safe.width, safe.height) / 420f, 1f, 3f),
                Mathf.Min(safe.width / (width + 16), safe.height / (height + 108)));
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            bool oldEnabled = GUI.enabled;
            try
            {
                var origin = new Vector3(safe.xMin + 8 * scale, Screen.height - safe.yMax + 8 * scale, 0);
                GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
                if (large == null)
                {
                    small = Label(12, true, Color.white);
                    text = Label(13, false, new Color(0.88f, 0.92f, 1f));
                    large = Label(23, true, Color.white);
                    tip = Label(12, false, new Color(0.75f, 0.83f, 0.93f));
                    tip.wordWrap = true;
                }
                GUI.color = new Color(0.045f, 0.075f, 0.13f, 0.96f);
                GUI.DrawTexture(new Rect(0, 0, width, height), Texture2D.whiteTexture);
                GUI.color = accent;
                GUI.DrawTexture(new Rect(0, 0, 3, height), Texture2D.whiteTexture);
                GUI.Label(new Rect(14, 8, 195, 18), header, small);
                GUI.Label(new Rect(213, 8, 110, 18), phase, small);
                GUI.color = Color.white;
                GUI.Label(new Rect(14, 27, 303, 32), rate, large);
                DrawHistory();
                GUI.Label(new Rect(14, 109, 303, 18), times, text);
                GUI.Label(new Rect(14, 130, 303, 18), late, text);
                GUI.Label(new Rect(14, 151, 303, 18), optional, text);
                GUI.Label(new Rect(14, 175, 300, 40),
                    Time.realtimeSinceStartupAsDouble < messageUntil ? message : advice, tip);
                if (GUI.Button(new Rect(14, 221, 76, 34), IsRecording ? "Cancel" : "Reset")) ResetCapture();
                GUI.enabled = oldEnabled && !IsRecording;
                if (GUI.Button(new Rect(96, 221, 101, 34), "Run 10 s")) StartTimedCapture();
                GUI.enabled = oldEnabled && !IsRecording && SampleCount > 0;
                if (GUI.Button(new Rect(203, 221, 111, 34), "Save JSON"))
                {
                    try
                    {
                        string path = SaveReport();
                        Debug.Log("Performance Doctor saved " + path, this);
                        message = "Saved locally. The console shows the file path.";
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                        ex is InvalidOperationException || ex is NotSupportedException || ex is ArgumentException)
                    {
                        message = "Could not save. Check the console.";
                        Debug.LogWarning("Performance Doctor: " + ex.Message, this);
                    }
                    messageUntil = Time.realtimeSinceStartupAsDouble + 4;
                }
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.color = oldColor;
                GUI.enabled = oldEnabled;
            }
#endif
        }
    }
}
