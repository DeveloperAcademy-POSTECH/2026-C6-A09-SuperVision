#!/usr/bin/env python3
"""Compile the actual product result UI with isolated Unity-service stubs."""
import pathlib
import plistlib
import shutil
import subprocess
import tempfile

repo = pathlib.Path(__file__).resolve().parents[2]
out = pathlib.Path(tempfile.mkdtemp(prefix="dyno-results-", dir="/private/tmp"))
app = out / "GameResultsPreview.app"
app.mkdir()
shutil.copyfile(repo / "Docs/ReachWorkspaceExamples/bilateral/workspace.json", app / "measurement.json")
files = [repo / "Tests/GameResultsPreview/App.swift", repo / "Native/SwiftCore/DevelopmentTitleMailbox.swift"]
for name in ["DYNOAppCapabilities.swift", "GameplayViews.swift", "DevelopmentTitleReturn.swift", "GameResultSummary.swift", "GameResultsView.swift", "GameMovementPlotGeometry.swift"]:
    source = repo / "Native/AppUI" / name
    dest = out / name
    dest.write_text(source.read_text().replace("import UnityFramework\n", ""))
    files.append(dest)
with (app / "Info.plist").open("wb") as f:
    plistlib.dump(dict(CFBundleIdentifier="com.supervision.GameResultsPreviewQA", CFBundleExecutable="GameResultsPreview",
        CFBundleName="DYNO Results QA", CFBundleVersion="1", CFBundleShortVersionString="1.0",
        CFBundlePackageType="APPL", MinimumOSVersion="26.0", UIDeviceFamily=[7],
        UIApplicationSceneManifest=dict(UIApplicationSupportsMultipleScenes=True)), f)
sdk = subprocess.check_output(["xcrun", "--sdk", "xrsimulator", "--show-sdk-path"], text=True).strip()
subprocess.run(["xcrun", "--sdk", "xrsimulator", "swiftc", "-sdk", sdk,
    "-target", "arm64-apple-xros26.0-simulator", "-module-cache-path", str(out / "cache"),
    "-parse-as-library", *map(str, files), "-o", str(app / "GameResultsPreview")], check=True)
subprocess.run(["xcrun", "xcstringstool", "compile", str(repo / "Native/Assets/Interface.xcstrings"),
                "--output-directory", str(app)], check=True)
subprocess.run(["codesign", "--force", "--sign", "-", str(app)], check=True)
print(app)
