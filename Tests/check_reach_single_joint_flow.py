"""Production session/store regression for real single-joint and display-only estimated tracking."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
source = repo / 'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='ReachSingleJointFlow-') as folder:
    root = Path(folder)
    (root/'ReachSession.swift').write_text((source/'ReachSession.swift').read_text().replace('private func tick(', 'func tick('))
    (root/'Stub.swift').write_text((repo/'Tests/ReachDataFlowChecks.swift').read_text().split('@main struct')[0])
    names = ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift','ReachVisualization.swift']
    executable = root/'checks'
    subprocess.run(['xcrun','swiftc', *guidance_flags(root),'-whole-module-optimization','-module-cache-path',str(root/'cache'),*[str(source/name) for name in names],str(repo/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift'),str(root/'ReachSession.swift'),str(root/'Stub.swift'),str(repo/'Tests/ReachSingleJointFlowChecks.swift'),'-o',str(executable)],check=True)
    subprocess.run([str(executable),str(root/'data')],check=True)
