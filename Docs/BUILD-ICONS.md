# visionOS 빌드 구성별 앱 아이콘 (#171)

저장소의 Unity 후처리가 모든 아이콘 리소스와 Xcode 빌드 구성을 자동 등록합니다. 개인 Mac의 환경 변수나 아이콘 생성 도구 설치가 필요하지 않습니다.

| Xcode 구성 | 아이콘 | 용도 |
| --- | --- | --- |
| Debug | 파란 blueprint + 노란 DEV 배지 | 개발/디버깅 |
| Experiment | 기존 파란 blueprint + EXP 배지 | 실험용 (기존 Release 설정 복제) |
| Release | 제공받은 연두색 3D DYNO 로고 + 어두운 배경 | 배포 |
| ReleaseForRunning / ReleaseForProfiling | Release와 동일 | Unity가 생성하는 나머지 Release 계열 |

## 팀원 사용법

1. 이 변경이 포함된 브랜치를 받고 저장소 안의 `DYNO unity` 프로젝트를 엽니다.
2. 평소처럼 visionOS Device 또는 Simulator로 Build합니다. 출력 폴더는 Git에 올리지 않습니다.
3. 개발 앱은 공용 **DYNO Development** scheme을 선택합니다. 모든 동작은 Debug 구성을 사용합니다.
   정식 앱은 기본 **Unity-VisionOS** scheme을 사용합니다. Unity 기본 Run 구성인 ReleaseForRunning과 Archive 구성인 Release는 모두 3D 로고입니다. 직접 선택하려면 `Product > Scheme > Edit Scheme`에서 구성을 바꿉니다.
4. 실험용 아이콘으로 빌드할 때는 자동 생성되는 공용 **DYNO Experiment** scheme을 선택합니다. Run·Profile·Archive 모두 Experiment 구성을 사용합니다.
5. 기존 출력은 Unity의 `Tools > SuperVision > Apply SwiftUI to Existing visionOS Export...`로 갱신한 후 Xcode에서 다시 빌드합니다. 오래된 출력의 게임 코드까지 최신화하는 기능은 아닙니다.

CLI 예시(출력 폴더에서):

```sh
xcodebuild -project Unity-VisionOS.xcodeproj -scheme Unity-VisionOS -configuration Debug -sdk xros -destination 'generic/platform=visionOS' build
xcodebuild -project Unity-VisionOS.xcodeproj -scheme 'DYNO Experiment' -configuration Experiment -sdk xros -destination 'generic/platform=visionOS' build
xcodebuild -project Unity-VisionOS.xcodeproj -scheme Unity-VisionOS -configuration Release -sdk xros -destination 'generic/platform=visionOS' build
```

서명 팀/기기는 각 팀원의 기존 Xcode 설정을 사용합니다. Unity의 Development Build와 Xcode의 Debug/Release는 서로 다른 설정입니다. 아이콘은 **최종 Xcode 구성**으로 선택하며, `DYNO_PERSONALIZED=1` 등 실험용 내보내기 옵션도 Release 아이콘을 EXP로 바꾸지 않습니다.

이 변경은 Bundle ID를 구성별로 나누지 않습니다. 같은 Bundle ID로 설치하면 기존 앱을 교체하며, 아이콘 구분만으로 세 앱이 동시에 설치되지는 않습니다. 이름·Bundle ID를 별도 지정하는 기존 실험 옵션은 유지됩니다.

## 혼동하기 쉬운 점

- 기본 Unity-VisionOS scheme의 Run은 ReleaseForRunning이므로 정식 로고가 나옵니다. DEV가 필요하면 DYNO Development를 선택합니다.
- Experiment는 기존 Release의 컴파일 설정을 재사용합니다. 별도 성능 개선 로직을 추가한 것이 아니며, 아이콘 구분 자체에 최적화가 필요한 것은 아닙니다.
- EXP 아이콘을 선택하는 것과 실험 기능을 포함하는 것은 별개입니다. 게임 내용은 Unity에서 내보낸 소스·프로필·옵션에 따라 결정됩니다.
- Unity Development Build 체크 여부가 아이콘을 직접 고르지 않습니다. 최종 Xcode 빌드 구성이 아이콘을 결정합니다.
- 세 아이콘은 앱 3개 동시 설치를 의미하지 않습니다. 같은 Bundle ID면 기존 앱을 교체합니다.

## 아이콘 비교

| Debug / DEV | Experiment / EXP | Release |
| --- | --- | --- |
| ![DEV](Images/BuildIcons/DYNODevelopmentIcon.png) | ![EXP](Images/BuildIcons/DYNOExperimentIcon.png) | ![Release](Images/BuildIcons/DYNOAppIcon.png) |

원본 카탈로그의 레이어를 정면으로 합성한 2D 참고 이미지입니다. Vision Pro 홈 화면 캡처가 아니며 시스템의 레이어 시차·크기 보정은 표현하지 않습니다.

## 원본과 수정 위치

- `Native/Assets/DYNOAppIcon.xcassets`: 사용자가 제공한 `background.png`와 `logo_3d.png`를 1024px 원본 그대로 보존한 배경/전경 레이어. 평면 `logo.png`는 릴리즈 아이콘에서 사용하지 않습니다.
- `Native/Assets/DYNODevelopmentIcon.xcassets`: 기존 blueprint 배경/로고 레이어와 코드로 작성한 `DEV.png` 배지(`Tools/generate-dev-badge.swift`로 재생성). 기존 EXP 리소스의 MIT 고지는 `DYNOExperimentIcon-LICENSE.txt`를 따릅니다.
- `Native/Assets/DYNOExperimentIcon.xcassets`: 기존 EXP 리소스.
- `DynoBuildIcons.cs`: 모든 타깃/프로젝트의 Release 설정을 Experiment 생성 시 복제하고, 앱 타깃의 아이콘을 구성별로 지정합니다. 기존 Experiment 구성이 있으면 다시 생성하지 않습니다.
- `SuperVisionVisionOSPostprocessor.cs`: 카탈로그 복사·등록 및 Info.plist의 아이콘 이름을 빌드 설정 변수로 연결합니다.

리소스나 후처리 수정 후에는 새 export 또는 Apply 후 빌드해야 합니다. 생성 Xcode 사본에서만 아이콘을 바꾸면 팀원에게 전달되지 않습니다.

## 검증

`DynoBuildIconsChecks.Run`을 disposable export에서 실행하면 실험 옵션을 켠 상태에서도 각 구성의 아이콘, 반복 Apply의 동일성을 검사합니다. 환경 변수 `DYNO_ICONS_EXPORT`에 검증용 export 절대 경로를 지정하세요. 실제 빌드 결과는 `Info.plist`의 `CFBundleIcons.CFBundlePrimaryIcon`과 `Assets.car` 생성 여부도 확인합니다. Vision Pro 홈 화면의 실물 크기·시차는 별도 착용 확인 대상입니다.
