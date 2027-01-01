using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace PerformanceDoctor.Samples
{
    /// <summary>Adds a short, opt-in CPU load for testing frame-time measurements.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PerformanceMonitor))]
    [AddComponentMenu("Performance Doctor/Samples/Frame Budget Lab")]
    public sealed class FrameBudgetLab : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const double RunSeconds = 10.0;
        private const float Width = 260f;
        private const float Height = 76f;
        private const float Padding = 8f;
        private static readonly int[] Durations = { 0, 4, 10, 20 };
        private static readonly GUIContent[] Buttons =
        {
            new GUIContent("Off"), new GUIContent("4 ms"),
            new GUIContent("10 ms"), new GUIContent("20 ms")
        };
        private static readonly GUIContent[] Status =
        {
            new GUIContent("CPU stress test   /   Off"),
            new GUIContent("Caution   +4 ms CPU   /   10 s max"),
            new GUIContent("Caution   +10 ms CPU   /   10 s max"),
            new GUIContent("Caution   +20 ms CPU   /   10 s max")
        };

        private static FrameBudgetLab activeLab;
        private int selected;
        private double stopAt;
        private long ticks;

        private void OnEnable()
        {
            // Prevent accidentally stacking the synthetic load across additive scenes.
            if (activeLab != null && activeLab != this)
            {
                enabled = false;
                return;
            }
            activeLab = this;
            useGUILayout = false;
            StopLoad();
        }

        private void OnDisable()
        {
            StopLoad();
            if (activeLab == this) activeLab = null;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) StopLoad();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) StopLoad();
        }

        private void StopLoad()
        {
            selected = 0;
            ticks = 0;
            stopAt = 0;
        }

        private void Update()
        {
            if (selected == 0) return;
            if (Time.realtimeSinceStartupAsDouble >= stopAt || !Application.isFocused)
            {
                StopLoad();
                return;
            }

            // Deliberately occupy the main thread once per frame. Never run in OnGUI,
            // which can be called several times per rendered frame.
            long start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetTimestamp() - start < ticks) { }
        }

        private void OnGUI()
        {
            Rect safe = Screen.safeArea;
            if (safe.width <= 0f || safe.height <= 0f) return;
            float shortSide = Mathf.Min(safe.width, safe.height);
            float scale = Mathf.Clamp(shortSide / 420f, 1f, 3f);
            scale = Mathf.Min(scale, safe.width / (Width + 2f * Padding));
            scale = Mathf.Min(scale, safe.height / (Height + 2f * Padding));
            var origin = new Vector3(safe.xMin + Padding * scale,
                Screen.height - safe.yMin - (Height + Padding) * scale, 0f);

            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldBackground = GUI.backgroundColor;
            try
            {
                GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
                GUI.Box(new Rect(0, 0, Width, Height), GUIContent.none);
                GUI.Label(new Rect(Padding, 4f, Width - 2f * Padding, 22f), Status[selected]);
                for (int i = 0; i < Buttons.Length; i++)
                {
                    GUI.backgroundColor = i == selected
                        ? (i == 0 ? new Color(0.45f, 0.9f, 0.64f) : new Color(1f, 0.59f, 0.24f))
                        : oldBackground;
                    if (!GUI.Button(new Rect(Padding + i * 62f, 28f, 58f, 40f), Buttons[i]))
                        continue;

                    if (i == 0 || !Application.isFocused)
                    {
                        StopLoad();
                        continue;
                    }
                    selected = i;
                    ticks = Stopwatch.Frequency * (long)Durations[i] / 1000L;
                    stopAt = Time.realtimeSinceStartupAsDouble + RunSeconds;
                }
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.backgroundColor = oldBackground;
            }
        }
#endif
    }
}
