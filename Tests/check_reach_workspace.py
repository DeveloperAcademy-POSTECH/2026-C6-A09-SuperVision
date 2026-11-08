"""Compile real Swift models/session/coordinator; inject only the sensor service and tick input."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile
repo = Path(__file__).resolve().parents[1]
source = repo / 'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='C6-Workspace-') as folder:
    temp = Path(folder)
    (temp/'ReachSession.swift').write_text((source/'ReachSession.swift').read_text().replace('private func tick(', 'func tick('))
    binary = temp/'checks'
    sources = [source/name for name in ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift']] + [repo/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift']
    subprocess.run(['xcrun','swiftc', *guidance_flags(temp),'-module-cache-path',str(temp/'module-cache'),*map(str,sources),str(temp/'ReachSession.swift'),str(repo/'Tests/WorkspaceChecks.swift'),'-o',str(binary)],check=True)
    subprocess.run([str(binary),str(temp),str(repo/'Docs/ReachWorkspaceExamples')],check=True)
