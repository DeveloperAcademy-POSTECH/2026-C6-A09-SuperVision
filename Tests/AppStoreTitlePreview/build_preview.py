#!/usr/bin/env python3
"""Build actual title/picker/tutorial SwiftUI with isolated services for visual QA."""
from pathlib import Path
import argparse
import plistlib
import shutil
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser()
p.add_argument('--diorama', type=Path, required=True, help='TitleDiorama.json from a Unity export')
a = p.parse_args()
out = Path(tempfile.mkdtemp(prefix='dyno-appstore-title-', dir='/private/tmp'))
app = out / 'AppStoreTitlePreview.app'
app.mkdir()
shutil.copyfile(a.diorama, app / 'TitleDiorama.json')
sdk = subprocess.check_output(['xcrun', '--sdk', 'xrsimulator', '--show-sdk-path'], text=True).strip()
files = [repo / 'Tests/AppStoreTitlePreview/App.swift'] + [repo / 'Native/AppUI' / name for name in [
    'SavedMeasurementPicker.swift', 'CheckpointTutorialView.swift',
    'TitleDioramaView.swift', 'DYNOAppCapabilities.swift', 'DevelopmentSessionPolicy.swift']]
# Inject only the initial route into a QA copy; render the production panel itself.
title = (repo / 'Native/AppUI/ProductionTitleView.swift').read_text().replace(
    '_showSplash = State(initialValue: DynoSplashPresentation.claim())',
    '_showSplash = State(initialValue: DynoSplashPresentation.claim())\n'
    '        if ProcessInfo.processInfo.arguments.contains("--settings") { _panel = State(initialValue: .settings) }')
# Exercise real title routing/actions with fake I/O; these hooks never enter the product.
title = title.replace('                    mainMenu\n',
    '                    mainMenu.onAppear { PreviewEvents.record("menu") }\n')
title = title.replace('        .onReceive(clock)', r'''        .task {
            let args = ProcessInfo.processInfo.arguments
            guard args.contains("--play") || args.contains("--remeasure") else { return }
            for _ in 0..<100 {
                if permissionReady && measurementsLoaded && !loadingMeasurements && latestMeasurement != nil { break }
                try? await Task.sleep(for: .milliseconds(100))
            }
            if args.contains("--remeasure") { begin(.measurement) }
            else if let latestMeasurement {
                begin(.saved(latestMeasurement.folder))
                if args.contains("--repeat-play") {
                    try? await Task.sleep(for: .seconds(1))
                    begin(.saved(latestMeasurement.folder))
                }
            }
        }
        .onReceive(clock)''')
(out / 'ProductionTitleView.swift').write_text(title)
files.append(out / 'ProductionTitleView.swift')
gameplay = (repo / 'Native/AppUI/GameplayViews.swift').read_text()
preparation = gameplay.split('struct GamePreparationPanel: View {', 1)[1].split('// Let Unity consume', 1)[0]
splash = (repo / 'Native/AppUI/DynoSplashView.swift').read_text().split('struct DynoSplashView: View {', 1)[1]
(out / 'SharedPanels.swift').write_text('import SwiftUI\nstruct GamePreparationPanel: View {' + preparation + '\nstruct DynoSplashView: View {' + splash)
files.append(out / 'SharedPanels.swift')
# Compile a stable snapshot even if another workspace edit lands during swiftc.
snapshot_files = []
for source in files:
    destination = out / source.name
    if source != destination:
        shutil.copyfile(source, destination)
    snapshot_files.append(destination)
files = snapshot_files
with (app / 'Info.plist').open('wb') as f:
    plistlib.dump(dict(CFBundleIdentifier='com.supervision.AppStoreTitlePreviewQA',
        CFBundleExecutable='AppStoreTitlePreview', CFBundleName='DYNO Title QA',
        CFBundleVersion='1', CFBundleShortVersionString='1.0', CFBundlePackageType='APPL',
        MinimumOSVersion='26.0', UIDeviceFamily=[7],
        UIApplicationSceneManifest=dict(UIApplicationSupportsMultipleScenes=True)), f)
subprocess.run(['xcrun', '--sdk', 'xrsimulator', 'swiftc', '-sdk', sdk,
    '-target', 'arm64-apple-xros26.0-simulator', '-D', 'DYNO_APP_STORE',
    '-module-cache-path', str(out / 'cache'), '-parse-as-library', *map(str, files),
    '-o', str(app / 'AppStoreTitlePreview')], check=True)
catalog = out / 'Tutorial.xcassets'
catalog.mkdir()
for asset in (repo / 'Native/Assets/ReachMeasure.xcassets').glob('CheckpointTutorial*.imageset'):
    shutil.copytree(asset, catalog / asset.name)
shutil.copytree(repo / 'Native/Assets/ReachMeasure.xcassets/DynoSplash.imageset', catalog / 'DynoSplash.imageset')
subprocess.run(['xcrun', 'actool', str(catalog), str(repo / 'Native/Assets/DYNOAppIcon.xcassets'),
    '--app-icon', 'DYNOAppIcon', '--compile', str(app), '--platform', 'xrsimulator',
    '--minimum-deployment-target', '26.0', '--target-device', 'vision',
    '--output-partial-info-plist', str(out / 'assets.plist')], check=True)
with (app / 'Info.plist').open('rb') as f:
    info = plistlib.load(f)
with (out / 'assets.plist').open('rb') as f:
    info.update(plistlib.load(f))
with (app / 'Info.plist').open('wb') as f:
    plistlib.dump(info, f)
subprocess.run(['xcrun', 'xcstringstool', 'compile', str(repo / 'Native/Assets/Interface.xcstrings'),
                '--output-directory', str(app)], check=True)
subprocess.run(['codesign', '--force', '--sign', '-', str(app)], check=True)
print(app)
