using static KoreanEditorText;
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public sealed class SunyuniePanel : EditorWindow
{
    // 수치 탭(던전·상태이상·글자 모션·분위기·GPU 입자·피해 숫자, 화면 탭의 카메라 수치)은 제작실로 옮겼다(이관 계획 P6 명세 0.3·D7):
    // 던전 = 모든 수치 WORLD/GENERATION, 상태이상 = 상태이상 화면, 나머지 = 화면·연출 화면. 연출 탭은 기존 연출 원본·프리팹 연결(Unity 전용) 때문에 남는다.
    private static readonly string[] Pages = { "화면", "연출", "UI 소리", "아트" };
    private static readonly string[] AssetsByPage =
    {
        "Assets/Resources/FeedbackCatalog.asset",
        "Assets/Resources/UI/UISoundSettings.asset"
    };

    private SerializedObject settings;
    private Editor assetEditor;
    private int page;
    private Vector2 scroll;

    [MenuItem("Tools/Sunyunie Panel", priority = 0)]
    private static void Open()
    {
        var window = GetWindow<SunyuniePanel>("Sunyunie Panel");
        window.minSize = new Vector2(460f, 300f);
        window.Show();
    }

    private void OnDisable()
    {
        if (assetEditor != null) DestroyImmediate(assetEditor);
    }

    private void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying || page == Pages.Length - 1) Repaint();
    }

    private void OnGUI()
    {
        using var propertyFonts = new PropertyFontScope(EditorStyles.label, EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!WorkshopBuild.CanOpenInPlayMode()))
        {
            if (Button(EditorApplication.isPlaying ? "현재 플레이에서 제작실로 이동" : "제작실로 플레이 시작"))
                WorkshopBuild.OpenInPlayMode();
        }
        int selected = GUILayout.SelectionGrid(page, Pages, Pages.Length, Style(GUI.skin.button));
        if (selected != page)
        {
            page = selected;
            scroll = Vector2.zero;
        }
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (page == 0) DrawRendering();
        else if (page == Pages.Length - 1) DrawArt();
        else DrawSharedAsset(AssetsByPage[page - 1]);   // 연출 탭의 회색 칸은 전용 인스펙터(FeedbackCatalogEditor)가 칠한다
        EditorGUILayout.EndScrollView();
    }

    private bool Button(string caption) => GUILayout.Button(caption, Style(GUI.skin.button));

    private void Label(string caption, GUIStyle style) => GUILayout.Label(caption, Style(style));

    private void Label(string caption, string value)
    {
        var row = EditorGUILayout.GetControlRect();
        var labelStyle = Style(EditorStyles.label);
        var valueRect = EditorGUI.PrefixLabel(row, new GUIContent(caption), labelStyle);
        GUI.Label(valueRect, value, labelStyle);
    }

    private void DrawRendering()
    {
        var cameraSettings = CameraSettingsSO.Instance;
        if (cameraSettings == null)
        {
            Help("Resources/CameraSettings.asset을 찾을 수 없습니다.", MessageType.Error);
            return;
        }
        if (settings == null || settings.targetObject != cameraSettings)
            settings = new SerializedObject(cameraSettings);

        settings.Update();
        Label("화면", EditorStyles.boldLabel);
        Label("내부 해상도", $"{PixelViewport.Width} × {PixelViewport.Height}");
        Vector2Int output = PixelArtUpscaleRig.OutputSize;
        Label("출력 크기", output.x > 0 ? $"{output.x} × {output.y}" : "Play Mode에서 표시");
        Label("UI 폰트", "논리 해상도에 맞춰 구운 Point 비트맵");
        var ppu = settings.FindProperty(nameof(CameraSettingsSO.assetsPPU));
        EditorGUILayout.PropertyField(ppu, new GUIContent("아트 원본 PPU"));
        var lens = settings.FindProperty(nameof(CameraSettingsSO.orthographicSize));
        EditorGUILayout.PropertyField(lens, new GUIContent("카메라 Ortho Size"));
        if (Button("아트 1픽셀을 화면 1픽셀에 맞추기"))
            lens.floatValue = PixelViewport.Height / (2f * Mathf.Max(1, ppu.intValue));
        settings.ApplyModifiedProperties();
        Help("렌즈·PPU는 편집 모드 저작 값이라 여기서 고칩니다. 그 밖의 카메라·벡터·분위기 수치는 제작실 > 게임 콘텐츠 > 화면·연출에서 편집합니다.", MessageType.Info);
        using (new EditorGUI.DisabledScope(!WorkshopBuild.CanOpenInPlayMode()))
        {
            if (Button("제작실에서 화면·연출 열기")) WorkshopBuild.OpenInPlayMode();
        }

        EditorGUILayout.Space();
        Label("플레이어 이동과 근접 공격", EditorStyles.boldLabel);
        var player = EditorApplication.isPlaying && GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (player != null)
            editPlayerDefaults = GUILayout.Toolbar(editPlayerDefaults ? 1 : 0, PlayerTargets, Style(GUI.skin.button)) == 1;
        if (player != null && !editPlayerDefaults)
        {
            DrawPlayerControls(player, ref playerSettings);
            DrawPlayerControls(player.GetComponent<MeleeCombatController>(), ref meleeSettings);
        }
        else DrawPlayerDefaults();
    }

    private SerializedObject playerSettings, meleeSettings;
    private bool editPlayerDefaults;
    private static readonly string[] PlayerTargets = { "현재 플레이어 · 시험값", "기본값 · DATA" };
    // '현재 플레이어 · 시험값'이 고치는 다섯 값(DATA BALANCE/PLAYER의 옛 두 파일). 기본값 · DATA는 DATA 파일의 모든 키를 돈다.
    private static readonly (string file, string field, string caption)[] PlayerFields =
    {
        ("movement.json", "clearedRoomSprint", "완료한 방 질주 배율"),
        ("movement.json", "hurtPushDistance", "피격 밀림 거리"),
        ("melee.json", "aimAssistDegrees", "조준 보정 최대 각도"),
        ("melee.json", "reachAssistDistance", "공격 거리 보정 한도"),
        ("melee.json", "attackWalkSpeedMultiplier", "공격 중 걷기 배율")
    };

    private void DrawPlayerControls(Component component, ref SerializedObject data)
    {
        if (component == null) return;
        if (data == null || data.targetObject != component) data = new SerializedObject(component);
        data.Update();
        foreach (var (_, field, caption) in PlayerFields)
        {
            var property = data.FindProperty(field);
            if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(caption));
        }
        if (data.ApplyModifiedProperties()) EditorUtility.SetDirty(component);
    }

    private void DrawPlayerDefaults()
    {
        Help("플레이어가 생성될 때 DATA BALANCE/PLAYER 값이 프리팹 기본값을 덮어씁니다. 제작실 > 게임 콘텐츠 > 플레이어에서 편집하세요.", MessageType.Info);
        using (new EditorGUI.DisabledScope(!WorkshopBuild.CanOpenInPlayMode()))
        {
            if (Button("제작실에서 플레이어 수치 편집")) WorkshopBuild.OpenInPlayMode();
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab");
        if (prefab == null) return;
        // DATA 파일의 모든 키를 돈다(키 = 컴포넌트 필드 이름, 목록은 런타임 ProjectPlayerTuning.Knobs). 키가 없는 값은 프리팹 값을 쓴다.
        var authored = Array.ConvertAll(new Component[] { prefab.GetComponent<PlayerController>(), prefab.GetComponent<MeleeCombatController>(),
            prefab.GetComponent<MeleeDodgeController>(), prefab.GetComponent<PlayerSkillController>() }, c => c != null ? new SerializedObject(c) : null);
        var folder = Path.Combine(ProjectContentStore.Root, "BALANCE", "PLAYER");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json") : Array.Empty<string>();
        if (files.Length == 0) Label("DATA", "없음 · 모두 프리팹 값");
        Array.Sort(files, StringComparer.Ordinal);
        foreach (var path in files)
        {
            var json = ReadPlayerData(Path.GetFileName(path));
            if (json == null) { Label(Path.GetFileName(path), "읽을 수 없음"); continue; }
            foreach (var pair in json)
            {
                SerializedProperty property = null;
                foreach (var owner in authored)
                    if (owner != null && (property = owner.FindProperty(pair.Key)) != null) break;
                var field = property?.serializedObject.targetObject.GetType().GetField(pair.Key,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                string caption = field != null ? DesignerInspectorLabels.Describe(field).label : pair.Key;
                string data = pair.Value is JValue { Type: JTokenType.Float or JTokenType.Integer } number ? ((float)number).ToString("0.###")
                    : pair.Value.Type == JTokenType.String ? (string)pair.Value : pair.Value.ToString(Formatting.None);
                string authoredValue = property == null ? "필드 없음" : property.propertyType switch
                {
                    SerializedPropertyType.Float => property.floatValue.ToString("0.###"),
                    SerializedPropertyType.Integer => property.intValue.ToString(),
                    SerializedPropertyType.Boolean => property.boolValue ? "true" : "false",
                    SerializedPropertyType.Enum => property.enumNames[property.enumValueIndex],
                    _ => property.propertyType.ToString(),
                };
                Label(caption, $"DATA {data} · 프리팹 {authoredValue}");
            }
        }
    }

    private static JObject ReadPlayerData(string file)
    {
        try { return JObject.Parse(File.ReadAllText(Path.Combine(ProjectContentStore.Root, "BALANCE", "PLAYER", file))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void DrawSharedAsset(string path)
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
        if (asset == null)
        {
            Help($"설정 에셋을 찾을 수 없습니다. {path}", MessageType.Error);
            return;
        }

        Editor.CreateCachedEditor(asset, null, ref assetEditor);
        assetEditor.OnInspectorGUI();
    }

    private void DrawArt()
    {
        Label("ARTIST 원본", EditorStyles.boldLabel);
        Label("동기화 대상", ArtistSourceSync.SourceCount.ToString());
        Label("대기 중", ArtistSourceSync.PendingCount.ToString());
        Help(ArtistSourceSync.Status, MessageType.Info);
        if (Button("도트 밀도와 배치 검사")) PixelDensityAudit.Show();
        if (Button("선택한 그림의 편집 원본 찾기")) ArtistSourceSync.RevealSelection();
        if (Button("ARTIST 폴더 열기")) ArtistSourceSync.OpenFolder();
        if (Button("모든 원본의 변경 확인")) ArtistSourceSync.CheckAll();
        if (Button("Aseprite 실행 파일 지정")) ArtistSourceSync.SelectAseprite();
        EditorGUILayout.Space();
        Label("벡터 UI 원본", EditorStyles.boldLabel);
        Help(VectorUiSourceSync.Status, MessageType.Info);
        if (Button("벡터 UI 다시 빌드")) VectorUiSourceSync.Schedule();
    }
}
