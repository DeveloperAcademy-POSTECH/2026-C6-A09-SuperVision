"""Read-only spatial snapshots, real-hand milestones and placement regression."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess,tempfile,argparse
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
r=Path(__file__).resolve().parents[1];src=r/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='ReachSpatial-') as folder:
 t=Path(folder);(t/'ReachSession.swift').write_text((src/'ReachSession.swift').read_text().replace('private func tick(','func tick('))
 (t/'Stub.swift').write_text((r/'Tests/ReachFlowPreview/AutomaticCompletionChecks.swift').read_text().split('struct FlowCase')[0])
 names=['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachVisualization.swift']
 subprocess.run(['xcrun','swiftc', *guidance_flags(t),'-whole-module-optimization','-module-cache-path',str(t/'cache'),*[str(src/n) for n in names],str(r/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift'),str(t/'ReachSession.swift'),str(t/'Stub.swift'),str(r/'Tests/ReachSpatialProgressChecks.swift'),'-o',str(t/'check')],check=True)
 subprocess.run([str(t/'check'),str(a.output.resolve())],check=True)
