using System.Collections.Generic;
using UnityEngine;

/// <summary>장비 착용/강화/패시브/저장 관리. 씬 배선과 기존 저장 형식을 유지한다.</summary>
[UnityEngine.Scripting.APIUpdating.MovedFrom(true, "", "Assembly-CSharp", "PlayerSkillInventoryManager")]
public class EquipmentInventoryManager : MonoBehaviour
{
    public static EquipmentInventoryManager Instance;

    public System.Action OnEquipmentUpdated;

    // [장비] 착용 중인 한 자루(런타임 전용, Unity 직렬화 안 함 → 없으면 null). 저장은 EquipmentSaveData 로.
    private EquipmentInstance _equipped;
    public EquipmentInstance EquippedEquipment => _equipped;
    public EquipmentSO Weapon => _equipped != null ? _equipped.baseData : null;
    private float _serendipityElapsed;
    private float _moveBuffRemaining;
    private readonly object _moveBuffSource = new object();

    // [조건형 버프] 착용 장비의 EquipmentConditionBuffPassive 상태 추적 + 플레이어 피격 훅.
    private class BuffState { public EquipmentConditionBuffPassive passive; public float noHitTimer; public bool active; }
    private readonly List<BuffState> _buffs = new List<BuffState>();
    private CharacterHealth _hookedHealth;

    // [발동형 버프] 이벤트 트리거(밀침/끌기) → 다음 타격 소비.
    private class TriggerState { public EquipmentTriggerBuffPassive passive; public float timer; public bool active; }
    private readonly List<TriggerState> _triggers = new List<TriggerState>();

    // [이벤트 버프] 교대·반응 터짐 → N초 능력치(교대 템포·반응 추격, 26/12/04). 스탯 출처 = 패시브 인스턴스.
    private class EventBuffState { public EquipmentEventBuffPassive passive; public float remaining; }
    private readonly List<EventBuffState> _eventBuffs = new List<EventBuffState>();

    /// <summary>지금 켜진 이벤트 버프와 남은 시간(교대 UI 옆 버프 표시용).</summary>
    public IEnumerable<(EquipmentEventBuffPassive passive, float remaining)> ActiveEventBuffs
    {
        get { foreach (var s in _eventBuffs) if (s.remaining > 0f) yield return (s.passive, s.remaining); }
    }

    /// <summary>
    /// GameManager 초기화 순서에서 InventoryManager와 함께 등록한다.
    /// </summary>
    public void Initialize() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── 장비 ─────────────────────────────────────────────────────────
    private static CharacterStat PlayerStat()
        => GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
            ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;

    /// <summary>
    /// 장비 한 자루를 착용한다. 기존 장비는 버려진다(한 자루 원칙).
    /// 장비 패시브만 적용하며 개인 액티브 스킬은 부여하지 않는다.
    /// </summary>
    public void EquipEquipment(EquipmentInstance inst)
    {
        var stat = PlayerStat();

        // 이전 장비 패시브 회수 (스탯 보정은 소스 키로 통째로 걷어낸다).
        stat?.Mods.RemoveSource(_moveBuffSource);
        _serendipityElapsed = 0f;
        _moveBuffRemaining = 0f;
        if (_equipped != null && stat != null)
        {
            stat.Mods.RemoveSource(_equipped);
            if (_equipped.baseData != null && _equipped.baseData.passives != null)
                foreach (var p in _equipped.baseData.passives) p?.Remove(stat, _equipped);
        }

        _equipped = inst;

        // 새 장비 패시브 적용 (플레이어 스탯이 아직 없으면 스탯형은 스킵됨 — 로드 순서 대비 가드).
        if (inst != null && stat != null && inst.baseData != null && inst.baseData.passives != null)
            foreach (var p in inst.baseData.passives) p?.Apply(stat, inst, inst.enhanceLevel);

        RebuildBuffs();  // 옛 버프 스탯 회수 + 새 장비 버프 트래커 구성
        HookPlayerHit(); // 현재 플레이어 피격 이벤트로 (재)구독
        OnEquipmentUpdated?.Invoke();
    }

    /// <summary>
    /// 착용 장비의 스탯 패시브를 현재 플레이어에게 (다시) 적용한다.
    /// 로드/씬 전환 때 EquipEquipment 는 플레이어가 아직 스폰 전이라 스탯 패시브를 못 붙인다
    /// (EquipEquipment 의 stat==null 가드로 스킵됨). 그래서 플레이어 스폰 '직후'(GameManager.SpawnPlayer)
    /// 이걸 불러 재적용한다. RemoveSource 를 먼저 해서 중복 호출에도 안전(멱등)하다.
    /// </summary>
    public void ReapplyEquipmentPassives()
    {
        if (Weapon == null)
        {
            var registry = GameManager.Instance?.dataManager?.GET_GROWTH_REGISTRY();
            if (registry != null && registry.startingEquipment != null)
                EquipEquipment(EquipmentInstance.Roll(registry.startingEquipment));
        }
        var stat = PlayerStat();
        if (stat == null || _equipped == null || _equipped.baseData == null) return;

        stat.Mods.RemoveSource(_equipped); // 혹시 이미 붙어 있으면 걷어내고 다시(멱등)
        if (_equipped.baseData.passives != null)
            foreach (var p in _equipped.baseData.passives)
                p?.Apply(stat, _equipped, _equipped.enhanceLevel);

        RebuildBuffs();  // 새 플레이어라 버프 스탯이 사라졌으니 트래커 리셋(드라이버가 조건 맞으면 재적용)
        HookPlayerHit(); // 새 플레이어 피격 이벤트로 재구독
        RefreshMoveBuff(stat);
    }

    // ── 장비 강화 ─────────────────────────────────────────────────────
    /// <summary>강화 가능 = 착용 장비에 다음 장비(강화 선택지)가 있다.</summary>
    public bool CanEnhanceEquipped()
        => Weapon != null && System.Array.Exists(Weapon.upgradeOptions ?? System.Array.Empty<EquipmentSO>(), e => e != null);

    public bool UpgradeTo(EquipmentSO next)
    {
        if (next == null || Weapon == null || !System.Array.Exists(Weapon.upgradeOptions, e => e == next)) return false;
        EquipEquipment(EquipmentInstance.Roll(next));
        PolishFeedback.AtPlayer(FeedbackCue.Upgrade, next.upgradeStage);
        return true;
    }

    private void OnBasicHit(CharacterHealth target, CharacterStat attacker, DamageInfo info, bool critical)
    {
        var roll = info.playerBasicAttack;
        if (roll == null || !roll.TryResolve()) return;
        if (Weapon == null || !Weapon.serendipity || roll.Equipment != Weapon || !IsPlayerObject(info.attacker)) return;
        var stat = PlayerStat();
        if (stat != null && Random.value < Weapon.ResetChance(stat.LUCK)) ProcSerendipity(stat);
    }

    private void TickSerendipity(float delta)
    {
        var stat = PlayerStat();
        if (stat == null || stat.IsDead || Weapon == null || !Weapon.serendipity) return;
        if (_moveBuffRemaining > 0f)
        {
            _moveBuffRemaining = Mathf.Max(0f, _moveBuffRemaining - delta);
            if (_moveBuffRemaining == 0f) stat.Mods.RemoveSource(_moveBuffSource);
        }
        // 전투 여부/현재 스킬 쿨타임과 무관하게 경과한다. 일시정지 중에는 게임 시간도 멈춘다.
        _serendipityElapsed += delta;
        if (_serendipityElapsed >= Mathf.Max(0.01f, Weapon.guaranteedProcSeconds)) ProcSerendipity(stat);
    }

    private void ProcSerendipity(CharacterStat stat)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (player != null && player.TryGetComponent(out PlayerSkillController skills)) skills.ResetMainSummonCooldown();
        _serendipityElapsed = 0f;
        _moveBuffRemaining = Weapon.moveBuffSeconds;
        RefreshMoveBuff(stat);
    }

    private void RefreshMoveBuff(CharacterStat stat)
    {
        stat.Mods.RemoveSource(_moveBuffSource);
        if (_moveBuffRemaining > 0f && Weapon != null && Weapon.serendipity)
            stat.Mods.AddPercent(_moveBuffSource, StatType.MoveSpeed, Weapon.moveBuffPercent);
    }

    // ── 조건부 버프 드라이버 ───────────────────────────────────────────
    private void Update()
    {
        if (_equipped == null) return;
        TickSerendipity(Time.deltaTime);

        TickEventBuffs(Time.deltaTime);

        // 발동형 버프 타이머(스탯 불필요 — 이벤트로 켜지고 다음 타격 or 만료로 꺼진다).
        for (int i = 0; i < _triggers.Count; i++)
        {
            var tr = _triggers[i];
            if (tr.active) { tr.timer -= Time.deltaTime; if (tr.timer <= 0f) tr.active = false; }
        }

        if (_buffs.Count == 0) return;
        var stat = PlayerStat();
        if (stat == null) return;

        int level = _equipped.enhanceLevel;
        bool inCombat = LiveEnemyExists();

        foreach (var b in _buffs)
        {
            if (b.passive == null) continue;

            if (!inCombat)
            {
                if (b.active) { stat.Mods.RemoveSource(b.passive); b.active = false; }
                b.noHitTimer = 0f;
                continue;
            }

            b.noHitTimer += Time.deltaTime;
            if (!b.active && b.noHitTimer >= b.passive.EffectiveDelay(level))
            {
                if (b.passive.effects != null)
                    foreach (var e in b.passive.effects) e?.Apply(stat, b.passive, level);
                b.active = true;
            }
        }
    }

    /// <summary>플레이어가 실제 피해를 입으면 모든 조건부 버프 해제 + 재부여 타이머 리셋.</summary>
    private void OnPlayerDamaged(float amount)
    {
        if (amount <= 0f) return;
        var stat = PlayerStat();
        foreach (var b in _buffs)
        {
            if (b.active && stat != null) stat.Mods.RemoveSource(b.passive);
            b.active = false;
            b.noHitTimer = 0f;
        }
    }

    /// <summary>착용 장비의 버프 트래커를 새로 구성한다(옛 활성 버프 스탯은 먼저 회수).</summary>
    private void RebuildBuffs()
    {
        var stat = PlayerStat();
        foreach (var b in _buffs)
            if (b.active && stat != null) stat.Mods.RemoveSource(b.passive);
        _buffs.Clear();
        _triggers.Clear(); // 발동형은 스탯 모드가 아니라(데미지 소비형) 그냥 리셋
        foreach (var s in _eventBuffs)
            if (s.remaining > 0f && stat != null) stat.Mods.RemoveSource(s.passive);
        _eventBuffs.Clear();

        if (_equipped == null || _equipped.baseData == null || _equipped.baseData.passives == null) return;
        foreach (var p in _equipped.baseData.passives)
        {
            if (p is EquipmentConditionBuffPassive bp) _buffs.Add(new BuffState { passive = bp });
            else if (p is EquipmentTriggerBuffPassive tp) _triggers.Add(new TriggerState { passive = tp });
            else if (p is EquipmentEventBuffPassive ep) _eventBuffs.Add(new EventBuffState { passive = ep });
        }
    }

    /// <summary>현재 플레이어의 피격 이벤트로 (재)구독. 층 이동 시 플레이어가 새로 생겨 매번 다시 걸어야 한다.</summary>
    private void HookPlayerHit()
    {
        var stat = PlayerStat();
        var health = stat != null ? stat.Health : null;
        if (_hookedHealth == health) return;
        if (_hookedHealth != null) _hookedHealth.OnDamageTaken -= OnPlayerDamaged;
        _hookedHealth = health;
        if (_hookedHealth != null) _hookedHealth.OnDamageTaken += OnPlayerDamaged;
    }

    private void OnDisable()
    {
        if (_hookedHealth != null) { _hookedHealth.OnDamageTaken -= OnPlayerDamaged; _hookedHealth = null; }
        SkillCombatUtil.OnEnemyDisplaced -= OnEnemyDisplaced;
        DamageEventBus.OnBeforeDamageCalculated -= HandleTriggerBeforeDamage;
        DamageEventBus.OnAttackHitResolved -= OnBasicHit;
        PlayerSkillController.Swapped -= OnSwapped;
        CharacterStatus.ReactionBurst -= OnReactionBurst;
        var stat = PlayerStat();
        stat?.Mods.RemoveSource(_moveBuffSource);
        foreach (var s in _eventBuffs) { if (s.remaining > 0f) stat?.Mods.RemoveSource(s.passive); s.remaining = 0f; }
    }

    /// <summary>"전투 중" 판정 = 살아있는 적이 하나라도 있는가(방에 적 있으면).</summary>
    private static bool LiveEnemyExists()
    {
        var list = CharacterStatus.ActiveEnemies;
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++) if (list[i] != null) return true;
        return false;
    }

    // ── 발동형 버프(투지) + 상태이상 발동(얼음) ─────────────────────────
    private void OnEnable()
    {
        SkillCombatUtil.OnEnemyDisplaced += OnEnemyDisplaced;
        DamageEventBus.OnBeforeDamageCalculated += HandleTriggerBeforeDamage;
        DamageEventBus.OnAttackHitResolved += OnBasicHit;
        PlayerSkillController.Swapped += OnSwapped;
        CharacterStatus.ReactionBurst += OnReactionBurst;
    }

    // ── 이벤트 버프(교대 템포·반응 추격) ───────────────────────────────
    private void OnSwapped(PlayerSkillController _) => FireEventBuffs(EquipmentEvent.Swap);
    // 한 번의 진입 일격으로 여러 적·여러 상태이상이 터져도 시간만 새로 잡는다(중첩 없음).
    private void OnReactionBurst(CharacterStatus target, StatusType type, int stacks) => FireEventBuffs(EquipmentEvent.ReactionBurst);

    private void FireEventBuffs(EquipmentEvent ev)
    {
        if (_eventBuffs.Count == 0 || _equipped == null) return;
        var stat = PlayerStat();
        if (stat == null || stat.IsDead) return;
        int level = _equipped.enhanceLevel;
        foreach (var s in _eventBuffs)
        {
            if (s.passive == null || s.passive.Trigger != ev || s.passive.buffDuration <= 0f) continue;
            stat.Mods.RemoveSource(s.passive);
            if (s.passive.effects != null)
                foreach (var e in s.passive.effects) e?.Apply(stat, s.passive, level);
            s.remaining = s.passive.buffDuration;
        }
    }

    private void TickEventBuffs(float delta)
    {
        if (_eventBuffs.Count == 0) return;
        var stat = PlayerStat();
        foreach (var s in _eventBuffs)
        {
            if (s.remaining <= 0f) continue;
            s.remaining -= delta;
            if (s.remaining <= 0f) { s.remaining = 0f; stat?.Mods.RemoveSource(s.passive); }
        }
    }

    private static bool IsPlayerObject(GameObject go)
        => go != null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
           && go == GameManager.Instance.PLAYERCONTROLLER.gameObject;

    /// <summary>밀침/끌기 발생 → 착용 장비의 발동형 버프를 켠다(비중첩, 지속만 갱신).</summary>
    private void OnEnemyDisplaced()
    {
        for (int i = 0; i < _triggers.Count; i++)
        {
            _triggers[i].active = true;
            _triggers[i].timer = _triggers[i].passive.buffDuration;
        }
    }

    /// <summary>다음 플레이어 기본/스킬 타격에 발동형 버프 데미지 보너스를 태우고 소비한다(대쉬 제외).</summary>
    private void HandleTriggerBeforeDamage(CharacterHealth target, ref DamageInfo info)
    {
        // 기본 공격·스킬 타격만 버프를 쓴다. 대쉬와 출혈 터짐(Debuff) 같은 부수 피해가 버프를 먹어 버리면 안 된다.
        if (_triggers.Count == 0 || (info.category != DamageCategory.BasicAttack && info.category != DamageCategory.Skill)) return;
        if (!IsPlayerObject(info.attacker)) return;
        int level = _equipped != null ? _equipped.enhanceLevel : 0;
        for (int i = 0; i < _triggers.Count; i++)
        {
            var t = _triggers[i];
            if (!t.active) continue;
            info.amount *= (1f + t.passive.EffectiveBonus(level));
            t.active = false;
            t.timer = 0f;
        }
    }

    /// <summary>플레이어 Q/E 스킬 타격 시 착용 장비의 상태이상 확률을 굴려 target 에 부여(얼음 건틀릿 등).
    /// CharacterHealth 가 '데미지 뒤'에 호출 → 빙결 자가붕괴 없음. 슈퍼아머/내성은 ApplyStatus 가 알아서 막는다.</summary>
    public void TryProcEquipmentStatus(CharacterStatus targetStatus)
    {
        if (targetStatus == null || _equipped == null || _equipped.baseData == null
            || _equipped.baseData.passives == null) return;
        int level = _equipped.enhanceLevel;
        foreach (var p in _equipped.baseData.passives)
            if (p is EquipmentStatusPassive sp && sp.status != StatusType.None)
            {
                float chance = sp.EffectiveChance(level);
                if (chance > 0f && Random.value < chance)
                {
                    // 출혈 틱 피해가 플레이어 공격력을 따르도록 power 를 넘긴다(다른 상태이상은 무시한다).
                    var ps = GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
                        ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;
                    float power = ps != null ? ps.ATK * (1f + ps.PHYS_AMP) : 0f;
                    targetStatus.ApplyStatus(sp.status, power: power);
                }
            }
    }

    /// <summary>Q/E 스킬 타격이 해당 상태이상을 부여할 확률 보너스 합(강화 반영). 스킬이 굴릴 때 질의.</summary>
    public float GetStatusApplyChanceBonus(StatusType status) => SumStatus(status, true);

    /// <summary>해당 상태이상의 강도 보너스 합(강화 반영). DoT/지속 계산이 질의.</summary>
    public float GetStatusStrengthBonus(StatusType status) => SumStatus(status, false);

    private float SumStatus(StatusType status, bool chance)
    {
        if (_equipped == null || _equipped.baseData == null || _equipped.baseData.passives == null) return 0f;
        int level = _equipped.enhanceLevel;
        float sum = 0f;
        foreach (var p in _equipped.baseData.passives)
            if (p is EquipmentStatusPassive sp && sp.status == status)
                sum += chance ? sp.EffectiveChance(level) : sp.EffectiveStrength(level);
        return sum;
    }

    // 세이브의 장비를 해석하지 못해 시작 장비로 대신 들었을 때의 원본 기록과 그 대체 인스턴스.
    // 플레이어가 장비를 바꾸면(EquipEquipment·UpgradeTo가 새 인스턴스를 만든다) 대체가 끝나 원본을 더 되쓰지 않는다.
    private EquipmentSaveData _unresolved;
    private EquipmentInstance _substitute;

    public void SaveToData(SaveData data)
    {
        if (_unresolved != null && _equipped == _substitute) { data.equipment = _unresolved; return; }
        data.equipment = _equipped != null && _equipped.baseData != null
            ? new EquipmentSaveData { equipmentSOName = _equipped.baseData.name, enhanceLevel = _equipped.enhanceLevel,
                serendipityElapsed = _serendipityElapsed, moveBuffRemaining = _moveBuffRemaining }
            : null;
    }

    internal void LoadFromData(SaveData data, GrowthRegistrySO registry)
    {
        if (data == null || registry == null) return;
        _unresolved = null;
        _substitute = null;
        var saved = data.equipment;
        var so = registry.ResolveSavedEquipment(saved?.equipmentSOName);
        if (so == null)
        {
            if (saved != null && !string.IsNullOrEmpty(saved.equipmentSOName))
            {
                Debug.LogWarning($"[EquipmentInventoryManager] Unknown saved equipment '{saved.equipmentSOName}'. Using starting equipment and keeping the saved entry.");
                _unresolved = saved;
            }
            so = registry.startingEquipment;
            saved = null;
        }
        // 세이브의 enhanceLevel은 읽지 않는다: 강화 레벨은 장비의 upgradeStage다(EquipmentInstance.Roll).
        EquipEquipment(so != null ? EquipmentInstance.Roll(so) : null);
        if (_unresolved != null) _substitute = _equipped;
        if (so != null && so.serendipity && saved != null)
        {
            _serendipityElapsed = Mathf.Clamp(saved.serendipityElapsed, 0f, so.guaranteedProcSeconds);
            _moveBuffRemaining = Mathf.Clamp(saved.moveBuffRemaining, 0f, so.moveBuffSeconds);
        }
    }
}
