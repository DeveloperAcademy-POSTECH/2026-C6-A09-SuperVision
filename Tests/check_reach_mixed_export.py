"""Validate a generated measurement Xcode export; does not build or run a device.

Paths come from CLI/repository location. No developer-local defaults or mutations.
"""
import argparse
import hashlib
import json
import plistlib
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--export', type=Path, required=True)
    parser.add_argument('--repo', type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument('--output', type=Path, help='Optional verification JSON')
    args = parser.parse_args()
    root, repo = args.export.resolve(), args.repo.resolve()
    checks = []

    def require(name, condition):
        checks.append({'name': name, 'status': 'PASS' if condition else 'FAIL'})
        if not condition:
            raise RuntimeError(name)

    def swift(name):
        matches = list(root.rglob(name))
        require('one ' + name, len(matches) == 1)
        return matches[0].read_text()

    info = plistlib.loads((root / 'Info.plist').read_bytes())
    manifest = info['UIApplicationSceneManifest']
    require('initial app scene is Window', manifest['UIApplicationPreferredDefaultSceneSessionRole'] == 'UIWindowSceneSessionRoleApplication')
    spaces = manifest['UISceneConfigurations']['CPSceneSessionRoleImmersiveSpaceApplication']
    require('mixed compositor configuration retained', bool(spaces) and all(x['UISceneInitialImmersionStyle'] == 'UIImmersionStyleMixed' for x in spaces))
    require('hand/world usage descriptions', bool(info.get('NSHandsTrackingUsageDescription')) and bool(info.get('NSWorldSensingUsageDescription')))
    settings = swift('VisionOSSettings.swift')
    require('mixed default', 'VisionOSImmersionStyle: ImmersionStyle = .mixed' in settings)
    require('physical hands visible', 'VisionOSUpperLimbVisibility: Visibility = .visible' in settings)
    scene = swift('UnityCompositorSpace.swift')
    require('original Full Space ID', 'ImmersiveSpace(id: "CompositorSpace")' in scene)
    require('mixed binding retained', 'measuring ? .mixed : VisionOSImmersionStyle' in scene)
    entry = swift('UnityMetalMainApp.swift')
    require('measurement Window uses original SwiftUI root', 'WindowGroup(id: "rehab-settings")' in entry and 'ReachUnityRootView()' in entry)
    wrapper = swift('VisionOSNativeBridge.mm')
    require('plane values captured inside native callbacks', wrapper.count('RC_ReachCapturePlane((__bridge void*)plane_anchor,') == 3)
    require('plane cache generation reset', 'const uint64_t reachGeneration = RC_ReachPlaneCacheBegin();' in wrapper)
    native = swift('ReachUnityPlaneExtent.mm')
    require('Update reads plane values by ID without ObjC bridge', 'int RC_ReachPlaneExtent(uint64_t low, uint64_t high,' in native and 'reachPlaneCache.read({low,high},value)' in native)
    generated = root / 'Il2CppOutputProject/Source/il2cppOutput'
    require('IL2CPP plane lookup has two uint64 IDs, not pointer ABI', any('RC_ReachPlaneExtent(uint64_t, uint64_t,' in p.read_text() for p in generated.glob('Assembly-CSharp*.cpp')))
    hashes = {}
    for name in ['ReachVisualization.swift', 'ReachSession.swift', 'ReachGeometry.swift', 'HandTrackingService.swift', 'ReachUnityRootView.swift', 'ContentView.swift', 'ReachMeasurementCoordinator.swift', 'ReachWorkspaceStore.swift']:
        source = (repo / 'Native/AppUI/ReachMeasure' / name).read_bytes()
        exported = (root / 'SuperVision/AppUI/ReachMeasure' / name).read_bytes()
        require('canonical Native copy: ' + name, source == exported)
        hashes[name] = hashlib.sha256(source).hexdigest()
    result = {'checks': checks, 'productionSHA256': hashes, 'deviceStatus': 'NOT TESTED'}
    if args.output:
        args.output.write_text(json.dumps(result, indent=2) + '\n')
    print('PASS:', len(checks), 'generated export checks; device NOT TESTED')


if __name__ == '__main__':
    main()
