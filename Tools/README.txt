개발 보조 도구

Invoke-UnityVerification.ps1
  Assets, Packages, ProjectSettings, ARTIST, DATA를 임시 폴더의 격리 복사본 NecromanderVerification-<RunId>에 미러링한다. 복사본의 Library는 다음 실행이 재사용한다.
  복사본이 %TEMP% 아래라 저장소 센스가 패키지 파일을 지울 수 있다. 실행 전에 .meta 짝이 빠진 Library/PackageCache 패키지 폴더를 지워 Unity가 다시 풀게 한다.
  검증용 회사명·제품명으로 저장 데이터와 PlayerPrefs를 분리하고 콘솔에 복사본 경로를 출력한다. 모든 스위트 시작 전에 루트 Legacy의 실행 확장자와 .claude/settings.json의 폴더별 읽기 거부를 검사한다.
  예시  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Baseline
  성능  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Performance
  던전  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Dungeon
  기획 값  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Presentation,Workshop -DataOverlay Tools/Verification/DesignerValues
        (-DataOverlay는 복사본 DATA 위에 <폴더>/DATA를 덮는다. 검사가 원본 에셋 값을 가정하지 않는지 본다.)
  항목별 명령과 검사 범위는 Docs/Maintenance/작업_검증.md에서 확인한다.

Build-VectorUi.py
  ARTIST/UI/Vector의 SVG를 Assets/Resources/UI/VectorUiCatalog.asset 메시로 변환한다.
  Unity의 VectorUiSourceSync가 SVG 저장과 Sunyunie Panel 아트 탭의 벡터 UI 다시 빌드 때 실행한다. Python 패키지 설치는 ARTIST/README.md에 있다.

Verification
  RenderBudget·CombatPolish 스위트가 검사용 Windows 플레이어에 쓰는 도구다.
  Build-GpuTimer.ps1  PixelGpuTimer.cpp로 D3D11 타임스탬프 플러그인을 격리 복사본에 빌드한다.
  Invoke-PixelRenderPlayer.ps1  출력과 프레임 시간을 측정한다.
  Invoke-CrowdMatrix.ps1  장면 전환·층 진행·광역 처치·혼전을 측정한다.
  Compare-CombatPolish.ps1  전후 측정의 장치·표본을 검증해 CSV로 비교한다. 스위트가 부르지 않아 직접 실행한다.
        machine-load.txt가 noisy=True인 실행과 기준 구간(-Canary)이 1.10배 넘게 느린 실행은 거부한다.
  두 측정 스크립트는 실행마다 결과 폴더의 machine-load.txt에 CPU·GPU 부하를 한 줄 쓴다.
  개발 판 계수  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite CombatPolish -DevelopmentBench
        (Builds/PixelBenchDev 개발 판으로 할당 바이트·프로파일러 마커·Instantiate 수를 센다. RenderBudget·CombatPolish와만 쓴다.)
  DesignerValues  -DataOverlay용 픽스처. 플레이어 근접·대쉬, 상태이상, 카메라, 공격 소리를 원본과 다른 값으로 저장한 DATA다.
