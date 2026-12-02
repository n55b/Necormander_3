using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 에디터에서 CameraSettingsSO 를 열린 씬 카메라에 자동 반영한다.
///  - 에디터 시작 / 스크립트 리로드 / 씬 열기 시 적용
///  - CameraSettings 에셋 값을 바꾸면 즉시 적용
/// 씬 파일에는 따로 저장하지 않아도 된다 (열 때마다, 플레이할 때마다 다시 적용됨).
/// 카메라·화면 수치는 제작실 게임 콘텐츠 > 화면·연출 > 화면, 렌즈·PPU는 Sunyunie Panel > 화면에서 고친다.
/// 옛 메뉴 '카메라 설정 열기'·'Apply Camera Settings To Open Scenes'는 2026-12-02 퇴역했다(이관 계획 부록 F).
/// </summary>
[InitializeOnLoad]
static class CameraSettingsApplierEditor
{
    static CameraSettingsApplierEditor()
    {
        EditorSceneManager.sceneOpened -= OnSceneOpened;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        CameraSettingsSO.Changed -= ApplyAll;
        CameraSettingsSO.Changed += ApplyAll;
        EditorApplication.delayCall += ApplyAll;
    }

    static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
        => CameraSettingsApplier.ApplyToScene(scene);

    static void ApplyAll()
    {
        CameraSettingsApplier.ApplyToAllLoadedScenes();
        SceneView.RepaintAll();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }
}
