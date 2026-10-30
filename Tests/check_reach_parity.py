"""Run the original state/geometry regressions against the Swift sources shipped by Unity."""
from pathlib import Path
import subprocess
import tempfile
import os

repo = Path(__file__).resolve().parents[1]
source = repo / 'Native/AppUI/ReachMeasure'
original = Path(os.environ.get('REACHMEASURE_ORIGINAL', '/Users/ds/Desktop/애플_아카데미/Challenge6/폴더 정리/가동범위 측정/ReachMeasure/ReachMeasure'))
unchanged = ['ReachEnvironment.swift',
             'ReachRegionView.swift', 'ReachTheme.swift',
             'MovementSketch.swift', 'TrackingGapSummary.swift']
for name in unchanged:
    assert (source/name).read_bytes() == (original/name).read_bytes(), name
with tempfile.TemporaryDirectory(prefix='C6-ReachParity-') as folder:
    temp = Path(folder)
    session = (source/'ReachSession.swift').read_text().replace('private func tick(', 'func tick(')
    (temp/'ReachSession.swift').write_text(session)
    shared = [str(source/'ReachGeometry.swift'), str(source/'ReachEnvironment.swift'), str(source/'ReachWorkspace.swift'), str(source/'AssumedReachRegion.swift')]
    for name, files in [('session', [str(temp/'ReachSession.swift'), str(repo/'Tests/ReachMeasureReference/SessionChecks.swift')]),
                        ('geometry', [str(repo/'Tests/ReachMeasureReference/GeometryChecks.swift')])]:
        binary = temp/name
        subprocess.run(['xcrun','swiftc','-module-cache-path','/private/tmp/C6-ReachSwift/cache-macos',
                        *shared,*files,'-o',str(binary)],check=True)
        subprocess.run([str(binary)],check=True)
print('PASS: original state, geometry and five unchanged sources; deferred features removed')
