from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess
import tempfile
import os
repo=Path(__file__).resolve().parents[1]
source=repo/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='C6-Assumed-') as folder:
    temp=Path(folder)
    output=Path(os.environ.get('C6_ASSUMED_FIXTURE',str(temp)))
    output.mkdir(parents=True,exist_ok=True)
    files=[source/name for name in ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift']]+[repo/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift']
    binary=temp/'checks'
    subprocess.run(['xcrun','swiftc', *guidance_flags(temp),'-module-cache-path',str(temp/'module-cache'),*map(str,files),str(repo/'Tests/AssumedRegionChecks.swift'),'-o',str(binary)],check=True)
    subprocess.run([str(binary),str(output)],check=True)
