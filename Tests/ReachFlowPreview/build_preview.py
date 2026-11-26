"""Build an isolated visionOS QA app from real ReachMeasure SwiftUI + session sources.

Only temporary compiler copies get platform-import, tick visibility/clock and autoplay
instrumentation. Production files are never rewritten. Synthetic data stays in this
separate application's Documents/SyntheticPreviewRecords. Not a Unity player build.
"""
import argparse, hashlib, json, plistlib, shutil, subprocess
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from reach_guidance_native import guidance_flags


def run(command):
    subprocess.run(command,check=True)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repo',type=Path,default=Path(__file__).resolve().parents[2])
    parser.add_argument('--output',type=Path,required=True)
    parser.add_argument('--ref',help='Optional Git commit/ref; fixes the source version without changing branches')
    parser.add_argument('--native-spatial',action='store_true',help='QA-only RealityKit ball/trail + native SwiftUI glass attachment; synthetic input')
    args=parser.parse_args()
    repo=args.repo.resolve(); output=args.output.resolve(); output.mkdir(parents=True,exist_ok=False)
    src=repo/'Native/AppUI/ReachMeasure'; build=output/'Sources';build.mkdir()
    app=output/'ReachFlowPreview.app';app.mkdir()
    names=['ReachUnityRootView.swift','ReachVisualization.swift','ReachDeviceDiagnostics.swift','ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift','ReachSession.swift','HandTrackingService.swift','ContentView.swift','ReachTheme.swift','ReachFeedback.swift','MovementSketch.swift','MovementInstructionVideo.swift','ReachMeasurementImmersion.swift']
    if not args.ref:
        names += ['ReachBallInstructionCard.swift', 'ReachPalmPathResult.swift', 'DYNOAppCapabilities.swift',
                  'GameMovementCapture.swift', 'GameMovementRecord.swift', 'GameResultSummary.swift']
    result_names = ['ROMCalibration.swift', 'ROMResultRenderer.swift', 'ReachROMResult.swift', 'ReachMeasuredResultView.swift']
    # Historical --ref previews still build their own source set.
    if not args.ref or subprocess.run(['git', 'cat-file', '-e', args.ref + ':Native/AppUI/ReachMeasure/ReachROMResult.swift'], cwd=repo, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0:
        names += result_names
    names += ['ReachBoundaryModel.swift']
    def source_path(name):
        if name in ['DYNOAppCapabilities.swift', 'GameMovementCapture.swift', 'GameMovementRecord.swift', 'GameResultSummary.swift']:
            return 'Native/AppUI/'+name
        return 'Native/SwiftCore/ReachAmplification/'+name if name == 'ReachBoundaryModel.swift' else 'Native/AppUI/ReachMeasure/'+name
    resolved=subprocess.check_output(['git','rev-parse',args.ref+'^{commit}'],cwd=repo,text=True).strip() if args.ref else None
    hashes={}
    for name in names:
        data=subprocess.check_output(['git','show',resolved+':'+source_path(name)],cwd=repo) if resolved else (repo/source_path(name)).read_bytes()
        code=data.decode(); hashes[name]=hashlib.sha256(data).hexdigest()
        if name=='ReachMeasurementCoordinator.swift' and 'movementSaveRequestCount' not in code:
            raise RuntimeError('Issue #30 policy is missing from selected sources. Use --ref <policy commit>; no branch is changed by this tool.')
        if name=='ReachSession.swift' and 'func demoPalmPosition' not in code:
            raise RuntimeError('This QA driver requires the Issue #32 demo fix in the selected sources.')
        code=code.replace('import UnityFramework','')
        if name=='ReachSession.swift':
            code=code.replace('private func tick(', 'func tick(')
            code=code.replace('    private var startedAt: Double = 0','''    func previewResetClock(_ now: Double) { startedAt = now; previousTick = now; lastRecord = now; lastTickTime = now }
    private var startedAt: Double = 0''')
        if name=='ContentView.swift':
            if args.native_spatial:
                code=code.replace('await start(demo: false)', 'await start(demo: true)')
            marker='            // Explicit opt-in for repeatable simulator QA; never enabled by default.'
            assert marker in code
            code=code.replace(marker,'''            if ProcessInfo.processInfo.arguments.contains("--flow-preview-autoplay"), session.phase == .welcome {
                try? await Task.sleep(for:.seconds(2))
                session.phase = .setup
                try? await Task.sleep(for:.seconds(2))
                try? await Task.sleep(for:.seconds(2))
                await start(demo:true)
            }
'''+marker)
        # Read-only geometry observation in temporary QA copies, never production source.
        if name in ['ContentView.swift','MovementInstructionVideo.swift']:
            for ident in ['reach.window','reach.media','reach.movement-heading','reach.movement-status','reach.movement-actions','reach.pause']:
                marker='.accessibilityIdentifier("'+ident+'")'
                code=code.replace(marker,marker+'.onGeometryChange(for: CGRect.self) { $0.frame(in: .global) } action: { PreviewLayoutProbe.record("'+ident+'", $0) }')
        (build/name).write_text(code)
    sdk=subprocess.check_output(['xcrun','--sdk','xrsimulator','--show-sdk-path'],text=True).strip()
    run(['xcrun','swiftc', *(guidance_flags(build, repo, sdk="xrsimulator", target="arm64-apple-xros26.0-simulator", revision=resolved, include_language=bool(args.ref)) if 'import ReachGuidanceNative' in (build / 'ReachGeometry.swift').read_text() else []),'-parse-as-library','-D','DEBUG','-sdk',sdk,'-target','arm64-apple-xros26.0-simulator','-module-cache-path',str(output/'module-cache'),*(['-D','REACH_NATIVE_SPATIAL_PREVIEW'] if args.native_spatial else []),*[str(build/name) for name in names],str(Path(__file__).with_name('NativeReachTrailGeometry.swift')),str(Path(__file__).with_name('NativeSpatialPreview.swift')),str(Path(__file__).with_name('PreviewApp.swift')),str(Path(__file__).with_name('WindowUICases.swift')),'-o',str(app/'ReachFlowPreview')])
    info={'CFBundleIdentifier':'com.supervision.ReachNativeSpatialPreviewQA' if args.native_spatial else 'com.supervision.ReachFlowPreviewQA','CFBundleName':'ReachFlowPreview','CFBundleDisplayName':'Reach Swift QA · 합성 입력' if args.native_spatial else 'Reach QA · 합성 입력','CFBundleExecutable':'ReachFlowPreview','CFBundlePackageType':'APPL','CFBundleVersion':'1','CFBundleShortVersionString':'1.0','MinimumOSVersion':'26.0','UIDeviceFamily':[7],'UIApplicationSceneManifest':{'UIApplicationSupportsMultipleScenes':True},'UISupportedInterfaceOrientations':['UIInterfaceOrientationLandscapeLeft'],'LSRequiresIPhoneOS':True}
    with (app/'Info.plist').open('wb') as file:plistlib.dump(info,file)
    run(['xcrun','actool',str(repo/'Native/Assets/ReachMeasure.xcassets'),'--compile',str(app),'--platform','xrsimulator','--minimum-deployment-target','26.0','--target-device','vision','--output-partial-info-plist',str(output/'assets.plist')])
    compiled_assets=json.loads(subprocess.check_output(['xcrun','assetutil','--info',str(app/'Assets.car')],text=True))
    validated_colors={}
    for colorset in (repo/'Native/Assets/ReachMeasure.xcassets').glob('*.colorset'):
        spec=json.loads((colorset/'Contents.json').read_text())['colors'][0]['color']['components']
        expected=[float(spec[k]) for k in ['red','green','blue','alpha']]
        actual=next(row['Color components'] for row in compiled_assets if row.get('Name')==colorset.stem and row.get('AssetType')=='Color')
        if any(abs(a-b)>0.0001 for a,b in zip(actual,expected)):
            raise RuntimeError('Compiled color differs from design token: '+colorset.stem+'; use decimal strings such as 1.000 instead of integer 1')
        validated_colors[colorset.stem]=actual
    for name in ['ReachWelcome','ReachPalmCheck','ReachRecognizeLeft','ReachRecognizeRight','ReachBallGlow']:
        assert any(row.get('Name')==name and row.get('SizeOnDisk',0)>0 for row in compiled_assets),name
    shutil.copytree(repo/'Native/Assets/ReachInstructionVideos',app/'ReachInstructionVideos')
    if not args.ref:
        run(['xcrun', 'xcstringstool', 'compile', str(repo/'Native/Assets/Interface.xcstrings'), '--output-directory', str(app)])
    run(['codesign','--force','--sign','-',str(app)])
    (output/'source-manifest.json').write_text(json.dumps({'gitSourceRef':resolved,'assetsFromWorkingTree':True,'assetSHA256':{str(p.relative_to(repo)):hashlib.sha256(p.read_bytes()).hexdigest() for base in ['Native/Assets/ReachMeasure.xcassets','Native/Assets/ReachInstructionVideos'] for p in (repo/base).rglob('*') if p.is_file()},'validatedAssetColors':validated_colors,'productionSHA256':hashes,'qaOnly':True,'unityPlayer':False,'nativeSpatial':args.native_spatial,'input':'synthetic, anchored round trip; original completion rules','instrumentation':['strip UnityFramework import','tick access','clock initializer','opt-in autoplay through original ContentView.start(demo:true)','read-only geometry probes in temporary QA sources']},indent=2))
    print('QA app:',app)


if __name__=='__main__':main()
