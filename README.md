# Performance Doctor for Unity

Measure slow frames in a running scene and compare two captures in the Unity Editor. This local package includes an optional, time-limited CPU stress test. It sends no telemetry and never changes your frame cap, VSync or graphics settings.

**0.2.0 · Development build** · Unity 2022.3 or later is the intended target. Start with an empty project on Unity 6.3. See [the Russian guide](README.ru.md) for a walkthrough.

## Install

In Unity Package Manager, choose **Install package from git URL** (or **Add package from git URL**) and paste the following URL. This method requires Git.

```text
https://github.com/AndreyBudykin/PerformanceDoctor-Unity.git
```

Alternatively, download the repository ZIP, extract it outside Assets and install the package from disk by selecting the **package.json** at the root of the extracted folder.

## First run

1. Check that **Performance Doctor** appears in Package Manager. If you already embedded the package in Packages, keep just one copy.
2. In an empty scene, create a GameObject. Choose **Add Component → Performance Doctor → Performance Monitor**. If testing the optional sample, add **Frame Budget Lab** instead. It adds the monitor automatically.
3. Enter Play mode and focus the Game view. The default monitor skips the first 30 frames, then keeps the latest 300 valid frame intervals. Set **Target Fps** in the Inspector to the rate you want to test. Changing **Window Size** or **Warmup Frames** takes effect on **Reset**.
4. Save the baseline with **Save JSON**. The Unity Console shows the local path. Reset, repeat the same scene under the same conditions with one deliberate change, then save a second capture.
5. Choose **Tools → Performance Doctor → Compare reports**. Select the baseline and candidate JSON files. A positive FPS change or a negative P95 change is usually favorable. The budget delta is in percentage points.

For the sample, open the package's **Samples** section, import **Frame Budget Lab** and follow [the sample guide](Samples~/FrameBudgetLab/README.md). Select 20 ms briefly to exceed a 60 FPS frame budget. Save during the run, before the slower frames roll out of the window. **Off** cancels the load. It also stops after ten seconds. The sample and HUD are for the Editor and Development Builds only.

## Capture a complete run

Choose **Run 10 s** to clear old samples, warm up and then measure ten seconds of valid, unscaled frame intervals. The live display still uses the rolling window while recording. **DONE** freezes the result for the entire interval. **Save JSON** writes it locally. **Cancel** discards an active run. **Reset** after a run returns to live mode. A new run replaces any unsaved result. The duration includes the whole last frame. A pause or focus transition skips the next frame interval.

The strip shows the latest 60 frames. Its horizontal line is the target frame time. An amber bar means the frame exceeded budget. Heights saturate at twice the budget, so check the report for precise durations. The report lists up to five slowest frames over budget. Frame 1 is the oldest sample in the report. Each timestamp marks the end of that frame relative to the start of this window or run. Load just one JSON file in **Compare reports** to inspect its slow frames. Reports from 0.1.0 still open without these extra fields.

Start, peak and latest memory cover the session since reset or the start of the timed run, after warm-up. Sampling happens roughly every 250 ms and when capturing a snapshot. A short peak can fall between readings. No hardware counter is required to run the frame-time test.

## Reading the numbers

| Measurement | Interpretation |
| --- | --- |
| FPS | 1000 divided by mean frame time in milliseconds. Calculated from unscaled frame intervals. |
| P95 and P99 | Nearest-rank frame time at the 95th and 99th percentiles. High values reveal slow frames that average FPS can hide. |
| Max | Slowest frame remaining in this window. Reset after loading the scene. |
| Over budget | Frames longer than 1000 / target FPS, allowing up to 0.001 ms for rounding. A tightly capped game can straddle the threshold. |
| CPU and GPU | Latest timing samples in ms when available. They may be delayed, can include waiting and do not represent window averages or utilization. |
| MiB | Snapshot of Unity allocator usage. This excludes some driver and native allocations. Treat it as a lead to investigate, never proof of a leak. |

An unavailable optional counter reads **n/a** and is stored as zero. Check Frame Timing Stats and platform support if GPU timing is missing. Advice is heuristic. Confirm suspected bottlenecks in the Unity Profiler on a target device. Disable **Show Panel** and **Collect Timings** to reduce observer overhead. The monitor continues recording frame durations when hidden. The editor, HUD and file export all add work. Reset after saving and repeat runs.

## Capture API

In a development build, reference the PerformanceDoctor.Runtime assembly and the PerformanceDoctor namespace. After warm-up, read monitor.SampleCount, call monitor.Capture() to get a PerformanceReport or monitor.SaveReport() for an explicit local write. Reset with monitor.ResetCapture(). Release players disable the component. Access the API from the main thread. For a fixed duration, call monitor.StartTimedCapture(seconds) with 1 to 30 seconds. Wait for monitor.Finished before requesting a snapshot. The timed buffer holds 65,536 frames. If it fills early, the run stops with a warning and the monitor returns to live mode.

Saved reports live in Application.persistentDataPath/PerformanceDoctor. They include UTC time, platform, build context, graphics API, Unity version and measurements. There is no scene name, device identifier, screenshot, project path or account data in the JSON. Review files before sharing. Files stay local unless you share them.

## Tests

Install the Unity Test Framework. Add "dev.performance-doctor.core" to the testables array at the root of Packages/manifest.json when testing a local package. Run the PerformanceDoctor suites under EditMode and PlayMode in Test Runner. The sample is separate. Import it to check the optional script in your build.

## Limits

Version 0.2.0 focuses on frame-time variation. It samples allocated memory, so it can miss short peaks. It does not detect leaks automatically or measure CPU/GPU utilization percentages.

## License

[MIT](LICENSE.md)
