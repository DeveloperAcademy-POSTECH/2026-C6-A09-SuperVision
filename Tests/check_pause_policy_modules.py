"""Check the actual AppUI policy against a separately compiled SwiftCore module."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
core = repo / "Native/SwiftCore/DevelopmentTitleMailbox.swift"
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
        subprocess.run(base + ["-parse-as-library", "-emit-module", "-module-name", "UnityFramework",
            str(core), "-emit-module-path", str(out / "UnityFramework.swiftmodule")], check=True)
        # Preserve the real target boundary: do not add SwiftCore as an AppUI source.
        subprocess.run(base + ["-typecheck", "-parse-as-library", "-I", str(out), str(policy)], check=True)
        # Prove this test catches the original missing-import failure.
        broken = out / "MissingImport.swift"
        broken.write_text(policy.read_text().replace("import UnityFramework", ""))
        result = subprocess.run(base + ["-typecheck", "-parse-as-library", "-I", str(out), str(broken)],
            capture_output=True, text=True)
        assert result.returncode != 0 and "cannot find 'DevelopmentPausePolicy' in scope" in result.stderr, result.stderr
        print("PAUSE_POLICY_MODULES_PASS", sdk_name, "separate framework/app compilation; missing import reproduced")
