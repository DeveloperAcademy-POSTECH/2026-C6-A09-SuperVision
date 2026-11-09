from pathlib import Path
import subprocess
root=Path(__file__).resolve().parents[1]; out=root/'.local-work/merge-prep'
out.mkdir(parents=True, exist_ok=True)
s=(root/'DYNO unity/Assets/Plugins/Native/DevelopmentLauncherPlugin.swift').read_text()
start=s.index('@_cdecl("RC_DevelopmentPublishSession")')
end=s.index('@_cdecl("RC_DevelopmentVolume")',start)
source=s[start:end].replace('UserDefaults.standard','checkDefaults')
swift='''import Foundation
var developmentLauncherEnabled = true
let checkDefaults = UserDefaults(suiteName: "DYNO.MergePrep.ABI.Check")!
checkDefaults.removePersistentDomain(forName: "DYNO.MergePrep.ABI.Check")
'''+source+'''
@_silgen_name("callLegacy") func callLegacy()
@_silgen_name("callExtended") func callExtended()
callExtended()
precondition(checkDefaults.float(forKey: "DYNO.Development.remaining") == 278.5)
precondition(checkDefaults.integer(forKey: "DYNO.Development.duration") == 300)
precondition(checkDefaults.integer(forKey: "DYNO.Development.ropePhase") == 1)
precondition(checkDefaults.bool(forKey: "DYNO.Development.showCheckpointFlag"))
callLegacy()
precondition(checkDefaults.float(forKey: "DYNO.Development.remaining") == 123.25)
precondition(checkDefaults.integer(forKey: "DYNO.Development.completed") == 7)
precondition(checkDefaults.integer(forKey: "DYNO.Development.total") == 20)
precondition(checkDefaults.integer(forKey: "DYNO.Development.duration") == 180)
precondition(checkDefaults.integer(forKey: "DYNO.Development.ropePhase") == 0)
precondition(!checkDefaults.bool(forKey: "DYNO.Development.showCheckpointFlag"))
developmentLauncherEnabled = false
callExtended()
precondition(checkDefaults.float(forKey: "DYNO.Development.remaining") == 123.25)
precondition(checkDefaults.integer(forKey: "DYNO.Development.duration") == 180)
checkDefaults.removePersistentDomain(forName: "DYNO.MergePrep.ABI.Check")
print("SESSION_ABI_CHECKS_PASSED: C callers, legacy reset, extended HUD, disabled guard")
'''
(out/'main.swift').write_text(swift)
(out/'caller.c').write_text('''#include <stdint.h>
extern void RC_DevelopmentPublishSession(float,int32_t,int32_t,int32_t,int32_t);
extern void RC_DevelopmentPublishSessionV2(float,int32_t,int32_t,int32_t,int32_t,int32_t,int32_t,int32_t);
void callLegacy(void) { RC_DevelopmentPublishSession(123.25f,2,7,20,1); }
void callExtended(void) { RC_DevelopmentPublishSessionV2(278.5f,0,3,40,0,1,300,1); }
''')
subprocess.run(['clang','-c',str(out/'caller.c'),'-o',str(out/'caller.o')],check=True)
subprocess.run(['swiftc',str(out/'main.swift'),str(out/'caller.o'),'-o',str(out/'bridge-check')],check=True)
subprocess.run([str(out/'bridge-check')],check=True)
