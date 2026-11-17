"""Compile real SwiftCore bridges with/without DYNO_APP_STORE and exercise both modes."""
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='dyno-store-mode-') as folder:
    root = Path(folder)
    bundle = root / 'Fixture.bundle'
    bundle.mkdir()
    with (bundle / 'Info.plist').open('wb') as f:
        plistlib.dump(dict(CFBundleIdentifier='com.supervision.AppStoreModeChecks', CFBundlePackageType='BNDL'), f)
    shutil.copytree(repo / 'Native/Assets/ReleaseGameProfiles', bundle / 'ReleaseGameProfiles')
    sources = sorted((repo / 'Native/SwiftCore/ReachAmplification').glob('*.swift')) + [
        repo / 'Native/SwiftCore/PersonalizedCourseBridge.swift', repo / 'Native/AppUI/DYNOAppCapabilities.swift',
        repo / 'Tests/AppStoreModeChecks.swift']
    for name, flags in [('AppStore', ['-D', 'DYNO_APP_STORE']), ('Release', [])]:
        binary = root / name
        subprocess.run(['xcrun', 'swiftc', *flags, '-module-cache-path', str(root / 'cache'),
                        *map(str, sources), '-o', str(binary)], check=True)
        subprocess.run([str(binary), str(bundle)], check=True)
