using UnityEditor;
using UnityEngine;

/// <summary>UI 스킨 설정 인스펙터: 안내. 모양·연출 값은 제작실이 맡아 회색이다(DesignerInspectorView, 이관 계획 P6 명세 D8·D12).
/// 역할은 프리팹에 `UI 스킨/스킨 이미지` 컴포넌트로 직접 붙인다. 프리팹에 스킨을 일괄로 붙이는 버튼은 UI 키트 그림을 옛 스킨으로 덮으므로 두지 않는다.</summary>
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
        EditorGUILayout.Space(6);
        EditorGUI.BeginChangeCheck();
        (view ??= new DesignerInspectorView()).Draw(serializedObject);
        if (EditorGUI.EndChangeCheck()) UISkinSettings.NotifyChanged();
    }
}
