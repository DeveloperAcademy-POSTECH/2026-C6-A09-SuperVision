"""Run production gesture/provider math. Rendering and headset behavior require Unity/device checks."""
from pathlib import Path
import os, subprocess, tempfile
repo=Path(__file__).resolve().parents[1]
unity=Path(os.environ.get("UNITY_EDITOR_APP", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app"))
scripting=unity/"Contents/Resources/Scripting"
mono=scripting/"MonoBleedingEdge/bin"
managed=scripting/"Managed/UnityEngine"
lib=scripting/"MonoBleedingEdge/lib/mono"
src=repo/"DYNO unity/Assets/Scripts/ExperimentalClimb"
with tempfile.TemporaryDirectory(prefix="shoulder-jump-") as folder:
    p=Path(folder)
    # Only the unused ordinary-course type check is stubbed. Grip/motion/jump rules are production.
    stub=p/"CourseStub.cs"
    stub.write_text("namespace SuperVision.ExperimentalClimb { public abstract class ExperimentalClimbRun : IClimbContacts { public float ContactPaddingFor(int hold) => new ClimbPrototypeSettings().contactPadding; public float GripSlackFor(int hold) => new ClimbPrototypeSettings().maximumGripSlack; public abstract int Count { get; } public abstract float Height(int i); public abstract float Distance(int i,UnityEngine.Vector3 p); public abstract bool AcceptsHand(int i,int h); } }")
    legacy=p/"JumpInputChecks.cs"
    legacy.write_text((repo/"DYNO unity/Assets/Editor/CourseStart/JumpInputChecks.cs").read_text().replace("using UnityEditor;", "").replace("Debug.Log(","Console.WriteLine("))
    shared=[str(src/n) for n in ["ClimbContracts.cs","SummitTopOut.cs","ChargedJumpPull.cs","PrototypeGripProvider.cs"]]
    compiler=[str(scripting/"NetCoreRuntime/dotnet"),str(scripting/"DotNetSdkRoslyn/csc.dll"),"-nologo","-noconfig","-nostdlib","-langversion:latest","-define:UNITY_EDITOR"]
    compiler += ["-r:"+str(lib/"4.5"/name) for name in ["mscorlib.dll","System.dll","System.Core.dll"]]
    compiler += ["-r:"+str(lib/"unityjit-macos/Facades/netstandard.dll"),"-r:"+str(managed/"UnityEngine.CoreModule.dll")]
    for name,harness,extras in [("shoulder",repo/"Tests/ShoulderJumpChecks.cs",[str(legacy)]),("chest",repo/"Tests/SummitChestChecks.cs",[])]:
        binary=p/(name+".exe")
        subprocess.run([*compiler,"-out:"+str(binary),*shared,str(stub),str(harness),*extras],check=True)
        subprocess.run([str(mono/"mono"),str(binary)],env={**os.environ,"MONO_PATH":str(managed)},check=True)
