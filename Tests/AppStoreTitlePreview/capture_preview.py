#!/usr/bin/env python3
"""Capture the isolated title QA app without touching production app data."""
import argparse
import json
from pathlib import Path
import subprocess
import time

p = argparse.ArgumentParser()
p.add_argument('--app', type=Path, required=True)
p.add_argument('--device', required=True)
p.add_argument('--audit', action='store_true', help='Capture pre-game panels and large text layouts')
p.add_argument('--case', action='append', dest='case_names', help='Capture only these case names')
p.add_argument('--language', choices=['ko', 'en'], help='Override language in the isolated QA app')
a = p.parse_args()
out = Path(__file__).resolve().parents[1] / 'Artifacts/AppStoreTitlePreview'
out.mkdir(parents=True, exist_ok=True)
bundle = 'com.supervision.AppStoreTitlePreviewQA'

def sim(*args, check=True):
    return subprocess.run(['xcrun', 'simctl', *args], check=check, capture_output=True, text=True, timeout=45)

sim('terminate', a.device, bundle, check=False)
sim('install', a.device, str(a.app))
cases = [
    ('01-first-launch', ['--empty']),
    ('02-measurement-list', ['--picker']),
    ('03-selected-measurement', ['--picker', '--selected']),
    ('09-measurement-delete-menu', ['--picker', '--selected', '--delete-menu']),
    ('10-measurement-delete-confirm', ['--picker', '--selected', '--delete-confirm']),
    ('11-measurement-delete-all-confirm', ['--picker', '--delete-all-confirm']),
    ('12-measurement-menu-no-selection', ['--picker', '--delete-menu']),
    ('00-menu-with-measurement', [])
]
if a.audit:
    cases = [
        ('14-title-compact', []),
        ('15-settings-compact', ['--settings']),
        ('16-title-permission-denied', ['--permission-denied']),
        ('17-title-tutorial-navigation', ['--tutorial']),
        ('18-large-text-picker', ['--picker', '--selected', '--large-type']),
        ('19-large-text-title', ['--large-type']),
        ('20-large-text-tutorial', ['--tutorial', '--large-type']),
        ('21-game-preparation', ['--preparation']),
        ('22-large-text-preparation', ['--preparation', '--large-type']),
        ('23-splash', ['--splash']),
        ('24-startup-permission', ['--permission-wait']),
        ('25-large-text-settings', ['--settings', '--large-type']),
        ('26-title-empty-guidance', ['--empty']),
    ]
layouts = {}
if a.case_names:
    selected = set(a.case_names)
    assert selected <= {name for name, _ in cases}, 'Unknown capture case'
    cases = [(name, args) for name, args in cases if name in selected]
for name, args in cases:
    if a.language:
        args = args + ['--english' if a.language == 'en' else '--korean']
        name += '-' + a.language
    sim('terminate', a.device, bundle, check=False)
    sim('launch', a.device, bundle, *args)
    time.sleep((16 if name.startswith(('14-title-compact', '16-title-permission-denied')) else 8) if a.audit else 4)
    sim('io', a.device, 'screenshot', str(out / (name + '.png')))
    container = Path(sim('get_app_container', a.device, bundle, 'data').stdout.strip())
    layout = container / 'Documents/qa-layout.json'
    if layout.exists():
        layouts[name] = json.loads(layout.read_text())
    print('Captured', name, flush=True)
if layouts:
    layout_file = out / ('audit-layouts.json' if a.audit else 'layouts.json')
    if a.case_names and layout_file.exists():
        previous = json.loads(layout_file.read_text())
        previous.update(layouts)
        layouts = previous
    layout_file.write_text(json.dumps(layouts, indent=2))
