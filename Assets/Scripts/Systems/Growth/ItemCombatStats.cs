using UnityEngine;

/// <summary>
/// 아이템 능력치 중 '피해'에 붙는 것의 실행(26/12/09 아이템 목록 묶음 1). 능력치 값은 플레이어 CharacterStat 게터가 읽고,
/// 여기서는 어느 피해에 곱할지만 정한다. 판정 함수(ApplyOutgoing·ApplyIncoming·LifestealOf)는 점검(WorkshopItemCheck)이 직접 부른다.
///   · 교대 피해: 교대 진입 일격(DamageInfo.triggersReaction)만. 출혈 터짐 같은 반응 피해는 넣지 않는다.
///   · 소환수 피해: 소환수가 내는 모든 피해(minionSource 가 있는 평타·대시·스킬 + 진입 일격).
///   · 소환수 평타 피해 / 소환수 대시 피해: minionSource 가 있는 평타(마무리) / 대시.
///   · 받는 피해: 플레이어가 맞는 직접 피해(적·함정). 상태이상 틱(Debuff·EnemyDebuff)은 넣지 않는다.
///   · 평타 흡혈: 플레이어 평타(소환수 제외)가 방어·보호막 뒤 실제로 준 피해(넘친 피해 제외)의 비율만큼 회복.
/// 갈래가 다른 배율끼리는 곱한다(소환수 피해 +10%, 소환수 대시 피해 +20% = x1.1 x1.2). 같은 능력치 안에서는 합산이다.
/// 받는 보호막은 CharacterStatus(보호막을 주는 곳), 바람 칼날 피해·사거리는 ItemProjectileEffect 가 읽는다.
/// </summary>
public static class ItemCombatStats
{
    private static float pendingHeal;          // 1 미만 회복은 모아 두었다가 1 이상이 되면 준다('+0' 글자 방지)
    private static CharacterStat pendingOwner; // 플레이어가 바뀌면 모은 값을 버린다

    // 도메인 리로드를 꺼도 두 번 구독하지 않게 먼저 뺀다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        DamageEventBus.OnBeforeDamageCalculated -= OnBeforeDamage;
        DamageEventBus.OnDamageDealt -= OnDealt;
        DamageEventBus.OnBeforeDamageCalculated += OnBeforeDamage;
        DamageEventBus.OnDamageDealt += OnDealt;
        pendingHeal = 0f; pendingOwner = null;
        empowers.Clear();
        swapChargeBonus = 0f;
    }

    private static CharacterStat PlayerStat()
        => GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;

    private static void OnBeforeDamage(CharacterHealth target, ref DamageInfo info)
    {
        var player = PlayerStat();
        if (player == null || target == null) return;
        if (target.Stat != null && target.Stat.IsPlayer) ApplyIncoming(player, ref info);
        else
        {
            ApplyOutgoing(player, ref info);
            if (info.triggersReaction && swapChargeBonus > 0f && Time.time - swapChargeAt <= SwapChargeWindow) info.amount *= 1f + swapChargeBonus;
            if (empowers.Count > 0 && info.amount > 0f && EmpowerTargetOf(info, GameManager.Instance.PLAYERCONTROLLER.gameObject) is ItemEmpowerTarget aim)
                info.amount *= 1f + ConsumeEmpower(aim, ActionKey(info), Time.time);
        }
    }

    /// <summary>소환수가 낸 피해인가(시전자가 있는 타격, 또는 시전자가 없는 교대 진입 일격).</summary>
    public static bool IsMinionHit(DamageInfo info) => info.minionSource != null || info.triggersReaction;

    /// <summary>플레이어 쪽이 적에게 주는 피해에 소환수·교대 배율을 곱한다. 대상이 플레이어인 피해에는 부르지 않는다.</summary>
    public static void ApplyOutgoing(CharacterStat player, ref DamageInfo info)
    {
        if (player == null || info.amount <= 0f || !IsMinionHit(info)) return;
        float mult = player.MINION_DAMAGE_MULT;
        if (info.triggersReaction) mult *= player.SWAP_DAMAGE_MULT;
        if (info.minionSource != null && info.category == DamageCategory.BasicAttack) mult *= player.MINION_BASIC_DAMAGE_MULT;
        if (info.minionSource != null && info.category == DamageCategory.DashAttack) mult *= player.MINION_DASH_DAMAGE_MULT;
        info.amount *= mult;
    }

    /// <summary>받는 피해가 곱해지는 피해인가: 상태이상 틱이 아닌 양수 피해.</summary>
    public static bool TakesDamageTaken(DamageInfo info)
        => info.amount > 0f && info.category != DamageCategory.Debuff && info.category != DamageCategory.EnemyDebuff;

    /// <summary>플레이어가 맞는 피해에 받는 피해 배율을 곱한다.</summary>
    public static void ApplyIncoming(CharacterStat player, ref DamageInfo info)
    {
        if (player == null || !TakesDamageTaken(info)) return;
        info.amount *= player.DAMAGE_TAKEN_MULT;
    }

    /// <summary>플레이어 평타(소환수 제외)인가. 흡혈이 읽는다.</summary>
    public static bool IsPlayerBasicAttack(DamageInfo info, GameObject playerObject)
        => info.category == DamageCategory.BasicAttack && info.minionSource == null && playerObject != null && info.attacker == playerObject;

    /// <summary>실제로 준 피해 dealt 에서 회복할 양.</summary>
    public static float LifestealOf(CharacterStat player, float dealt) => player != null && dealt > 0f ? dealt * player.BASIC_LIFESTEAL : 0f;


    // ── 교대 충전(26/12/09 묶음 5): 교대할 때 주머니가 잰 보너스를 그 교대의 진입 일격(교대 뒤 2초 안)에 곱한다 ──
    private static float swapChargeBonus, swapChargeAt;
    private const float SwapChargeWindow = 2f;
    public static void SetSwapCharge(float bonus) { swapChargeBonus = Mathf.Max(0f, bonus); swapChargeAt = Time.time; }
    internal static float SwapChargeBonus => swapChargeBonus;

    // ── 다음 공격 강화(26/12/09 묶음 3) ─────────────────────────────────
    // 효과(출처)마다 장전 하나: 대상·피해 %·남은 횟수·끝나는 시각. 한 동작(휘두르기·진입 일격·투사체 하나)이 여러 적을 맞히면
    // 처음 맞을 때 1회를 쓰고 같은 동작의 나머지 타격에도 같은 강화를 준다(lastAction).
    internal sealed class Empower
    {
        public object source; public ItemEmpowerTarget target; public float bonus; public int charges; public float endsAt; public object lastAction;
    }
    private static readonly System.Collections.Generic.List<Empower> empowers = new System.Collections.Generic.List<Empower>();
    internal static System.Collections.Generic.IReadOnlyList<Empower> Empowers => empowers;

    /// <summary>장전. 이미 있으면 횟수를 최대치까지만 채우고(더 쌓지 않음) 피해 %와 시간을 새로 잡는다. duration 0 = 쓸 때까지.</summary>
    public static void Arm(object source, ItemEmpowerTarget target, float bonus, int maxCharges, float duration) => Arm(source, target, bonus, maxCharges, duration, Time.time);
    internal static void Arm(object source, ItemEmpowerTarget target, float bonus, int maxCharges, float duration, float now)
    {
        if (source == null || maxCharges <= 0) return;
        var e = empowers.Find(x => x.source == source);
        if (e == null) { e = new Empower { source = source }; empowers.Add(e); }
        e.target = target; e.bonus = bonus;
        e.charges = Mathf.Max(e.charges, maxCharges);
        if (e.charges > maxCharges) e.charges = maxCharges;
        e.endsAt = duration > 0f ? now + duration : float.PositiveInfinity;
    }

    /// <summary>이 타격의 강화 합(0.4 = +40%). 같은 동작이면 횟수를 다시 쓰지 않는다. 다 쓴 장전은 다른 동작이 오면 지운다.</summary>
    internal static float ConsumeEmpower(ItemEmpowerTarget target, object action, float now)
    {
        float sum = 0f;
        for (int i = empowers.Count - 1; i >= 0; i--)
        {
            var e = empowers[i];
            if (now > e.endsAt) { empowers.RemoveAt(i); continue; }
            if (e.target != target) continue;
            if (action != null && Equals(e.lastAction, action)) { sum += e.bonus; continue; }
            if (e.charges <= 0) { empowers.RemoveAt(i); continue; }
            e.charges--; e.lastAction = action; sum += e.bonus;
        }
        return sum;
    }

    /// <summary>이 피해가 강화 대상이면 그 대상. 평타 = 플레이어 평타, 교대 일격 = 진입 일격, 바람 칼날 = 표식이 있는 아이템 투사체, 소환수 평타 = 소환수 마무리.</summary>
    public static ItemEmpowerTarget? EmpowerTargetOf(DamageInfo info, GameObject playerObject)
    {
        if (IsPlayerBasicAttack(info, playerObject)) return ItemEmpowerTarget.PlayerBasic;
        if (info.triggersReaction) return ItemEmpowerTarget.SwapStrike;
        if (info.windBlade && info.category == DamageCategory.Item) return ItemEmpowerTarget.WindBlade;
        if (info.minionSource != null && info.category == DamageCategory.BasicAttack) return ItemEmpowerTarget.MinionBasic;
        return null;
    }

    /// <summary>한 동작의 표식: 플레이어 평타는 휘두르기 토큰, 나머지는 동작 번호.</summary>
    public static object ActionKey(DamageInfo info)
        => info.playerBasicAttack != null ? (object)info.playerBasicAttack : info.statusActionId != 0 ? (object)info.statusActionId : null;

    private static void OnDealt(CharacterHealth target, DamageInfo info, float dealt, float shield)
    {
        var player = PlayerStat();
        if (player == null || player.Health == null || target == null || target == player.Health) return;
        if (!IsPlayerBasicAttack(info, GameManager.Instance.PLAYERCONTROLLER.gameObject)) return;
        float heal = LifestealOf(player, dealt);
        if (heal <= 0f) return;
        if (pendingOwner != player) { pendingOwner = player; pendingHeal = 0f; }
        pendingHeal += heal;
        if (pendingHeal < 1f) return;
        float whole = Mathf.Floor(pendingHeal);
        pendingHeal -= whole;
        player.Health.Heal(whole);
    }
}
