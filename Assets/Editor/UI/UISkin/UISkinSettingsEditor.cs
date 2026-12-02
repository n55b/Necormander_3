using UnityEditor;
using UnityEngine;

/// <summary>UI 스킨 설정 인스펙터: 안내 + 스킨 다시 붙이기. 모양·연출 값은 제작실이 맡아 회색이다(DesignerInspectorView, 이관 계획 P6 명세 D8·D12).</summary>
[CustomEditor(typeof(UISkinSettings))]
public class UISkinSettingsEditor : Editor
{
    private DesignerInspectorView view;

    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox(
            "모양과 연출은 제작실 > 게임 콘텐츠 > 화면·연출 > UI 스타일에서 편집합니다. 회색 칸은 여기서 바꿔도 반영되지 않습니다.\n" +
            "되돌리기는 제작실의 [원본으로]·[변경 취소]가, 에셋을 처음 값으로 돌리는 일은 Git이 맡습니다.",
            MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button(new GUIContent("인게임 UI 프리팹에 스킨 다시 붙이기", "HUD·미니맵·주머니·장착 정보·툴팁 프리팹에 빠진 스킨 부품과 연출만 붙입니다. 이미 붙은 곳의 조정값은 유지합니다. (플레이 중에는 못 누릅니다)"))
                && EditorUtility.DisplayDialog("UI 스킨", "HUD·미니맵·주머니·장착 정보·툴팁 프리팹을 열어 빠진 스킨 부품과 연출을 붙이고 저장합니다.\n이미 붙은 곳의 역할·색·배치는 유지합니다. 진행할까요?", "붙이기", "취소"))
                UISkinApplyTool.ApplyAll();
        }

        EditorGUILayout.Space(6);
        EditorGUI.BeginChangeCheck();
        (view ??= new DesignerInspectorView()).Draw(serializedObject);
        if (EditorGUI.EndChangeCheck()) UISkinSettings.NotifyChanged();
    }
}
