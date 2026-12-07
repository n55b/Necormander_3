using UnityEditor;
using UnityEngine;

/// <summary>
/// 타이틀 수정구슬 인스펙터 (기획자용).
///  - 연결된 설정 에셋을 이 오브젝트 인스펙터 안에서 바로 편집
///  - 값을 바꾸면 Play 없이 Game 뷰에 즉시 반영
///  - '둘러보기 미리보기' 패드를 드래그하면 마우스를 움직인 것처럼 미리 볼 수 있음
/// </summary>
[CustomEditor(typeof(TitleCrystalBall))]
public class TitleCrystalBallEditor : Editor
{
    // 설정 SO는 공용 한글 인스펙터(DesignerAssetInspector)로 그린다. 칸 이름·설명·범위는 SO 필드의 [KoLabel]·[Tooltip]이
    // 한 벌로 가진다(D2-088). 캐시해 두어 그릴 때마다 SerializedObject를 새로 만들지 않는다.
    private Editor _settingsEditor;

    private void OnDisable()
    {
        if (_settingsEditor != null) DestroyImmediate(_settingsEditor);
    }

    public override void OnInspectorGUI()
    {
        var ball = (TitleCrystalBall)target;
        serializedObject.Update();

        EditorGUILayout.HelpBox(
            "여기서 값을 바꾸면 Play 없이 Game 뷰에 바로 보입니다.\n" +
            "설정은 에셋에 저장되므로 Play 중에 바꾼 값도 Play를 꺼도 남습니다.\n" +
            "거리 값은 '그림 높이 대비 비율'입니다 (0.1 = 그림 높이의 10%).",
            MessageType.Info);

        // ── 설정 에셋 ─────────────────────────────────────────
        var settingsProp = serializedObject.FindProperty("settings");
        EditorGUILayout.PropertyField(settingsProp, new GUIContent("설정 에셋", "값이 저장되는 에셋. 다른 버전을 만들어 바꿔 끼워 비교할 수도 있음"));
        if (settingsProp.objectReferenceValue == null)
        {
            EditorGUILayout.HelpBox("설정 에셋이 없습니다.", MessageType.Warning);
            if (GUILayout.Button("새 설정 에셋 만들기"))
            {
                var path = EditorUtility.SaveFilePanelInProject("설정 에셋 만들기", "TitleCrystalBallSettings", "asset", "");
                if (!string.IsNullOrEmpty(path))
                {
                    var so = CreateInstance<TitleCrystalBallSettingsSO>();
                    AssetDatabase.CreateAsset(so, path);
                    settingsProp.objectReferenceValue = so;
                }
            }
            serializedObject.ApplyModifiedProperties();
            return;
        }

        // ── 미리보기 패드 ─────────────────────────────────────
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("둘러보기 미리보기 (에디터 전용)", EditorStyles.boldLabel);
        var lookProp = serializedObject.FindProperty("editorPreviewLook");
        using (new EditorGUILayout.HorizontalScope())
        {
            Rect pad = GUILayoutUtility.GetRect(110, 110, GUILayout.Width(110), GUILayout.Height(110));
            Vector2 v = DrawLookPad(pad, lookProp.vector2Value);
            if (v != lookProp.vector2Value) lookProp.vector2Value = v;

            using (new EditorGUILayout.VerticalScope())
            {
                EditorGUILayout.LabelField("패드를 드래그하면 마우스를 그쪽으로", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("최대로 옮겼을 때 모습을 미리 봅니다.", EditorStyles.miniLabel);
                EditorGUILayout.LabelField("Play 중에는 실제 마우스를 따릅니다.", EditorStyles.miniLabel);
                GUILayout.Space(6);
                if (GUILayout.Button("가운데로 (기본 모습)", GUILayout.Width(150))) lookProp.vector2Value = Vector2.zero;
            }
        }
        if (serializedObject.ApplyModifiedProperties()) ball.Refresh();

        // ── 설정 에셋 내용 ────────────────────────────────────
        EditorGUILayout.Space(8);
        var settings = (TitleCrystalBallSettingsSO)settingsProp.objectReferenceValue;
        CreateCachedEditor(settings, null, ref _settingsEditor);
        // 공용 인스펙터가 그 안에서 값을 적용하므로 끝난 뒤 바로 다시 그린다. Undo·Project 창 수정은 TitleCrystalBall.EditorTick이 맡는다.
        EditorGUI.BeginChangeCheck();
        _settingsEditor.OnInspectorGUI();
        if (EditorGUI.EndChangeCheck()) ball.Refresh();

        EditorGUILayout.Space(10);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("설정 에셋 선택"))
                EditorGUIUtility.PingObject(settings);
            if (GUILayout.Button("기본값으로 되돌리기") &&
                EditorUtility.DisplayDialog("기본값으로 되돌리기", "그림을 제외한 모든 값을 처음 값으로 되돌립니다.\n(Ctrl+Z 로 취소 가능)", "되돌리기", "취소"))
            {
                Undo.RecordObject(settings, "Reset Title Crystal Ball");
                settings.ResetToDefaults();
                EditorUtility.SetDirty(settings);
                ball.Refresh();
            }
        }
    }

    /// <summary>-1~1 2D 패드. 드래그로 값 지정.</summary>
    private static Vector2 DrawLookPad(Rect r, Vector2 value)
    {
        EditorGUI.DrawRect(r, new Color(0.12f, 0.12f, 0.12f));
        Handles.color = new Color(1, 1, 1, 0.15f);
        Handles.DrawLine(new Vector2(r.center.x, r.yMin), new Vector2(r.center.x, r.yMax));
        Handles.DrawLine(new Vector2(r.xMin, r.center.y), new Vector2(r.xMax, r.center.y));
        Handles.color = new Color(1, 1, 1, 0.3f);
        Handles.DrawWireDisc(r.center, Vector3.forward, r.width * 0.5f - 1);

        int id = GUIUtility.GetControlID(FocusType.Passive);
        Event e = Event.current;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; value = PadValue(r, e.mousePosition); GUI.changed = true; e.Use(); }
                break;
            case EventType.MouseDrag:
                if (GUIUtility.hotControl == id) { value = PadValue(r, e.mousePosition); GUI.changed = true; e.Use(); }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                break;
        }

        Vector2 dot = new Vector2(r.center.x + value.x * r.width * 0.5f, r.center.y - value.y * r.height * 0.5f);
        EditorGUI.DrawRect(new Rect(dot.x - 4, dot.y - 4, 8, 8), new Color(1f, 0.8f, 0.3f));
        return value;
    }

    private static Vector2 PadValue(Rect r, Vector2 mouse)
    {
        Vector2 v = new Vector2((mouse.x - r.center.x) / (r.width * 0.5f), -(mouse.y - r.center.y) / (r.height * 0.5f));
        return Vector2.ClampMagnitude(v, 1f);
    }
}
