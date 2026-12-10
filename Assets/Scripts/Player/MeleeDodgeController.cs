using UnityEngine;

public class MeleeDodgeController : MonoBehaviour
{
    [Header("대쉬 설정")]
    [SerializeField] private float dashSpeed = 15f;
    [SerializeField] private float dashDuration = 0.2f;
    [Header("소환수 대쉬 공격 기본 히트박스 (소환수 SO 에 없을 때 사용)")]
    [SerializeField] private BaseHitBox dashHitBoxPrefab;
    [SerializeField] private BaseHitBox originHitBoxPrefab;

    /// <summary>LShift 대쉬에 붙는 소환수 대쉬 공격을 어느 소환수가 내는지.</summary>
    public enum PlayerDashAttackSource
    {
        [InspectorName("끔")] Off = 0,
        [InspectorName("대기 소환수 (필드에 없는 쪽)")] StandbySummon = 1,
        [InspectorName("현현 소환수 (필드에 있는 쪽)")] ActiveSummon = 2,
    }

    [Header("플레이어 대쉬 공격 (LShift)")]
    [SerializeField, Tooltip("LShift 대쉬 때 어느 소환수의 대쉬 공격(dashModifier)을 대쉬 경로에 붙일지.\n" +
        "기본은 필드에 현현해 있는 '현현 소환수'. 소환수가 1마리여도 발동한다.\n" +
        "대쉬 거리는 소환수와 무관하게 항상 같다.")]
    private PlayerDashAttackSource playerDashAttackSource = PlayerDashAttackSource.ActiveSummon;

    public PlayerDashAttackSource DashAttackSource
    {
        get => playerDashAttackSource;
        set => playerDashAttackSource = value;
    }

    /// <summary>마지막으로 LShift 대쉬 공격을 낸 소환수(툴·점검 표시용).</summary>
    public MainMinionDataSO LastDashAttackMinion { get; private set; }
    [SerializeField] private int maxCharges = 2;
    [SerializeField] private float rechargeTime = 2.0f; // 스택 회복 시간
    
    [Header("대쉬 이펙트")]
    [SerializeField] private GameObject dashEffectPrefab; // 대쉬 이펙트 프리팹
    [SerializeField, Tooltip("위쪽으로 대시할 때 재생할 이펙트 Animator 상태 이름입니다. 원본 Aseprite 태그 이름을 사용합니다.")]
    private string upwardEffectState = "Up";
    [SerializeField, Tooltip("아래쪽 또는 수평으로 대시할 때 재생할 이펙트 Animator 상태 이름입니다. 좌우는 대시 방향에 맞춰 반전합니다.")]
    private string downwardEffectState = "Down";

    private int _currentCharges;
    private float _rechargeTimer;
    private int _lastMaxCharges;
    private float _lastRechargeTime;

    private bool _isDashing;
    private float _dashTimeLeft;
    private Vector2 _dashDir;
    /// <summary>마지막 대시의 실제 방향(입력 방향, 없으면 바라보는 방향, 벽에 막히면 실제 이동 방향). OnDodgeStarted 때 이미 정해져 있다.</summary>
    public Vector2 DashDirection => _dashDir;
    private Vector2 _dashEndPosition;
    private Vector2 _dashStartPosition;
    private float _dashTravelDuration;
    private float _dashElapsed;
    private float _dashProgress;

    private PlayerController _player;
    private Rigidbody2D _rb;

    public bool IsDashing => _isDashing;
    /// <summary>TryDash 성공 시 발생</summary>
    public event System.Action OnDodgeStarted;
    private DashAfterimage _afterimage;

    public int CurrentCharges => DashInterval.HasValue ? (Time.time >= _nextIntervalDash ? 1 : 0) : _currentCharges;
    /// <summary>아이템 '대시 규칙 바꾸기'(26/12/09): 값이 있으면 충전 횟수 대신 이 간격(초)으로 대시한다. 주머니(ItemPouch)가 넣는다.</summary>
    public float? DashInterval { get; set; }
    /// <summary>아이템 '대시 규칙 바꾸기'(헤르메스의 전령): 켜면 대시 무적이 걸리지 않는다. 주머니(ItemPouch)가 넣는다.</summary>
    public bool DashWithoutInvulnerability { get; set; }
    private float _nextIntervalDash;
    // 검사가 대시를 연달아 낼 수 있게 충전만 가득 채운다. 회복 타이머는 건드리지 않는다.
    internal void RefillCharges() => _currentCharges = MaxCharges;

    /// <summary>아이템 '계기: 대시 충전'(26/12/09). 충전 게이지를 fraction(0.1 = 충전 시간의 10%)만큼 채운다. 넘치면 다음 칸으로 넘어간다. 가득이면 아무 일도 없다.</summary>
    public void AddRechargeProgress(float fraction)
    {
        SyncItemBonuses();
        float rt = EffectiveRechargeTime;
        if (fraction <= 0f || _currentCharges >= MaxCharges || rt <= 0f) return;
        _rechargeTimer -= fraction * rt;
        while (_rechargeTimer <= 0f && _currentCharges < MaxCharges)
        {
            _currentCharges++;
            _rechargeTimer += rt;
        }
        if (_currentCharges >= MaxCharges) _rechargeTimer = 0f;
    }

    // 마지막 대시의 길(아이템 '소환수 함께 대시'가 같은 길로 다른 소환수의 대시 공격을 낸다).
    private Vector2 _lastDashOrigin, _lastDashDir;
    private float _lastDashDist;
    private MainMinionDataSO _lastDashMinion;

    /// <summary>아이템 '계기: 소환수 함께 대시'(26/12/09). 방금 대시에서 대시 공격을 내지 않은 다른 장착 소환수가 같은 길로 대시 공격을 한다.
    /// 소환수가 둘이 아니면 false.</summary>
    public bool CastCompanionDash()
    {
        var inv = InventoryManager.Instance;
        if (inv == null || inv.EquippedSummonCount < InventoryManager.SLOT_COUNT || _lastDashDir.sqrMagnitude < 1e-6f) return false;
        MainMinionDataSO companion = null;
        for (int i = 0; i < InventoryManager.SLOT_COUNT && companion == null; i++)
        {
            var m = inv.GetSummonAt(i) as MainMinionDataSO;
            if (m != null && m != _lastDashMinion) companion = m;
        }
        if (companion == null) return false;
        CastPlayerDashAttack(companion, _lastDashOrigin, _lastDashDir, _lastDashDist);
        return true;
    }

    private void Awake()
    {
        TryGetComponent(out _afterimage);
        _player = GetComponent<PlayerController>();
        _rb = GetComponent<Rigidbody2D>();
        _currentCharges = _lastMaxCharges = MaxCharges;
        _lastRechargeTime = EffectiveRechargeTime;
    }

    // 첫 대시 때 생성 비용이 몰리지 않게 로딩 중 대시 연기를 풀에 채운다.
    private void Start()
    {
        var catalog = PolishFeedback.Catalog;
        if (catalog != null && catalog.enabled && PolishFeedback.ExistingEnabled(ExistingFeedbackCue.DashSmoke))
            AutoDestroyEffect.Prewarm(dashEffectPrefab, catalog.prewarmMovementCount);
    }

    private void Update()
    {
        SyncItemBonuses();
        // 쿨타임(스택) 회복
        if (_currentCharges < MaxCharges)
        {
            _rechargeTimer -= Time.deltaTime;
            if (_rechargeTimer <= 0f)
            {
                _currentCharges++;
                if (_currentCharges < MaxCharges)
                {
                    _rechargeTimer = EffectiveRechargeTime;
                }
            }
        }

    }

    private void FixedUpdate()
    {
        if (_isDashing && _rb != null)
        {
            _dashElapsed += Time.fixedDeltaTime;
            bool finished = _player.AdvanceDash(_dashStartPosition, _dashEndPosition, _dashElapsed, _dashTravelDuration, ref _dashProgress);
            _dashTimeLeft -= Time.fixedDeltaTime;
            if (finished || _dashTimeLeft <= 0f) EndDash();
        }
    }

    public bool TryDash(Vector2 moveInput, float currentFacingSign)
    {
        SyncItemBonuses();
        if (DashInterval.HasValue)
        {
            if (_isDashing || Time.time < _nextIntervalDash) return false;
            _nextIntervalDash = Time.time + Mathf.Max(0.1f, DashInterval.Value);
            StartDash(moveInput, currentFacingSign);
            return true;
        }
        if (_isDashing || _currentCharges <= 0) return false;

        // 스택 차감 및 타이머 시작
        if (_currentCharges == MaxCharges)
        {
            _rechargeTimer = EffectiveRechargeTime;
        }
        _currentCharges--;

        StartDash(moveInput, currentFacingSign);
        return true;
    }

    private void PlayDashEffect()
    {
        if (dashEffectPrefab == null || !PolishFeedback.ExistingEnabled(ExistingFeedbackCue.DashSmoke)) return;
        var fx = AutoDestroyEffect.Spawn(dashEffectPrefab, transform.position);
        Vector3 scale = fx.transform.localScale;
        scale.x = Mathf.Abs(scale.x) * (_dashDir.x < 0f ? 1f : -1f);
        fx.transform.localScale = scale;
        var animator = fx.GetComponent<Animator>();
        string state = _dashDir.y > 0f ? upwardEffectState : downwardEffectState;
        if (animator != null && animator.runtimeAnimatorController != null && !string.IsNullOrEmpty(state)
            && animator.HasState(0, Animator.StringToHash(state)))
            animator.Play(state, 0, 0f);
    }

    private void StartDash(Vector2 moveInput, float currentFacingSign)
    {
        // 플레이어 평타만 캔슬한다. 이미 나간 소환수 행동은 남는다.
        _player.InterruptAttack();

        _isDashing = true;

        // 입력 방향이 없으면 바라보는 방향으로 (Instantiate보다 먼저 계산해야 이펙트 방향을 알 수 있음)
        _dashDir = moveInput.normalized;
        if (_dashDir == Vector2.zero)
        {
            _dashDir = new Vector2(-Mathf.Sign(currentFacingSign), 0).normalized;
        }

        PlayDashEffect();

        // Unsteppable 안전 체크 및 대시 도달 범위 축소
        float baseDist = dashSpeed * dashDuration * (_player.Stat != null ? _player.Stat.DASH_DISTANCE_MULTIPLIER : 1f);
        float originalDist = baseDist;

        // 평소에는 기존 거리 그대로. 그 거리 안에 물(Unsteppable)이 끼어 있을 때만
        // 기본 대시의 1.5배까지 뻗어서 건너편 Ground 착지를 시도한다.
        float requestedDist = originalDist;
        Vector2 start = _rb.position;
        MapGenerator map = MapGenerator.Instance;
        if (map != null && map.HasUnsteppableBetween(start, _dashDir, originalDist))
            requestedDist = Mathf.Max(originalDist, baseDist * 1.5f);

        Vector2 safePos = _player.GetSafeDashPosition(start, _dashDir, requestedDist);
        _dashEndPosition = safePos;
        float actualDist = Vector2.Distance(start, safePos);
        if (actualDist > 0.0001f) _dashDir = (safePos - start).normalized;
        _dashStartPosition = _rb.position;
        _dashTravelDuration = actualDist / Mathf.Max(0.01f, dashSpeed);
        _dashElapsed = _dashProgress = 0f;
        _dashTimeLeft = _dashTravelDuration + 0.1f; // 충돌로 도착 불가할 때만 쓰는 안전 종료
        if (_afterimage != null) _afterimage.BeginDash(_dashTimeLeft);

        // 대쉬 공격: 플레이어 대쉬 경로(실제 이동 거리 그대로)에 소환수의 대쉬 판정·연출을 깐다.
        // 기본은 필드에 현현한 소환수의 대쉬 공격이다. 거리 배율은 쓰지 않는다.
        _lastDashMinion = GetPlayerDashAttackMinion();
        _lastDashOrigin = start; _lastDashDir = _dashDir; _lastDashDist = actualDist;
        CastPlayerDashAttack(_lastDashMinion, start, _dashDir, actualDist);

        if (_player.Stat != null && _player.Stat.Health != null && !DashWithoutInvulnerability)
        {
            _player.Stat.Health.AddInvulnerable(this); // 대쉬 무적. 피격 깜빡임 무적과 따로 건다.
        }

        _player.SetDashLayer(true); // 대쉬 중에는 Player_Dash 레이어를 쓴다. 무엇과 부딪히는지는 레이어 충돌 표가 정한다

        // 실제 대쉬 시간 동안 Idle/Walk 자동 전환을 잠근다. 잠그지 않으면 다음 프레임 PlayerController.Update가 대쉬 포즈를 덮는다.
        _player.LockAnimState(_dashTimeLeft + 0.1f);
        _player.ResetAnimStateCache();
        // 잠금 중에는 걷기 배속 갱신이 멈추므로(UpdateLocomotionAnimation) 직전 걷기·공격 배속이 대쉬 모션에 남지 않게 1배속으로 둔다.
        _player.SetAttackAnimSpeed(1f);
        _player.PlayAllAnim("Dash", "Idle");
        OnDodgeStarted?.Invoke();
    }

    // ─── 플레이어 대쉬 공격 (LShift) ───────────────────────────────
    /// <summary>
    /// 지금 LShift 대쉬를 하면 대쉬 공격을 낼 소환수. 없으면 null.
    /// 현현 소환수 모드(기본)는 1마리만 장착해도 동작한다. 대기 소환수 모드는 2마리를 장착했을 때만 동작한다.
    /// </summary>
    public MainMinionDataSO GetPlayerDashAttackMinion()
    {
        var inv = InventoryManager.Instance;
        if (inv == null) return null;
        switch (playerDashAttackSource)
        {
            case PlayerDashAttackSource.ActiveSummon:
                return inv.MainSummon;
            case PlayerDashAttackSource.StandbySummon:
                if (inv.EquippedSummonCount < InventoryManager.SLOT_COUNT) return null;
                var standby = inv.GetSummonAt(1 - inv.ActiveSummonSlot) as MainMinionDataSO;
                return standby != null && standby != inv.MainSummon ? standby : null;
            default:
                return null;
        }
    }

    /// <summary>대쉬 공격이 판정을 낼 수 있는가(피해 설정 + 히트박스 프리팹). 연출만 있는 소환수는 false.</summary>
    public bool CanDealPlayerDashAttack(MainMinionDataSO main) => CanCastSummonDashAttack(main);

    /// <summary>대쉬 출발점·방향·실제 이동 거리로 소환수 대쉬 공격(판정 + 연출)을 깐다.</summary>
    private void CastPlayerDashAttack(MainMinionDataSO main, Vector2 origin, Vector2 dir, float dist)
    {
        if (main == null || main.dashModifier == null || _player == null || _player.Stat == null) return;
        var mod = main.dashModifier;
        bool canHit = CanCastSummonDashAttack(main) && (mod.hitAtOrigin || dist > 0.01f);
        bool hasVisual = main.dashAnim != null && main.dashAnim.HasVisual;
        if (!canHit && !hasVisual) return;

        Vector2 end = origin + dir * dist;
        var caster = MinionSkillCaster.Spawn(main, origin);
        float life = canHit ? SpawnSummonDashHitBox(main, mod, caster, origin, dir, dist) : 0f;
        if (!PlaySummonDashVisual(caster, main, mod, origin, end, dir))
        {
            if (!canHit) { Destroy(caster.gameObject); return; }
            // 연출 없는 소환수는 판정 시간만큼 있다가 끝 지점에서 사라진다.
            if (!mod.hitAtOrigin) caster.transform.position = end;
            caster.SetLifetime(life);
        }
        LastDashAttackMinion = main;
    }

    /// <summary>Space 스왑 대쉬 공격 사거리(유닛). 모든 소환수 공통 = 대쉬 속도 x 대쉬 시간.</summary>
    public float SummonDashAttackDistance => dashSpeed * dashDuration;

    // ─── 소환수 대쉬 공격 (Space 스왑) ─────────────────────────────
    // 플레이어 대쉬와는 무관하다. 소환수가 플레이어 위치에서 마우스 방향으로 대쉬 공격을 한다.
    public bool CanCastSummonDashAttack(MainMinionDataSO main)
    {
        var mod = main != null ? main.dashModifier : null;
        if (mod == null || !mod.DealsDamage) return false;
        if (mod.hitBoxPrefab != null) return true;
        return HasHitBox(mod.hitAtOrigin);
    }

    /// <summary>전용 히트박스가 없는 소환수가 쓰는 기본 히트박스가 있는가. 제작실 대쉬 배지가 초안 값으로 같은 판정을 한다.</summary>
    public bool HasHitBox(bool atOrigin) => (atOrigin ? originHitBoxPrefab : dashHitBoxPrefab) != null;

    public MinionSkillCaster CastSummonDashAttack(MainMinionDataSO main)
    {
        if (!CanCastSummonDashAttack(main) || _player == null || _player.Stat == null) return null;
        var mod = main.dashModifier;
        Vector2 origin = transform.position;
        Vector2 dir = Vector2.right;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse != null && PixelViewport.TryPointerToWorld(mouse.position.ReadValue(), out var point))
        {
            Vector2 aim = point - origin;
            if (aim.sqrMagnitude > 0.0001f) dir = aim.normalized;
        }

        // 사거리는 모든 소환수가 같다(기본 대쉬 거리). 소환수별 거리 배율은 쓰지 않는다.
        float wanted = SummonDashAttackDistance;
        float dist = mod.hitAtOrigin ? wanted : Vector2.Distance(origin, SkillCombatUtil.GetSafeDestination(origin, dir, wanted));
        Vector2 end = origin + dir * dist;

        var caster = MinionSkillCaster.Spawn(main, origin);
        float life = SpawnSummonDashHitBox(main, mod, caster, origin, dir, dist);
        if (!PlaySummonDashVisual(caster, main, mod, origin, end, dir))
        {
            // 연출 없는 소환수는 판정 시간만큼 있다가 끝 지점에서 이어간다.
            if (!mod.hitAtOrigin) caster.transform.position = end;
            caster.SetLifetime(life);
        }
        return caster;
    }

    // ─── 교대 진입 일격 (Space 교대 때 들어오는 소환수) ──────────────
    /// <summary>진입 일격을 낼 수 있는가(피해 설정 + 원형 히트박스).</summary>
    public bool CanCastSummonEntryStrike(MainMinionDataSO main)
    {
        var es = main != null ? main.entryStrike : null;
        return es != null && es.DealsDamage && (es.hitBoxPrefab != null || originHitBoxPrefab != null);
    }

    /// <summary>
    /// 들어오는 소환수의 진입 일격: at 을 중심으로 원형 판정 1발. 맞은 적은 피해 → 다른 반응형 터짐 → 이 소환수의 상태이상 부여(CharacterHealth).
    /// 상태이상은 소환수 단위 상태이상(ReactionStatus), 스택은 동작 1회(REACTIVE_STACKS_PER_ACTION).
    /// </summary>
    public bool CastSummonEntryStrike(MainMinionDataSO main, Vector2 at)
    {
        if (!CanCastSummonEntryStrike(main) || _player == null || _player.Stat == null) return false;
        var es = main.entryStrike;
        StatusType status = main.ReactionStatus;
        var element = main.dashModifier != null ? main.dashModifier.element : DamageType.Physical;
        var info = new DamageInfo(_player.Stat.ATK * es.damageMultiplier, element, _player.gameObject, 1f, "진입 일격",
            causesHitstun: es.causesHitstun, category: DamageCategory.DashAttack,
            applyStatus: status == StatusType.None ? (StatusType?)null : status);
        info.statusActionId = DamageInfo.NewStatusAction();
        info.triggersReaction = true;

        var prefab = es.hitBoxPrefab != null ? es.hitBoxPrefab : originHitBoxPrefab;
        var box = Instantiate(prefab, at, Quaternion.identity);
        box.transform.localScale = new Vector3(es.radius * 2f, es.radius * 2f, 1f);
        main.ApplyHitEffect(box);
        box.Init(info, Layers.EnemyMask, 0.15f, 0f, true, null);
        LastEntryStrikeMinion = main;
        return true;
    }

    /// <summary>마지막으로 진입 일격을 낸 소환수(툴·점검 표시용).</summary>
    public MainMinionDataSO LastEntryStrikeMinion { get; private set; }

    private float SpawnSummonDashHitBox(MainMinionDataSO main, MinionDashModifier mod, MinionSkillCaster caster, Vector2 origin, Vector2 dir, float dist)
    {
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float dmg = _player.Stat.ATK * mod.damageMultiplier * MinionEnhance.DashDamageMult(main);
        var weapon = EquipmentInventoryManager.Instance != null ? EquipmentInventoryManager.Instance.Weapon : null;
        dmg *= weapon != null ? weapon.minionDashDamageMultiplier : 1f;
        StatusType? status = mod.onHitStatus == StatusType.None ? (StatusType?)null : mod.onHitStatus;
        var info = new DamageInfo(dmg, mod.element, _player.gameObject, 1f, "Dash",
            causesHitstun: true, knockbackForce: mod.pushesEnemies ? mod.pushForce : 0f,
            category: DamageCategory.DashAttack, applyStatus: status);
        info.minionSource = caster;
        // 대시 1회 = 반응형 스택 1회(2타여도 대상마다 한 번).
        info.statusActionId = DamageInfo.NewStatusAction();
        // 밀기 방향은 대쉬 방향이다. CharacterHealth 가 knockbackForce 로 한 번만 민다(슈퍼아머·무적·회피도 거기서 거른다).
        if (mod.pushesEnemies) info.knockbackDir = dir;

        BaseHitBox box;
        float life;
        if (mod.hitAtOrigin)
        {
            var prefab = mod.hitBoxPrefab != null ? mod.hitBoxPrefab : originHitBoxPrefab;
            box = Instantiate(prefab, origin, Quaternion.identity);
            box.transform.localScale = new Vector3(mod.originRadius * 2f, mod.originRadius * 2f, 1f);
            life = 0.15f;
        }
        else
        {
            var prefab = mod.hitBoxPrefab != null ? mod.hitBoxPrefab : dashHitBoxPrefab;
            box = Instantiate(prefab, origin, Quaternion.Euler(0, 0, angle));
            box.transform.localScale = new Vector3(Mathf.Max(0.01f, dist), mod.width, 1f);
            life = Mathf.Max(0.05f, dist / Mathf.Max(0.01f, dashSpeed));
        }
        box.hitEffectAngle = angle;
        box.isContinuousDamage = mod.hitCount > 1;
        if (mod.hitCount > 1) box.damageTickRate = life / mod.hitCount;
        main.ApplyHitEffect(box);
        box.Init(info, Layers.EnemyMask, life, 0f, true, null);
        return life;
    }

    /// <returns>연출을 재생했으면 true.</returns>
    private static bool PlaySummonDashVisual(MinionSkillCaster caster, MainMinionDataSO main, MinionDashModifier mod, Vector2 origin, Vector2 end, Vector2 dir)
    {
        var da = main.dashAnim;
        if (da == null || !da.HasVisual) return false;
        Vector2 center = (origin + end) * 0.5f;
        float? hitBoxRot = da.rotateHitBoxClipToDir ? (float?)(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg) : null;
        var steps = new System.Collections.Generic.List<(string clip, Vector3 pos, float? rotZ)>();
        if (mod.hitAtOrigin)
        {
            string clip = !string.IsNullOrWhiteSpace(da.startClip) ? da.startClip
                        : !string.IsNullOrWhiteSpace(da.hitBoxClip) ? da.hitBoxClip
                        : da.endClip;
            if (!string.IsNullOrWhiteSpace(clip)) steps.Add((clip, (Vector3)origin, null));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(da.startClip))  steps.Add((da.startClip,  (Vector3)origin, null));
            if (!string.IsNullOrWhiteSpace(da.hitBoxClip)) steps.Add((da.hitBoxClip, (Vector3)center, hitBoxRot));
            if (!string.IsNullOrWhiteSpace(da.endClip))    steps.Add((da.endClip,    (Vector3)end,    null));
        }
        if (steps.Count == 0) return false;
        caster.PlayDashSequence(da.visual, steps, da.clipDuration, dir.x >= 0f);
        return true;
    }

    // 대쉬 정리는 이 한 벌이다. 정상 종료(EndDash)와 중단(CancelDash) 모두 여기를 지나 무적·레이어·애니메이션 잠금을 돌려준다.
    private void StopDash()
    {
        if (_afterimage != null) _afterimage.EndDash();
        _isDashing = false;

        // 목적지를 향해 매 물리 틱 제한 이동한다. 종료 시 목적지로 순간이동하지 않는다.
        if (_rb != null) _rb.linearVelocity = Vector2.zero;

        if (_player.Stat != null && _player.Stat.Health != null)
            _player.Stat.Health.RemoveInvulnerable(this);

        // 원래 레이어로 되돌린다. 물 위에서 끊기면 지나온 안전 지점으로 내려놓는다(RestoreDashLanding).
        _player.SetDashLayer(false);

        _player.CanChangeAnimState(); // 대쉬 잠금과 LockAnimState 안전장치 타이머를 함께 푼다
        _player.ResetAnimStateCache();
    }

    // 이름은 SummonCombatPlaytest가 리플렉션으로 부르므로 바꾸지 않는다.
    private void EndDash()
    {
        StopDash();
        _player.PlayAllAnim("Idle");
        _player.ResumeLocomotionAfterDash();
    }

    /// <summary>
    /// 진행 중인 대쉬를 그 자리에서 끝낸다. 입력 차단(문·대화·제작실)·사망·비활성화가 부른다.
    /// 걷기 재개는 하지 않는다. 다음 걷기 애니메이션은 부른 쪽(차단 시 Idle 전환, 해제 뒤 Update)이 정한다.
    /// </summary>
    internal void CancelDash()
    {
        if (_isDashing && _player != null) StopDash();
    }

    private void OnDisable() => CancelDash();


public int   MaxCharges      => Mathf.Max(1, maxCharges + (_player != null && _player.Stat != null
    ? Mathf.FloorToInt(_player.Stat.Mods.Flat(StatType.DashCharges)) : 0));
    public float RechargeTime    => rechargeTime;

    /// <summary>대쉬 쿨감(DASH_CDR)이 반영된 실제 재충전 시간. 스탯 없으면 원본 rechargeTime.</summary>
    private float EffectiveRechargeTime
        => (_player != null && _player.Stat != null) ? _player.Stat.ApplyDashCooldown(rechargeTime) : rechargeTime;

    public float RechargeProgress
    {
        get
        {
            if (DashInterval.HasValue)
                return 1f - Mathf.Clamp01((_nextIntervalDash - Time.time) / Mathf.Max(0.1f, DashInterval.Value));
            float rt = EffectiveRechargeTime;
            return (_currentCharges < MaxCharges && rt > 0f)
                ? 1f - Mathf.Clamp01(_rechargeTimer / rt)
                : 1f;
        }
    }

    private void SyncItemBonuses()
    {
        int max = MaxCharges;
        _currentCharges = Mathf.Clamp(_currentCharges + Mathf.Max(0, max - _lastMaxCharges), 0, max);
        _lastMaxCharges = max;
        float time = EffectiveRechargeTime;
        if (_lastRechargeTime > 0f && !Mathf.Approximately(time, _lastRechargeTime))
            _rechargeTimer *= time / _lastRechargeTime;
        _lastRechargeTime = time;
    }
}
