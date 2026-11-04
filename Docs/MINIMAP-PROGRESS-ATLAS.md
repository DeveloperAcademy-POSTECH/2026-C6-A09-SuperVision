# Unity 진행 표시 리소스

`Assets/Resources/MinimapProgressAtlas.png`는 0–100% 정수 표시를 위한 6열×17행 아틀라스다. 각 타일은 256×112px이며 원본 크기는 1536×1904px이다. 런타임에서는 승인된 진행률에 해당하는 UV만 선택한다. 별도 텍스트 플러그인은 필요하지 않다.

- 숫자: 제공된 `Native/Assets/MinimapFonts/Montserrat-SemiBold.ttf`, 라이선스 `OFL.txt`.
- 아이콘: macOS 시스템 SF Symbol `figure.climbing`. 디자이너가 전달한 특수 글리프와 동일성은 미확정이며 Apple 플랫폼용 앱에서 사용하는 후보 아이콘이다.
- 재생성: macOS에서 `swift Tools/GenerateMinimapProgressAtlas.swift Native/Assets/MinimapFonts/Montserrat-SemiBold.ttf "DYNO unity/Assets/Resources/MinimapProgressAtlas.png"`.
- 아틀라스 임포트: NPOT 변환 없음, mipmap 없음, 압축 없음, alpha transparency, clamp, bilinear. `MinimapSurfaceBake`가 설정을 적용한다.
