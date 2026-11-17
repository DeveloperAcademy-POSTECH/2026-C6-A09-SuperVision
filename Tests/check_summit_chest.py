"""Exercise the real motor/provider with Unity's managed Vector3/Mathf, no Editor or device.

This verifies input rules, not rendered contacts, native linkage or real hand tracking.
"""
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
    stub = Path(folder) / "HostTypes.cs"
    stub.write_text("""namespace SuperVision.ExperimentalClimb {
        public abstract class ExperimentalClimbRun : IClimbContacts { public float ContactPaddingFor(int hold) => new ClimbPrototypeSettings().contactPadding; public float GripSlackFor(int hold) => new ClimbPrototypeSettings().maximumGripSlack;
            public abstract int Count { get; }
            public abstract float Height(int hold);
            public abstract float Distance(int hold, UnityEngine.Vector3 point);
            public bool AcceptsHand(int hold, int hand) => true;
        }
    }""")
    subprocess.run([
        str(mono / "mcs"), "-langversion:latest", "-define:UNITY_EDITOR",
        "-r:"+str(scripting / "MonoBleedingEdge/lib/mono/unityjit-macos/Facades/netstandard.dll"),
        "-r:"+str(managed / "UnityEngine.CoreModule.dll"), "-out:"+str(binary),
        str(stub), str(repo / "Tests/SummitChestChecks.cs"),
        *[str(sources / name) for name in ["ClimbContracts.cs", "SummitTopOut.cs", "ChargedJumpPull.cs", "PrototypeGripProvider.cs"]],
    ], check=True)
    subprocess.run([str(mono / "mono"), str(binary)], env={**os.environ,"MONO_PATH":str(managed)}, check=True)
