# 기획 값 픽스처

`Invoke-UnityVerification.ps1 -DataOverlay Tools/Verification/DesignerValues`가 격리 복사본의 DATA를 복사한 직후 이 폴더의 `DATA`를 덮어쓴다. 기획자가 값을 저장해 둔 상태에서도 검사가 원본 에셋 값을 가정하지 않는지 본다.

- 값은 모두 원본 에셋(프리팹·SO)과 다르다. 같으면 거짓 실패를 잡지 못한다.
- 키는 `ProjectPlayerTuning.Knobs`(BALANCE/PLAYER)와 `ProjectParameters` 칸 이름만 쓴다. 없는 키는 경고 뒤 건너뛰어 거짓 PASS가 된다.
- 폴더 이름은 `ProjectParameterBindings.Group(경로)/<.meta GUID>`다: `BALANCE/STATUS` = `Resources/Settings/StatusBalance.asset`, `PRESENTATION/CAMERA` = `Resources/CameraSettings.asset`, `AUDIO/CUES` = `SOData/Sound/PlayerAttackSoundData.asset`.
- `BALANCE/PLAYER/melee.json`은 파일째 바뀌므로 실제 DATA의 다른 키도 함께 둔다.
