#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

SV_DEVICE_ID="${SV_SIMULATOR_ID:-$(xcrun simctl list devices available -j | python3 -c '
import json,sys
devices=json.load(sys.stdin)["devices"]
candidates=[(runtime,d) for runtime,items in devices.items() if "xrOS" in runtime for d in items if d.get("isAvailable")]
if not candidates: sys.exit("visionOS 시뮬레이터가 없습니다. Xcode에서 visionOS 런타임을 설치해주세요.")
booted=[item for item in candidates if item[1]["state"] == "Booted"]
def version(item):
    return tuple(int(x) for x in item[0].split("xrOS-")[-1].split("-"))
print(max(booted or candidates,key=version)[1]["udid"])
')}"
SV_STATE="$(xcrun simctl list devices -j | python3 -c 'import json,sys; data=json.load(sys.stdin); print(next(d["state"] for items in data["devices"].values() for d in items if d["udid"]==sys.argv[1]))' "$SV_DEVICE_ID")"
if [ "$SV_STATE" != "Booted" ]; then xcrun simctl boot "$SV_DEVICE_ID"; fi
xcrun simctl bootstatus "$SV_DEVICE_ID" -b
mkdir -p .build
echo "Super Vision을 빌드하고 있습니다…"
if ! xcodebuild -project SuperVision.xcodeproj -scheme SuperVision -configuration Debug \
    -sdk xrsimulator -destination "platform=visionOS Simulator,id=$SV_DEVICE_ID" \
    -derivedDataPath .build ONLY_ACTIVE_ARCH=YES CODE_SIGNING_ALLOWED=NO build > .build/simulator-build.log 2>&1; then
    tail -n 60 .build/simulator-build.log
    exit 1
fi
xcrun simctl install "$SV_DEVICE_ID" .build/Build/Products/Debug-xrsimulator/SuperVision.app
if [ "${SV_3D_DEMO:-0}" = "1" ]; then
    xcrun simctl launch --terminate-running-process "$SV_DEVICE_ID" dev.supervision.LoFi --demo-patient
else
    xcrun simctl launch --terminate-running-process "$SV_DEVICE_ID" dev.supervision.LoFi
fi
if ! open -a "Device Hub" 2>/dev/null; then
    open -a Simulator --args -CurrentDeviceUDID "$SV_DEVICE_ID"
fi
echo "실행 완료. Apple Vision Pro를 선택하고, 환자 명단 → 환자 선택 → 측정 시작 순서로 눌러보세요."
echo "첫 화면 하단 디버그 모드 → 맨 위 3D 더미 ON. 더미는 핀치 드래그로 바닥 위에서 이동합니다."
echo "더미 옆 작은 톱니바퀴 → 자세·행동 설정. 검사는 정확히 5회 후 기록 화면으로 이동합니다."
echo "메인 창을 닫았다면 디버그 패널의 '메인 화면 다시 열기'로 복구할 수 있습니다."
