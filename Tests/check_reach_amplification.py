"""Compile Native/SwiftCore/ReachAmplification with the real measurement data models and run Mac checks.

Synthetic geometry and the synthetic fixture only. This does not verify Vision Pro tracking,
the Unity C# call path, rendering or clinical thresholds.
"""
from pathlib import Path
from reach_guidance_native import guidance_flags
import json
import subprocess
import tempfile

repo = Path(__file__).resolve().parents[1]
measure = repo / 'Native/AppUI/ReachMeasure'
amplification = repo / 'Native/SwiftCore/ReachAmplification'
with tempfile.TemporaryDirectory(prefix='C6-Amplification-') as folder:
    temp = Path(folder)
    sources = [measure / name for name in ['ReachGeometry.swift', 'ReachEnvironment.swift', 'ReachWorkspace.swift',
                                           'AssumedReachRegion.swift', 'ReachWorkspaceStore.swift']]
    sources += sorted(amplification.glob('*.swift'))
    binary = temp / 'checks'
    for configuration, flags in [('production', []), ('app-store', ['-D', 'DYNO_APP_STORE']),
                                 ('development', ['-D', 'DEBUG', '-D', 'DYNO_DEVELOPMENT_LAUNCHER'])]:
        print('Checking', configuration, flush=True)
        run_folder = temp / configuration
        run_folder.mkdir()
        subprocess.run(['xcrun', 'swiftc', *flags, *guidance_flags(temp), '-module-cache-path', str(temp / 'module-cache'), *map(str, sources),
                        str(repo / 'Tests/ReachAmplificationChecks.swift'), '-o', str(binary)], check=True)
        subprocess.run([str(binary), str(repo), str(run_folder)], check=True)


    # Encoded keys must match Docs/reach-workspace.schema.json exactly (additionalProperties: false).
    schema = json.loads((repo / 'Docs/reach-workspace.schema.json').read_text())
    definition = schema['$defs']['boundaryModel']
    assert 'boundaryModel' in schema['properties']['arms']['items']['properties']
    for arm in json.loads((temp / 'development/amplification-workspace.json').read_text())['arms']:
        model = arm['boundaryModel']
        assert set(model) == set(definition['properties']) == set(definition['required']), set(model) ^ set(definition['properties'])
        assert set(model['parameters']) == set(definition['properties']['parameters']['required'])
        bin_definition = definition['properties']['bins']['items']
        for item in model['bins']:
            assert set(item) == set(bin_definition['required']) and item['status'] in bin_definition['properties']['status']['enum']
    print('PASS boundaryModel JSON keys match Docs/reach-workspace.schema.json')
