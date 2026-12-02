개발 보조 도구

Invoke-UnityVerification.ps1
  Assets, Packages, ProjectSettings, ARTIST를 임시 프로젝트에 복사한다.
  별도 저장 경로로 실행하며 콘솔에 임시 경로를 출력한다.
  예시  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Baseline
  성능  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Performance
  던전  pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Dungeon
  항목별 명령과 검사 범위는 Docs/Maintenance/작업_검증.md에서 확인한다.

Unity 에디터 밖에서 실행하는 개발 보조 도구다.
