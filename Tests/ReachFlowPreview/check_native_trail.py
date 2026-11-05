"""Check the native QA trail's geometry, segmentation and coordinate convention."""
from pathlib import Path
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
folder = Path(__file__).parent
with tempfile.TemporaryDirectory(prefix='ReachNativeTrail-') as directory:
    work = Path(directory)
    source = (repo / 'Native/AppUI/ReachMeasure/ReachVisualization.swift').read_text()
    (work / 'ReachDisplayPoint.swift').write_text(source.split('struct UnityDisplayFrame:')[0])
    binary = work / 'checks'
    subprocess.run(['xcrun', 'swiftc', str(work / 'ReachDisplayPoint.swift'),
                    str(folder / 'NativeReachTrailGeometry.swift'),
                    str(folder / 'NativeTrailGeometryChecks.swift'), '-o', str(binary)], check=True)
    subprocess.run([str(binary)], check=True)
