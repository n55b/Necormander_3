using UnityEngine;

/// <summary>Damage modifiers and the rules shared by combat callers.</summary>
public static class DamageRules
{
    /// <summary>
    /// 방어력을 무시하는가 = '고정피해 성격'인가. 세 경우를 OR 로 묶는다:
    ///   · 속성이 Fixed(순수 고정피해)  · 갈래가 Debuff(아군 상태이상)  · 갈래가 EnemyDebuff(적 상태이상)
    /// Fixed 는 속성 축, Debuff/EnemyDebuff 는 갈래 축이라 두 축을 같이 본다.
    /// 크리·빙결 파쇄도 이 하나가 같이 가른다(고정피해는 크리 안 뜨고, 빙결도 안 깬다 — 파쇄 자해 재귀 방지).
    /// (쉴드는 별개 — 고정피해도 쉴드는 못 뚫는다.)
    /// </summary>
    public static bool IgnoresDefense(DamageInfo info)
        => info.type == DamageType.Fixed
        || info.category == DamageCategory.Debuff
        || info.category == DamageCategory.EnemyDebuff;

    /// <summary>치명타가 터질 수 있는가. 고정피해엔 안 붙는다.</summary>
    public static bool CanCrit(DamageInfo info) => info.category != DamageCategory.Item && (!IgnoresDefense(info) || info.allowCrit);   // 아이템 피해는 치명타 없음

    /// <summary>이 직접 피해가 빙결을 깨는가(CharacterStatus.OnDirectDamageTaken 관문). 반응 터짐(출혈·취약)과는 무관하다 —
    /// 터짐은 교대 진입 일격의 TriggerReaction 하나가 정한다. 상태이상 피해(파쇄 자해 포함)는 막아 재귀를 끊는다.</summary>
    public static bool BreaksFreeze(DamageInfo info) => !IgnoresDefense(info);

    /// <summary>유닛의 공격 속성을 직접 피해의 DamageType 으로 옮긴다.</summary>
    public static DamageType FromAttackType(AttackType t)
        => t == AttackType.Magic ? DamageType.Magic : DamageType.Physical;

    /// <summary>적발 피해 갈래(티어)인가. 명중/회피 판정과 피격 방향 효과가 이걸로 갈린다.</summary>
    public static bool IsEnemyTier(DamageCategory c)
        => c == DamageCategory.EnemyMinion || c == DamageCategory.EnemyElite
        || c == DamageCategory.EnemyBoss || c == DamageCategory.EnemyDebuff;

    /// <summary>플레이어 진영이 낸 피해 갈래인가. 시전자에 스탯이 없을 때(미니언 스킬 등)
    /// 크리·증폭 스탯을 플레이어에서 빌려도 되는지를 이걸로 가른다.</summary>
    public static bool IsPlayerSourced(DamageCategory c)
        => c == DamageCategory.BasicAttack || c == DamageCategory.Skill
        || c == DamageCategory.DashAttack;

    /// <param name="exposedBonus">약점 노출로 받는 모든 피해 증가 비율(CharacterStatus.ExposedDamageBonus). 피해 종류를 가리지 않는다.</param>
    internal static float CalculateBeforeDefense(DamageInfo info, CharacterStat attacker, bool vulnerable, out bool isCritical, float exposedBonus = 0f)
    {
        float amount = info.amount;
        if (exposedBonus > 0f) amount *= 1f + exposedBonus;
        // Bleed scales as physical damage while retaining its status-specific damage type.
        if (vulnerable && info.type is DamageType.Physical or DamageType.Bleed)
            amount *= 1f + StatusRules.VULNERABLE_DAMAGE_BONUS;

        if (attacker != null)
        {
            float amplification = info.type == DamageType.Physical ? attacker.PHYS_AMP
                : info.type == DamageType.Magic ? attacker.MAGIC_AMP : 0f;
            if (amplification != 0f) amount *= 1f + amplification;
        }

        if (info.category == DamageCategory.Debuff && info.debuffMultiplier != 1f)
            amount *= info.debuffMultiplier;

        isCritical = attacker != null && CanCrit(info) && attacker.CRIT_CHANCE > 0f &&
            Random.value * 100f < attacker.CRIT_CHANCE;
        return isCritical ? amount * (attacker.CRIT_DAMAGE / 100f) : amount;
    }

    internal static float ApplyDefense(float amount, DamageInfo info, float defensePercent)
    {
        if (amount <= 0f) return 0f;
        return IgnoresDefense(info) ? amount : Mathf.Max(amount * (1f - defensePercent / 100f), 1f);
    }
}
