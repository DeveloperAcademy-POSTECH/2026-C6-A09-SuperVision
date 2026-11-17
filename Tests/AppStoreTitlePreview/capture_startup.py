"""Capture the real startup transition with a delayed, isolated permission service."""
import argparse
import json
from pathlib import Path
import signal
import subprocess
import time

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--app', type=Path, required=True)
p.add_argument('--device', required=True)
p.add_argument('--output', type=Path, required=True)
p.add_argument('--expect-stable', action='store_true')
p.add_argument('--immediate-permission', action='store_true')
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
bundle = 'com.supervision.AppStoreTitlePreviewQA'

def sim(*args, check=True):
    return subprocess.run(['xcrun', 'simctl', *args], check=check,
                          capture_output=True, text=True, timeout=45)

sim('terminate', a.device, bundle, check=False)
sim('install', a.device, str(a.app))
container = Path(sim('get_app_container', a.device, bundle, 'data').stdout.strip())
history = container / 'Documents/qa-startup-layouts.json'
if history.exists():
    history.unlink()  # Only this isolated QA bundle's previous trace.
with (a.output / 'recording.log').open('w') as log:
    recording = subprocess.Popen(['xcrun', 'simctl', 'io', a.device, 'recordVideo',
                                  '--codec=h264', str(a.output / 'startup.mp4')],
                                 stdout=log, stderr=log)
    try:
        time.sleep(1)
        launch_args = ['--startup', '--empty']
        if not a.immediate_permission:
            launch_args.append('--permission-delay')
        sim('launch', a.device, bundle, *launch_args)
        deadline = time.monotonic() + 30
        while not history.exists() and time.monotonic() < deadline:
            time.sleep(0.1)
        assert history.exists(), 'The startup view did not appear'
        start = time.monotonic()
        for delay, name in [(1.5, 'splash'), (4, 'authorization'), (7, 'title')]:
            time.sleep(max(0, start + delay - time.monotonic()))
            sim('io', a.device, 'screenshot', str(a.output / (name + '.png')))
    finally:
        recording.send_signal(signal.SIGINT)
        recording.wait(timeout=30)
events = json.loads(history.read_text())
origin = events[0]['time']
for event in events:
    event['time'] = round(event['time'] - origin, 3)
(a.output / 'layouts.json').write_text(json.dumps(events, indent=2))
sizes = {(e['width'], e['height']) for e in events}
print('Startup window sizes:', sorted(sizes))
if a.expect_stable:
    assert sizes == {(960, 458)}, events
    print('PASS: splash, authorization and title keep the same window bounds')
