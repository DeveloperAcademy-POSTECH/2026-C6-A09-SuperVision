"""Run real Swift automatic-completion/session/store logic with controlled inputs.
Production demo regressions, environment continuity, diagnostics and storage boundaries.
"""
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from reach_guidance_native import guidance_flags
import argparse,hashlib,json,subprocess,tempfile

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--repo',type=Path,default=Path(__file__).resolve().parents[2]);p.add_argument('--output',type=Path,required=True);p.add_argument('--ref',help='Pinned Git source revision; no checkout');a=p.parse_args()
    repo=a.repo.resolve();out=a.output.resolve();out.mkdir(parents=True,exist_ok=False)
    src=repo/'Native/AppUI/ReachMeasure'
    names=['ReachGeometry.swift','ReachEnvironment.swift','ReachWorkspace.swift','AssumedReachRegion.swift','ReachWorkspaceStore.swift','ReachMeasurementCoordinator.swift','ReachSession.swift']
    names += ['ReachBoundaryModel.swift']
    def source_path(name):
        return 'Native/SwiftCore/ReachAmplification/'+name if name == 'ReachBoundaryModel.swift' else 'Native/AppUI/ReachMeasure/'+name
    resolved=subprocess.check_output(['git','rev-parse',a.ref+'^{commit}'],cwd=repo,text=True).strip() if a.ref else None
    sources={n:subprocess.check_output(['git','show',resolved+':'+source_path(n)],cwd=repo) if resolved else (repo/source_path(n)).read_bytes() for n in names}
    if b'movementSaveRequestCount' not in sources['ReachMeasurementCoordinator.swift']:
        raise RuntimeError('Selected code has no Issue #30 data-flow policy. Use --ref <policy commit>; current branch stays untouched.')
    if b'func demoPalmPosition' not in sources['ReachSession.swift']:
        raise RuntimeError('This QA version requires the Issue #32 demo fix. Use the working tree or a revision containing that fix.')
    (out/'production-hashes.json').write_text(json.dumps({n:hashlib.sha256(sources[n]).hexdigest() for n in names},indent=2))
    (out/'source-revision.json').write_text(json.dumps({'gitSourceRef':resolved}))
    with tempfile.TemporaryDirectory(prefix='ReachAutomatic-') as temp:
        temp=Path(temp)
        for n,data in sources.items():
            code=data.decode()
            if n=='ReachSession.swift':code=code.replace('private func tick(','func tick(')
            (temp/n).write_text(code)
        files=[temp/n for n in names]
        exe=temp/'checks'
        subprocess.run(['xcrun','swiftc', *(guidance_flags(temp, repo, revision=resolved) if 'import ReachGuidanceNative' in (temp / 'ReachGeometry.swift').read_text() else []),'-O','-module-cache-path',str(temp/'cache'),*[str(x) for x in files],str(Path(__file__).with_name('AutomaticCompletionChecks.swift')),'-o',str(exe)],check=True)
        subprocess.run([str(exe),str(out)],check=True)
if __name__=='__main__':main()
