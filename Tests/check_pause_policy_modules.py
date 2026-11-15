"""Typecheck the native recovery policy without UnityFramework on all target SDKs."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
policy = repo / "Native/AppUI/DevelopmentSessionPolicy.swift"
with tempfile.TemporaryDirectory(prefix="dyno-pause-modules-", dir="/private/tmp") as folder:
    for sdk_name, target in [("macosx", None), ("xros", "arm64-apple-xros26.0"),
                             ("xrsimulator", "arm64-apple-xros26.0-simulator")]:
        out = Path(folder) / sdk_name
        out.mkdir()
        sdk = subprocess.check_output(["xcrun", "--sdk", sdk_name, "--show-sdk-path"], text=True).strip()
        base = ["xcrun", "swiftc", "-sdk", sdk, "-module-cache-path", str(out / "cache")]
        if target:
            base += ["-target", target]
        # The retired timer was the only dependency on SwiftCore's pause policy.
        # Recovery must now compile independently, including when Unity is unavailable.
        subprocess.run(base + ["-typecheck", "-parse-as-library", str(policy)], check=True)
        print("PAUSE_POLICY_MODULES_PASS", sdk_name, "standalone recovery policy")
