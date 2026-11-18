"""Exercise real game capture, real sensor adapter, and result geometry without Unity runtime."""
from pathlib import Path
import subprocess
import tempfile
from reach_guidance_native import guidance_flags

repo = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix="game-movement-", dir="/private/tmp") as folder:
    root = Path(folder)
    base = [repo / "Native/AppUI" / name for name in ["GameResultSummary.swift", "GameMovementRecord.swift"]]
    def run(name, sources, flags=()):
        exe = root / name
        subprocess.run(["xcrun", "swiftc", "-module-cache-path", str(root / "cache"),
                        "-parse-as-library", *flags, *map(str, sources), "-o", str(exe)], check=True)
        subprocess.run([str(exe)], check=True)
    run("movement", base + [repo / "Tests/GameResultsPreview/MovementChecks.swift"])
    run("summary", [base[0], repo / "Tests/GameResultsPreview/SummaryChecks.swift"])
    run("plot", [base[0], repo / "Native/AppUI/GameMovementPlotGeometry.swift", repo / "Tests/GameResultsPreview/PlotGeometryChecks.swift"])
    run("spatial-mesh", [repo / "Native/AppUI/GameMovementPlotMesh.swift", repo / "Tests/GameResultsPreview/SpatialMeshChecks.swift"])
    paths = [repo / "Native/AppUI/ReachMeasure" / name for name in
             ["ReachGeometry.swift", "ReachEnvironment.swift", "ReachWorkspace.swift", "AssumedReachRegion.swift", "HandTrackingService.swift"]]
    paths += [repo / "DYNO unity/Assets/Plugins/Native/ReachUnityTransport.swift", repo / "Native/AppUI/GameMovementCapture.swift"]
    copies = []
    for path in paths:
        text = path.read_text().replace("import UnityFramework", "")
        if path.name == "GameMovementCapture.swift":
            text = text.replace("private func tick()", "func tick()")  # Expose polling only in the QA copy.
        copy = root / path.name
        copy.write_text(text)
        copies.append(copy)
    controller = (repo / "DYNO unity/Assets/Scripts/CourseStart/DevelopmentCourseController.cs").read_text()
    bridge = (repo / "DYNO unity/Assets/Plugins/Native/DevelopmentLauncherPlugin.swift").read_text()
    publisher = root / "MovementHandPublisher.swift"
    start = bridge.index('@_cdecl("RC_DevelopmentPublishMovementHand")')
    end = bridge.index('@_cdecl("RC_DevelopmentPublishSessionV2")', start)
    publisher.write_text("import Foundation\n" + bridge[start:end])
    run("capture", base + copies + [publisher, repo / "Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift",
        repo / "Tests/GameResultsPreview/CaptureChecks.swift"], guidance_flags(root))
    assert 'extern void RC_DevelopmentPublishMovementHand(int hand)' in controller
    assert '@_cdecl("RC_DevelopmentPublishMovementHand")' in bridge
    assert 'RC_DevelopmentPublishMovementHand(MovementRecordingHand)' in controller
    assert 'route.ReachPlan.Hand' in controller
    print("PASS: additive recording-hand ABI; measured/profile hand selection wired to session publication")
