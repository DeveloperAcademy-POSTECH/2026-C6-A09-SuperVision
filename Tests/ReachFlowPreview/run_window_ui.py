"""Capture actual production SwiftUI exception screens in the synthetic QA app.

Uses real session/coordinator/store actions and injected media/disk failures.
Not a Vision Pro tracking test, and not UI gesture automation.
"""
import argparse
import json
import shutil
import subprocess
import time
from pathlib import Path


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--app-output',type=Path,required=True)
    p.add_argument('--output',type=Path,required=True)
    p.add_argument('--device',required=True)
    a=p.parse_args();out=a.output.resolve();out.mkdir(parents=True,exist_ok=False)
    bundle='com.supervision.ReachFlowPreviewQA'
    def sim(*args,check=True):
        return subprocess.run(['xcrun','simctl',*args],capture_output=True,text=True,check=check)
    sim('terminate',a.device,bundle,check=False)
    sim('install',a.device,str(a.app_output.resolve()/'ReachFlowPreview.app'))
    documents=Path(sim('get_app_container',a.device,bundle,'data').stdout.strip())/'Documents'
    for name in ['ui-case.txt','ui-ack.txt','ui-result.json']:
        (documents/name).unlink(missing_ok=True)
    sim('launch',a.device,bundle,'--flow-preview-ui-cases')
    seen=[];started=time.monotonic()
    while time.monotonic()-started<240:
        current=documents/'ui-case.txt'
        if current.exists():
            name=current.read_text()
            if name not in seen:
                sim('io',a.device,'screenshot',str(out/(name+'.png')))
                seen.append(name);(documents/'ui-ack.txt').write_text(name)
                print('Captured actual SwiftUI:',name,flush=True)
        result=documents/'ui-result.json'
        if result.exists():
            data=json.loads(result.read_text())
            shutil.copy2(result,out/'ui-result.json')
            shutil.copy2(documents/'ui-layout.json',out/'ui-layout.json')
            shutil.copy2(documents/'preview-trace.json',out/'preview-trace.json')
            (out/'screens.json').write_text(json.dumps(seen,indent=2)+'\n')
            print(json.dumps(data,ensure_ascii=False),flush=True)
            if data['status']!='PASS':raise RuntimeError(data.get('error','UI checks failed'))
            expected={'welcome','affected-side','head-reference','left-hand-check','left-horizontal-guide','video-failure','left-horizontal-measuring','tracking-loss','rest','manual-next-guide','right-hand-check','save-failure','retry-saving','retry-success'}
            expected |= {hand+'-'+plane+'-'+phase for hand in ['left','right'] for plane in ['horizontal','frontal','sagittal'] for phase in ['guide','preparing','measuring']}
            expected |= {'visualization-a','visualization-b'}
            assert set(seen)==expected,(set(seen),expected)
            return
        time.sleep(0.2)
    sim('io',a.device,'screenshot',str(out/'timeout.png'))
    raise RuntimeError('UI case timeout; inspect actual screenshot/trace')


if __name__=='__main__':main()
