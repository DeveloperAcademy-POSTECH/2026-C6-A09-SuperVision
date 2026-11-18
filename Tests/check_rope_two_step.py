"""Run the production rope motor with Unity managed math; no Editor/device rendering."""
from pathlib import Path
import os
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
unity = Path(os.environ.get("UNITY_EDITOR_APP", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app"))
scripting = unity / "Contents/Resources/Scripting"
mono = scripting / "MonoBleedingEdge/bin"
managed = scripting / "Managed/UnityEngine"
sources = repo / "DYNO unity/Assets/Scripts/ExperimentalClimb"
with tempfile.TemporaryDirectory(prefix="dyno-climb-motion-") as folder:
    binary = Path(folder) / "checks.exe"
    subprocess.run([
        str(mono / "mcs"), "-langversion:latest", "-define:UNITY_EDITOR",
        "-r:"+str(scripting / "MonoBleedingEdge/lib/mono/unityjit-macos/Facades/netstandard.dll"),
        "-r:"+str(managed / "UnityEngine.CoreModule.dll"), "-out:"+str(binary),
        str(repo / "Tests/RopeTwoStepChecks.cs"),
        *[str(sources / name) for name in ["ClimbContracts.cs", "RopeClimbMotor.cs"]],
    ], check=True)
    subprocess.run([str(mono / "mono"), str(binary)], env={**os.environ,"MONO_PATH":str(managed)}, check=True)
