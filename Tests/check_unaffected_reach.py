"""Validate stored synthetic v2/v3 reach files without running old measurement code."""
import argparse
import gzip
from pathlib import Path
import subprocess
import tempfile

from reach_guidance_native import guidance_flags

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--output", type=Path, help="Optional unpacked JSON for the Unity reader checks")
args = parser.parse_args()
repo = Path(__file__).resolve().parents[1]
source = repo / "Native/AppUI/ReachMeasure"
tests = repo / "Tests"

with tempfile.TemporaryDirectory(prefix="ReachLegacy-") as directory:
    root = Path(directory)
    fixtures = args.output.resolve() if args.output else root / "fixtures"
    for archive in (tests / "Fixtures/LegacyReachWorkspace").glob("*.json.gz"):
        name, file = archive.name.removesuffix(".gz").rsplit("-", 1)
        folder = fixtures / name
        folder.mkdir(parents=True, exist_ok=True)
        (folder / file).write_bytes(gzip.decompress(archive.read_bytes()))
    names = ["ReachGeometry.swift", "ReachEnvironment.swift", "ReachWorkspace.swift",
             "AssumedReachRegion.swift", "ReachWorkspaceStore.swift",
             "ReachMeasurementCoordinator.swift", "ReachSession.swift"]
    stub = root / "SensorStub.swift"
    stub.write_text((tests / "ReachDataFlowChecks.swift").read_text().split("@main struct")[0])
    binary = root / "checks"
    subprocess.run(["xcrun", "swiftc", *guidance_flags(root), "-whole-module-optimization",
                    "-module-cache-path", str(root / "cache"), *[str(source / name) for name in names],
                    str(repo / "Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift"),
                    str(stub), str(tests / "UnaffectedReachChecks.swift"), "-o", str(binary)], check=True)
    subprocess.run([str(binary), str(root / "store"), str(fixtures)], check=True)
