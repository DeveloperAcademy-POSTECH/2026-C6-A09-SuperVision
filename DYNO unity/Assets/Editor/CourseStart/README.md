# Course-start development workflow

Unity 6000.3.27f1. The dedicated simulator export opens a SwiftUI window with these steps:

1. Select the synthetic bilateral measurement example.
2. Review the prepared measurement summary.
3. Press Game Start; Unity generates the demonstration wall and five placeholder holds.
4. Wait for 3-2-1; interaction is locked until Playing.
5. Use the explicitly labelled test-hold button; return to the selection screen to restart.

Export: launch Unity with `-buildTarget VisionOS -executeMethod MockSimulatorExport.Run` and set `MOCK_SIM_EXPORT` to a fresh output folder. It creates a temporary scene, exports a Development build for the simulator, and marks only this export with `CourseStartPreview=true` in Info.plist. Build the generated Unity-VisionOS Xcode scheme for xrsimulator. Ordinary measurement and climbing scenes remain separate.

The fixture is the synthetic example from `Docs/ReachWorkspaceExamples/bilateral/workspace.json`. No patient records are read or written. The visible holds are fixed placeholders, not personalized reachability outputs. The test completion button does not validate hand tracking or pulling. Connecting actual K measurement completion and production holds belongs to the integration work.

For repeatable simulator flow verification, launch the app with `--course-preview-test`. The window labels the run as automatic; it invokes the same command handlers used by the buttons, progresses through selection/start/completion/reset, and does not claim manual input testing.

Editor checks: `MockCourseChecks.Run` checks generated objects and input gating. `MockCoursePlayChecks.Run` (without `-quit`) exercises real coroutine timing, selection, start, touch and reset. Unity Play-mode elapsed countdown on 2026-10-30: 2.98 seconds. VisionOS 27 simulator and Xcode Debug build succeeded; automated window flow was recorded. Device Hub mouse activation was inconclusive, so manual button interaction remains unverified.

After the countdown reaches Playing, the settings window closes by default. Select the optional debug-window toggle on the ready screen to retain a compact progress panel. `--course-preview-windowless-test` automatically selects mock data and starts the course, then leaves the running course visible without a window.

Device preview: set `MOCK_PREVIEW_SDK=device` when exporting. The same dedicated preview flag enables the workflow on a device; ordinary builds do not set it. Placeholder placement is aligned with the current head yaw and position when generated. The native preview bridge ignores commands unless the dedicated Info.plist flag is present. A signed Debug-xros build succeeded on 2026-10-30; device installation was attempted but the paired headset was unavailable. Device execution remains unverified.
