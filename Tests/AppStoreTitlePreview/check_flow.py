#!/usr/bin/env python3
"""Exercise production title routing in the isolated simulator app (fake services)."""
import argparse
import json
from pathlib import Path
import subprocess
import time

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--app', type=Path, required=True)
p.add_argument('--device', required=True)
a = p.parse_args()
bundle = 'com.supervision.AppStoreTitlePreviewQA'

def sim(*args, check=True):
    return subprocess.run(['xcrun', 'simctl', *args], check=check,
                          capture_output=True, text=True, timeout=45)

sim('terminate', a.device, bundle, check=False)
sim('install', a.device, str(a.app))
container = Path(sim('get_app_container', a.device, bundle, 'data').stdout.strip())
events_file = container / 'Documents/qa-flow-events.json'
# None means the menu may appear before an explicit action, but is not required.
cases = [
    ('empty', ['--empty'], 1, 0, False),
    ('slow-empty', ['--empty', '--slow-store'], 1, 0, False),
    ('existing', [], 0, 0, True),
    ('slow-existing', ['--slow-store'], 0, 0, True),
    ('denied-empty', ['--empty', '--permission-denied'], 0, 0, False),
    ('denied-existing', ['--permission-denied'], 0, 0, False),
    ('read-error', ['--store-error'], 0, 0, False),
    ('play', ['--play'], 0, 1, None),
    ('repeat-play', ['--play', '--repeat-play'], 0, 2, None),
    ('remeasure', ['--remeasure'], 1, 0, None),
    ('invalid-at-launch', ['--play', '--invalid-at-launch'], 0, 0, None),
]
results = {}
for name, flags, measurements, games, menu in cases:
    sim('terminate', a.device, bundle, check=False)
    events_file.unlink(missing_ok=True)
    sim('launch', a.device, bundle, *flags)
    # A cold simulator launch can take longer than the query itself. Wait for
    # the production view to start before timing query/observation transitions.
    deadline = time.monotonic() + 30
    while not events_file.exists() and time.monotonic() < deadline:
        time.sleep(0.25)
    assert events_file.exists(), (name, 'Preview did not start within 30 seconds')
    # Allow query latency, SwiftUI observation, and duplicate transitions.
    time.sleep(5)
    events = json.loads(events_file.read_text())
    assert events.count('measurement') == measurements, (name, events)
    assert events.count('game:one') == games, (name, events)
    assert not any(e.startswith('game:') and e != 'game:one' for e in events), (name, events)
    if menu is not None:
        assert ('menu' in events) == menu, (name, events)
    if name in ('play', 'repeat-play', 'invalid-at-launch'):
        assert events.count('load:one') == (games or 1), (name, events)
        assert 'load:two' not in events, (name, events)
    results[name] = events
    print('PASS', name, events, flush=True)
out = Path(__file__).resolve().parents[1] / 'Artifacts/AppStoreTitlePreview'
out.mkdir(parents=True, exist_ok=True)
(out / 'flow-checks.json').write_text(json.dumps(results, indent=2))
print('PASS: all 11 title routing scenarios (services stubbed; no physical tracking)')
