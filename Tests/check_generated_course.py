from pathlib import Path
import os,subprocess,tempfile
repo=Path(__file__).resolve().parents[1]
u=Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/Resources/Scripting');mono=u/'MonoBleedingEdge/bin';managed=u/'Managed/UnityEngine'
out=Path(os.environ.get('DYNO_GENERATED_FIXTURES',repo/'.local-work/generated-fixtures'));out.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory(prefix='dyno-generated-') as temp:
 binary=Path(temp)/'checks.exe'
 sources=[repo/'Tests/GeneratedCourseHost.cs']+[repo/'DYNO unity/Assets/Scripts/ExperimentalClimb'/s for s in ['SeededClimbLayout.cs','PersonalizedCourse.cs','GeneratedCourse.cs']]+[repo/'DYNO unity/Assets/Scripts/ReachWorkspace'/s for s in ['ReachWorkspaceReader.cs','ReachJsonPresence.cs','AssumedReachRegionReader.cs']]
 refs=[u/'MonoBleedingEdge/lib/mono/unityjit-macos/Facades/netstandard.dll',managed/'UnityEngine.CoreModule.dll',u/'Managed/Newtonsoft.Json.dll']
 subprocess.run([str(mono/'mcs'),'-langversion:latest','-define:UNITY_EDITOR',*['-r:'+str(r) for r in refs],'-out:'+str(binary),*map(str,sources)],check=True)
 subprocess.run([str(mono/'mono'),str(binary),str(repo),str(out)],check=True,env={**os.environ,'MONO_PATH':str(managed)+':'+str(u/'Managed')})
