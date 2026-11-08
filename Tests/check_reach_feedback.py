"""Compile the production feedback gate with Unity's bundled Roslyn/.NET runtime."""
from pathlib import Path
import argparse,json,subprocess,tempfile
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--unity',type=Path,default=Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app'))
args=parser.parse_args();repo=Path(__file__).resolve().parents[1]
scripting=args.unity/'Contents/Resources/Scripting'
dotnet=scripting/'NetCoreRuntime/dotnet';csc=scripting/'DotNetSdkRoslyn/csc.dll'
framework=next((scripting/'NetCoreRuntime/shared/Microsoft.NETCore.App').iterdir())
with tempfile.TemporaryDirectory(prefix='reach-feedback-') as folder:
 root=Path(folder);binary=root/'checks.dll'
 refs=[framework/name for name in ['System.Private.CoreLib.dll','System.Runtime.dll','System.Console.dll','System.Collections.dll']]
 subprocess.run([str(dotnet),str(csc),'-nologo','-target:exe','-define:REACH_FEEDBACK_GATE_ONLY','-out:'+str(binary),*['-r:'+str(p) for p in refs],str(repo/'DYNO unity/Assets/Scripts/ReachMeasurement/ReachMeasurementFeedback.cs'),str(repo/'DYNO unity/Assets/Scripts/ReachMeasurement/ReachGuidanceNarration.cs'),str(repo/'Tests/ReachFeedbackChecks.cs')],check=True)
 (root/'checks.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'net6.0','framework':{'name':'Microsoft.NETCore.App','version':framework.name}}}))
 subprocess.run([str(dotnet),str(binary)],check=True)
