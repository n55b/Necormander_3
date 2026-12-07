using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Tools > DATA 굽기. 본체는 ProjectDataBake(Assets/Scripts/World/Workshop/Runtime). 마일스톤 직전에 한 사람이 실행하고 한 커밋으로 올린다.
// 방은 DATA에 두지 않고 프리팹으로 저장하므로(레벨 제작실) 방 굽기(ProjectRoomBake)는 Legacy/Workshop에 보관했다.
public sealed class ProjectDataBakeWindow : EditorWindow
{
    private List<ProjectDataBake.Item> items = new();
    private readonly HashSet<string> open = new(StringComparer.Ordinal);
    private string blocker, result;
    private Vector2 scroll;

    [MenuItem("Tools/DATA 굽기")]
    private static void Open() => GetWindow<ProjectDataBakeWindow>("DATA 굽기");   // 새 창은 OnEnable이 읽는다. 열린 창은 [다시 읽기]

    private void OnEnable() => Reload();

    private void Reload()
    {
        blocker = ProjectDataBake.Blocker();
        try { items = blocker == null ? ProjectDataBake.Plan().ToList() : new List<ProjectDataBake.Item>(); }
        catch (Exception e) { blocker = e.Message; items = new List<ProjectDataBake.Item>(); }
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("DATA 문서의 값을 원본 에셋에 쓰고 그 문서를 지웁니다. 새 콘텐츠는 원본 옆에 새 에셋으로 만들고 옛 세이브 키 content_<id>를 남깁니다.\n" +
            "마일스톤 직전에 한 사람이 실행하고, 바뀐 DATA와 에셋을 한 커밋으로 올립니다.", MessageType.Info);
        if (GUILayout.Button("다시 읽기")) { result = null; Reload(); }
        if (blocker != null) { EditorGUILayout.HelpBox(blocker, MessageType.Warning); return; }
        if (items.Count == 0) EditorGUILayout.LabelField("구울 문서가 없습니다.");
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var item in items)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(item.error != null))
                    item.selected = EditorGUILayout.ToggleLeft((item.variant ? "새 콘텐츠  " : "원본 수치  ") + item.title, item.selected && item.error == null);
                bool shown = open.Contains(item.document);
                if (GUILayout.Button(shown ? "접기" : "바뀔 값 " + item.changes.Count, GUILayout.Width(90)))
                    if (shown) open.Remove(item.document); else open.Add(item.document);
            }
            EditorGUILayout.LabelField(item.document, EditorStyles.miniLabel);
            if (item.error != null) EditorGUILayout.HelpBox(item.error, MessageType.Error);
            if (open.Contains(item.document))
                using (new EditorGUI.IndentLevelScope())
                    foreach (string change in item.changes) EditorGUILayout.LabelField(change, EditorStyles.wordWrappedMiniLabel);
        }
        EditorGUILayout.EndScrollView();
        if (result != null) EditorGUILayout.HelpBox(result, MessageType.None);
        var chosen = items.Where(i => i.selected && i.error == null).Select(i => i.document).ToArray();
        using (new EditorGUI.DisabledScope(chosen.Length == 0))
            if (GUILayout.Button($"선택한 {chosen.Length}개 굽기", GUILayout.Height(28)) &&
                EditorUtility.DisplayDialog("DATA 굽기", $"{chosen.Length}개 문서를 에셋에 쓰고 DATA에서 지웁니다. 되돌릴 때는 Git을 사용합니다.", "굽기", "취소"))
            {
                try { result = ProjectDataBake.Execute(chosen); }
                catch (Exception e) { result = "굽기 실패: " + e.Message; Debug.LogException(e); }
                Reload();
            }
    }
}
