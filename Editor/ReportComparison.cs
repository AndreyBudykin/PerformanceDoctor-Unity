using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PerformanceDoctor.Editor
{
    internal sealed class ReportComparison : EditorWindow
    {
        private sealed class Source
        {
            public string Name;
            public string Error;
            public PerformanceReport Report;

            public void Choose(string title)
            {
                string path = EditorUtility.OpenFilePanel(title, string.Empty, "json");
                if (string.IsNullOrEmpty(path))
                    return;

                // Never leave stale measurements under a newly selected file name.
                Name = Path.GetFileName(path);
                Report = null;
                Error = null;
                try
                {
                    // Bound the file read before the parser's 65,536-character check.
                    // Allow four bytes per character and a byte-order mark.
                    if (new FileInfo(path).Length > 4L * 65536 + 4)
                    {
                        Error = "This file is too large for a Performance Doctor report.";
                        return;
                    }
                    PerformanceReport parsed;
                    if (!PerformanceReport.TryParse(File.ReadAllText(path), out parsed) ||
                        parsed == null || parsed.Schema != 1 || parsed.Frames.Count < 1 ||
                        parsed.TargetFps < 1)
                    {
                        Error = "Choose a valid Performance Doctor JSON report with recorded frames.";
                        return;
                    }
                    Report = parsed;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                           ex is ArgumentException || ex is NotSupportedException ||
                                           ex is System.Security.SecurityException)
                {
                    Error = "Could not read this report. Check the file format and read permissions.";
                }
            }
        }

        private Source baseline = new Source();
        private Source candidate = new Source();
        private Vector2 scroll;
        private GUIStyle number;
        private GUIStyle details;

        [MenuItem("Tools/Performance Doctor/Compare reports")]
        private static void Open()
        {
            var window = GetWindow<ReportComparison>();
            window.titleContent = new GUIContent("Compare reports");
            window.minSize = new Vector2(320f, 260f);
            window.Show();
        }

        private void OnGUI()
        {
            if (number == null)
            {
                number = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight };
                details = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { richText = false };
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            EditorGUILayout.Space();
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Performance Doctor", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(baseline.Report == null || candidate.Report == null))
            {
                if (GUILayout.Button("Swap", EditorStyles.miniButton, GUILayout.Width(62f)))
                {
                    var previous = baseline;
                    baseline = candidate;
                    candidate = previous;
                }
            }
            EditorGUILayout.EndHorizontal();

            bool alongside = position.width >= 600f;
            float width = alongside ? (position.width - 34f) * 0.5f : position.width - 28f;
            if (alongside)
                EditorGUILayout.BeginHorizontal();
            DrawSource(baseline, "Baseline", width);
            DrawSource(candidate, "Candidate", width);
            if (alongside)
                EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();
            if (baseline.Report != null && candidate.Report != null)
                Compare(baseline.Report, candidate.Report);
            else
                EditorGUILayout.HelpBox(baseline.Report == null && candidate.Report == null
                    ? "Choose one JSON report to inspect its slow frames. Add a second report to compare runs."
                    : "Choose a second report from the same device, scene and workload to compare runs.",
                    MessageType.Info);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndScrollView();
        }

        private void DrawSource(Source source, string title, float width)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(Mathf.Max(260f, width)));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(title, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Choose JSON…", EditorStyles.miniButton, GUILayout.Width(100f)))
                source.Choose("Choose " + title.ToLowerInvariant() + " report");
            EditorGUILayout.EndHorizontal();
            GUILayout.Label(source.Name ?? "No file selected", details);
            if (source.Error != null)
                EditorGUILayout.HelpBox(source.Error, MessageType.Error);
            var report = source.Report;
            if (report != null)
            {
                DrawCapture(report);
                EditorGUILayout.Space(4f);
                GUILayout.Label(report.Platform + "  ·  " + report.Build + "  ·  " + report.GraphicsApi, details);
                GUILayout.Label("Unity " + report.UnityVersion + "  ·  " + report.Utc, details);
            }
            EditorGUILayout.EndVertical();
        }

        private static string Value(double value) => value.ToString("F2", CultureInfo.InvariantCulture);

        private static string Memory(double value) => value > 0d ? Value(value) : "—";

        private void DrawCapture(PerformanceReport report)
        {
            var frames = report.Frames;
            string mode = report.CaptureMode == "Timed"
                ? "Timed · " + report.DurationSeconds + " s requested"
                : string.IsNullOrEmpty(report.CaptureMode) ? "Rolling window (legacy)" : "Rolling window";
            GUILayout.Label(mode + " · " + report.TargetFps + " FPS target", details);
            GUILayout.Label(frames.Count + " frames · " + Value(frames.Count * frames.MeanMs / 1000d)
                            + " s recorded", details);
            EditorGUILayout.Space(4f);
            GUILayout.Label(Value(frames.Fps) + " FPS     P95  " + Value(frames.P95Ms) + " ms",
                            EditorStyles.boldLabel);
            GUILayout.Label(frames.OverBudget + " over budget (" + Value(frames.OverBudgetPercent)
                            + "%) · Worst " + Value(frames.WorstMs) + " ms", details);
            if (report.MemoryStartMiB > 0d || report.MemoryPeakMiB > 0d)
            {
                EditorGUILayout.Space(4f);
                GUILayout.Label("Session memory (MiB)", EditorStyles.boldLabel);
                GUILayout.Label("Start " + Memory(report.MemoryStartMiB) + " · Peak " +
                                Memory(report.MemoryPeakMiB) + " · Latest " + Memory(report.AllocatedMiB), details);
                GUILayout.Label(report.CaptureMode == "Timed" ? "Sampled since the start of this run."
                    : "Sampled since the last reset. Peak memory can predate the rolling window.", details);
            }
            else if (report.AllocatedMiB > 0d)
                GUILayout.Label("Allocated at capture   " + Memory(report.AllocatedMiB) + " MiB", details);

            EditorGUILayout.Space(4f);
            if (report.Spikes == null || report.Spikes.Length == 0)
            {
                GUILayout.Label(frames.OverBudget == 0 ? "All recorded frames met the budget."
                                : "This report has no individual frame timings.", details);
                return;
            }
            GUILayout.Label("Slowest frames", EditorStyles.boldLabel);
            GUILayout.Label("Frame and end time from the start of this window. Bars show duration relative to its worst frame.", details);
            DrawSpikeRow("Frame", "End (s)", "Time (ms)", 0f);
            int count = Math.Min(5, report.Spikes.Length);
            for (int i = 0; i < count; i++)
            {
                var spike = report.Spikes[i];
                DrawSpikeRow("#" + spike.Frame, (spike.ElapsedMs / 1000d).ToString("F3", CultureInfo.InvariantCulture),
                             Value(spike.Milliseconds), Mathf.Clamp01((float)(spike.Milliseconds / frames.WorstMs)));
            }
        }

        private void DrawSpikeRow(string frame, string elapsed, string duration, float fraction)
        {
            Rect row = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight + 2f);
            float column = row.width / 3f;
            var right = new Rect(row.x + 2f * column, row.y, column, row.height);
            if (fraction > 0f)
            {
                var bar = new Rect(right.xMax - column * fraction, row.y, column * fraction, row.height);
                EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin
                    ? new Color(1f, 0.62f, 0.15f, 0.16f) : new Color(0.94f, 0.45f, 0.04f, 0.21f));
            }
            number.fontStyle = fraction > 0f ? FontStyle.Normal : FontStyle.Bold;
            GUI.Label(new Rect(row.x, row.y, column, row.height), frame,
                      fraction > 0f ? EditorStyles.label : EditorStyles.boldLabel);
            GUI.Label(new Rect(row.x + column, row.y, column - 8f, row.height), elapsed, number);
            GUI.Label(right, duration, number);
        }

        private void Compare(PerformanceReport a, PerformanceReport b)
        {
            if (a.Platform != b.Platform || a.Build != b.Build ||
                a.GraphicsApi != b.GraphicsApi || a.UnityVersion != b.UnityVersion)
                EditorGUILayout.HelpBox("The platform, build type, graphics API or Unity version differs. " +
                                        "These settings can affect the measurements.", MessageType.Warning);
            bool timedA = a.CaptureMode == "Timed";
            bool timedB = b.CaptureMode == "Timed";
            if (timedA != timedB)
                EditorGUILayout.HelpBox("One run is timed and the other uses a rolling window. " +
                                        "Use the same capture mode to compare equivalent workloads.", MessageType.Warning);
            else if (timedA && a.DurationSeconds != b.DurationSeconds)
                EditorGUILayout.HelpBox("The requested capture durations differ. Longer runs have more time " +
                                        "to encounter stalls.", MessageType.Warning);
            else if (!timedA && a.Frames.Count != b.Frames.Count)
                EditorGUILayout.HelpBox("The sample sizes differ. A larger window can capture more rare spikes.",
                                        MessageType.Warning);
            if (Math.Min(a.Frames.Count, b.Frames.Count) < 100)
                EditorGUILayout.HelpBox("With fewer than 100 frames, nearest-rank P99 equals the worst frame.",
                                        MessageType.Info);
            bool sameTarget = a.TargetFps == b.TargetFps;
            if (!sameTarget)
                EditorGUILayout.HelpBox("The FPS targets differ. Over-budget rates use different thresholds, " +
                                        "so their change is hidden.", MessageType.Warning);

            GUILayout.Label("Frame comparison", EditorStyles.boldLabel);
            GUILayout.Label("Confirm that both runs used the same device and workload. Reports contain no device ID.",
                            details);
            bool compact = position.width < 510f;
            DrawRow(compact, 0, "Metric", "Baseline", "Candidate", "Change", Color.clear);
            DrawMetric(compact, 1, "Average FPS", a.Frames.Fps, b.Frames.Fps, true);
            DrawMetric(compact, 2, "P95 (ms)", a.Frames.P95Ms, b.Frames.P95Ms, false);
            DrawMetric(compact, 3, "P99 (ms)", a.Frames.P99Ms, b.Frames.P99Ms, false);
            DrawMetric(compact, 4, "Worst frame (ms)", a.Frames.WorstMs, b.Frames.WorstMs, false);
            DrawMetric(compact, 5, "Over budget (%)", a.Frames.OverBudgetPercent,
                       b.Frames.OverBudgetPercent, false, sameTarget, " pp");
            DrawMetric(compact, 6, "Allocated (MiB)", a.AllocatedMiB, b.AllocatedMiB, null);
            EditorGUILayout.Space();
            GUILayout.Label("Change = candidate minus baseline. Over-budget change is in percentage points (pp). " +
                            "Allocated memory is a snapshot. A dash means unavailable or incomparable.", details);
        }

        private void DrawMetric(bool compact, int row, string label, double a, double b,
                                bool? higherIsBetter, bool compare = true, string suffix = "")
        {
            bool optional = !higherIsBetter.HasValue;
            bool hasA = !optional || a > 0d;
            bool hasB = !optional || b > 0d;
            string delta = "—";
            Color tint = Color.clear;
            if (compare && hasA && hasB)
            {
                double change = Math.Round(b - a, 2);
                delta = change.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + suffix;
                if (higherIsBetter.HasValue && change != 0d)
                {
                    bool favorable = (change > 0d) == higherIsBetter.Value;
                    if (EditorGUIUtility.isProSkin)
                        tint = favorable ? new Color(0.42f, 0.88f, 0.70f) : new Color(1f, 0.66f, 0.45f);
                    else
                        tint = favorable ? new Color(0.02f, 0.39f, 0.23f) : new Color(0.65f, 0.21f, 0.03f);
                }
            }
            DrawRow(compact, row, label,
                    hasA ? a.ToString("F2", CultureInfo.InvariantCulture) : "—",
                    hasB ? b.ToString("F2", CultureInfo.InvariantCulture) : "—", delta, tint);
        }

        private void DrawRow(bool compact, int row, string name, string a, string b, string delta, Color tint)
        {
            bool header = row == 0;
            float line = EditorGUIUtility.singleLineHeight + 4f;
            Rect rect = EditorGUILayout.GetControlRect(false, line * (compact && !header ? 2f : 1f));
            if (header || row % 2 == 0)
                EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, header ? 0.13f : 0.055f));
            rect.xMin += 4f;
            rect.xMax -= 4f;
            rect.height = line;
            float labelWidth = compact ? 0f : Mathf.Max(146f, rect.width * 0.32f);
            if (!compact || !header)
                GUI.Label(new Rect(rect.x, rect.y, compact ? rect.width : labelWidth, line),
                          name, header ? EditorStyles.boldLabel : EditorStyles.label);
            if (compact && !header)
                rect.y += line;
            float column = (rect.width - labelWidth) / 3f;
            Rect cell = new Rect(rect.x + labelWidth, rect.y, column, line);
            number.fontStyle = header ? FontStyle.Bold : FontStyle.Normal;
            GUI.Label(cell, a, number);
            cell.x += column;
            GUI.Label(cell, b, number);
            cell.x += column;
            var original = number.normal.textColor;
            if (tint.a > 0f)
                number.normal.textColor = tint;
            GUI.Label(cell, delta, number);
            number.normal.textColor = original;
        }
    }
}
