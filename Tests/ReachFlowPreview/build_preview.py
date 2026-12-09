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
    parser.add_argument('--native-spatial',action='store_true',help='QA-only RealityKit ball/trail + native SwiftUI glass attachment; synthetic input')
    args=parser.parse_args()
    repo=args.repo.resolve(); output=args.output.resolve(); output.mkdir(parents=True,exist_ok=False)
    src=repo/'Native/AppUI/ReachMeasure'; build=output/'Sources';build.mkdir()
    app=output/'ReachFlowPreview.app';app.mkdir()
    names=['ReachUnityRootView.swift','ReachVisualization.swift','ReachDeviceDiagnostics.swift','ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift','ReachSession.swift','HandTrackingService.swift','ContentView.swift','ReachTheme.swift','ReachFeedback.swift','ReachMeasurementImmersion.swift']
    names += ['ReachBallInstructionCard.swift', 'ReachPalmPathResult.swift', 'DYNOAppCapabilities.swift',
              'GameMovementCapture.swift', 'GameMovementRecord.swift', 'GameResultSummary.swift',
              'ROMCalibration.swift', 'ROMResultRenderer.swift', 'ReachROMResult.swift',
              'ReachMeasuredResultView.swift', 'ReachBoundaryModel.swift']
    def source_path(name):
        if name in ['DYNOAppCapabilities.swift', 'GameMovementCapture.swift', 'GameMovementRecord.swift', 'GameResultSummary.swift']:
            return 'Native/AppUI/'+name
        return 'Native/SwiftCore/ReachAmplification/'+name if name == 'ReachBoundaryModel.swift' else 'Native/AppUI/ReachMeasure/'+name
    hashes={}
    for name in names:
        data=(repo/source_path(name)).read_bytes()
        code=data.decode(); hashes[name]=hashlib.sha256(data).hexdigest()
        code=code.replace('import UnityFramework','')
        if name == 'ContentView.swift':
            code = code.replace('await start(demo: false)', 'await start(demo: true)')
        (build/name).write_text(code)
    sdk=subprocess.check_output(['xcrun','--sdk','xrsimulator','--show-sdk-path'],text=True).strip()
    run(['xcrun','swiftc', *(guidance_flags(build, repo, sdk="xrsimulator", target="arm64-apple-xros26.0-simulator", include_language=False) if 'import ReachGuidanceNative' in (build / 'ReachGeometry.swift').read_text() else []),'-parse-as-library','-D','DEBUG','-sdk',sdk,'-target','arm64-apple-xros26.0-simulator','-module-cache-path',str(output/'module-cache'),*(['-D','REACH_NATIVE_SPATIAL_PREVIEW'] if args.native_spatial else []),*[str(build/name) for name in names],str(Path(__file__).with_name('NativeReachTrailGeometry.swift')),str(Path(__file__).with_name('NativeSpatialPreview.swift')),str(Path(__file__).with_name('PreviewApp.swift')),'-o',str(app/'ReachFlowPreview')])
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
    run(['xcrun','xcstringstool','compile',str(repo/'Native/Assets/Interface.xcstrings'),'--output-directory',str(app)])
    shutil.copytree(repo/'Native/Assets/AppAudio/ReachNarration',app/'AppAudio/ReachNarration')
    run(['codesign','--force','--sign','-',str(app)])
    (output/'source-manifest.json').write_text(json.dumps({'assetsFromWorkingTree':True,'assetSHA256':{str(p.relative_to(repo)):hashlib.sha256(p.read_bytes()).hexdigest() for base in ['Native/Assets/ReachMeasure.xcassets'] for p in (repo/base).rglob('*') if p.is_file()},'validatedAssetColors':validated_colors,'productionSHA256':hashes,'qaOnly':True,'unityPlayer':False,'nativeSpatial':args.native_spatial,'input':'synthetic, anchored round trip; original completion rules','instrumentation':['strip UnityFramework import','synthetic sensor input through ContentView.start(demo:true)']},indent=2))
    print('QA app:',app)


if __name__=='__main__':main()
