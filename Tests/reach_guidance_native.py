"""Link the same Unity guidance plug-in into the standalone Swift harnesses."""
from pathlib import Path
import shutil
import subprocess


def guidance_flags(build, repo=None, *, sdk="macosx", target=None, revision=None):
    repo = repo or Path(__file__).resolve().parents[1]
    include = build / "guidance-native"
    include.mkdir(exist_ok=True)
    plugin = Path("DYNO unity/Assets/Plugins/Native")
    for source in [plugin / "ReachGuidanceFlow.h", plugin / "ReachGuidanceFlow.mm",
                   Path("Native/Interop/ReachGuidance/module.modulemap")]:
        destination = include / source.name
        if revision:
            destination.write_bytes(subprocess.check_output(["git", "show", f"{revision}:{source}"], cwd=repo))
        else:
            shutil.copyfile(repo / source, destination)
    obj = include / "flow.o"
    subprocess.run(["xcrun", "--sdk", sdk, "clang++", "-std=c++17",
                    *(["-target", target] if target else []), "-c", str(include / "ReachGuidanceFlow.mm"),
                    "-o", str(obj)], check=True)
    return ["-I", str(include), str(obj), "-lc++"]
