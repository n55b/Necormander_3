using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 음식이 런 동안만 더하는 보정(선호 음식 고유 강화, 회의록 결정 8). 원본 SO(MainMinionDataSO·StatusBalanceSO)는 고치지 않고,
/// 값을 읽는 곳이 여기를 더한다: 소환수 피해(MinionEnhance 배율 함수), 현현 확률(MeleeCombatController), 출혈 지속(CharacterStatus.ApplyStatus),
/// 출혈 터짐 계수·약점 노출 스택당(StatusRules). 소환수 피해·현현 확률은 강화가 걸린 소환수 형태에만, 상태이상 수치는 먹는 동안 전역이다.
/// 다음 식사(버프 있는 요리)·스테이지 보스 처치·새 런에서 다시 정한다(RestaurantRun.SetBuff/Initialize).
/// </summary>
public static class RunFoodModifiers
{
    private static readonly Dictionary<MainMinionDataSO, MinionFoodPreference> active = new Dictionary<MainMinionDataSO, MinionFoodPreference>();

    public static float BleedDurationBonus { get; private set; }
    public static float BleedBurstRatioBonus { get; private set; }
    public static float ExposeBonusPerStackBonus { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        active.Clear();
        BleedDurationBonus = BleedBurstRatioBonus = ExposeBonusPerStackBonus = 0f;
    }

    /// <summary>버프 요리와 강화가 걸린 소환수 형태(에셋 이름)로 보정을 다시 정한다. 같은 수치가 둘이면 큰 쪽(겹쳐 더하지 않는다).</summary>
    public static void Set(FoodSO food, IReadOnlyList<string> boostedMinions)
    {
        Clear();
        var prefs = RestaurantData.Preferences;
        if (food == null || boostedMinions == null || prefs == null || prefs.preferences == null) return;
        foreach (var name in boostedMinions)
            foreach (var p in prefs.preferences)
            {
                if (p == null || p.minion == null || !p.minion.MatchesSaveKey(name) || active.ContainsKey(p.minion)) continue;
                active[p.minion] = p;
                BleedDurationBonus = Mathf.Max(BleedDurationBonus, p.bleedDurationBonus);
                BleedBurstRatioBonus = Mathf.Max(BleedBurstRatioBonus, p.bleedBurstRatioBonus);
                ExposeBonusPerStackBonus = Mathf.Max(ExposeBonusPerStackBonus, p.exposeBonusPerStackBonus);
            }
    }

    /// <summary>소환수 피해 배율(자동 공격·대시·우클릭 스킬 공통). 강화가 없으면 1.</summary>
    public static float DamageMultiplier(MainMinionDataSO minion)
        => minion != null && active.TryGetValue(minion, out var p) ? 1f + Mathf.Max(0f, p.damageBonus) : 1f;

    /// <summary>현현 효과 확률에 더하는 값(이미 상태이상을 가진 현현 효과에만 쓴다 — 음식은 상태이상을 새로 걸지 못한다).</summary>
    public static float InfusionChanceBonus(MainMinionDataSO minion)
        => minion != null && active.TryGetValue(minion, out var p) ? Mathf.Max(0f, p.infusionChanceBonus) : 0f;

    public static bool IsBoosted(MainMinionDataSO minion) => minion != null && active.ContainsKey(minion);
}
