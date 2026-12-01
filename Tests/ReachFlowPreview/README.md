# 양팔 연속 측정 시뮬레이터 검증

검증 앱은 실제 측정 화면과 상태 로직에 합성 머리·손 입력을 공급합니다. RealityKit으로 공, 안내 패널, 관측 궤적을 표시하고 별도 앱 컨테이너에 측정 파일을 저장합니다.

```sh
python3 Tests/ReachFlowPreview/check_native_trail.py
python3 Tests/ReachFlowPreview/build_preview.py --native-spatial --output /tmp/ReachSwift-build
python3 Tests/ReachFlowPreview/run_preview.py --native-spatial --app-output /tmp/ReachSwift-build --output /tmp/ReachSwift-run --device <visionOS-Simulator-UDID> --record
```

완료 후 `preview-result.json`에서 팔별 연속 측정 1회와 v4 최종 저장을 확인합니다. `preview-trace.json`에서 시간순 상태 전환을 확인할 수 있습니다.

- `python3 Tests/check_reach_check_flow.py`는 음성 게이트, 공·체크 표시, 궤적 누락 시 팔별 재측정, 비교값 저장과 게임 증폭 연결을 검증합니다.
- `python3 Tests/check_reach_data_flow.py`는 중간 저장과 최종 저장, 쓰기 실패·동시 재시도, 읽기 전용 기록 조회를 검증합니다.
- `python3 Tests/check_unaffected_reach.py`는 보관된 합성 v2·v3 파일을 확인합니다. `--output`은 Unity 판독기 테스트에 넘길 JSON을 풉니다.
