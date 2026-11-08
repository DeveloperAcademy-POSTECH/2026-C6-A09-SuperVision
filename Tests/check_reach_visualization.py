"""Compile display-only tests with real session/raw models and the existing test sensor stub."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess,tempfile
r=Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix="ReachVisual-") as folder:
 p=Path(folder);names=["ReachGeometry.swift","ReachEnvironment.swift","ReachWorkspace.swift","AssumedReachRegion.swift","ReachSession.swift","ReachVisualization.swift"]
 files=[]
 for name in names:
  f=p/name;f.write_text((r/"Native/AppUI/ReachMeasure"/name).read_text().replace("private func tick(","func tick(").replace("private var routeElapsed", "var routeElapsed"));files.append(str(f))
 stub=p/"SensorStub.swift";stub.write_text((r/"Tests/ReachFlowPreview/AutomaticCompletionChecks.swift").read_text().split("struct FlowCase")[0]);files.append(str(stub))
 files.append(str(r/"Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift"))
 exe=p/"checks"
 subprocess.run(["xcrun","swiftc", *guidance_flags(p),"-parse-as-library","-module-cache-path",str(p/"cache"),*files,str(r/"Tests/ReachVisualizationChecks.swift"),"-o",str(exe)],check=True)
 subprocess.run([str(exe)],check=True)
