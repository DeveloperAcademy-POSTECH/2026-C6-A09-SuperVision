"""Adversarial audit using production Swift, synthetic sensors and temporary disk files.

No production source is modified. Access-only instrumentation and crash observers are
inserted into temporary compiler inputs. macOS/Xcode required; Vision Pro not tested.
Use --strict to return nonzero for confirmed regressions after writing all results.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
from reach_guidance_native import guidance_flags
import platform
import subprocess
import tempfile
import time
from datetime import datetime, timezone


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--repo', type=Path, help='Repository root (default: script parent)')
    parser.add_argument('--output', type=Path, required=True, help='New, non-existing output directory')
    parser.add_argument('--strict', action='store_true')
    parser.add_argument('--skip-benchmarks', action='store_true')
    parser.add_argument('--stress', action='store_true', help='Also run exceptional long-duration workloads')
    args = parser.parse_args()
    repo = (args.repo or Path(__file__).resolve().parents[1]).resolve()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    source = repo / 'Native/AppUI/ReachMeasure'
    harness = Path(__file__).with_name('ReachDataFlowAuditChecks.swift')
    names = ['ReachGeometry.swift', 'ReachEnvironment.swift', 'ReachWorkspace.swift',
             'AssumedReachRegion.swift', 'ReachWorkspaceStore.swift',
             'ReachMeasurementCoordinator.swift', 'ReachSession.swift', 'HandTrackingService.swift']
    meta = {'executedAtUTC': datetime.now(timezone.utc).isoformat(), 'gitHead': subprocess.check_output(['git','rev-parse','HEAD'],cwd=repo,text=True).strip(),
            'branch': subprocess.check_output(['git','branch','--show-current'],cwd=repo,text=True).strip(),
            'platform': platform.platform(), 'hardware': subprocess.check_output(['sysctl','-n','hw.model'],text=True).strip(),
            'swift': subprocess.check_output(['xcrun','swiftc','--version'],text=True).strip(),
            'sourceSHA256': {n:hashlib.sha256((source/n).read_bytes()).hexdigest() for n in names},
            'scope': 'Mac synthetic 30 Hz; -O; no Vision Pro tracking/rendering/thermal measurement',
            'crashScope': 'macOS subprocess _exit(77) at injected observer boundaries, not visionOS OS termination'}
    # The former resume/trim path must be absent from production, not merely hidden in UI.
    for name in ['ReachSession.swift','ReachMeasurementCoordinator.swift','ContentView.swift']:
        text = (source/name).read_text()
        for removed in ['prepareRecovery(', 'restoreCompleted(', 'completedArm(', 'useRecoveryReference(', 'canResumeSaved', 'recoveryFrame']:
            assert removed not in text, (name, removed)
    (output/'environment.json').write_text(json.dumps(meta,indent=2))
    with tempfile.TemporaryDirectory(prefix='ReachAudit-build-') as temporary:
        build = Path(temporary)
        for name in names:
            code = (source/name).read_text()
            if name == 'ReachSession.swift':
                code = code.replace('private func tick(', 'func tick(')
            elif name == 'HandTrackingService.swift':
                code = code.replace('import UnityFramework', '')
            elif name == 'ReachMeasurementCoordinator.swift':
                code = code.replace('private var pending: [SaveRequest] = []',
                                    'private var pending: [SaveRequest] = []\n    var auditPendingCount: Int { pending.count }')
            elif name == 'ReachWorkspaceStore.swift':
                # Observer callbacks only; production statements retain their original order.
                hooks = {
                    'try rawData.write(to: staging.appendingPathComponent("raw.json"), options: .atomic)': 'after-raw',
                    'try resultData.write(to: staging.appendingPathComponent("workspace.json"), options: .atomic)': 'after-workspace',
                    'try ReachWorkspaceIO.encoder().encode(metadata).write(to: staging.appendingPathComponent("state.json"), options: .atomic)': 'after-state',
                    'try FileManager.default.moveItem(at: staging, to: revision)': 'after-move',
                    'try ReachWorkspaceIO.encoder().encode(pointer).write(to: folder.appendingPathComponent("current.json"), options: .atomic)': 'after-pointer',
                }
                for statement, hook in hooks.items():
                    assert code.count(statement)==1
                    code = code.replace(statement,statement+f'\n            auditCrashObserver("{hook}")')
                code += '''\nprivate func auditCrashObserver(_ point: String) {
    if ProcessInfo.processInfo.environment["REACH_AUDIT_CRASH"] == point {
        _exit(77)
    }
}\n'''
                code = code.replace('private(set) var workspaceBuildCount = 0', 'private(set) var workspaceBuildCount = 0\n    private(set) var auditWorkspaceSeconds = 0.0\n    private(set) var auditEncodeSeconds = 0.0')
                code = code.replace('result = try ReachWorkspaceBuilder.build(raw, assumedParameters: assumedParameters)', 'let auditBuildStart = ProcessInfo.processInfo.systemUptime\n            result = try ReachWorkspaceBuilder.build(raw, assumedParameters: assumedParameters)\n            auditWorkspaceSeconds += ProcessInfo.processInfo.systemUptime-auditBuildStart')
                code = code.replace('let rawData = try ReachWorkspaceIO.encoder().encode(raw)', 'let auditEncodeStart = ProcessInfo.processInfo.systemUptime\n        let rawData = try ReachWorkspaceIO.encoder().encode(raw)')
                code = code.replace('let metadata = SnapshotState(', 'auditEncodeSeconds += ProcessInfo.processInfo.systemUptime-auditEncodeStart\n        let metadata = SnapshotState(')
                code = 'import Darwin\n' + code
            (build/name).write_text(code)
        binary = build/'audit'
        command = ['xcrun','swiftc', *guidance_flags(build, repo),'-O','-module-cache-path',str(build/'cache'),
                   *[str(build/n) for n in names],str(repo/'Native/SwiftCore/ReachAmplification/ReachBoundaryModel.swift'),str(harness),'-o',str(binary)]
        subprocess.run(command,check=True)
        with (output/'audit.log').open('w') as log:
            subprocess.run([str(binary),str(output),'audit'],stdout=log,stderr=subprocess.STDOUT,check=True,timeout=120)
        print((output/'audit.log').read_text(),flush=True)
        crashes=[]
        for prior,new in [('one','two'),('two','three')]:
            for hook in ['after-raw','after-workspace','after-state','after-move','after-pointer']:
                case=output/f'crash-{prior}-{hook}'; case.mkdir()
                for name in [prior,new]:
                    (case/(name+'.json')).write_bytes((output/(name+'.json')).read_bytes())
                subprocess.run([str(binary),str(case),'crash-write',prior],check=True)
                terminated=subprocess.run([str(binary),str(case),'crash-write',new],env={**os.environ,'REACH_AUDIT_CRASH':hook})
                recovered=subprocess.run([str(binary),str(case),'crash-read'],capture_output=True,text=True)
                expected = (2 if new=='two' else 3) if hook=='after-pointer' else (1 if prior=='one' else 2)
                expected_mode='final' if expected==3 else 'checkpoint'
                good=terminated.returncode==77 and recovered.returncode==0 and f'SNAPSHOT {expected_mode} {expected} ' in recovered.stdout
                crashes.append({'id':f'{prior}-{hook}','status':'PASS' if good else 'FAIL',
                                'expectedCompleted':expected,'exitCode':terminated.returncode,'recovered':recovered.stdout.strip(),
                                'stderr':recovered.stderr[-2000:]})
        # Corruption tested on fresh stores, with a newly created actor after each fault.
        for damage in ['pointer-corrupt','latest-raw-corrupt','both-revisions-corrupt','pointer-missing']:
            case=output/f'corruption-{damage}'; case.mkdir()
            for name in ['one','two']:
                (case/(name+'.json')).write_bytes((output/(name+'.json')).read_bytes())
                subprocess.run([str(binary),str(case),'crash-write',name],check=True)
            attempt=next((case/'crash-store').iterdir())
            pointer=json.loads((attempt/'current.json').read_text())
            if damage=='pointer-corrupt': (attempt/'current.json').write_text('broken')
            elif damage=='pointer-missing': (attempt/'current.json').unlink()
            else:
                (attempt/pointer['revision']/'raw.json').write_text('{}')
                if damage=='both-revisions-corrupt':
                    (attempt/pointer['previousRevision']/'raw.json').write_text('{}')
            run=subprocess.run([str(binary),str(case),'crash-read'],capture_output=True,text=True)
            expected=2 if damage in ['pointer-corrupt','pointer-missing'] else 1
            good=(run.returncode==2 and 'LOAD_ERROR' in run.stdout) if damage=='both-revisions-corrupt' else (run.returncode==0 and f'SNAPSHOT checkpoint {expected} true' in run.stdout)
            crashes.append({'id':damage,'status':'PASS' if good else 'FAIL',
                            'expected':'throws, no readable revision' if damage=='both-revisions-corrupt' else expected,
                            'recovered':run.stdout.strip(),'exitCode':run.returncode})
        (output/'crash-cases.json').write_text(json.dumps(crashes,indent=2))
        print('Crash boundaries:',json.dumps(crashes),flush=True)
        metrics=[]
        if not args.skip_benchmarks:
            scenarios=[('moving',seconds) for seconds in [1,5,10,20]] + [('three',seconds) for seconds in [1,5,10,20]]
            if args.stress:
                scenarios += [('preparation',600),('guidance',300),('rest',600),('stationary',300),('moving',660),('loss',660),('three',600)]
            for scenario,seconds in scenarios:
                case=output/f'bench-{scenario}-{seconds}'; case.mkdir()
                started=time.monotonic()
                try:
                    run=subprocess.run([str(binary),str(case),'benchmark',scenario,str(seconds)],capture_output=True,text=True,timeout=180)
                    files=list(case.glob('metric-*.json'))
                    row=json.loads(files[0].read_text()) if files else {'scenario':scenario,'seconds':seconds,'status':'FAIL','output':run.stderr[-3000:]}
                    expected_raw = 0 if scenario in ['preparation','guidance','rest'] else seconds*30*(3 if scenario=='three' else 1)
                    expected_builds = 1 if scenario=='three' else 0
                    expected_writes = 3 if scenario=='three' else (0 if expected_raw==0 else 1)
                    row['status'] = 'PASS' if (run.returncode == 0 and row.get('rawCount') == expected_raw
                        and row.get('builds') == expected_builds and row.get('writes') == expected_writes) else 'FAIL'
                except subprocess.TimeoutExpired:
                    row={'scenario':scenario,'seconds':seconds,'status':'NOT TESTED','reason':'180-second subprocess wall-time limit; no result'}
                row['subprocessWallSeconds']=time.monotonic()-started; metrics.append(row)
                (output/'metrics.json').write_text(json.dumps(metrics,indent=2))
                print('METRIC',json.dumps(row),flush=True)
        cases=json.loads((output/'cases.json').read_text())
        failures=sum(x.get('status')=='FAIL' for x in cases+crashes+metrics)
        print(f'Artifacts: {output}; confirmed failures: {failures}')
        if args.strict and failures: raise SystemExit(1)


if __name__=='__main__': main()
