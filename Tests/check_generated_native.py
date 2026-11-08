"""Production Swift amplifier + C# planner corrections, no Unity/OS input substitution."""
from pathlib import Path
from reach_guidance_native import guidance_flags
import subprocess,tempfile,os
repo=Path(__file__).resolve().parents[1];measure=repo/'Native/AppUI/ReachMeasure'
with tempfile.TemporaryDirectory(prefix='dyno-generated-native-') as folder:
 temp=Path(folder);library=temp/'libGeneratedMappingAudit.dylib'
 models=[measure/n for n in ['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift']]
 sources=sorted((repo/'Native/SwiftCore/ReachAmplification').glob('*.swift'))+[repo/'Native/SwiftCore/GeneratedCourseMappingAudit.swift']
 subprocess.run(['xcrun','swiftc','-O','-emit-library','-module-cache-path',str(temp/'module-cache'),*map(str,sources),'-o',str(library)],check=True)
 subprocess.run(['xcrun','swiftc', *guidance_flags(temp),'-O','-module-cache-path',str(temp/'module-cache'),*map(str,models+[p for p in sources if p.name!='GeneratedCourseMappingAudit.swift']),str(repo/'Native/SwiftCore/PersonalizedCourseBridge.swift'),str(repo/'Tests/PersonalizedWorkspaceChecks.swift'),'-o',str(temp/'workspace-checks')],check=True)
 subprocess.run([str(temp/'workspace-checks')],check=True,cwd=repo)
 for seed in [7,20261031]:
  subprocess.run(['python3',str(repo/'Tests/check_generated_course.py')],check=True,env={**os.environ,'DYNO_NATIVE_AUDIT':'1','DYLD_LIBRARY_PATH':str(temp),'DYNO_GENERATED_SEED':str(seed),'DYNO_GENERATED_FIXTURES':str(repo/f'.local-work/native-fixtures-{seed}')})
