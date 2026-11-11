#!/usr/bin/env python3
"""Compile the actual native mist C bridge with isolated CLI preferences, in both configs."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
source = (repo / "DYNO unity/Assets/Plugins/Native/DevelopmentLauncherPlugin.swift").read_text()
# These two exported functions only depend on Foundation; compile their product bodies unchanged.
bridge = source[source.index('@_cdecl("RC_DevelopmentSkyMistSetting")'):]
with tempfile.TemporaryDirectory(prefix="dyno-sky-mist-", dir="/private/tmp") as folder:
    root = Path(folder)
    (root / "Bridge.swift").write_text("import Foundation\n" + bridge)
    (root / "main.swift").write_text((repo / "Tests/SkyMistTuningChecks.swift").read_text())
    for debug in (True, False):
        exe = root / ("debug" if debug else "release")
        flags = ["-D", "DYNO_DEVELOPMENT_LAUNCHER"] if debug else []
        subprocess.run(["xcrun", "swiftc", "-module-cache-path", str(root / "cache"), *flags,
                        str(root / "Bridge.swift"), str(root / "main.swift"), "-o", str(exe)], check=True)
        subprocess.run([str(exe)], check=True)
