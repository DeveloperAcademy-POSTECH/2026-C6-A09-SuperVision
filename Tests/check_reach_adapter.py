"""Run the real Swift transport/adapter and verify opt-in bounded diagnostic output."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix="ReachAdapter-") as folder:
    root = Path(folder)
    wrist_check = root / "wrist-reference"
    subprocess.run(["xcrun", "clang++", "-std=c++17", str(repo/"Tests/ReachWristReferenceChecks.mm"), "-o", str(wrist_check)], check=True)
    subprocess.run([str(wrist_check)], check=True)
    inputs = [repo/"Native/AppUI/ReachMeasure"/name for name in
              ["ReachGeometry.swift", "ReachEnvironment.swift", "ReachWorkspace.swift",
               "AssumedReachRegion.swift", "HandTrackingService.swift"]]
    inputs += [repo/"DYNO unity/Assets/Plugins/Native/ReachUnityTransport.swift",
               repo/"Tests/ReachUnityAdapterChecks.swift"]
    sources = []
    for original in inputs:
        copy = root/original.name
        copy.write_text(original.read_text().replace("import UnityFramework", ""))
        sources.append(str(copy))
    sources.append(str(repo/"Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift"))
    exe = root/"checks"
    subprocess.run(["xcrun", "swiftc", *guidance_flags(root), "-parse-as-library", "-module-cache-path", str(root/"cache"),
                    *sources, "-o", str(exe)], check=True)
    plain = subprocess.run([str(exe)], capture_output=True, text=True, check=True)
    assert "[ReachDevice]" not in plain.stdout
    enabled = subprocess.run([str(exe), "--reach-device-diagnostics"], capture_output=True,
                             text=True, check=True)
    trace = enabled.stdout.split("DIAGNOSTIC CHECK BEGIN")[1].split("DIAGNOSTIC CHECK END")[0]
    rows = [line for line in trace.splitlines() if "[ReachDevice][Tracking]" in line]
    assert len(rows) == 3, trace  # 200 rapid refreshes must not add per-frame logs.
    for stage in ["transport-empty", "accepted", "native-provider-not-running"]:
        assert any("stage="+stage+" " in row for row in rows), trace
    assert "lastValidSourceAge=never" in rows[0]
    assert "lastValidSourceAge=never" not in rows[-1]
    print(plain.stdout.strip())
    print("PASS: diagnostics off by default; empty/accepted/provider stages, last good source, 1Hz throttle")
