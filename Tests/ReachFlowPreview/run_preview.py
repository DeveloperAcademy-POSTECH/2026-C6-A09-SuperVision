"""Install/run the explicitly labelled QA app; record real Simulator output, never rendered mock frames."""
import argparse,json,os,shutil,signal,subprocess,time
from pathlib import Path

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--app-output',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--device',required=True);p.add_argument('--record',action='store_true');p.add_argument('--native-spatial',action='store_true');a=p.parse_args()
    out=a.output.resolve();out.mkdir(parents=True,exist_ok=False)
    app=a.app_output.resolve()/'ReachFlowPreview.app';bundle='com.supervision.ReachNativeSpatialPreviewQA' if a.native_spatial else 'com.supervision.ReachFlowPreviewQA'
    def run(*args,check=True):return subprocess.run(['xcrun','simctl',*args],capture_output=True,text=True,check=check)
    run('install',a.device,str(app));run('terminate',a.device,bundle,check=False)
    container=Path(run('get_app_container',a.device,bundle,'data').stdout.strip());documents=container/'Documents'
    # Only this QA target's synthetic outputs are reset for a fresh replay.
    for file in ['preview-result.json','preview-trace.json']:
        (documents/file).unlink(missing_ok=True)
    recorder=None;log=None
    try:
        if a.record:
            log=(out/'recording.log').open('w')
            recorder=subprocess.Popen(['xcrun','simctl','io',a.device,'recordVideo','--codec=h264',str(out/'reach-flow-simulator.mp4')],stdout=log,stderr=subprocess.STDOUT)
            time.sleep(2)
        launched=run('launch',a.device,bundle,'--flow-preview-autoplay')
        (out/'launch.txt').write_text(launched.stdout)
        print('Launched real QA application in Simulator; inputs synthetic.',flush=True)
        start=time.monotonic()
        while time.monotonic()-start<180:
            final=documents/'preview-result.json'
            if final.exists():
                result=json.loads(final.read_text());time.sleep(6)
                for file in ['preview-result.json','preview-trace.json']:
                    shutil.copy2(documents/file,out/file)
                run('io',a.device,'screenshot',str(out/'final-result.png'))
                print(json.dumps(result,ensure_ascii=False),flush=True)
                assert result['schemaVersion']==2 and result['measurementProtocol']=='affected-three-plane-v1'
                assert result['unaffectedSaved'] and result['unaffectedPoints']>0 and result['unaffectedAttempt']!=result['affectedAttempt']
                assert result['leftRoutes']==0 and result['rightRoutes']==3
                assert result['saved'] and result['requests']==3 and result['workspaceBuilds']==2
                assert result['automaticReasons']==['automaticRoundTrip']*3
                return
            time.sleep(1)
        if (documents/'preview-trace.json').exists():shutil.copy2(documents/'preview-trace.json',out/'preview-trace.json')
        run('io',a.device,'screenshot',str(out/'timeout.png'))
        raise RuntimeError('No three-automatic final within 180s; inspect actual screenshot/trace')
    finally:
        if recorder:
            recorder.send_signal(signal.SIGINT)
            try:recorder.wait(timeout=20)
            except subprocess.TimeoutExpired:recorder.terminate();recorder.wait(timeout=5)
        if log:log.close()

if __name__=='__main__':main()
