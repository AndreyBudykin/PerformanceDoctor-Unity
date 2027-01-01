# Frame Budget Lab

Use an empty scene to see how added CPU work changes frame times. The sample runs in the Unity Editor and Development Builds only.

1. Import **Frame Budget Lab** from the package's **Samples** section in Package Manager.
2. Create an empty GameObject and add **Frame Budget Lab**. Unity also adds **Performance Monitor**.
3. Enter Play mode and focus the Game view. Observe a baseline with **Off** selected.
4. Choose **4 ms**, **10 ms**, or **20 ms** in the lower-left panel. Watch the monitor as the load starts and ends.

**Caution** — each active setting deliberately occupies the main thread once per frame and can make a device warm or temporarily slow. Press **Off** to stop immediately. Each selection starts a fresh ten-second run. Losing focus, pausing the app or disabling the component also clears the load.

At 60 FPS the frame budget is about 16.7 ms. The 20 ms setting alone exceeds that budget. Smaller loads may fit within time the game would otherwise spend waiting for the next frame. The sample leaves frame-rate and VSync settings unchanged. Use a single lab component per scene.
