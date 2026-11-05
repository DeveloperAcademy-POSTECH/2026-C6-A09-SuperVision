"""Check the production command/reset/opacity functions with isolated preferences.

Only platform dependencies (bundle capability, transport, and defaults instance)
are supplied by the harness; function bodies come from the actual native plugin.
"""
from pathlib import Path
import subprocess,tempfile
repo=Path(__file__).resolve().parents[1]
source=(repo/'DYNO unity/Assets/Plugins/Native/DevelopmentLauncherPlugin.swift').read_text()
def function(name):
    start=source.index('public func '+name);brace=source.index('{',start);depth=1;end=brace+1
    while depth:
        if source[end]=='{':depth+=1
        elif source[end]=='}':depth-=1
        end+=1
    return source[start:end].replace('UserDefaults.standard','testDefaults')
harness='''import Foundation
let suite="CliffStart113.\\(UUID())"
let testDefaults=UserDefaults(suiteName:suite)!
let developmentLauncherEnabled=true
let developmentTitleMailbox=DevelopmentTitleMailbox(defaults:testDefaults)
enum ReachUnityTransport {static func configure(right:Bool,running:Bool){}}
'''+function('developmentPopCommand')+'\n'+function('developmentCliffOpacity')+'''
@main struct Checks {
 static func main(){
  defer{testDefaults.removePersistentDomain(forName:suite)}
  let key="DYNO.Development.cliffOpacity"
  precondition(developmentCliffOpacity()==0,"Missing preference starts transparent")
  for command in [1,6,9,10] {
   testDefaults.set(0.8,forKey:key);testDefaults.set(command,forKey:"DYNO.Development.command")
   precondition(developmentPopCommand()==Int32(command))
   precondition(developmentCliffOpacity()==0,"Every new course/restart overrides previous opacity")
   testDefaults.set(0.65,forKey:key)
   precondition(abs(developmentCliffOpacity()-0.65)<0.00001,"Menu may change opacity after entry")
  }
  for command in [0,2,4,5,11] {
   testDefaults.set(0.65,forKey:key);testDefaults.set(command,forKey:"DYNO.Development.command")
   precondition(developmentPopCommand()==Int32(command))
   precondition(abs(developmentCliffOpacity()-0.65)<0.00001,"Pause/resume/title preserve current choice")
  }
  testDefaults.set(-1,forKey:key);precondition(developmentCliffOpacity()==0)
  testDefaults.set(2,forKey:key);precondition(developmentCliffOpacity()==1)
  print("CLIFF_START_113_PASSED: first/default/start/restart/measured/pause/resume/menu/clamp")
 }
}
'''
with tempfile.TemporaryDirectory(prefix='dyno-cliff113-')as folder:
    folder=Path(folder);swift=folder/'NativeCliffChecks.swift';swift.write_text(harness);binary=folder/'checks'
    subprocess.run(['xcrun','swiftc','-parse-as-library','-module-cache-path',str(folder/'cache'),str(swift),str(repo/'Native/SwiftCore/DevelopmentTitleMailbox.swift'),'-o',str(binary)],check=True)
    subprocess.run([str(binary)],check=True)
