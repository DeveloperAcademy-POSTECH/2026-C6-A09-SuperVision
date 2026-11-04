"""Run the real exporter with fake Editor APIs and real temporary files.

Checks ownership on rejection/failure/success, not Unity/Xcode build correctness.
Set UNITY_EDITOR_APP if Unity is installed outside the default Hub location.
"""
from pathlib import Path
import os
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
unity = Path(os.environ.get(
    "UNITY_EDITOR_APP", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app"))
mono = unity / "Contents/Resources/Scripting/MonoBleedingEdge/bin"
with tempfile.TemporaryDirectory(prefix="dyno-export-cleanup-") as folder:
    binary = Path(folder) / "checks.exe"
    subprocess.run([
        str(mono / "mcs"), "-define:UNITY_EDITOR_OSX", "-out:" + str(binary),
        str(repo / "Tests/LauncherCleanupChecks.cs"),
        str(repo / "DYNO unity/Assets/Scripts/CourseStart/ForestEnvironmentScene.cs"),
        str(repo / "DYNO unity/Assets/Editor/CourseStart/DevelopmentLauncherExport.cs"),
    ], check=True)
    subprocess.run([str(mono / "mono"), str(binary), folder], check=True)
