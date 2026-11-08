"""Run the original state/geometry regressions against the Swift sources shipped by Unity."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile
import os
import argparse
import hashlib
import json

repo = Path(__file__).resolve().parents[1]
source = repo / 'Native/AppUI/ReachMeasure'
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--original', type=Path, default=os.environ.get('REACHMEASURE_ORIGINAL'),
                    help='Optional original ReachMeasure source folder; no developer-local default')
args = parser.parse_args()
baseline = json.loads((repo/'Tests/ReachMeasureReference/unchanged-sources.json').read_text())
# User-requested removal of the range-result UI is intentional. Assert removal,
# while retaining exact hashes for all other protected original sources.
retired_result_views = {'ReachRegionView.swift', 'TrackingGapSummary.swift'}
for name, digest in baseline.items():
    if name in retired_result_views:
        assert not (source/name).exists(), 'retired range-result UI returned: ' + name
        continue
    assert hashlib.sha256((source/name).read_bytes()).hexdigest() == digest, name
    if args.original:
        assert (source/name).read_bytes() == (Path(args.original)/name).read_bytes(), name
with tempfile.TemporaryDirectory(prefix='C6-ReachParity-') as folder:
    temp = Path(folder)
    session = (source/'ReachSession.swift').read_text().replace('private func tick(', 'func tick(')
    (temp/'ReachSession.swift').write_text(session)
    shared = [str(source/'ReachGeometry.swift'), str(source/'ReachEnvironment.swift'), str(source/'ReachWorkspace.swift'), str(source/'AssumedReachRegion.swift'), str(repo/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift')]
    for name, files in [('session', [str(temp/'ReachSession.swift'), str(repo/'Tests/ReachMeasureReference/SessionChecks.swift')]),
                        ('geometry', [str(repo/'Tests/ReachMeasureReference/GeometryChecks.swift')])]:
        binary = temp/name
        subprocess.run(['xcrun','swiftc', *guidance_flags(temp),'-module-cache-path',str(temp/'module-cache'),
                        *shared,*files,'-o',str(binary)],check=True)
        subprocess.run([str(binary)],check=True)
print('PASS: state/geometry regressions and checked-in unchanged-source baseline')
