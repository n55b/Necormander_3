using System.Collections.Generic;
using UnityEngine;

public class CharacterStatus : MonoBehaviour
{
    private class SlowInstance { public string EffectId; public float Reduction; public float EndTime; }
    private class ShieldInstance { public float RemainingAmount; public float EndTime; public object Source; public ShieldInstance(float amount, float duration){ RemainingAmount = amount; EndTime = Time.time + duration; }}

    private List<SlowInstance> _activeSlows = new List<SlowInstance>();
    private List<ShieldInstance> _shieldInstances = new List<ShieldInstance>();
    private float _cachedMoveSpeedMultiplier = 1f;
    private float _cachedTotalShield = 0f;

    public float MoveSpeedMultiplier => _cachedMoveSpeedMultiplier;
    public float TotalShield => _cachedTotalShield;
    /// <summary>유닛 등급. EnemyMinionDataSO.tier 에서 주입되고, 데이터가 없는 유닛은 Normal 로 남는다.
    /// 피해 갈래 판정(CharacterHealth.ResolveCategoryFromAttacker)의 단일 소스다.</summary>
    public EnemyTier Tier { get; set; } = EnemyTier.Normal;

    [Header("슈퍼아머 설정")]
    [SerializeField] private bool _hasSuperArmor = false;
    [SerializeField] private float _superArmorGauge = 0f;
    [SerializeField] private float _maxSuperArmorGauge = 100f;

    public bool HasSuperArmor => _hasSuperArmor;
    public float SuperArmorGauge => _superArmorGauge;
    public float MaxSuperArmorGauge => _maxSuperArmorGauge;

    public void ApplySuperArmor(float amount = 100f)
    {
        _hasSuperArmor = true;
        _superArmorGauge = amount;
        _maxSuperArmorGauge = amount;
    }

    /// <summary>
    /// 슈퍼아머 게이지를 깎는다. 0 이 되면 그대로 부서지고 끝 — 추가 보상은 없다.
    /// 재생도 없다. 한 번 부서지면 이 유닛이 죽을 때까지 돌아오지 않는다(설계 확정).
    /// </summary>
    public void DamageSuperArmor(float amount)
    {
        if (!_hasSuperArmor) return;
        _superArmorGauge = Mathf.Max(0f, _superArmorGauge - amount);
        if (_superArmorGauge <= 0f)
        {
            _hasSuperArmor = false;
            Debug.Log($"<color=red>[Super Armor]</color> {gameObject.name}의 슈퍼아머 파괴!");
        }
    }

    // ── 상태이상 컨테이너 ─────────────────────────────────────────────
    // 5종이 독립적으로 동시 존재한다. 구 구조는 슬롯이 하나(_currentDebuffType)라 다른 걸
    // 걸면 기존 게 터지고 새 건 증발했는데, 그 규칙이 통째로 사라졌다.
    private class StatusInstance
    {
        public float EndTime;       // 만료 시각. 재적중하면 갱신된다.
        public int Stacks;          // 비폭(자동 폭발)과 반응형(출혈·취약, 교대 진입 일격으로 터짐)이 쓴다.
        public long LastActionId;   // 반응형 전용. 같은 동작(대시 2타·스킬 다단히트)이 스택을 두 번 쌓지 않게 마지막 동작 번호를 기억한다.
        public float NextTickTime;  // 틱형(중독/출혈) 전용. '절대 격자' — 아래 UpdateStatuses 주석 참조.
        public float TickDamage;    // 출혈 전용. 걸린 순간 공격자 공격력에서 뽑은 틱 피해(재적중 시 큰 값 유지).
    }
    private readonly Dictionary<StatusType, StatusInstance> _statuses = new Dictionary<StatusType, StatusInstance>();

    // 상태이상별 '이 시각까지 다시 안 걸림' 내성. 기절은 자연 종료 후, 빙결은 피해로 깨진 후에만 채워진다.
    private readonly Dictionary<StatusType, float> _immuneUntil = new Dictionary<StatusType, float>();

    /// <summary>상태이상이 터졌을 때 띄울 한글 라벨. FloatingTextSpawner 가 듣는다.</summary>
    public event System.Action<StatusVisual> OnDebuffPopped;

    /// <summary>
    /// 반응형 상태이상이 교대 진입 일격으로 터졌다(대상, 터진 상태이상, 터진 스택). 적 하나에서 둘 이상 터지면 각각 한 번씩 온다.
    /// 장비·아이템은 상태이상 이름이 아니라 이 '터짐' 이벤트만 조건으로 읽는다(26/12/04 원칙). UI 연출도 여기서 듣는다.
    /// </summary>
    public static event System.Action<CharacterStatus, StatusType, int> ReactionBurst;

    [Header("비폭 폭발")]
    [Tooltip("비폭이 터질 때 쓸 원형 히트박스. 비우면 폭발이 피해를 못 준다. " +
             "(Center Skill Hitbox Circle Prefab — 콜라이더 반지름 0.5 전제)")]
    [SerializeField] private BaseHitBox bloodPopExplosionPrefab;
#if NECRO_RENDER_BENCH
    internal BaseHitBox BenchmarkExplosion => bloodPopExplosionPrefab;
#endif

    [SerializeField] private EnemyDebuffTerminal debuffTerminal; // 머리 위 아이콘은 적만 쓴다. 플레이어 프리팹은 비워 둔다(C-051).

    private CharacterStat _stat;
    /// <summary>같은 몸의 체력. CharacterStat.Setup 이 묶은 참조라 ActiveEnemies 를 도는 쪽이 계층을 다시 뒤지지 않는다(Init 전이면 null).</summary>
    public CharacterHealth Health => _stat != null ? _stat.Health : null;
    public static readonly List<CharacterStatus> ActiveEnemies = new List<CharacterStatus>();
    public static readonly List<CharacterStatus> ActiveAllies = new List<CharacterStatus>();

    public void Init(CharacterStat stat)
    {
        Unregister();
        _stat = stat;
        if (isActiveAndEnabled) Register();
    }

    private void OnEnable() => Register();
    private void OnDisable() => Unregister();

    private void Register()
    {
        // 죽은 대상은 CharacterHealth.Die 가 빼낸다. 사체가 다시 켜져도(OnEnable) 돌아오지 않게 한다.
        if (_stat == null || _stat.IsDead) return;
        var active = IsEnemyTarget ? ActiveEnemies : ActiveAllies;
        if (!active.Contains(this)) active.Add(this);
    }

    /// <summary>활성 목록에서 뺀다. CharacterHealth.Die 가 죽는 순간 부른다(Destroy 를 기다리지 않음).</summary>
    internal void Unregister()
    {
        ActiveEnemies.Remove(this);
        ActiveAllies.Remove(this);
    }

    private bool IsEnemyTarget => _stat != null && _stat.IsEnemy;
    // 아이템 지속 시간 증가가 닿는 상태이상. 경직은 '기절 시간 증가'가 묻지 않게 따로 둔 상태이고, 약점 노출은 취약이 터진 결과다.
    internal static bool ItemDurationApplies(StatusType type) => type != StatusType.Hitstun && type != StatusType.Exposed && type != StatusType.None;

    /// <summary>
    /// 걸 지속 시간을 정한다(장면 없이 부를 수 있어 자체 검사가 쓴다).
    /// 0 이하면 타입별 기본값. 적에게 거는 것(enemyTarget)은 아이템 합 itemBonus 만큼 x (1 + itemBonus) — 경직·약점 노출·bypassLimits 는 제외.
    /// 기절 상한: 명시한 값은 예전처럼 0.5~2초로 자른다. 기본값은 그대로 두되, 아이템으로 늘어난 몫만 2초에서 멈춘다.
    /// </summary>
    internal static float ResolveDuration(StatusType type, float duration, bool bypassLimits, bool enemyTarget, float itemBonus)
    {
        bool given = duration > 0f;
        if (!given) duration = StatusRules.DefaultDuration(type);
        float baseDuration = duration;
        if (!bypassLimits && enemyTarget && ItemDurationApplies(type)) duration *= 1f + Mathf.Max(0f, itemBonus);
        if (type == StatusType.Stun && !bypassLimits)
        {
            if (given) duration = Mathf.Clamp(duration, StatusRules.STUN_MIN, StatusRules.STUN_MAX);
            else if (duration > baseDuration) duration = Mathf.Max(baseDuration, Mathf.Min(duration, StatusRules.STUN_MAX));
        }
        return duration;
    }

    private void Update()
    {
        UpdateInstances();
        UpdateStatuses();
    }

    private void UpdateInstances()
    {
        float multiplier = 1.0f;
        for (int i = _activeSlows.Count - 1; i >= 0; i--)
        {
            if (Time.time > _activeSlows[i].EndTime) { _activeSlows.RemoveAt(i); continue; }
            multiplier *= (1.0f - _activeSlows[i].Reduction);
        }

        _cachedMoveSpeedMultiplier = Mathf.Max(0.1f, multiplier);

        float sum = 0;
        for (int i = _shieldInstances.Count - 1; i >= 0; i--)
        {
            if (Time.time > _shieldInstances[i].EndTime || _shieldInstances[i].RemainingAmount <= 0)
            {
                _shieldInstances.RemoveAt(i);
                continue;
            }
            sum += _shieldInstances[i].RemainingAmount;
        }
        _cachedTotalShield = sum;
    }

    private static readonly List<StatusType> _statusScratch = new List<StatusType>();

    private void UpdateStatuses()
    {
        if (_statuses.Count == 0) return;

        _statusScratch.Clear();
        _statusScratch.AddRange(_statuses.Keys); // 순회 중 제거하므로 키를 복사해서 돈다

        foreach (var type in _statusScratch)
        {
            if (!_statuses.TryGetValue(type, out var inst)) continue;

            // 중독 틱. '절대 격자'라 재적중해도 다음 틱이 밀리지 않는다.
            // 예약 시각을 '지금 + 주기'로 다시 잡으면, 다단히트가 1초에 5번 갱신할 때
            // 틱이 계속 뒤로 밀려서 중독 피해가 하나도 안 들어간다. (BaseHitBox 에서 똑같은
            // 드리프트 버그를 이미 한 번 잡았다 — 같은 함정이다.)
            if (type == StatusType.Poison && Time.time >= inst.NextTickTime)
            {
                inst.NextTickTime += StatusRules.POISON_TICK_INTERVAL;
                DealSelfDamage(StatusRules.POISON_TICK_DAMAGE, DamageType.Poison, "중독");
            }

            // 출혈 틱. 중독과 같은 절대 격자. 피해량은 걸 때 기억한 TickDamage(공격력 비례)다.
            // DamageType.Bleed + 갈래 Debuff 라 방어/치명타/출혈 재트리거는 없고, 취약(물리 취급)만 탄다.
            if (type == StatusType.Bleed && Time.time >= inst.NextTickTime)
            {
                inst.NextTickTime += StatusRules.BLEED_TICK_INTERVAL;
                if (inst.TickDamage > 0f)
                    DealSelfDamage(inst.TickDamage, DamageType.Bleed, "출혈");
            }

            if (Time.time >= inst.EndTime)
            {
                // 기절이 자연 종료되면 3초 내성이 붙는다. 빙결은 자연 만료엔 안 붙는다
                // (피해로 깨졌을 때만 — OnDirectDamageTaken 참조).
                if (type == StatusType.Stun)
                    _immuneUntil[StatusType.Stun] = Time.time + StatusRules.STUN_IMMUNITY;
                RemoveStatus(type);
            }
        }
    }

    /// <summary>자기 자신에게 상태이상 피해를 넣는다. 공격자는 없다(도트라 귀속이 애매함).</summary>
    private void DealSelfDamage(float amount, DamageType type, string popup)
    {
        var health = Health;
        if (health != null && !health.IsDead)
            health.TakeDamage(new DamageInfo(amount, type, null, 1f, popup, category: DamageCategory.Debuff));
    }

    public void ApplySlow(string id, float reduction, float duration)
    {
        var existing = _activeSlows.Find(s => s.EffectId == id);
        if (existing != null) { existing.Reduction = Mathf.Max(existing.Reduction, reduction); existing.EndTime = Time.time + duration; }
        else { _activeSlows.Add(new SlowInstance { EffectId = id, Reduction = reduction, EndTime = Time.time + duration }); }
    }

    public void AddShield(float amount, float duration) { _shieldInstances.Add(new ShieldInstance(ShieldGained(amount), duration)); UpdateInstances(); }

    /// <summary>받는 보호막(아이템 능력치, 26/12/09): 플레이어가 받는 보호막에 배율을 곱한다. 다른 유닛은 그대로다.</summary>
    public float ShieldGained(float amount) => ShieldsBlocked ? 0f : amount > 0f && _stat != null && _stat.IsPlayer ? amount * _stat.SHIELD_GAIN_MULT : amount;

    /// <summary>켜면 보호막이 생기지 않는다(아이템 목숨, 26/12/09). 켤 때 ClearShields 로 남은 보호막도 걷는다. 받는 보호막 배율을 쓰지 않는 보호막(SetShield(…, false))은 그대로다.</summary>
    public bool ShieldsBlocked { get; set; }
    public void ClearShields() { _shieldInstances.Clear(); UpdateInstances(); }

    /// <summary>특정 출처의 보호막만 갱신한다. 방 이동으로 다른 스킬 보호막을 지우거나 중복 누적하지 않는다.</summary>
    public void SetShield(object source, float amount) => SetShield(source, amount, true);

    /// <summary>그 출처의 남은 보호막. 없으면 0.</summary>
    public float ShieldOf(object source)
    {
        float sum = 0f;
        foreach (var shield in _shieldInstances) if (ReferenceEquals(shield.Source, source)) sum += Mathf.Max(0f, shield.RemainingAmount);
        return sum;
    }

    /// <summary>applyGain 이 false 면 받는 보호막 배율을 먹이지 않는다(죽음 유예의 유예 체력처럼 보호막으로 보이기만 하는 값, 26/12/09).</summary>
    public void SetShield(object source, float amount, bool applyGain)
    {
        if (source == null) return;
        _shieldInstances.RemoveAll(shield => ReferenceEquals(shield.Source, source));
        if (applyGain) amount = ShieldGained(amount);
        if (amount > 0f) _shieldInstances.Add(new ShieldInstance(amount, float.PositiveInfinity) { Source = source });
        UpdateInstances();
    }

    public float ConsumeShield(float amount)
    {
        float remainingToConsume = amount;
        for (int i = 0; i < _shieldInstances.Count; i++)
        {
            float canTake = Mathf.Min(remainingToConsume, _shieldInstances[i].RemainingAmount);
            _shieldInstances[i].RemainingAmount -= canTake;
            remainingToConsume -= canTake;
            if (remainingToConsume <= 0) break;
        }
        UpdateInstances(); 
        return amount - remainingToConsume;
    }

    // ── 상태이상 API ─────────────────────────────────────────────────

    /// <summary>
    /// 상태이상을 건다. 이미 걸려 있으면 지속시간이 갱신되고, 스택형(비폭)이면 스택이 쌓인다.
    /// 슈퍼아머가 있으면 이동 방해 계열(기절/빙결)은 씹힌다 — 저장되지 않으므로 나중에 다시 걸어야 한다.
    /// </summary>
    /// <param name="duration">0 이하면 StatusRules.DURATION(5초)을 쓴다. 경직처럼 짧은 건 직접 넘긴다.</param>
    /// <summary>
    /// 고정 스턴(그로기). 슈퍼아머를 무시하고 반드시 들어간다.
    ///
    /// 일반 CC 와 구분해서 쓴다: 이건 <b>남이 거는 CC 가 아니라 유닛이 스스로 자초한 경직</b>이다.
    /// 엘리트 차저가 돌진하다 벽에 처박는 게 대표적인데, 그건 플레이어가 회피에 성공해서 얻어낸
    /// 보상이라 슈퍼아머(엘리트는 게이지 999999 = 사실상 무한)로 씹히면 패턴 자체가 성립하지 않는다.
    ///
    /// StatusType 을 새로 만들지 않고 Stun 을 그대로 쓰는 이유: 아이콘/타이머/행동불가 판정/내성이
    /// 전부 이미 Stun 에 붙어 있고, 플레이어 입장에서 보이는 것도 똑같은 '기절'이다.
    /// 다른 건 "슈퍼아머가 막느냐" 하나뿐이라 타입이 아니라 경로를 나누는 게 맞다.
    /// </summary>
    /// <remarks>
    /// [수정 — 보스 그로기가 조용히 2초로 잘리던 문제] 기절의 0.5~2초 clamp(STUN_MIN/STUN_MAX)와
    /// 종료 후 3초 내성(STUN_IMMUNITY)은 둘 다 <b>'플레이어가 거는 CC'를 위한 밸런스 장치</b>다.
    /// 자초한 그로기는 그 규칙의 대상이 아닌데도 같은 경로를 타는 바람에,
    ///   · 본 마스터 카운터 파훼 5초 / 4초 / 2.5초 → 전부 2초로 잘렸고,
    ///   · 카운터를 연속 성공시키면 두 번째 그로기가 내성에 막혀 통째로 씹혔다.
    /// (경직 연출은 IsGroggy 플래그로 계속 돌아서 "스턴 애니메이션 없이 멈춰만 있는" 상태가 됐다.)
    /// bypassLimits 로 두 장치를 함께 우회한다 — 슈퍼아머 우회와 정확히 같은 이유다.
    /// </remarks>
    public void ApplyFixedStun(float duration)
        => ApplyStatus(StatusType.Stun, duration, 1, bypassSuperArmor: true, bypassLimits: true);

    /// <param name="bypassSuperArmor">
    /// 슈퍼아머를 무시하고 건다. '남이 거는 CC'가 아니라 <b>자기가 자초한 그로기</b>에만 쓴다 —
    /// 엘리트 차저가 돌진하다 벽에 처박았을 때가 그렇다. 그건 플레이어가 회피에 성공해서 얻어낸
    /// 보상이지 CC 가 아닌데, 슈퍼아머(엘리트는 게이지 999999)가 통째로 씹어버려서 회피 보상이
    /// 아예 발생하지 않았다.
    /// </param>
    /// <param name="bypassLimits">
    /// 기절 지속시간 clamp(0.5~2초)와 종료 후 내성을 함께 무시한다. 둘 다 '플레이어가 거는 CC'를
    /// 겨냥한 밸런스 장치라, 자초한 그로기(<see cref="ApplyFixedStun"/>)에는 적용되면 안 된다.
    /// </param>
    /// <param name="power">
    /// 출혈 전용: 건 공격자의 공격력(물리 증폭 포함). 틱 피해 = power x StatusRules.BLEED_ATK_RATIO.
    /// 0 이하면(공격력을 모르는 출처) StatusRules.BLEED_FALLBACK_TICK_DAMAGE 를 쓴다.
    /// </param>
    /// <param name="actionId">
    /// 반응형(출혈·취약) 전용 동작 번호(DamageInfo.statusActionId). 같은 번호로 다시 걸리면 지속시간만 갱신하고 스택은 쌓지 않는다.
    /// 0 이면 호출 하나가 동작 하나다. stacks 는 반응형이면 이 동작이 쌓을 스택이고, 상한은 StatusRules.REACTIVE_STACK_CAP 이다.
    /// </param>
    public void ApplyStatus(StatusType type, float duration = 0f, int stacks = 1, bool bypassSuperArmor = false, bool bypassLimits = false, float power = 0f, long actionId = 0)
    {
        if (_stat != null && _stat.IsDead) return;
        if (!bypassSuperArmor && _hasSuperArmor && StatusRules.BlockedBySuperArmor(type)) return;
        // 내성: 기절 종료 후 3초 / 빙결이 피해로 깨진 후 1초 동안은 다시 안 걸린다.
        if (!bypassLimits && _immuneUntil.TryGetValue(type, out var immuneEnd) && Time.time < immuneEnd) return;

        // [재빙결] 이미 빙결된 적에게 빙결이 '또 부여'되면 아래에서 지속시간만 갱신된다. 부가 효과는 없다.
        //   (혼동 주의: 얼린 적을 '때려서' 깨는 건 별개로 살아 있다 — OnDirectDamageTaken 의
        //    FREEZE_BREAK_DAMAGE 경로. 여기는 피해가 아니라 '부여 중복' 경로다.)
        // ⚠ 여기에 재빙결 시 추가 피해를 넣을 거면 주의: 자해 피해 → OnDirectDamageTaken 이 빙결을
        //   해제/내성부여하고, 이어서 이 ApplyStatus 가 다시 빙결을 재적용하는 재진입이 생긴다.

        // 타입별 기본 지속시간. 기절만, 소스가 명시한 값을 0.5~2초로 clamp 한다.
        // (bypassLimits = 자초한 그로기는 clamp 대상이 아니다 — ApplyFixedStun 주석 참조)
        // [아이템 '상태이상 지속 시간 증가'] 적에게 거는 것만 x (1 + 주머니 합). 규칙은 ResolveDuration.
        bool enemyTarget = IsEnemyTarget;
        float itemBonus = enemyTarget && ItemPouch.Instance != null ? ItemPouch.Instance.StatusDurationBonus() : 0f;
        duration = ResolveDuration(type, duration, bypassLimits, enemyTarget, itemBonus);
        // 야전식당 선호 음식(무사·장수): 먹는 동안 적에게 걸리는 출혈 지속 +N초(전역, 런 동안).
        if (type == StatusType.Bleed && enemyTarget) duration += RunFoodModifiers.BleedDurationBonus;

        // 이번 호출로 '새로' 걸린 것인지. 재적중(지속시간 갱신)에는 텍스트를 안 띄운다 —
        // 다단히트 스킬이 1초에 다섯 번 갱신하면 "빙결!"이 다섯 번 겹쳐 뜬다.
        bool isNewlyApplied = !_statuses.TryGetValue(type, out var inst); // 조회 한 번으로 겸함

        
if (isNewlyApplied)
        {
            inst = new StatusInstance();
            _statuses[type] = inst;
            // 틱형(중독/출혈)의 첫 틱은 '건 시점 + 주기'다. 여기서만 잡고, 갱신 때는 절대 안 건드린다.
            inst.NextTickTime = Time.time + StatusRules.TickInterval(type);
        }

        // 출혈 틱 피해. 재적중이면 더 센 쪽을 유지한다 — 약한 출처가 덮어써서 피해가 줄면 안 되니까.
        if (type == StatusType.Bleed)
        {
            float tick = power > 0f ? power * StatusRules.BLEED_ATK_RATIO : StatusRules.BLEED_FALLBACK_TICK_DAMAGE;
            inst.TickDamage = isNewlyApplied ? tick : Mathf.Max(inst.TickDamage, tick);
        }

        // 재적중은 더 긴 쪽을 남긴다(출혈 틱 피해와 같은 '센 쪽 유지' 규칙). 짧은 재적중(0.5초 기절)이 남은 2초 그로기를 자르면 안 된다. 새 인스턴스는 EndTime 0 이라 전체 지속을 받는다.
        inst.EndTime = Mathf.Max(inst.EndTime, Time.time + duration);

        // 반응형 스택: 동작당 한 번, 상한까지. 지속시간이 끝나면 인스턴스째 사라지므로 스택도 함께 소멸한다.
        if (StatusRules.IsReactive(type) && (actionId == 0 || inst.LastActionId != actionId))
        {
            inst.LastActionId = actionId;
            inst.Stacks = Mathf.Min(StatusRules.REACTIVE_STACK_CAP, inst.Stacks + Mathf.Max(0, stacks));
        }

        // 약점 노출: 터진 취약 스택을 기억한다(받는 피해 +스택 x 비율). 다시 걸리면 큰 쪽.
        if (type == StatusType.Exposed)
            inst.Stacks = Mathf.Max(inst.Stacks, stacks);

        if (StatusRules.IsStacking(type))
        {
            inst.Stacks += stacks;
            if (inst.Stacks >= StatusRules.BLOODPOP_THRESHOLD)
            {
                DetonateBloodPop();
                return;
            }
        }

        // 직렬화 칸이라 비어 있으면 에디터에서 가짜 null이다. ?.는 그것을 못 걸러 낸다.
        if (debuffTerminal != null) debuffTerminal.UpdateUI(type, inst.Stacks);

        // 걸린 순간의 알림 텍스트. 비폭은 여기 못 온다 — 위 임계치 분기에서 return 되고,
        // 터질 때 DetonateBloodPop 이 따로 띄운다.
        if (isNewlyApplied && StatusRules.AnnouncesOnApply(type))
            OnDebuffPopped?.Invoke(StatusEffectPalette.FromStatus(type));
        if (isNewlyApplied && type == StatusType.Freeze)
            PolishFeedback.PlaySound(FeedbackCue.FreezeApplied, transform.position);
    }

    public bool HasStatus(StatusType type) => _statuses.ContainsKey(type);

    /// <summary>지금 걸린 상태이상들을 into 에 담는다(아이템 전이·퍼뜨리기가 읽는다).</summary>
    public void GetActiveStatuses(List<StatusType> into)
    {
        into.Clear();
        into.AddRange(_statuses.Keys);
    }

    /// <summary>약점 노출로 받는 모든 피해 증가 비율. 없으면 0.</summary>
    public float ExposedDamageBonus
        => _statuses.TryGetValue(StatusType.Exposed, out var inst) ? inst.Stacks * StatusRules.EXPOSE_BONUS_PER_STACK : 0f;

    /// <summary>
    /// 교대 진입 일격의 반응(26/12/04). 이 대상에 걸린 반응형 상태이상 중 incoming 과 다른 것을 전부 터뜨리고 지운다.
    /// 진입 소환수의 상태이상 부여는 호출한 쪽이 이 뒤에 한다(터짐 → 부여). incoming 이 None(전사)이면 아무것도 터지지 않는다.
    /// 같은 상태이상은 터지지 않는다 — 부여 쪽에서 스택 +1·지속 갱신만 된다.
    /// 터지는 순서는 StatusRules.ReactiveTypes(출혈 → 취약)다: 출혈 터짐은 같은 일격의 약점 노출을 받지 않는다. 0스택은 터지지 않고 지워진다.
    /// </summary>
    /// <param name="power">출혈 터짐에 쓰는 공격력(물리 증폭 포함, 출혈 틱과 같은 값).</param>
    /// <param name="attacker">피해의 공격자(진입 일격을 낸 플레이어). 치명타·연출 귀속에만 쓴다.</param>
    /// <returns>터진 상태이상 수.</returns>
    public int TriggerReaction(StatusType incoming, float power, GameObject attacker = null)
    {
        if ((_stat != null && _stat.IsDead) || incoming == StatusType.None) return 0;
        int bursts = 0;
        foreach (var type in StatusRules.ReactiveTypes)
        {
            if (type == incoming || !_statuses.TryGetValue(type, out var inst)) continue;
            int stacks = inst.Stacks;
            RemoveStatus(type);   // 먼저 지운다: 터짐 피해가 같은 상태이상을 다시 건드리지 않게
            if (stacks <= 0) continue; // 0스택(동작당 스택 0 설정)은 조용히 지운다: 피해·글자·연출·이벤트 없음
            Burst(type, stacks, power, attacker);
            bursts++;
            // 터짐 전용 글자(StatusEffectPalette: 출혈 터짐 / 약점 노출)와 연출(스택 최대 연출 재사용).
            OnDebuffPopped?.Invoke(type == StatusType.Bleed ? StatusVisual.BleedBurst : StatusVisual.Exposed);
            if (Application.isPlaying) PolishFeedback.Play(FeedbackCue.StackMax, transform.position, Vector2.up, 1, transform);
            ReactionBurst?.Invoke(this, type, stacks);
            if (_stat != null && _stat.IsDead) break;
        }
        return bursts;
    }

    private void Burst(StatusType type, int stacks, float power, GameObject attacker)
    {
        switch (type)
        {
            case StatusType.Bleed:
                // 스택 x 공격력 x 계수. DamageType.Burst + 갈래 Debuff = 방어 무시·치명타 없음·취약 보너스 없음, 약점 노출은 받는다.
                float damage = stacks * Mathf.Max(0f, power) * StatusRules.BLEED_BURST_ATK_RATIO;
                var health = Health;
                if (damage > 0f && health != null && !health.IsDead)
                    health.TakeDamage(new DamageInfo(damage, DamageType.Burst, attacker, 1f, "출혈 터짐", category: DamageCategory.Debuff));
                break;
            case StatusType.Vulnerable:
                // 사라지면서 약점 노출(받는 모든 피해 +스택 x 비율). 반응형이 아니라 다시 터지지 않는다.
                if (stacks > 0) ApplyStatus(StatusType.Exposed, StatusRules.EXPOSE_DURATION, stacks, bypassLimits: true);
                break;
        }
    }

    /// <summary>
    /// 상태이상이 하나라도 걸려 있는가. 매 프레임 도는 시각 효과(CharacterVisualFeedback)가
    /// 아무것도 안 걸린 흔한 경우를 int 비교 한 번으로 빠져나가기 위한 통로다.
    /// </summary>
    public bool HasAnyStatus => _statuses.Count > 0;

    public int GetStacks(StatusType type)
        => _statuses.TryGetValue(type, out var inst) ? inst.Stacks : 0;

    public void RemoveStatus(StatusType type)
    {
        if (!_statuses.Remove(type)) return;
        if (debuffTerminal != null) debuffTerminal.RemoveIcon(type);
    }

    /// <summary>걸린 상태이상과 그 내성만 푼다(제작실 시험의 [모두 풀기]). 감속·보호막·슈퍼아머는 상태이상이 아니라 그대로 둔다(ClearStatus와 다르다).</summary>
    public void ClearStatusEffects()
    {
        foreach (var type in new List<StatusType>(_statuses.Keys)) RemoveStatus(type);
        _immuneUntil.Clear();
    }

    /// <summary>행동이 막혀 있는가. 기절/빙결/경직 중 하나라도 걸려 있으면 true.</summary>
    public bool IsActionBlocked
    {
        get
        {
            foreach (var kv in _statuses)
                if (StatusRules.PreventsAction(kv.Key)) return true;
            return false;
        }
    }

    // ── 피격 훅 (CharacterHealth 가 부른다) ───────────────────────────

    /// <summary>
    /// 직접 피해를 받았을 때 상태이상이 반응하는 지점. 지금은 빙결 해제(파쇄) 하나뿐이다.
    /// 출혈·취약의 터짐은 여기가 아니라 교대 진입 일격의 TriggerReaction 이 정한다(26/12/04 반응 규칙).
    ///
    /// [철칙] 상태이상 피해(Fixed 계열)는 여기 못 들어온다 — DamageRules.BreaksFreeze 가 막는다.
    /// 안 그러면 파쇄 자해 피해가 다시 파쇄를 부르는 재귀가 난다.
    /// 같은 이유로 중독 틱이 빙결을 깨지도 않는다(얼려놓자마자 도트가 깨버리면 이상하다).
    /// 이 타격에 죽은 대상은 CharacterHealth 가 부르지 않는다(막타의 공격자를 지키려고).
    /// </summary>
    public void OnDirectDamageTaken()
    {
        // 빙결: 맞으면 고정 피해를 터뜨리고 즉시 풀린다.
        if (HasStatus(StatusType.Freeze))
        {
            RemoveStatus(StatusType.Freeze);
            // 피해로 깨진 경우에만 1초 내성. 자연 만료(리힛 없이 2.5초)엔 안 붙는다.
            _immuneUntil[StatusType.Freeze] = Time.time + StatusRules.FREEZE_IMMUNITY;
            OnDebuffPopped?.Invoke(StatusVisual.FreezeBreak);
            DealSelfDamage(StatusRules.FREEZE_BREAK_DAMAGE, DamageType.Freeze, "빙결");
        }
    }

    /// <summary>
    /// 비폭 폭발. 자신과 주변에 고정 피해를 주고 스택을 0 으로 되돌린다.
    /// [철칙] 폭발 피해는 DamageType.BloodPop 이라 다른 적의 비폭 스택을 쌓지 않는다 —
    /// 안 그러면 연쇄 폭발이 무한히 번진다.
    /// </summary>
    private void DetonateBloodPop()
    {
        RemoveStatus(StatusType.BloodPop);
        OnDebuffPopped?.Invoke(StatusVisual.BloodPop);

        if (bloodPopExplosionPrefab == null)
        {
            Debug.LogWarning($"[비폭] {gameObject.name}: bloodPopExplosionPrefab 이 비어 있어 폭발이 피해를 못 줍니다.");
            return;
        }

        // 함정(TrapBombBarrel)과 같은 방식: 히트박스를 미리 띄우고 startDelay 동안 빨간 원이
        // 차오르게 해서 예고한다. 프리팹 콜라이더 반지름이 0.5 인 걸 전제로 스케일을 잡는다.
        var box = Instantiate(bloodPopExplosionPrefab, transform.position, Quaternion.identity);
        box.transform.localScale = new Vector3(StatusRules.BLOODPOP_RADIUS * 2f, StatusRules.BLOODPOP_RADIUS * 2f, 1f);

        // 폭발은 '터진 유닛이 속한 진영의 반대'가 아니라 그 유닛과 같은 진영을 친다 —
        // 적에게 걸린 비폭이니 적을 때린다. 자신도 범위에 들어가므로 같이 맞는다.
        LayerMask mask = IsEnemyTarget ? Layers.EnemyMask : Layers.PlayerArmy;
        var info = new DamageInfo(StatusRules.BLOODPOP_DAMAGE, DamageType.BloodPop, null, 1f, "비폭", category: DamageCategory.Debuff);
        box.Init(info, mask, StatusRules.BLOODPOP_HIT_DURATION, StatusRules.BLOODPOP_FUSE, isAlly: !IsEnemyTarget);
    }



    public void ClearStatus()
    {
        _activeSlows.Clear(); _shieldInstances.Clear();
        _statuses.Clear();
        _immuneUntil.Clear(); // 오브젝트 재사용 시 이전 유닛의 내성을 물려받지 않도록
        _cachedMoveSpeedMultiplier = 1f; _cachedTotalShield = 0f;

        // 슈퍼아머도 여기서 지운다. 예전엔 안 지워서, 오브젝트가 재사용되면 이전 유닛의
        // 슈퍼아머를 그대로 물려받았다.
        _hasSuperArmor = false; _superArmorGauge = 0f;

        // UI 갱신
        if (debuffTerminal != null) debuffTerminal.RemoveAll();
    }
}
