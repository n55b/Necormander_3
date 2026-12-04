using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

/// <summary>
/// 스탯 보정 한 조각(재사용). 강화 레벨당 증가(valuePerLevel)를 스스로 갖는다.
/// EquipmentStatPassive(단일) 와 EquipmentBuffPassive(리스트) 가 공유한다.
/// </summary>
[System.Serializable]
public class StatEffect
{
    public StatType statType = StatType.Attack;

    [Tooltip("보정치. isPercent 면 0.1 = +10%, 아니면 고정치.")]
    public float value = 0.1f;

    [Tooltip("true=비율(합연산), false=고정치.")]
    public bool isPercent = true;

    [Tooltip("강화 레벨당 증가분(value 단위). 0 이면 강화 무관.")]
    public float valuePerLevel = 0f;

    public float Effective(int level) => value + valuePerLevel * Mathf.Max(0, level);

    /// <summary>그 단계의 문구("공격 +5"). 아이템 능력치 보정과 같은 뜻이라 그 문구를 쓴다.</summary>
    public string Describe(int level) => new ItemStatEffect { statType = statType, value = Effective(level), isPercent = isPercent }.AutoDescribe(1);

    public void Apply(CharacterStat stat, object source, int level)
    {
        if (stat == null) return;
        float v = Effective(level);
        if (isPercent) stat.Mods.AddPercent(source, statType, v);
        else           stat.Mods.AddFlat(source, statType, v);
    }
}

/// <summary>
/// 장비 패시브 한 개. EquipmentSO.passives 에 [SerializeReference] 로 담기므로 종류를 자유롭게 늘릴 수 있고
/// 장비 하나가 여러 개(1개 이상)를 가질 수 있다.
///
/// 종류(설계):
///   · 스탯형     (EquipmentStatPassive)          — 착용 중 상시, 플레이어 스탯 증가.
///   · 상태이상형 (EquipmentStatusPassive)        — 특정 상태이상의 부여 확률/강도 증가. 질의형.
///   · 조건형버프 (EquipmentConditionBuffPassive) — 조건 성립 '중' 계속 유지되는 스탯 버프(전투 고양). 매니저가 매 프레임 토글.
///   · 발동형버프 (EquipmentTriggerBuffPassive)   — 이벤트로 발동해 '다음 타격'에 소비되는 1회성 버프(밀침/끌기→다음 1타 강화).
///
/// 강화 스케일은 각 패시브가 자기 파라미터별로 enhanceLevel 을 반영한다(전역 배수 아님).
/// 나중에 미니언 패시브로 이관하려면 이 타입들을 그대로 재사용하면 된다(전부 CharacterStat + source 로만 동작).
/// </summary>
[System.Serializable]
public abstract class EquipmentPassive
{
    [HideInInspector, WorkshopKey] public string id;
    [Tooltip("인스펙터 식별용 라벨(표기 전용).")]
    public string label;

    /// <summary>착용 시. source 는 이 장비 인스턴스(해제 때 Mods.RemoveSource(source) 로 통째로 걷어내는 키).
    /// enhanceLevel = 장비 강화레벨(각 패시브가 파라미터별로 반영).</summary>
    public abstract void Apply(CharacterStat stat, object source, int enhanceLevel);

    /// <summary>해제 시. 스탯 보정은 매니저의 Mods.RemoveSource(source) 가 일괄 처리하므로 대개 비워도 된다.</summary>
    public virtual void Remove(CharacterStat stat, object source) { }

    /// <summary>그 강화 레벨의 문구. 제작실 장비 화면의 카드·요약이 쓴다. 기본은 메모(label).</summary>
    public virtual string Describe(int level) => label;

    protected static string Num(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>스탯형: 착용 중 상시 스탯 증가.</summary>
[System.Serializable]
public class EquipmentStatPassive : EquipmentPassive
{
    public StatEffect effect = new StatEffect();

    public override void Apply(CharacterStat stat, object source, int enhanceLevel)
        => effect?.Apply(stat, source, enhanceLevel);
    public override string Describe(int level) => effect != null ? effect.Describe(level) : label;
    // Remove: 매니저가 Mods.RemoveSource(source) 로 처리 → 오버라이드 불필요.
}

/// <summary>
/// 상태이상형: 특정 상태이상의 부여 확률/강도를 올린다. 질의형(착용 시 걸어둘 영구 상태 없음) —
/// 플레이어가 직접 낸 스킬 타격(지금 게임에는 없음)이 굴린다. 소환수 스킬은 소환수가 낸 타격이라 굴리지 않는다.
/// 확률만 / 강도만 / 둘 다 전부 가능 — 안 쓰는 건 0 으로 둔다.
/// </summary>
[System.Serializable]
public class EquipmentStatusPassive : EquipmentPassive
{
    [Tooltip("어떤 상태이상에 대한 증폭인지. (예: Freeze)")]
    public StatusType status = StatusType.None;

    [Tooltip("플레이어가 직접 낸 스킬 타격(지금 게임에는 없음)이 이 상태이상을 부여할 확률 보너스. 소환수 스킬은 소환수가 낸 타격이라 굴리지 않는다. 0.2 = +20%p.")]
    public float applyChanceBonus = 0f;
    [Tooltip("확률 보너스의 강화 레벨당 증가분.")]
    public float applyChancePerLevel = 0f;

    [Tooltip("이 상태이상의 강도 보너스(지속·피해 등). 0.3 = +30%.")]
    public float strengthBonus = 0f;
    [Tooltip("강도 보너스의 강화 레벨당 증가분.")]
    public float strengthPerLevel = 0f;

    public float EffectiveChance(int level) => applyChanceBonus + applyChancePerLevel * Mathf.Max(0, level);
    public float EffectiveStrength(int level) => strengthBonus + strengthPerLevel * Mathf.Max(0, level);

    public override void Apply(CharacterStat stat, object source, int enhanceLevel) { } // 질의형 — no-op

    // "<상태> 부여 확률 +a%p · 강도 +b%"(0인 쪽은 뺀다)
    public override string Describe(int level)
    {
        float chance = EffectiveChance(level) * 100f, strength = EffectiveStrength(level) * 100f;
        var parts = new List<string>();
        if (chance != 0f) parts.Add("부여 확률 " + (chance > 0f ? "+" : "") + Num(chance) + "%p");
        if (strength != 0f) parts.Add("강도 " + (strength > 0f ? "+" : "") + Num(strength) + "%");
        return DesignerInspectorLabels.EnumLabel(typeof(StatusType), status.ToString()) + " " + (parts.Count == 0 ? "(수치 없음)" : string.Join(" · ", parts));
    }
}

/// <summary>
/// 조건형 버프: 조건이 성립하는 '동안' effects 의 스탯을 부여한다(전투 고양 등).
/// 매니저(EquipmentInventoryManager)가 매 프레임 조건을 굴려 on/off 토글한다 — Apply 는 no-op.
///
/// InCombatNoRecentHit: 전투 중(방에 적 있음) + 마지막 피격 후 EffectiveDelay 초 경과 → ON.
///                      피격 시 OFF + 타이머 리셋. (나중에 Always 등 조건을 enum 에 추가하면 항시 버프도 같은 타입으로.)
/// </summary>
[System.Serializable]
public class EquipmentConditionBuffPassive : EquipmentPassive
{
    public BuffCondition condition = BuffCondition.InCombatNoRecentHit;

    [Tooltip("조건 재성립까지 필요한 무피격 시간(초). InCombatNoRecentHit 에서 사용.")]
    public float reapplyDelay = 5f;
    [Tooltip("무피격 시간의 강화 레벨당 증가분(초). 예: -0.1 이면 레벨당 0.1초 단축(5→4.5).")]
    public float reapplyDelayPerLevel = 0f;

    [Tooltip("조건 성립 중 부여할 스탯들(각자 강화 커브 가능). 새로 만든 패시브는 공격 +10% 하나로 시작한다.")]
    public List<StatEffect> effects = new List<StatEffect> { new StatEffect() };

    public float EffectiveDelay(int level) => Mathf.Max(0f, reapplyDelay + reapplyDelayPerLevel * Mathf.Max(0, level));

    public override void Apply(CharacterStat stat, object source, int enhanceLevel) { } // 드라이버 관리 — no-op
    public override string Describe(int level) => "전투 중 " + Num(EffectiveDelay(level)) + "초 무피격 동안 " +
        (effects != null && effects.Any(e => e != null) ? string.Join(", ", effects.Where(e => e != null).Select(e => e.Describe(level))) : "(능력치 없음)");
}

/// <summary>조건형 버프 발동 조건. 확장 가능(예: 나중에 Always 추가 → 항시 버프).</summary>
public enum BuffCondition
{
    [UnityEngine.InspectorName("진입 전투 없음 최근 타격")] InCombatNoRecentHit,   // 전투 중 + 최근 피격 없음
}

/// <summary>
/// 발동형 버프: 특정 이벤트로 발동해 잠깐 유지되다 '다음 타격'에 소비되는 1회성 버프(투지 등).
/// 매니저가 트리거 이벤트를 구독해 켜고, 다음 조건 타격의 데미지를 boost 한 뒤 소비한다. 비중첩(발동 시 지속만 갱신).
///
/// OnPushOrPull: 플레이어 진영이 적을 밀치거나 끌어당기면 발동. 소비 대상 = 다음 플레이어 기본공격 or 스킬 타격.
/// </summary>
[System.Serializable]
public class EquipmentTriggerBuffPassive : EquipmentPassive
{
    public BuffTrigger trigger = BuffTrigger.OnPushOrPull;

    [Tooltip("발동 후 유지 시간(초). 이 안에 조건 타격을 안 하면 사라진다.")]
    public float buffDuration = 3f;

    [Tooltip("소비되는 타격의 데미지 증가율. 0.2 = +20%.")]
    public float damageBonus = 0.2f;
    [Tooltip("데미지 증가율의 강화 레벨당 증가분. 0.02 = 레벨당 +2%.")]
    public float damageBonusPerLevel = 0f;

    public float EffectiveBonus(int level) => damageBonus + damageBonusPerLevel * Mathf.Max(0, level);

    public override void Apply(CharacterStat stat, object source, int enhanceLevel) { } // 드라이버 관리 — no-op
    public override string Describe(int level) => "적을 밀치거나 끌면 " + Num(buffDuration) + "초 안의 다음 타격 +" + Num(EffectiveBonus(level) * 100f) + "%";
}

/// <summary>
/// 이벤트 버프의 계기(26/12/04). 장비는 적의 상태를 특정 상태이상 이름이 아니라 '교대'·'반응 터짐' 같은 공통 이벤트로만 읽는다.
/// </summary>
public enum EquipmentEvent
{
    [UnityEngine.InspectorName("교대")] Swap,                 // Space 교대(PlayerSkillController.Swapped)
    [UnityEngine.InspectorName("반응 터짐")] ReactionBurst,   // 교대 진입 일격으로 반응형이 터짐(CharacterStatus.ReactionBurst)
}

/// <summary>
/// 이벤트 버프: 계기(교대·반응 터짐)가 일어나면 buffDuration 초 동안 effects 를 플레이어에게 준다(아군 강화).
/// 다시 일어나면 시간만 새로 잡는다(중첩 없음). 매니저(EquipmentInventoryManager)가 이벤트를 듣고 켜고 끈다 — Apply 는 no-op.
/// </summary>
[System.Serializable]
public abstract class EquipmentEventBuffPassive : EquipmentPassive
{
    [Tooltip("계기가 일어난 뒤 버프가 유지되는 시간(초). 다시 일어나면 시간만 새로 잡는다(중첩 없음).")]
    [Min(0f)] public float buffDuration = 3f;

    [Tooltip("유지되는 동안 줄 능력치(각자 강화 커브 가능).")]
    public List<StatEffect> effects = new List<StatEffect>();

    /// <summary>이 패시브를 켜는 계기.</summary>
    public abstract EquipmentEvent Trigger { get; }
    /// <summary>문구 앞머리("교대 후" 등).</summary>
    protected abstract string When { get; }

    public override void Apply(CharacterStat stat, object source, int enhanceLevel) { } // 드라이버 관리 — no-op
    public override string Describe(int level) => When + " " + Num(buffDuration) + "초 동안 " +
        (effects != null && effects.Any(e => e != null) ? string.Join(", ", effects.Where(e => e != null).Select(e => e.Describe(level))) : "(능력치 없음)");
}

/// <summary>교대 템포(26/12/04): 교대 후 N초 동안 평타 피해 +X(기본 3초, 평타 배율 +0.2 = +20%). AS 갈래는 유지 시간을 늘린다.</summary>
[System.Serializable]
public class EquipmentSwapTempoPassive : EquipmentEventBuffPassive
{
    public EquipmentSwapTempoPassive()
    {
        buffDuration = 3f;
        effects = new List<StatEffect> { new StatEffect { statType = StatType.BasicAttackMultiplier, value = 0.2f, isPercent = false } };
    }
    public override EquipmentEvent Trigger => EquipmentEvent.Swap;
    protected override string When => "교대 후";
}

/// <summary>반응 추격(26/12/04): 교대 진입 일격으로 반응형이 터지면 N초 동안 공격력 +X(기본 4초, +3).</summary>
[System.Serializable]
public class EquipmentReactionChasePassive : EquipmentEventBuffPassive
{
    public EquipmentReactionChasePassive()
    {
        buffDuration = 4f;
        effects = new List<StatEffect> { new StatEffect { statType = StatType.Attack, value = 3f, isPercent = false } };
    }
    public override EquipmentEvent Trigger => EquipmentEvent.ReactionBurst;
    protected override string When => "반응 터짐 후";
}

/// <summary>발동형 버프 트리거. 확장 가능.</summary>
public enum BuffTrigger
{
    [UnityEngine.InspectorName("발생 시 밀기 또는 당기기")] OnPushOrPull,   // 적을 밀치거나 끌어당김
}
