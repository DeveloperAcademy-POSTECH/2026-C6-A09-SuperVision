# 시선 기반 진행 표시 (#91)

선행: #68 / PR #84, 로컬 기반 417949b. 브랜치 feat/#91-minimap-hover-progress. 기존 PR의 게임 화면 검증과 분리한다.

## 확정 표시 요구

평소 디오라마/경로/화살표만 유지하고, 미니맵 또는 오른쪽 정보 영역을 바라보면 디오라마 오른쪽 고정 지점에서 나오는 연결선·등반 아이콘·Montserrat 퍼센트를 표시한다. 라벨과 연결선은 화살표 이동에 따라 흔들리지 않는다(2026-11-04 사용자 승인 단순화). 정상 동작이 연결된 뒤 기존 하단 퍼센트를 제거한다. 표시0.3초/숨김0.45초 지연과0.2초 디졸브는 초기 실험값이다.

## 구현된 프로토타입

Native/AppUI/MinimapProgressCallout.swift: 실제 SwiftUI 시스템 hoverEffectGroup·opacity animation 사용. 눈 좌표/콜백으로 상태를 읽지 않는다. 입력 progress(0–1, 비정상값0), mapSize를 받는다. 연결점은 mapSize 오른쪽 가장자리의 높이45%에 고정하며 화살표 좌표 입력은 제거했다. 우측 고정 라벨/연결선/동작 줄이기/접근성 값 포함. figure.climbing은 후보 심볼이며 디자이너 글리프와 동일성은 아직 미확정이다.

Native/Assets/MinimapFonts: 제공 zip의 Montserrat-SemiBold.ttf와 OFL.txt. 빌드 후처리가 앱 Resources에 폴더로 등록하며 CoreText로 한 번 등록한다. SwiftUI Preview에 배치 확인용 평면이 있다. 이 평면은 실제 디오라마가 아니다.

## 현재 플랫폼 연결 제한

Apple의 CustomHoverEffect는 SwiftUI View에서 추가 정보를 공개하는 효과를 지원한다. 반면 설치된 XRSimulator27.0 SDK의 CompositorServices TrackingArea.HoverEffect는 automatic만 공개한다. Apple Metal 예제도 trackingAreasTextures에 draw-call ID를 써 시스템 강조를 수행하며 임의 UIKit/Unity 상태 변경이나 투명도 공개 콜백을 제공하지 않는다.

현재 Unity visionOS 패키지의 UnityCompositorSpace.swift는 LayerRenderer를 UnityVisionOSCompositorBridge로 넘기며 시스템 tracking area 연결 코드가 없다. 따라서 trackingAreasFormat만 활성화해도 이 요구가 구현되지 않는다. 패키지 캐시/Unity 내부 렌더러를 추측해서 수정하지 않았다.

남은 기술 작업: SwiftUI 표시 계층을 Unity 미니맵과 같은 공간에 유지하는 지원 가능한 호스팅 경로 검증. 별도 떠다니는 창을 붙이는 것만으로 완료로 보지 않는다. 머리 방향이나 핀치를 시선 호버로 대체하지 않는다. 연결 전에는 본게임의 하단 진행률을 제거하지 않아 정보 손실을 막는다.

## 검증 및 다음 단계

- Swift 컴파일/폰트 리소스 자동 등록 및 Debug/Release 빌드로 기반 검증.
- Simulator 실행/설치/녹화는 다른 대화 사용이 끝난 뒤 사용자 요청 시에만 한다.
- 실제 hover 활성 범위, 숫자로 시선 이동 시 유지, 디졸브, 공간 좌표 일치, 양안 시차는 미검증.
- #91은 진행 중이며 본게임 적용 완료 또는 이슈 완료가 아니다.

공식 근거:
- https://developer.apple.com/videos/play/wwdc2024/10152/
- https://developer.apple.com/documentation/compositorservices/rendering_hover_effects_in_metal_immersive_apps

## 2026-11-04 검사 기록

SwiftUI 컴파일 검사(visionOS Simulator SDK27, 최소2.0), 새 일반 Unity export 및 반복 후처리 검사 통과. 전체 새 IL2CPP 재컴파일은 비용 때문에 중단하고 변경 없는417949b 게임 코드의 기존 export에 최신 후처리를 적용해 네이티브 변경을 재검증했다. 후처리 후 Unity 종료가 지연되어 이 작업의 프로세스만 종료했다. Debug/Release 빌드 및 두 앱 번들의 폰트 원본 일치 확인 통과. 폰트 내부 PostScript 이름 Montserrat-SemiBold 확인. Simulator 설치/실행 및 실제 호버 검증은 수행하지 않았다.

## 2026-11-04 Simulator 검증 시도

사용자가 자동 검증 후 성공하면 다음 연결 단계 진행을 요청했다. 제품 SwiftUI 원본을 그대로 컴파일하는 별도 com.SuperVision.DynoHoverProbe 앱(고정39%, 배치 확인용 초록 평면)을 미니맵 검증 기기에 설치·실행했다. 앱 실행 및 선/숫자가 숨겨진 초기 화면을 직접 확인했다. 실제 디오라마/게임 연결 검증이 아니다.

CUA의 AX 선택/창 전환/스크린샷은 동작하나 포인터 좌표 입력은 noWindowsAvailable(-10005)로 실패했다. 앱 재선택·창 활성화·작은 별도 창 전환 후에도 같은 오류가 반복되어 호버 진입/유지/이탈·디졸브 검증은 미완료다. hover 상태를 코드로 강제하여 성공으로 대체하지 않았다. 사용자가 지정한 성공 조건을 만족하지 못했으므로 공간 연결 단계로 진행하지 않았다. 다른 기기 종료/서비스 재시작·기존 게임 앱 교체 없음. 프로토타입은 실행 상태로 남겼다.

## 2026-11-04 사용자 호버 확인 및 본게임 적용 검토

검증 평면 자체를 그룹의 호버 대상으로 포함하도록 수정한 테스트 앱을 빌드·재설치했다. 사용자가 스크린샷으로 선/등반 아이콘/39% 공개를 보여주고 마우스 호버가 잘 된다고 확인했다. 버튼 클릭 카운터는 증가하지 않았다는 별도 보고가 있다. 이는 시뮬레이터에서 사용자 조작으로 확인한 창형 SwiftUI 효과이며 에이전트 자동 조작 성공이나 게임 연결 성공이 아니다.

본게임 적용 요청에 따라 공개 SDK를 추가 확인했다. CompositorLayer.overlay는 실제 SDK27 타입 검사에서 존재하지 않는 멤버로 거절됐다. CompositorContent의 환경/생명주기 확장은 일반 SwiftUI View를 직접 중첩하는 기능이 아니다. UIWindowSceneGeometryPreferencesVision에는 크기/크기 제한/리사이즈 설정만 있어 Unity 월드 포즈를 창 위치로 쓰는 경로가 없다. 이 확인은 모든 우회 구현의 불가능성을 증명하지 않지만 현재 구현에서 바로 연결할 수 있다는 주장을 뒷받침하지 않는다.

구체적인 후보: 미니맵만 별도 네이티브3D 볼륨으로 이전하고 Unity의 승인된 진행률을 전달한다. 디오라마/화살표와 SwiftUI attachment를 같은 RealityView 안에 두고 위치를 맞춘다. 코스/손/등반은 Unity에 유지한다. 단, 시스템 창 배치와 이동 핸들이 기존 월드 고정 미니맵과 달라질 수 있어 사용자에게 이 변경을 확인 중이다. 기존 게임 표시는 아직 변경하지 않았다.

## 2026-11-04 고정 연결점으로 단순화

사용자는 PR #84 최신 develop 통합·검증을 새 대화로 분리하고, 현재 #91에서는 디오라마 고정 연결점으로 단순화해 각각 빌드하도록 요청했다. 별도 네이티브 볼륨으로의 전체 이전은 진행하지 않는다. 고정 연결점은 화살표 투영 추적을 없애지만 Unity 공간과 SwiftUI 호버 표면의 연결 문제를 해결한 것은 아니다. 본게임의 기존 미니맵과 하단 진행률은 연결 검증 전까지 유지한다.

검증: 고정 연결점 버전의 독립 호버 앱 컴파일·임시 서명과 일반 게임 앱의 Simulator Debug/Release 빌드가 모두 통과했다. 변경 없는 Unity 산출물은 재사용하고 변경 Swift 원본을 기존 등록 위치에 동기화하여 빌드했다. 이번 버전의 실행·호버 화면·본게임 공간 연결은 미검증이며 설치/실행하지 않았다.

## 투명 네이티브 영역 실험 (2026-11-04)

사용자 승인으로 Unity 모델은 유지하고 네이티브 RealityView attachment를 겹치는 실험을 진행한다. 실제 Metal 게임과 별도 네이티브 볼륨의 동시 실행을 확인했다. `Entity.transformMatrix(relativeTo: .immersiveSpace)`는 nil이었으나 `RealityViewContent.transform`의 SwiftUI immersive 변환은 global 변환과 다른 값을 반환했다. 이것만으로 게임과의 정렬 성공을 주장하지 않는다.

MinimapHoverVolume은 Unity 미니맵의 앞쪽 bounds 평면과 실제 진행률을 받아 SwiftUI immersive 포인트↔RealityKit 미터로 변환한다. 전체 볼륨을 불투명하게 그리지 않고 기존 callout의 투명 호버 영역만 사용한다. 루트 바운드가 볼륨을 벗어나거나 데이터가 오래되면 표시하지 않는다. 1.5m 볼륨 크기는 검증용 초기값이며 확정 UX가 아니다. 공개 clipping margins는 바깥에서 입력을 받지 못하므로 이 기능으로 영역을 늘리지 않는다.

실험 인수: `-DYNO.Minimap.nativeHover YES`. 기본 꺼짐이며 Unity 하단 퍼센트를 유지한다. 실제 호버·좌표 일치·이동 및 재시작·가상 장갑 가림 확인은 아직 완료되지 않았다.


### 본게임 동시 실행 결과 — 공간 배치 미통과

전용 Simulator에서 Unity Metal 게임과 네이티브 볼륨을 함께 실행했다. 1.5m 볼륨의 기본 배치와 `utilityPanel` 배치를 각각 시험했으나, 변환된 callout 바운드가 볼륨의 입력 범위를 벗어났다. 기본 배치의 로컬 z 범위는 약 2.49–2.69m, utilityPanel은 약 2.09–2.29m였고 볼륨의 z 범위는 0–1.5m였다. y도 일부 벗어났다. 가드가 해당 attachment를 숨겼으므로 실제 투명 표면 호버·미니맵 정렬·가상 장갑 가림은 검증하지 못했다.

이 결과는 모든 네이티브 배치 방법의 불가능성을 뜻하지 않는다. 현재 시험한 크기와 시스템 배치에서는 기존 Unity 미니맵 위치를 그대로 덮지 못했다는 제한이다. 미니맵 위치를 임의로 옮기거나 사용자에게 수동 배치를 요구하는 UX는 도입하지 않았다. 기능은 계속 기본 꺼짐이다. 진단용 `-DYNO.Minimap.showHoverBounds YES`는 표면을 초록색으로 그리지만 범위 가드를 우회하지 않는다.

새 Unity 일반 export와 후처리 반복 검사, 최종 일반 Simulator Debug/Release 빌드 통과. 자동 게임 진입은 생성된 검증 사본에만 잠시 넣었다가 최종 빌드 전에 제거했다. 실기기 검증 없음. Metal 게임/네이티브 볼륨 동시 실행의 짧은 진단 녹화는 C6 `output/hover91/metal-native-spatial-probe-short.mp4`이며 호버 성공 영상이 아니다.
