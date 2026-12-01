"""Test actual-hand progress and non-recording Figma check feedback."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess,tempfile,argparse
parser=argparse.ArgumentParser(description=__doc__);parser.add_argument("--output",type=Path);args=parser.parse_args()
r=Path(__file__).resolve().parents[1];src=r/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='ReachBall-') as folder:
 p=Path(folder)
 (p/'ReachSession.swift').write_text((src/'ReachSession.swift').read_text().replace('private func tick(','func tick('))
 (p/'Stub.swift').write_text((r/'Tests/ReachDataFlowChecks.swift').read_text().split('@main struct')[0])
 names=['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift','ReachVisualization.swift','ROMCalibration.swift','ReachROMResult.swift','ReachPalmPathResult.swift']
 amplification=sorted((r/'Native/SwiftCore/ReachAmplification').glob('*.swift'))
 subprocess.run(['xcrun','swiftc', *guidance_flags(p),'-whole-module-optimization','-module-cache-path',str(p/'cache'),*[str(src/n) for n in names],*map(str,amplification),str(p/'ReachSession.swift'),str(p/'Stub.swift'),str(r/'Tests/ReachCheckFlowChecks.swift'),'-o',str(p/'checks')],check=True)
 subprocess.run([str(p/'checks'),str(p/'data'),*([str(args.output.resolve())] if args.output else [])],check=True)
