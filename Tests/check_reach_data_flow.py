"""Exercise real session/coordinator/store with synthetic tracking and injected disk faults.

macOS + Xcode are required. All generated files live in a temporary directory.
"""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile
import argparse

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output', type=Path, help='Optional synthetic JSON fixtures for Unity reader verification')
args = parser.parse_args()
repo = Path(__file__).resolve().parents[1]
source = repo / 'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='ReachDataFlow-') as folder:
    temp = Path(folder)
    (temp / 'ReachSession.swift').write_text(
        (source / 'ReachSession.swift').read_text().replace('private func tick(', 'func tick('))
    names = ['ReachGeometry.swift', 'ReachEnvironment.swift', 'ReachWorkspace.swift',
             'AssumedReachRegion.swift', 'ReachWorkspaceStore.swift', 'ReachMeasurementCoordinator.swift']
    binary = temp / 'checks'
    subprocess.run(['xcrun', 'swiftc', *guidance_flags(temp), '-module-cache-path', str(temp / 'module-cache'),
                    *[str(source / name) for name in names], str(repo / 'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift'),
                    str(temp / 'ReachSession.swift'),
                    str(repo / 'Tests/ReachDataFlowChecks.swift'), '-o', str(binary)], check=True)
    subprocess.run([str(binary), str(temp), *([str(args.output.resolve())] if args.output else [])], check=True)
