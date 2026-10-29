# Mock course-start preview

Unity 6000.3.27f1: choose **Tools > SuperVision > Open Mock Course Start**, then press Play. In the Game view, select Start and wait for 3-2-1. Afterward, mouse-click the spheres. Reset returns to the beginning. This creates a temporary scene; opening it asks before discarding an existing modified scene.

The JSON is the synthetic bilateral example copied from `Docs/ReachWorkspaceExamples/bilateral/workspace.json` on the #15 branch. The reader validates it; the preview projects selected sample coordinates onto a demonstration wall. This is not a reachability calculation, personalized route, coordinate registration, clinical assessment, actual hand tracking, or pull-mode gameplay. The fixture and menu are Editor-only. The preview component is compiled in the Editor and Development builds; the simulator export uses a separate temporary scene and fixture. There is no production bypass or patient data storage.

The static editor check can be run in batch mode with `-executeMethod MockCourseChecks.Run`. It checks the generated object count, state order, countdown and interaction lock. It advances the coroutine manually and does not verify wall-clock timing, the rendered UI, or a headset.

A separate batch-mode Play-mode smoke test is `-executeMethod MockCoursePlayChecks.Run` (without `-quit`); it checks real elapsed countdown time, touch after start, and reset. It does not render or test a headset.

`MockSimulatorExport.Run` exports a separate temporary visionOS Development scene using the simulator SDK. Set `MOCK_SIM_EXPORT` to a new output directory and launch Unity with `-buildTarget VisionOS`. The test scene auto-starts and uses fixed visible hold positions; it is not connected to the application start flow or real input.
