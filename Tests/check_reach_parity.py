"""Check coordinate transforms and historical route/geometry invariants."""
from pathlib import Path
import subprocess
import tempfile

from reach_guidance_native import guidance_flags

repo = Path(__file__).resolve().parents[1]
source = repo / "Native/AppUI/ReachMeasure"
with tempfile.TemporaryDirectory(prefix="ReachGeometry-") as folder:
    temp = Path(folder)
    binary = temp / "geometry"
    files = ["ReachGeometry.swift", "ReachEnvironment.swift", "ReachWorkspace.swift", "AssumedReachRegion.swift"]
    subprocess.run(["xcrun", "swiftc", *guidance_flags(temp), "-module-cache-path", str(temp / "cache"),
                    *[str(source / f) for f in files],
                    str(repo / "Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift"),
                    str(repo / "Tests/ReachMeasureReference/GeometryChecks.swift"), "-o", str(binary)], check=True)
    subprocess.run([str(binary)], check=True)
