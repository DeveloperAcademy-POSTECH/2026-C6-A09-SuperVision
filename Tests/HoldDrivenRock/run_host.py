"""Run terrain source geometry checks without starting Unity.

Requires a local Unity installation; no package download. Mesh is an array container
and seeded pose rotations use identity because LookRotation requires the engine.
Facet normals and all terrain arithmetic are unchanged. Use the Editor entry point
HoldDrivenRockChecks.Run for actual Mesh/Quaternion/JsonUtility verification.
"""
from pathlib import Path
import os
import subprocess

root = Path(__file__).resolve().parents[2]
editor = Path(os.environ.get("UNITY_EDITOR_CONTENTS", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents"))
scripting = editor / "Resources/Scripting"
mono = scripting / "MonoBleedingEdge"
managed = scripting / "Managed/UnityEngine"
scratch = root / ".local-work/terrain-host"
scratch.mkdir(parents=True, exist_ok=True)
source = root / "DYNO unity/Assets/Scripts/ExperimentalClimb"
for name in ["NaturalCliffMesh.cs", "HoldDrivenRockRegions.cs", "SeededClimbLayout.cs", "CliffStyle.cs"]:
    code = (source / name).read_text()
    if name == "NaturalCliffMesh.cs":
        code = code.replace("using UnityEngine.Rendering;", "using UnityEngine.Rendering;\nusing Mesh = TerrainHostMesh;")
    if name == "SeededClimbLayout.cs":
        code = code.replace("Quaternion.LookRotation(Inward,Vector3.up)", "Quaternion.identity")
    (scratch / name).write_text(code)
contract = (source / "PersonalizedCourse.cs").read_text()
start = contract.index("    public interface IClimbLayout")
end = contract.index("    [Serializable]", start)
(scratch / "LayoutContract.cs").write_text("using UnityEngine;using System.Collections.Generic;namespace SuperVision.ExperimentalClimb {\n" + contract[start:end] + "\n}")
checks = (root / "DYNO unity/Assets/Editor/CourseStart/HoldDrivenRockChecks.cs").read_text()
checks = checks.replace("Application.dataPath", '"' + str(root / "DYNO unity/Assets") + '"')
checks = checks.replace("UnityEngine.Object.DestroyImmediate(result.Mesh);", "")
checks = checks.replace("JsonUtility.ToJson", "HostJson.Serialize").replace("JsonUtility.FromJson", "Newtonsoft.Json.JsonConvert.DeserializeObject")
checks = checks.replace("UnityEngine.Debug.LogException", "Console.WriteLine").replace("UnityEngine.Debug.Log", "Console.WriteLine")
checks = checks.replace("EditorApplication.Exit", "Environment.Exit")
(scratch / "Checks.cs").write_text(checks)
(scratch / "Host.cs").write_text((Path(__file__).parent / "TerrainHost.cs.txt").read_text())
refs = [mono / "lib/mono/4.5/Facades/netstandard.dll", managed / "UnityEngine.CoreModule.dll", scripting / "Managed/Newtonsoft.Json.dll"]
exe = scratch / "checks.exe"
sources = [scratch / name for name in ["NaturalCliffMesh.cs", "HoldDrivenRockRegions.cs", "SeededClimbLayout.cs", "CliffStyle.cs", "LayoutContract.cs", "Checks.cs", "Host.cs"]]
subprocess.run([str(mono / "bin/mono"), str(mono / "lib/mono/msbuild/Current/bin/Roslyn/csc.exe"), "-nologo", "-langversion:latest", "-define:UNITY_EDITOR", "-out:" + str(exe), *["-r:" + str(p) for p in refs], *map(str, sources)], check=True, cwd=root)
env = {**os.environ, "MONO_PATH": str(managed) + ":" + str(scripting / "Managed")}
env.setdefault("DYNO_TERRAIN_FIXTURES", str(root / "Tests/Fixtures/HoldDrivenRock"))
subprocess.run([str(mono / "bin/mono"), str(exe)], check=True, env=env, cwd=root)
