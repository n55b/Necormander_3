using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>제작실 경고 '게임이 읽지 않는 능력치 조합'(ItemAuthoring.FlatOnlyStats·PercentOnlyStats)이 CharacterStat 게터와 맞는지 실제로 걸어 보고 판정한다.
/// 능력치마다 새 보정으로 고정치 +1을 건 뒤 비율 +1을 걸고, 공개 float 게터와 float 하나를 받는 Apply… 메서드(쿨타임) 값을 매번 찍는다.
/// 고정치가 아무 값도 바꾸지 않으면 비율만 읽는 능력치(PercentOnly), 비율이 아무 값도 바꾸지 않으면 고정치만 읽는 능력치(FlatOnly)여야 한다.
/// 고정치를 먼저 거는 이유: 기본값이 0인 능력치(마법·행운)는 비율만 걸면 0×2 = 0이라 '안 읽음'으로 오판한다.
/// 에셋·씬을 저장하지 않는다(-Suite Combat).</summary>
public static class StatReadRuleCheck
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Combat/Verify Item Stat Read Rules")]
    public static void Run()
    {
        var host = new GameObject("Stat read rule check") { hideFlags = HideFlags.HideAndDontSave };
        host.SetActive(false);   // Awake·OnEnable 없이 게터만 읽는다
        try
        {
            var stat = host.AddComponent<CharacterStat>();
            // MOVESPEED는 Status가 없으면 기본값만 돌려준다. 상태이상 없는 CharacterStatus를 붙인다(CriticalItemsCheck와 같은 방법).
            typeof(CharacterStat).GetProperty("Status").SetValue(stat, host.GetComponent<CharacterStatus>());
            // 경계에 걸리지 않게 기본값을 옮긴다: 명중률 1은 +1이 Clamp01에 묻히고, 치명타 초과분 변환은 확률이 100%를 넘어야 피해가 생긴다.
            Set(stat, "baseAccuracy", 0.5f);
            Set(stat, "baseCritChance", 150f);

            var getters = typeof(CharacterStat).GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.PropertyType == typeof(float) && p.GetMethod != null && p.GetIndexParameters().Length == 0).ToArray();
            var appliers = typeof(CharacterStat).GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(m => m.ReturnType == typeof(float) && m.GetParameters().Select(x => x.ParameterType).SequenceEqual(new[] { typeof(float) })).ToArray();
            Check(getters.Length > 0 && appliers.Length >= 2, $"CharacterStat 공개 float 게터 {getters.Length}개, 쿨타임 메서드 {appliers.Length}개");
            Dictionary<string, float> Snapshot()
            {
                var values = new Dictionary<string, float>();
                foreach (var p in getters)
                    try { values[p.Name] = (float)p.GetValue(stat); }
                    catch (TargetInvocationException) { }   // 없는 Player·Health를 읽는 게터는 건너뛴다(어느 능력치에서나 같다)
                foreach (var m in appliers) values[m.Name] = (float)m.Invoke(stat, new object[] { 10f });
                return values;
            }
            static bool Same(Dictionary<string, float> a, Dictionary<string, float> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);

            var problems = new List<string>();
            foreach (StatType type in Enum.GetValues(typeof(StatType)))
            {
                stat.Mods.Clear();
                var start = Snapshot();
                stat.Mods.AddFlat(null, type, 1f);
                var flat = Snapshot();
                stat.Mods.AddPercent(null, type, 1f);
                var percent = Snapshot();
                bool readsFlat = !Same(start, flat), readsPercent = !Same(flat, percent);
                bool flatOnly = ItemAuthoring.FlatOnlyStats.Contains(type), percentOnly = ItemAuthoring.PercentOnlyStats.Contains(type);
                if (!readsFlat && !readsPercent)
                {
                    // CharacterStat이 읽지 않는 능력치. 대시 충전 횟수는 MeleeDodgeController.MaxCharges가 Mods.Flat으로 읽는다.
                    if (type != StatType.DashCharges) problems.Add($"{type}: CharacterStat 게터가 고정치·비율 모두 읽지 않습니다. 읽는 곳을 찾아 이 검사에 예외로 적으세요.");
                    else if (!flatOnly || percentOnly) problems.Add($"{type}: MeleeDodgeController가 고정치만 읽는데 FlatOnlyStats에 없습니다.");
                    continue;
                }
                if (flatOnly != !readsPercent) problems.Add($"{type}: 비율을 {(readsPercent ? "읽는데" : "읽지 않는데")} FlatOnlyStats에 {(flatOnly ? "있습니다" : "없습니다")}.");
                if (percentOnly != !readsFlat) problems.Add($"{type}: 고정치를 {(readsFlat ? "읽는데" : "읽지 않는데")} PercentOnlyStats에 {(percentOnly ? "있습니다" : "없습니다")}.");
            }
            Check(problems.Count == 0, "ItemAuthoring 능력치 표가 CharacterStat과 다릅니다:\n" + string.Join("\n", problems));
            Debug.Log($"[StatReadRule] PASS {Enum.GetValues(typeof(StatType)).Length}개 능력치 · FlatOnly {ItemAuthoring.FlatOnlyStats.Count} · PercentOnly {ItemAuthoring.PercentOnlyStats.Count}");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void Set(CharacterStat stat, string field, float value)
    {
        var info = typeof(CharacterStat).GetField(field, Private);
        Check(info != null, "CharacterStat." + field);
        info.SetValue(stat, value);
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[StatReadRule] " + message);
    }
}
