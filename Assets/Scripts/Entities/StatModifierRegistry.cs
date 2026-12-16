using System.Collections.Generic;

/// <summary>
/// 런타임에 보정할 수 있는 스탯의 종류. 보물/유물/장비/서브 소환수가 전부 이 키로 보정치를 건다.
///
/// [중요] 값을 반드시 명시적으로 박는다. 예전엔 암묵적 인덱스였는데, 중간의 RespawnTime(3)을
/// 지웠더니 뒤 항목이 전부 하나씩 밀려서 에셋 2개가 조용히 다른 스탯을 가리켰다.
/// 에셋은 이 숫자를 그대로 직렬화하므로, 항목을 지울 땐 번호를 비워두고 재사용하지 않는다.
///
/// 원래 GemSO.cs 에 있었는데 젬 시스템을 철거하면서 이리로 옮겼다.
/// </summary>
public enum StatType
{
    [UnityEngine.InspectorName("공격")] Attack = 0,         // 물리 공격력 (배율: 0.1 = 10% 증가)
    [UnityEngine.InspectorName("체력")] Health = 1,         // 최대 체력
    [UnityEngine.InspectorName("공격 속도")] AttackSpeed = 2,    // 공격 속도 (회/초)
    // 3 = 구 RespawnTime (삭제됨 — 재사용 금지)
    // 4, 5, 6 = 구 투척 스탯. 투척 철거와 함께 삭제 — 재사용 금지.

    // ── 26/07/17 스탯 재설계 ──────────────────────────────────────
    [UnityEngine.InspectorName("마법")] Magic = 10,                    // 마법 공격력
    [UnityEngine.InspectorName("방어")] Defense = 11,                  // 방어력(%). 감소율 상한 75%
    [UnityEngine.InspectorName("이동 속도")] MoveSpeed = 12,
    [UnityEngine.InspectorName("치명타 확률")] CritChance = 13,               // 치명타 확률(%)
    [UnityEngine.InspectorName("치명타 피해")] CritDamage = 14,               // 치명타 피해량(%)
    [UnityEngine.InspectorName("회피율")] Evasion = 15,                  // 회피율 (0~1)
    [UnityEngine.InspectorName("명중률")] Accuracy = 16,                 // 적중률 (0~1). 기본 1 = 100%
    [UnityEngine.InspectorName("스킬 재사용 대기 감소")] SkillCooldownReduction = 17,   // 스킬 쿨감(%) — 플레이어 전용. 합연산, 상한 없음
    [UnityEngine.InspectorName("대시 재사용 대기 감소")] DashCooldownReduction = 18,    // 대쉬 쿨감(%) — 플레이어 전용
    [UnityEngine.InspectorName("평타 공격 배율")] BasicAttackMultiplier = 19,    // 평타 1·2타 배율 — 플레이어 전용
    [UnityEngine.InspectorName("물리 피해 증폭")] PhysDamageAmp = 20,            // 물리 피해 증폭 (0.1 = +10%). 유물로만 오른다
    [UnityEngine.InspectorName("마법 피해 증폭")] MagicDamageAmp = 21,           // 마법 피해 증폭
    [UnityEngine.InspectorName("행운")] Luck = 22,                    // 행운(%). 5 = 확률 +5%p. 지정된 효과만 사용한다.
    [UnityEngine.InspectorName("대시 거리")] DashDistance = 23,             // Percent: 0.03 = 거리 +3%
    [UnityEngine.InspectorName("대시 충전 속도")] DashRechargeSpeed = 24,        // Percent: 0.05 = 충전 속도 +5%
    [UnityEngine.InspectorName("대시 충전 횟수")] DashCharges = 25,              // Flat: 최대 충전 횟수
    [UnityEngine.InspectorName("치명타 초과분 변환")] CritOverflowConversion = 26,   // Flat > 0이면 100% 초과 확률을 10% 단위로 피해로 변환

    // ── 26/12/09 아이템 목록 묶음 1. 모두 비율 전용(0.1 = +10%, ItemAuthoring.PercentOnlyStats)이고 CharacterStat 게터가 읽는다 ──
    [UnityEngine.InspectorName("교대 가속")] SwapHaste = 27,              // + = 교대 대기 감소, - = 증가. 공식은 PlayerSkillController.SwapCooldownDuration
    [UnityEngine.InspectorName("교대 피해")] SwapDamage = 28,             // 교대 진입 일격 피해(ItemCombatStats)
    [UnityEngine.InspectorName("소환수 피해")] MinionDamage = 29,         // 소환수가 내는 모든 피해(평타·대시·스킬·진입 일격)
    [UnityEngine.InspectorName("소환수 평타 피해")] MinionBasicDamage = 30,
    [UnityEngine.InspectorName("소환수 대시 피해")] MinionDashDamage = 31,
    [UnityEngine.InspectorName("받는 피해")] DamageTaken = 32,            // 플레이어가 적에게서 받는 피해. - 면 덜 받는다
    [UnityEngine.InspectorName("평타 흡혈")] BasicLifesteal = 33,         // 플레이어 평타가 실제로 준 피해의 비율만큼 회복
    [UnityEngine.InspectorName("받는 보호막")] ShieldGain = 34,           // 플레이어가 받는 모든 보호막(CharacterStatus)
    [UnityEngine.InspectorName("바람 칼날 피해")] BladeDamage = 35,       // '바람 칼날로 셈'을 켠 투사체 효과만
    [UnityEngine.InspectorName("바람 칼날 사거리")] BladeRange = 36,
}

/// <summary>
/// 한 유닛의 런타임 스탯 보정치 저장소. CharacterStat 하나당 하나씩 들고 있다.
///
/// 예전엔 StatEventBus 가 ref 파라미터 4개(atk/hp/atkSpd/moveSpd)를 넘기는 방식이었는데,
/// 스탯이 10개로 늘면서 시그니처가 감당이 안 됐다. 그리고 그 버스는 구독자가 한 명도
/// 없어서 실제로는 아무것도 안 하고 있었다. 그래서 키-값 방식으로 갈아엎었다.
///
/// [보정 방식 2가지]
///   Flat    — 고정치 합산. 예: 서브 소환수의 최대 체력 +20
///   Percent — 비율 합산(합연산). 예: 유물 30% + 유물 30% = +60% (곱연산 아님, 기획 확정)
///
/// 최종값은 대체로 (base + Flat) * (1 + Percent) 로 조립한다. 조립은 CharacterStat 이 한다 —
/// 스탯마다 상한이나 반전 같은 사정이 달라서 여기서 일괄 처리하면 오히려 숨는다.
///
/// [source] 보정치를 건 주체(유물 인스턴스 등). 나중에 그 유물만 떼어낼 때 RemoveSource 로
/// 한 번에 걷어낸다. 없애는 쪽을 안 만들어두면 버프가 영원히 눌러앉는다.
/// </summary>
public class StatModifierRegistry
{
    private readonly Dictionary<StatType, float> _flat = new Dictionary<StatType, float>();
    private readonly Dictionary<StatType, float> _percent = new Dictionary<StatType, float>();

    // source -> 그 source 가 건 (스탯, 값, isPercent) 목록
    private readonly Dictionary<object, List<(StatType type, float value, bool percent)>> _bySource
        = new Dictionary<object, List<(StatType, float, bool)>>();

    /// <summary>고정치 보정을 건다. 예: AddFlat(relic, StatType.Health, 20f)</summary>
    public void AddFlat(object source, StatType type, float value) => Add(source, type, value, false);

    /// <summary>비율 보정을 건다. 0.3 = +30%. 같은 스탯에 여러 개면 합연산.</summary>
    public void AddPercent(object source, StatType type, float value) => Add(source, type, value, true);

    private void Add(object source, StatType type, float value, bool percent)
    {
        if (value == 0f) return;

        var table = percent ? _percent : _flat;
        table.TryGetValue(type, out float cur);
        table[type] = cur + value;

        if (source == null) return; // 뗄 수 없는 영구 보정
        if (!_bySource.TryGetValue(source, out var list))
        {
            list = new List<(StatType, float, bool)>();
            _bySource[source] = list;
        }
        list.Add((type, value, percent));
    }

    /// <summary>그 source 가 걸었던 보정치를 전부 되돌린다.</summary>
    public void RemoveSource(object source)
    {
        if (source == null || !_bySource.TryGetValue(source, out var list)) return;

        foreach (var (type, value, percent) in list)
        {
            var table = percent ? _percent : _flat;
            if (!table.TryGetValue(type, out float cur)) continue;
            table[type] = cur - value;
        }
        _bySource.Remove(source);
    }

    /// <summary>비율 보정을 올리는 쪽(양수 합)과 내리는 쪽(음수 합의 크기)으로 나눠 읽는다. 교대 가속 감쇠 공식처럼
    /// 둘을 서로 상쇄하지 않고 따로 쓸 때 쓴다. source 없이 건 영구 보정은 목록에 없어 합계와의 차이로 부호대로 더한다.</summary>
    public void PercentSplit(StatType type, out float up, out float down)
    {
        up = 0f; down = 0f;
        foreach (var list in _bySource.Values)
            foreach (var (t, v, p) in list)
                if (p && t == type) { if (v > 0f) up += v; else down -= v; }
        float rest = Percent(type) - (up - down);
        if (rest > 0.00001f) up += rest; else if (rest < -0.00001f) down -= rest;
    }

    /// <summary>합산된 고정치. 없으면 0.</summary>
    public float Flat(StatType type) => _flat.TryGetValue(type, out float v) ? v : 0f;

    /// <summary>합산된 비율. 없으면 0 (= 보정 없음). 0.6 이면 +60%.</summary>
    public float Percent(StatType type) => _percent.TryGetValue(type, out float v) ? v : 0f;

    public void Clear()
    {
        _flat.Clear();
        _percent.Clear();
        _bySource.Clear();
    }
}
