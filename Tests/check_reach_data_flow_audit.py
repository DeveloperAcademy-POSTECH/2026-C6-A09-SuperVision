"""Interrupt the production writer while committing a final v4 workspace."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import tempfile

from reach_guidance_native import guidance_flags

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--output", type=Path, required=True)
parser.add_argument("--strict", action="store_true", help="Fail the audit if any case regresses")
args = parser.parse_args()
repo = Path(__file__).resolve().parents[1]
tests = repo / "Tests"
source = repo / "Native/AppUI/ReachMeasure"
output = args.output.resolve()
output.mkdir(parents=True, exist_ok=False)
fixtures = output / "fixtures"
subprocess.run(["python3", str(tests / "check_reach_data_flow.py"), "--output", str(fixtures)], check=True)
checkpoint = fixtures / "checkpoint/raw.json"
final = fixtures / "final/raw.json"
attempt_id = json.loads(final.read_text())["attemptID"]

# Executed only on a temporary compiler copy. Force process loss on each side of the commit.
hooks = {
    'try rawData.write(to: staging.appendingPathComponent("raw.json"), options: .atomic)': "after-raw",
    'try resultData.write(to: staging.appendingPathComponent("workspace.json"), options: .atomic)': "after-workspace",
    'try ReachWorkspaceIO.encoder().encode(metadata).write(to: staging.appendingPathComponent("state.json"), options: .atomic)': "after-state",
    'try FileManager.default.moveItem(at: staging, to: revision)': "after-move",
    'try ReachWorkspaceIO.encoder().encode(pointer).write(to: folder.appendingPathComponent("current.json"), options: .atomic)': "after-pointer",
}
results = []
with tempfile.TemporaryDirectory(prefix="ReachAudit-v4-") as scratch:
    temp = Path(scratch)
    code = (source / "ReachWorkspaceStore.swift").read_text()
    for statement, label in hooks.items():
        assert code.count(statement) == 1, statement
        code = code.replace(statement, statement + f'\n        auditCrashObserver("{label}")')
    code = 'import Darwin\n' + code + '''
private func auditCrashObserver(_ point: String) {
    if ProcessInfo.processInfo.environment["REACH_AUDIT_CRASH"] == point { _exit(77) }
}
'''
    store = temp / "ReachWorkspaceStore.swift"
    store.write_text(code)
    binary = temp / "audit"
    files = ["ReachGeometry.swift", "ReachEnvironment.swift", "ReachWorkspace.swift", "AssumedReachRegion.swift"]
    subprocess.run(["xcrun", "swiftc", *guidance_flags(temp), "-O", "-module-cache-path", str(temp / "cache"),
                    *[str(source / file) for file in files], str(store),
                    str(repo / "Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift"),
                    str(tests / "ReachDataFlowAuditChecks.swift"), "-o", str(binary)], check=True)

    for label in hooks.values():
        folder = output / label
        subprocess.run([str(binary), str(folder), "write", str(checkpoint)], check=True)
        crashed = subprocess.run([str(binary), str(folder), "write", str(final)],
                                 env={**os.environ, "REACH_AUDIT_CRASH": label})
        recovered = subprocess.run([str(binary), str(folder), "read", attempt_id], capture_output=True, text=True)
        expected = "SNAPSHOT final 2 true" if label == "after-pointer" else "SNAPSHOT checkpoint 1 true"
        passed = crashed.returncode == 77 and recovered.returncode == 0 and recovered.stdout.strip() == expected
        results.append({"case": label, "passed": passed, "read": recovered.stdout.strip(), "expected": expected})

    for damage in ["pointer-corrupt", "pointer-missing", "latest-raw-corrupt", "both-revisions-corrupt"]:
        folder = output / damage
        for raw in [checkpoint, final]:
            subprocess.run([str(binary), str(folder), "write", str(raw)], check=True)
        attempt = folder / attempt_id
        pointer_file = attempt / "current.json"
        pointer = json.loads(pointer_file.read_text())
        if damage == "pointer-corrupt":
            pointer_file.write_text("broken")
        elif damage == "pointer-missing":
            pointer_file.unlink()
        else:
            (attempt / pointer["revision"] / "raw.json").write_text("{}")
            if damage == "both-revisions-corrupt":
                (attempt / pointer["previousRevision"] / "raw.json").write_text("{}")
        recovered = subprocess.run([str(binary), str(folder), "read", attempt_id], capture_output=True, text=True)
        read = recovered.stdout.strip()
        if damage == "both-revisions-corrupt":
            passed = recovered.returncode == 2 and read.startswith("LOAD_ERROR")
        elif damage in ["pointer-corrupt", "pointer-missing"]:
            passed = recovered.returncode == 0 and read == "SNAPSHOT final 2 false"
        else:
            passed = recovered.returncode == 0 and read == "SNAPSHOT checkpoint 1 true"
        results.append({"case": damage, "passed": passed, "read": read})

(output / "crash-cases.json").write_text(json.dumps(results, indent=2) + "\n")
for result in results:
    print("PASS" if result["passed"] else "FAIL", result["case"], result["read"])
if args.strict and not all(result["passed"] for result in results):
    raise SystemExit(1)
