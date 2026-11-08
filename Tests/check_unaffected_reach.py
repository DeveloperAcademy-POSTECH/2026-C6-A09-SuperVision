"""Exercise production recognition, kinematic inference and storage with synthetic poses.

The existing sensor stub is reused. No live headset/provider or clinical accuracy claim.
"""
from pathlib import Path
from reach_guidance_native import guidance_flags
import argparse, subprocess, tempfile
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output',type=Path,help='Optional actual Swift-produced fixtures for the Unity reader')
a=parser.parse_args();repo=Path(__file__).resolve().parents[1];src=repo/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='ReachUnaffected-') as directory:
 root=Path(directory)
 (root/'ReachSession.swift').write_text((src/'ReachSession.swift').read_text().replace('private func tick(','func tick('))
 (root/'SensorStub.swift').write_text((repo/'Tests/ReachDataFlowChecks.swift').read_text().split('@main struct')[0])
 sources=[src/name for name in ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift']]
 sources+=sorted((repo/'Native/SwiftCore/ReachAmplification').glob('*.swift'))
 binary=root/'checks'
 subprocess.run(['xcrun','swiftc', *guidance_flags(root),'-whole-module-optimization','-module-cache-path',str(root/'cache'),*map(str,sources),str(root/'ReachSession.swift'),str(root/'SensorStub.swift'),str(repo/'Tests/UnaffectedReachChecks.swift'),'-o',str(binary)],check=True)
 subprocess.run([str(binary),str(root/'data'),*([str(a.output.resolve())] if a.output else [])],check=True)
