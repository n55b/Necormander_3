using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>실제 프리팹/SO의 표시 항목과 Undo·직렬화를 확인한다. 게임 에셋은 저장하지 않는다.</summary>
public static class DesignerInspectorCheck
{
    // 개발용 검사 메뉴는 이것 하나다(Run = 조절항목 조사·한글 인스펙터 검증, FeedbackCheck, 그래픽 장치가 있으면 DesignerInspectorGuiCheck). 2026-12-02 메뉴 넷을 하나로 줄였다.
    [MenuItem("Tools/기획/개발용 검사 (인스펙터·라벨·연출)", priority = 100)]
    public static void RunWithFeedback()
    {
        Run();
        FeedbackCheck.Run();
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            DesignerInspectorGuiCheck.Run();
    }
    public static void Run()
    {
        // 플레이 중에는 게임이 같은 에셋(Resources의 상태이상 설정 등)을 읽는다. 값을 바꿨다 되돌리는 사이에 게임이 끼지 않게 막는다(X06-4).
        // RunWithFeedback은 Run을 먼저 부르므로 FeedbackCheck·GUI 검사도 여기서 막힌다.
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode에서 실행하세요.");
        RunWordKeys();
        DesignerInspectionInventory.Export();
        var fields = new SortedSet<string>();
        var types = new HashSet<Type>();
        var unknown = new SortedSet<string>();
        var missing = new SortedSet<string>();
        int objects = 0;
        var report = new System.Text.StringBuilder();
        var inventory = JsonUtility.FromJson<DesignerInspectionInventory.Report>(File.ReadAllText("Logs/Designer-fields.json"));
        var assembly = typeof(PlayerController).Assembly;
        foreach (var field in inventory.fields)
        {
            // [KoLabel] 필드는 화면에 그 한글 이름이 그대로 보이므로 영어 단어 사전 검사에서 뺀다.
            if (assembly.GetType(field.owner)?.GetField(field.field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.IsDefined(typeof(KoLabelAttribute)) == true) continue;
            foreach (string word in DesignerInspectorLabels.UnknownWords(field.field)) unknown.Add(word);
        }
        void Inspect(Object target)
        {
            if (target == null || !DesignerInspectorView.IsProjectType(target.GetType())) return;
            objects++; types.Add(target.GetType());
            string before = EditorJsonUtility.ToJson(target);
            using (var serialized = new SerializedObject(target))
            {
                var p = serialized.GetIterator();
                while (p.NextVisible(true))
                {
                    if (p.name == "m_Script" || p.name.StartsWith("data[")) continue;
                    var f = DesignerInspectorView.ResolveField(target, p.propertyPath);
                    if (f == null || !DesignerInspectorView.IsProjectType(f.DeclaringType)) continue;
                    if (!f.IsDefined(typeof(KoLabelAttribute))) foreach (string word in DesignerInspectorLabels.UnknownWords(f.Name)) unknown.Add(word);
                    var label = DesignerInspectorLabels.Content(f, p.displayName, p.tooltip);
                    if (!System.Text.RegularExpressions.Regex.IsMatch(label.text, "[가-힣]|^(ID|UI|X|Y|Z|A|B)$")) missing.Add(f.DeclaringType.Name + "." + f.Name);
                    Require(label.tooltip.Contains("코드:"), "설명 경로 없음: " + f.Name);
                    string key = f.DeclaringType.Name + "." + f.Name;
                    if (fields.Add(key)) report.AppendLine(key + " → " + label.text + " | " + label.tooltip.Replace("\n", " / "));
                }
            }
            Require(before == EditorJsonUtility.ToJson(target), "표시 중 값 변경: " + target.name);
            if (target is ScriptableObject data) ProjectParameters.RequireKeys(data, AssetDatabase.GetAssetPath(data));
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources" }))
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true)) Inspect(component);
        }
        foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/SOData", "Assets/Resources" }))
            Inspect(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid)));
        Inspect(Resources.Load<StatusBalanceSO>(StatusRules.BalanceResourcePath));
        Inspect(Resources.Load<FeedbackCatalog>("FeedbackCatalog"));
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/Designer-inspector-untranslated.txt", "단어: " + string.Join(", ", unknown) + "\n필드: " + string.Join(", ", missing));
        Require(unknown.Count == 0 && missing.Count == 0, "번역 누락: " + string.Join(", ", unknown) + " / " + string.Join(", ", missing));
        CheckEditorsAndUndo();
        CheckDefaults();
        CheckStatusBalance();
        CheckDataOverride();
        CheckPlayerOverrides();
        Directory.CreateDirectory("Logs");
        string summary = $"[DesignerInspector] PASS: {objects} objects / {types.Count} types / {fields.Count} unique visible fields; labels read-only, Undo, nested fields, multi-edit, defaults.";
        File.WriteAllText("Logs/Designer-inspector-coverage.txt", summary + "\n\n" + report);
        Debug.Log(summary);
    }

    // 단어 사전의 중복 키(X25-22): 뒤의 값만 쓰이므로 앞 줄을 고쳐도 아무것도 바뀌지 않는다. 에셋을 읽지 않아 -Suite Typography가 따로 부른다.
    public static void RunWordKeys()
    {
        var duplicates = DesignerInspectorLabels.DuplicateWordKeys().ToArray();
        Require(duplicates.Length == 0, "단어 사전 중복 키: " + string.Join(", ", duplicates));
        Debug.Log("[DesignerInspector] PASS word dictionary has no duplicate keys");
    }

    // 플레이어 프리팹: DATA BALANCE/PLAYER가 덮는 칸은 인스펙터가 회색이다. 기대값은 DATA에서 읽는다(키를 고정하지 않는다).
    // 소환수 교대 쿨다운처럼 덮인 칸이 있는 컴포넌트가 하나는 있어야 이 검사가 의미가 있다. 덮인 칸이 없는 자식(주먹 Hand)은 비어야 한다.
    private static void CheckPlayerOverrides()
    {
        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab");
        Require(player != null, "플레이어 프리팹 누락");
        var tuning = new ProjectPlayerTuning();
        HashSet<string> Expected(Component c) => new HashSet<string>(Enumerable.Range(0, ProjectPlayerTuning.Knobs.Length)
            .Where(k => ProjectPlayerTuning.Knobs[k].owner == c.GetType() && tuning.Value(k) != null).Select(k => ProjectPlayerTuning.Knobs[k].key), StringComparer.Ordinal);
        var owners = ProjectPlayerTuning.Knobs.Select(n => n.owner).Distinct().Select(t => player.GetComponentInChildren(t, true)).Where(c => c != null).ToArray();
        Require(owners.Any(c => Expected(c).Count > 0), "DATA BALANCE/PLAYER가 덮는 플레이어 칸이 없음(검사 전제)");
        foreach (var c in owners)
            Require(DesignerInspectorView.PlayerOverrides(c).SetEquals(Expected(c)), "플레이어 DATA 덮어쓰기 표시가 다름: " + c.GetType().Name + " " +
                string.Join(",", DesignerInspectorView.PlayerOverrides(c)) + " ≠ " + string.Join(",", Expected(c)));
        // 기대값이 같은 Knobs 표에서 나오므로 위 비교만으로는 키 철자가 틀려도 통과한다. 회색 키는 인스펙터가 실제로 그리는 직렬화 칸이어야 한다.
        foreach (var c in owners)
        {
            var serialized = new SerializedObject(c);
            foreach (string key in DesignerInspectorView.PlayerOverrides(c))
                Require(serialized.FindProperty(key) != null, "DATA 덮어쓰기 키가 직렬화 칸이 아님(회색 표시가 안 걸림): " + c.GetType().Name + "." + key);
        }
        var hand = player.GetComponentsInChildren<PlayerHandAimController>(true).FirstOrDefault(h => h.name == "Hand");
        if (hand != null) Require(DesignerInspectorView.PlayerOverrides(hand).SetEquals(Expected(hand)), "주먹(Hand) 덮어쓰기 표시가 DATA와 다름");
        var outside = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/GameManager.prefab")?.GetComponentInChildren<MonoBehaviour>(true);
        Require(outside == null || DesignerInspectorView.PlayerOverrides(outside).Count == 0, "플레이어 밖 컴포넌트는 덮어쓰기 표시가 없어야 함");
    }

    private static void CheckStatusBalance()
    {
        var balance = Resources.Load<StatusBalanceSO>(StatusRules.BalanceResourcePath);
        Require(balance != null, "상태이상 공통 설정 에셋 누락");
        string before = JsonUtility.ToJson(balance);
        var go = new GameObject("DesignerStatusCheck") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            // 설정의 비기본값이 실제 상태 컨테이너에 반영되고, 명시한 시간은 보존되는지 확인한다.
            balance.defaultDuration = 7.25f;
            balance.poisonTickInterval = 0.4f;
            balance.stunMinDuration = 0.3f;
            balance.stunMaxDuration = 0.8f;
            var status = go.AddComponent<CharacterStatus>();
            status.ApplyStatus(StatusType.Poison);
            var states = (System.Collections.IDictionary)typeof(CharacterStatus)
                .GetField("_statuses", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(status);
            float Value(StatusType type, string field) => (float)states[type].GetType().GetField(field).GetValue(states[type]);
            Require(Mathf.Abs(Value(StatusType.Poison, "EndTime") - Time.time - 7.25f) < 0.01f, "중독 기본 지속시간 반영 실패");
            Require(Mathf.Abs(Value(StatusType.Poison, "NextTickTime") - Time.time - 0.4f) < 0.01f, "중독 주기 반영 실패");
            status.ApplyStatus(StatusType.Freeze, 4f);
            Require(Mathf.Abs(Value(StatusType.Freeze, "EndTime") - Time.time - 4f) < 0.01f, "공격에 지정한 시간 변경됨");
            status.ApplyStatus(StatusType.Stun, 8f);
            Require(Mathf.Abs(Value(StatusType.Stun, "EndTime") - Time.time - 0.8f) < 0.01f, "기절 상한 반영 실패");
            status.ApplyFixedStun(4f);
            Require(Mathf.Abs(Value(StatusType.Stun, "EndTime") - Time.time - 4f) < 0.01f, "보스 그로기 시간 제한됨");
            balance.poisonTickInterval = 0f;
            balance.stunMaxDuration = 0.1f;
            Require(StatusRules.POISON_TICK_INTERVAL > 0f && StatusRules.STUN_MAX >= StatusRules.STUN_MIN, "잘못된 입력 안전 보정 실패");
        }
        finally
        {
            JsonUtility.FromJsonOverwrite(before, balance);
            Object.DestroyImmediate(go);
        }
        Require(before == JsonUtility.ToJson(balance), "검사 후 상태이상 에셋 변경됨");
    }

    // DATA 덮어쓰기 배너가 읽는 키와 인스펙터 경로 → DATA 키 변환. 임시 폴더만 쓰고 실제 DATA와 에셋은 건드리지 않는다.
    private static void CheckDataOverride()
    {
        const string path = "Assets/SOData/Items/ClothArmor.asset";
        var asset = AssetDatabase.LoadAssetAtPath<ItemSO>(path);
        Require(asset != null && asset.effects.Count > 0 && !string.IsNullOrEmpty(asset.effects[0].id), "DATA 덮어쓰기 검사용 아이템 누락: " + path);
        string root = Path.Combine(Path.GetTempPath(), "DesignerDataOverride-" + Guid.NewGuid().ToString("N"));
        ItemSO copy = null;
        try
        {
            string file = Path.Combine(root, ProjectParameterBindings.Group(path), AssetDatabase.AssetPathToGUID(path), "parameters.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "{\"maxStack\":\"17\"}");
            Require(DesignerInspectorView.DataOverrides(asset, root).Contains("maxStack"), "DATA 덮어쓰기 키 읽기 실패");
            Require(DesignerInspectorView.DataOverrides(asset, Path.Combine(root, "none")).Count == 0, "DATA 문서 없는 에셋에 덮어쓰기 표시");

            copy = Object.Instantiate(asset);
            string id = copy.effects[0].id;
            copy.effects.Add(copy.effects[0]);   // 목록 +처럼 같은 id가 두 번 나온다.
            using var serialized = new SerializedObject(copy);
            string first = DesignerInspectorView.DataKey(serialized.FindProperty("effects.Array.data[0]"));
            string second = DesignerInspectorView.DataKey(serialized.FindProperty("effects.Array.data[" + (copy.effects.Count - 1) + "]"));
            Require(first == "effects/@" + Uri.EscapeDataString(id), "목록 원소 키(@id) 변환 실패: " + first);
            Require(second == "effects/" + (copy.effects.Count - 1), "중복 id 원소의 순서 키 변환 실패: " + second);
            Require(DesignerInspectorView.DataKey(serialized.FindProperty("maxStack")) == "maxStack", "필드 키 변환 실패");
        }
        finally
        {
            if (copy != null) Object.DestroyImmediate(copy);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void CheckEditorsAndUndo()
    {
        var a = ScriptableObject.CreateInstance<BoneMasterAIPatternSO>();
        var b = ScriptableObject.CreateInstance<BoneMasterAIPatternSO>();
        Editor editor = null;
        try
        {
            editor = Editor.CreateEditor(new Object[] { a, b });
            Require(editor is DesignerAssetInspector, "SO 공통 인스펙터 선택 실패");
            float old = a.attackGap;
            // 검사 편집은 자기 Undo 묶음에 넣고 그 묶음까지만 되돌린다. PerformUndo는 검사 편집이 기록되지 않으면 사용자의 마지막 편집을 되돌린다(X06-4).
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            using (var so = new SerializedObject(new Object[] { a, b }))
            {
                so.Update(); so.FindProperty("attackGap").floatValue = 2.345f;
                so.ApplyModifiedProperties(); Undo.FlushUndoRecordObjects();
                Require(Mathf.Approximately(a.attackGap, 2.345f) && Mathf.Approximately(b.attackGap, 2.345f), "다중 선택 편집 실패");
                Undo.RevertAllDownToGroup(group);
                Require(Mathf.Approximately(a.attackGap, old) && Mathf.Approximately(b.attackGap, old), "Undo 복구 실패");
            }
        }
        finally { if (editor != null) Object.DestroyImmediate(editor); Object.DestroyImmediate(a); Object.DestroyImmediate(b); }

        // Awake를 실행하지 않고 실제 프리팹 에셋에서 중첩 목록/파생 컴포넌트를 검사한다.
        var squashPath = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemy" })
            .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .First(p => p.GetComponentInChildren<VisualSquashStretch>(true) != null);
        var squash = squashPath.GetComponentInChildren<VisualSquashStretch>(true);
        editor = Editor.CreateEditor(squash);
        try { Require(editor is DesignerBehaviourInspector, "컴포넌트 공통 인스펙터 선택 실패"); }
        finally { Object.DestroyImmediate(editor); }
        var field = DesignerInspectorView.ResolveField(squash, "pulses.Array.data[0].curve");
        Require(field != null && field.DeclaringType == typeof(VisualSquashStretch.Pulse), "중첩 목록 필드 탐색 실패");
        var text = DesignerInspectorLabels.Content(field, "curve", "");
        Require(text.tooltip.Contains("X=") && text.tooltip.Contains("Y="), "변형 곡선 축 설명 없음");
    }
    private static void CheckDefaults()
    {
        var root = new GameObject("Designer default check"); root.SetActive(false);
        try
        {
            var impact = root.AddComponent<ImpactFeedback>();
            using (var so = new SerializedObject(impact))
            {
                Require(so.FindProperty("flashDuration").floatValue == .07f, "섬광 기본값 변경");
                Require(so.FindProperty("streakLifetimeRatio").floatValue == .65f, "파편 기본값 변경");
                Require(so.FindProperty("arcScaleRange").vector2Value == new Vector2(.3f, 1.65f), "파동 기본값 변경");
            }
            var feedback = root.AddComponent<CharacterVisualFeedback>();
            using (var so = new SerializedObject(feedback))
                Require(so.FindProperty("tintFlashDuration").floatValue == .1f, "피격 색 기본값 변경");
        }
        finally { Object.DestroyImmediate(root); }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception("[DesignerInspector] " + message); }
}
