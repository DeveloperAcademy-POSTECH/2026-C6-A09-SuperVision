"""Compile actual Swift input bridge and spacing policy in production and development."""
from pathlib import Path
import subprocess, tempfile
from reach_guidance_native import guidance_flags
repo=Path(__file__).resolve().parents[1]
measure=repo/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='dyno-profile-spacing-') as folder:
    temp=Path(folder)
    sources=[measure/n for n in ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift']]
    sources+=sorted((repo/'Native/SwiftCore/ReachAmplification').glob('*.swift'))
    sources+=[repo/'Native/SwiftCore/PersonalizedCourseBridge.swift',repo/'Tests/PersonalizedWorkspaceChecks.swift']
    for name,flags in [('production',[]),('development',['-D','DEBUG','-D','DYNO_DEVELOPMENT_LAUNCHER'])]:
        binary=temp/name
        subprocess.run(['xcrun','swiftc',*flags,*guidance_flags(temp),'-O','-module-cache-path',str(temp/'modules'),*map(str,sources),'-o',str(binary)],check=True)
        subprocess.run([str(binary)],cwd=repo,check=True)
        print('PERSONALIZED_BRIDGE_PASSED',name,flush=True)
