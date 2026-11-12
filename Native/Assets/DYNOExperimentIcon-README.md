# 개인화 A/B 실험 아이콘

기존 DYNO EXP의 3-layer visionOS 아이콘을 재사용한다. 사용자 DYNO 로고와 파란 blueprint 배경, EXP 배지를 보존했다.

- 원본 기록: DYNO 프로토타입 `Assets/Dyno/Branding/Generated/EXP/AppIcon.solidimagestack`; X/Z 실험의 동일 카탈로그에서 복사했다.
- 생성 도구: MustafaNatur/blueprint, commit `400e45e1fa6176b10251a415cdc4885f0da03c7e`. MIT 고지는 `DYNOExperimentIcon-LICENSE.txt`에 보존한다.
- 아이콘은 Xcode의 Experiment 구성에서 선택한다. `DYNO_PERSONALIZED=1`은 앱 이름/Bundle ID에만 영향을 주며 Release 아이콘은 정식 3D 로고로 고정한다.
- Debug는 이 blueprint 배경/로고를 재사용하고 별도 DEV 배지를 사용한다.
- [팀원 빌드 절차](../../Docs/BUILD-ICONS.md).
