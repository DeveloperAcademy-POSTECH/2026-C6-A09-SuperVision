"""Verify actual Unity Mesh data in a tiny isolated project, under the shared build lock."""
from pathlib import Path
import json
import os
import shutil
import subprocess
import uuid

root = Path(__file__).resolve().parents[2]
editor = Path(os.environ.get("UNITY_EDITOR_CONTENTS", "/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents"))
shared = Path(os.environ.get("DYNO_COORDINATION_DIR", str(root.parent / "output/dyno-integration-20261105")))
shared.mkdir(parents=True, exist_ok=True)
lock = shared / "build.lock"
token = uuid.uuid4().hex
try:
    lock.mkdir()
except FileExistsError:
    print("BUILD_LOCK_BUSY: another conversation owns Unity/Xcode execution")
    raise SystemExit(75)
(lock / "owner.json").write_text(json.dumps({"owner": "terrain", "token": token, "purpose": "isolated Unity geometry verification", "path": str(root)}, indent=2))
try:
    project = root / ".local-work/terrain-geometry-project"
    for folder in ["Assets/Editor", "ProjectSettings", "Packages"]:
        (project / folder).mkdir(parents=True, exist_ok=True)
    source = root / "DYNO unity/Assets/Scripts/ExperimentalClimb"
    for name in ["NaturalCliffMesh.cs", "HoldDrivenRockRegions.cs", "SeededClimbLayout.cs", "CliffStyle.cs"]:
        shutil.copyfile(source / name, project / "Assets" / name)
    contract = (source / "PersonalizedCourse.cs").read_text()
    start = contract.index("    public interface IClimbLayout")
    end = contract.index("    [Serializable]", start)
    (project / "Assets/ClimbLayoutContract.cs").write_text("using UnityEngine;using System.Collections.Generic;namespace SuperVision.ExperimentalClimb {\n" + contract[start:end] + "\n}")
    checks = (root / "DYNO unity/Assets/Editor/CourseStart/HoldDrivenRockChecks.cs").read_text()
    checks = checks.replace('Path.Combine(Application.dataPath,"../../.local-work/terrain-107")', '"' + str(root / ".local-work/terrain-unity-107") + '"')
    (project / "Assets/Editor/HoldDrivenRockChecks.cs").write_text(checks)
    shutil.copyfile(root / "DYNO unity/ProjectSettings/ProjectVersion.txt", project / "ProjectSettings/ProjectVersion.txt")
    (project / "Packages/manifest.json").write_text('{"dependencies":{}}\n')
    env = {**os.environ}
    env.setdefault("DYNO_TERRAIN_FIXTURES", str(root / "Tests/Fixtures/HoldDrivenRock"))
    result = subprocess.run([str(editor / "MacOS/Unity"), "-batchmode", "-nographics", "-projectPath", str(project), "-executeMethod", "HoldDrivenRockChecks.Run", "-logFile", str(root / ".local-work/terrain-unity.log")], env=env)
    print("UNITY_GEOMETRY_EXIT", result.returncode)
    raise SystemExit(result.returncode)
finally:
    owner_file = lock / "owner.json"
    if owner_file.exists() and json.loads(owner_file.read_text()).get("token") == token:
        owner_file.unlink()
        lock.rmdir()
