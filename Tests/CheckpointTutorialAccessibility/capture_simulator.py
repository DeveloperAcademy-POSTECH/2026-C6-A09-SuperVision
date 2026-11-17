#!/usr/bin/env python3
"""Capture complete compositor frames; visionOS XCTest app crops can be incorrect."""
import argparse
from pathlib import Path
import subprocess
import time

p = argparse.ArgumentParser()
p.add_argument("device", help="Dedicated, booted Vision Pro Simulator UUID")
p.add_argument("output", type=Path)
p.add_argument("--settle-seconds", type=float, default=20,
               help="Allow the visionOS launch placeholder to disappear before capture")
p.add_argument("--case", action="append", dest="selected_cases",
               help="Capture only the named case; repeat to select multiple cases")
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
cases = [
    ("default-page-1", []),
    ("default-page-2", ["--page2"]),
    ("default-page-3", ["--page3"]),
    ("largest-text-page-1", ["--large"]),
    ("largest-text-page-3", ["--large", "--page3"]),
]
for name, arguments in cases:
    if a.selected_cases and name not in a.selected_cases:
        continue
    subprocess.run(["xcrun", "simctl", "launch", "--terminate-running-process",
                    a.device, "com.supervision.TutorialQA", *arguments], check=True)
    time.sleep(a.settle_seconds)
    subprocess.run(["xcrun", "simctl", "io", a.device, "screenshot",
                    str(a.output / (name + ".png"))], check=True)
