using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 반응형 상태이상 아이템 효과의 실행(26/12/04). 주머니(ItemPouch)의 효과를 세어 피해·처치 이벤트에서 처리한다.
///   · 치명타 시 반응형 스택(약점 표식): 플레이어 평타 치명타 → 그 적의 반응형 스택 +n(새로 걸지 않음)
///   · 반응형 상태이상 퍼뜨리기(역병 운반자): 소환수 타격 → 확률로 주변 적에게 같은 반응형 n스택
///   · 터짐 치명타 허용(타오르는 심장): 출혈 터짐 피해(DamageType.Burst)에 치명타 판정을 켠다(태그 비례 보너스는 태그 기능이 생기면 붙인다)
///   · 처치 시 상태이상 전이(전염): 상태이상이 걸린 적 처치 → 가까운 적에게 같은 상태이상 n스택·짧은 지속
/// 아이템은 반응형 상태이상을 새로 만들지 못한다 — 모두 이미 걸린 상태이상만 늘리거나 옮긴다.
/// </summary>
public static class ItemReactionDriver
{
    private static readonly List<ItemCritReactiveStackEffect> critStacks = new List<ItemCritReactiveStackEffect>();
    private static readonly List<ItemReactiveSpreadEffect> spreads = new List<ItemReactiveSpreadEffect>();
    private static readonly List<ItemBurstCritEffect> burstCrits = new List<ItemBurstCritEffect>();
    private static readonly List<ItemStatusContagionEffect> contagions = new List<ItemStatusContagionEffect>();
    private static readonly List<StatusType> scratch = new List<StatusType>();
    private static readonly List<CharacterStatus> enemies = new List<CharacterStatus>();

    // 도메인 리로드를 꺼도 두 번 구독하지 않게 먼저 뺀다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        DamageEventBus.OnAttackHitResolved -= OnHit;
        DamageEventBus.OnBeforeDamageCalculated -= OnBeforeDamage;
        DamageEventBus.OnEntityDied -= OnDied;
        DamageEventBus.OnAttackHitResolved += OnHit;
        DamageEventBus.OnBeforeDamageCalculated += OnBeforeDamage;
        DamageEventBus.OnEntityDied += OnDied;
    }

    private static CharacterStat PlayerStat()
        => GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;
    private static bool IsPlayer(GameObject go)
        => go != null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null && go == GameManager.Instance.PLAYERCONTROLLER.gameObject;
    private static float PlayerPower() { var s = PlayerStat(); return s != null ? s.ATK * (1f + s.PHYS_AMP) : 0f; }
    private static CharacterStatus StatusOf(CharacterHealth h)
        => h == null ? null : h.TryGetComponent(out CharacterStatus own) ? own : h.GetComponentInParent<CharacterStatus>();
    private static bool Alive(CharacterStatus s)
    {
        if (s == null || !s.isActiveAndEnabled) return false;
        var h = s.TryGetComponent(out CharacterHealth own) ? own : s.GetComponentInChildren<CharacterHealth>();
        return h == null || !h.IsDead;
    }

    private static void OnHit(CharacterHealth target, CharacterStat attacker, DamageInfo info, bool critical)
    {
        var pouch = ItemPouch.Instance;
        var status = StatusOf(target);
        if (pouch == null || status == null || !CharacterStatus.ActiveEnemies.Contains(status)) return;

        // 약점 표식: 플레이어 평타(소환수 자동 공격 제외)의 치명타
        if (critical && info.category == DamageCategory.BasicAttack && info.minionSource == null && IsPlayer(info.attacker))
        {
            pouch.CollectEffects(critStacks);
            int add = 0;
            foreach (var e in critStacks) add += e.stacks;
            if (add > 0)
                foreach (var type in StatusRules.ReactiveTypes)
                    if (status.HasStatus(type)) status.ApplyStatus(type, 0f, add, power: PlayerPower(), actionId: DamageInfo.NewStatusAction());
        }

        // 역병 운반자: 소환수 타격. 대쉬·자동 공격·우클릭 스킬은 minionSource, 교대 진입 일격은 시전자가 없어 triggersReaction 으로 안다.
        if (info.minionSource != null || info.triggersReaction)
        {
            pouch.CollectEffects(spreads);
            if (spreads.Count == 0) return;
            float chance = 0f, radius = 0f; int stacks = 1;
            foreach (var e in spreads) { chance += e.chance; radius = Mathf.Max(radius, e.radius); stacks = Mathf.Max(stacks, e.stacks); }
            scratch.Clear();
            foreach (var type in StatusRules.ReactiveTypes) if (status.HasStatus(type)) scratch.Add(type);
            if (scratch.Count == 0 || Random.value >= Mathf.Clamp01(chance)) return;
            Vector2 at = status.transform.position;
            enemies.Clear(); enemies.AddRange(CharacterStatus.ActiveEnemies);
            foreach (var other in enemies)
            {
                if (other == status || !Alive(other) || ((Vector2)other.transform.position - at).sqrMagnitude > radius * radius) continue;
                foreach (var type in scratch) other.ApplyStatus(type, 0f, stacks, power: PlayerPower(), actionId: DamageInfo.NewStatusAction());
            }
        }
    }

    // 타오르는 심장: 출혈 터짐도 치명타 판정(플레이어 치명타 확률·피해)
    private static void OnBeforeDamage(CharacterHealth target, ref DamageInfo info)
    {
        if (info.type != DamageType.Burst || ItemPouch.Instance == null) return;
        ItemPouch.Instance.CollectEffects(burstCrits);
        if (burstCrits.Count > 0) info.allowCrit = true;
    }

    // 전염: 상태이상이 걸린 적을 처치하면 가까운 적에게 같은 상태이상을 옮긴다(경직·약점 노출 제외).
    private static void OnDied(CharacterHealth dead, DamageInfo info)
    {
        var pouch = ItemPouch.Instance;
        var status = StatusOf(dead);
        if (pouch == null || status == null || !CharacterStatus.ActiveEnemies.Contains(status)) return;
        pouch.CollectEffects(contagions);
        if (contagions.Count == 0) return;
        var effect = contagions[0];
        float ratio = effect.Ratio(contagions.Count);
        status.GetActiveStatuses(scratch);
        scratch.RemoveAll(t => t == StatusType.Hitstun || t == StatusType.Exposed || t == StatusType.None);
        if (scratch.Count == 0 || ratio <= 0f) return;

        Vector2 at = status.transform.position;
        enemies.Clear();
        foreach (var other in CharacterStatus.ActiveEnemies)
            if (other != status && Alive(other) && ((Vector2)other.transform.position - at).sqrMagnitude <= effect.radius * effect.radius) enemies.Add(other);
        enemies.Sort((a, b) => ((Vector2)a.transform.position - at).sqrMagnitude.CompareTo(((Vector2)b.transform.position - at).sqrMagnitude));
        int n = Mathf.Min(effect.targets, enemies.Count);
        var types = scratch.ToArray();
        for (int i = 0; i < n; i++)
            foreach (var type in types)
                enemies[i].ApplyStatus(type, StatusRules.DefaultDuration(type) * ratio, effect.stacks, power: PlayerPower(), actionId: DamageInfo.NewStatusAction());
    }
}
