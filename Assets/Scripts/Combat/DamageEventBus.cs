using UnityEngine;
using System;

/// <summary>
/// 전투 중 발생하는 주요 이벤트(피격, 명중, 사망 등)를 전역적으로 중계하는 이벤트 버스입니다.
/// 장비·증강·보스 피해 보정과 화면 연출이 특정 엔티티 코드에 결합되지 않고 이 버스를 구독합니다.
/// </summary>
public static class DamageEventBus
{
    /// <summary>
    /// 공격이 명중하여 데미지 계산이 시작되기 직전 (여기서 데미지 증폭/감소 연산 수행)
    /// 인자: 피해자(CharacterHealth), 공격 정보(ref DamageInfo)
    /// </summary>
    public delegate void DamageCalculationHandler(CharacterHealth target, ref DamageInfo info);
    public static event DamageCalculationHandler OnBeforeDamageCalculated;

    /// <summary>
    /// 실제 데미지를 입었을 때 (반사 대미지, 타격 횟수 누적 등에 사용)
    /// 인자: 피해자(CharacterHealth), 공격 정보(DamageInfo)
    /// </summary>
    public static event Action<CharacterHealth, DamageInfo> OnDamageReceived;

    /// <summary>방어·보호막을 지나 실제로 준 피해(26/12/09). 인자: 피해자, 공격 정보, 준 피해 = 보호막이 흡수한 양 + 깎인 체력(넘친 피해 제외),
    /// 그중 보호막이 흡수한 양. 0 이하면 발행하지 않는다. 아이템 평타 흡혈(ItemCombatStats)과 성장 목표(ItemPouch)가 듣는다.</summary>
    public static event Action<CharacterHealth, DamageInfo, float, float> OnDamageDealt;

    /// <summary>회피/무적을 통과한 양수 피해의 명중 결과. 대상별 1회이며 보호막 명중도 포함한다.
    /// 가드 소모량 미리 계산에서는 발행하지 않는다. 치명타를 다시 추첨하지 않고 실제 결과를 전달한다.</summary>
    public static event Action<CharacterHealth, CharacterStat, DamageInfo, bool> OnAttackHitResolved;

    /// <summary>회피율로 공격이 빗나갔을 때(피해자, 공격자 스탯). 대시 무적으로 피한 것은 포함하지 않는다.
    /// 아이템 계기 효과의 회피 계기(ItemBuffTrigger.Evade, ItemPouch)가 듣는다.</summary>
    public static event Action<CharacterHealth, CharacterStat> OnEvasionOccurred;

    /// <summary>
    /// 엔티티가 사망했을 때 사망자와 마지막 피해 정보를 알린다.
    /// </summary>
    public static event Action<CharacterHealth, DamageInfo> OnEntityDied;

    // --- 이벤트 트리거 헬퍼 함수 --- //

    public static void TriggerBeforeDamageCalculated(CharacterHealth target, ref DamageInfo info)
    {
        OnBeforeDamageCalculated?.Invoke(target, ref info);
    }

    public static void TriggerDamageReceived(CharacterHealth target, DamageInfo info)
    {
        OnDamageReceived?.Invoke(target, info);
    }

    public static void TriggerDamageDealt(CharacterHealth target, DamageInfo info, float dealt, float shield)
    {
        if (dealt > 0f) OnDamageDealt?.Invoke(target, info, dealt, shield);
    }

    public static void TriggerAttackHitResolved(CharacterHealth target, CharacterStat attacker, DamageInfo info, bool critical)
    {
        OnAttackHitResolved?.Invoke(target, attacker, info, critical);
    }

    public static void TriggerEvasionOccurred(CharacterHealth target, CharacterStat attackerStat)
    {
        OnEvasionOccurred?.Invoke(target, attackerStat);
    }

    public static void TriggerEntityDied(CharacterHealth target, DamageInfo info)
    {
        OnEntityDied?.Invoke(target, info);
    }
}
