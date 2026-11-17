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
    if info.get('MeasuredGameFlow') or info.get('DevelopmentLauncher'):
        require('physical hands shown in pause and results', '.upperLimbVisibility([6, 8].contains(gamePhase) ? .visible : hands)' in scene)
        require('fixed mixed measurement with visible hands', 'spaceID: "ReachMeasurementSpace", style: .mixed, hands: .visible' in scene)
        require('mixed game scene keeps its original ID', 'spaceID: "CompositorSpace", style: .mixed, hands: .hidden' in scene)
        require('each compositor has an immutable style', '.immersionStyle(selection: .constant(style), in: style)' in scene and '@AppStorage("RC.Measurement.mixedSpace")' not in scene)
        measure = swift('ContentView.swift')
        game = swift('DevelopmentTitleView.swift')
        require('separate measurement and game entry points', 'await openSpace(id: "ReachMeasurementSpace")' in measure and 'await openSpace(id: "CompositorSpace")' in game)
    else:
        require('legacy compositor ID', 'ImmersiveSpace(id: "CompositorSpace")' in scene)
        require('legacy measurement binding', 'measuring ? .mixed : VisionOSImmersionStyle' in scene)
    require('existing compositor and hands policy', 'CompositorLayer' in scene and '.upperLimbVisibility(' in scene)
    entry = swift('UnityMetalMainApp.swift')
    require('measurement Window keeps current entry routing', ('WindowGroup(id: "rehab-settings")' in entry or 'WindowGroup(id: "rehab-settings", for: String.self)' in entry) and ('ReachUnityRootView()' in entry or 'RehabSettingsBridgePOCView()' in entry))
    native = swift('ReachUnityPlaneExtent.mm')
    require('retained provider snapshot preserved', 'ar_plane_detection_provider_copy_all_plane_anchors(provider)' in native and 'RC_ReachCopyPlaneExtent' in native)
    require('canonical native plane reader', native == (repo/'DYNO unity/Assets/Plugins/Native/ReachUnityPlaneExtent.mm').read_text())
    hands = swift('ReachUnityHandSnapshot.mm')
    require('observed palm native bridge', 'RC_ReachReadPalms' in hands and hands == (repo/'DYNO unity/Assets/Plugins/Native/ReachUnityHandSnapshot.mm').read_text())
    hashes = {}
    for name in ['ReachVisualization.swift', 'ReachSession.swift', 'ReachGeometry.swift', 'HandTrackingService.swift', 'ReachUnityRootView.swift', 'ContentView.swift', 'ReachMeasurementCoordinator.swift', 'ReachWorkspaceStore.swift', 'ReachROMResult.swift', 'ROMCalibration.swift', 'ROMResultRenderer.swift', 'ReachMeasuredResultView.swift']:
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
