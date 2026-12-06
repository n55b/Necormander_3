using UnityEngine;
using UnityEngine.AI;

public enum Team
{
    [UnityEngine.InspectorName("아군")] Ally,
    [UnityEngine.InspectorName("적")] Enemy
}

/// <summary>
/// 모든 아군과 적군 유닛의 공통 기반 클래스입니다.
/// 통합 AI 패턴(AIPatternSO)을 통해 유닛의 행동을 제어합니다.
/// </summary>
[RequireComponent(typeof(NearestTargetFinder))]
public abstract class BaseEntity : MonoBehaviour
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0.01f), Tooltip("공통 기본 공격 히트박스가 타격 순간 이후 남아 있는 시간입니다. 별도 보스·스킬 판정은 각 패턴 설정을 따릅니다.")]
    private float attackHitActiveDuration = 0.2f;
    [SerializeField, Range(0f, 1f), Tooltip("유닛 공격 효과음의 볼륨입니다. 전체 효과음 볼륨과 곱해집니다.")]
    private float attackSoundVolume = 0.4f;
    /// <summary>적 데이터 공격음(EnemyMinionDataSO.AttackSound)의 볼륨. 재생은 BaseAIPatternSO 공격 루틴의 타격 순간 한 곳이다.</summary>
    internal float AttackSoundVolume => attackSoundVolume;

    [Header("팀 설정")]
    public Team team;
    public LayerMask myTeamLayer;
    public LayerMask opponentLayer;

    [Header("탐색 설정")]
    public float detectRange = 10f;

    [Header("전투 프리팹")]
    [SerializeField] protected GameObject telegraphPrefab; // 공격 경고(Telegraph) 프리팹 (인스펙터 할당)

    [Header("데이터 참조 (직접 배치 시 필수)")]
    [SerializeField] protected EnemyMinionDataSO minionData;
    public EnemyMinionDataSO MinionData => minionData;
    protected Animator _animator;
    private VisualSquashStretch _visualSquash;
    public void PlayAttackFeedback() { if (_visualSquash != null) _visualSquash.PlayAttack(); }
    [SerializeField] protected AIState _lastState = (AIState)(-1); // 이전 상태 기록
    [SerializeField] protected Transform _target = null;
    [SerializeField] protected CharacterStat _targetStat = null;
    public Transform Target 
    {
        get => _target;
        set 
        {
            if (_target != value)
            {
                _target = value;
                if (_target != null)
                {
                    _targetStat = _target.GetComponentInParent<CharacterStat>();
                    if (_targetStat == null) _targetStat = _target.GetComponentInChildren<CharacterStat>();
                }
                else
                {
                    _targetStat = null;
                }
            }
        }
    }
    public CharacterStat TargetStat => _targetStat;

    [SerializeField] protected AIState _currentState = AIState.Idle;
    public AIState CurrentState
    {
        get => _currentState;
        set => _currentState = value;
    }

    public float AtkTimer { get; set; } = 0f;
    public NavMeshPath NavPath { get; set; }

    // 새로운 통합 AI 브레인 (공유 인스턴스)
    protected AIPatternSO _runtimeBrain;

    // 공통 컴포넌트 캐싱 및 노출
    protected CharacterStat _stats;
    protected NearestTargetFinder _nearestFinder;
    protected Rigidbody2D _rb;
    protected NavMeshAgent _agent;
    /// <summary>이 개체가 설 수 있는 NavMesh 영역. 이 개체의 착지·경로 질의는 이 마스크로 한다(Awake 전이나 에이전트가 없으면 땅 영역).</summary>
    public int WalkableAreas => _agent != null ? _agent.areaMask : Layers.GroundAreas;

    /// <summary>
    /// <b>명령을 걸어도 되는</b> NavMeshAgent. 아니면 null.
    ///
    /// NavMeshAgent 의 isStopped / SetDestination / ResetPath / velocity 는 에이전트가 NavMesh 위에
    /// 올라가 있지 않으면 전부 "can only be called on an active agent that has been placed on a
    /// NavMesh" 경고를 뱉는다. 예외가 아니라 경고라서 조용히 무시되고, 대신 콘솔이 폭발한다.
    ///
    /// 흔한 경우가 셋이다.
    ///   · 스폰 직후 — 에이전트가 NavMesh 에 실제로 얹히기까지 한 프레임이 걸린다.
    ///     한 웨이브에 몹을 여러 마리 뿌리면 그 프레임에 마리 수만큼 경고가 쏟아진다.
    ///   · 사망 처리 중 — MonsterDeathHandler 가 에이전트를 끄고 나서도 정지 명령이 한 번 더 온다.
    ///   · 넉백/대시 — 에이전트를 잠깐 꺼두고 Rigidbody 로 미는 구간.
    ///
    /// 예전엔 호출부마다 <c>isActiveAndEnabled</c> 만 봤는데 그건 '켜져 있나'일 뿐 '올라가 있나'가
    /// 아니다. 호출부가 스무 곳 가까이 되므로 각자 고치는 대신 여기 한 곳에서 걸러낸다.
    /// 에이전트를 켜고/끄거나 Warp 하려는 코드는 이 프로퍼티가 아니라 _agent 를 직접 써야 한다 —
    /// 그건 NavMesh 밖에서도 해야 하는 일이다.
    /// </summary>
    public NavMeshAgent NavAgent =>
        (_agent != null && _agent.isActiveAndEnabled && _agent.isOnNavMesh) ? _agent : null;
    protected Collider2D _collider;
    protected SpriteRenderer _sr;

    public CharacterStat Stats => _stats;
    public NearestTargetFinder TargetFinder => _nearestFinder;
    public AIPatternSO Brain => _runtimeBrain;
    public SpriteRenderer SpriteRenderer => _sr;
    public Animator Animator => _animator;

    private CenterMeetFill attackGauge;
    private bool attackGaugeResolved;
    public CenterMeetFill AttackGauge
    {
        get
        {
            if (!attackGaugeResolved)
            {
                attackGauge = GetComponentInChildren<CenterMeetFill>(true);
                attackGaugeResolved = true;
            }
            return attackGauge;
        }
    }

    public bool HasFiredHitEvent { get; set; } = false;
    public bool HasFiredAttackEndEvent { get; set; } = false;

    // =======================================================================
    // [애니메이션 작업자 가이드라인]
    // 향후 유니티 창에서 유닛의 공격(Attack) 애니메이션을 만들 때, 아래 두 개의 이벤트를 타임라인에 꼭 추가해 주세요!
    // 1. 공격 판정(Hit)이 들어가야 하는 프레임에 Add Event -> Function Name: OnHitEvent
    // 2. 무기를 다 휘두르고 원래 자세로 돌아가는(후딜레이 끝) 프레임에 Add Event -> Function Name: OnAttackEndEvent
    // OnHitEvent 가 없으면 BaseAIPatternSO 의 fallbackAttackWindup(공격 배속 반영) 뒤에 타격하고, OnAttackEndEvent 가 없으면 후딜 없이 끝납니다.
    // =======================================================================

    public virtual void OnHitEvent()
    {
        HasFiredHitEvent = true;
        PlayAttackFeedback();
        // 공격음은 여기서 내지 않는다. 이벤트가 있는 적만 소리가 나고 공용 검격음과 겹쳐 두 번 울렸다(A-021).
        // BaseAIPatternSO.AttackRoutine 의 타격 순간이 유일한 재생 지점이다.
    }

    public virtual void OnAttackEndEvent()
    {
        HasFiredAttackEndEvent = true;
    }

    /// <summary>
    /// 현재 Animator에 연결된 특정 클립이 주어진 이벤트를 가지고 있는지 검사합니다.
    /// (위에서 설명한 OnHitEvent, OnAttackEndEvent가 제대로 설정되어 있는지 검사하는 용도)
    /// </summary>
    public bool HasAnimationEvent(string clipName, string eventName)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return false;

        foreach (var clip in _animator.runtimeAnimatorController.animationClips)
        {
            // 클립 이름이 포함되어 있는지 확인 (Attack_Skeleton 등)
            if (clip.name.Contains(clipName))
            {
                foreach (var ev in clip.events)
                {
                    if (ev.functionName == eventName) return true;
                }
            }
        }
        return false;
    }

    private bool _isAttacking;
    public bool IsAttacking
    {
        get => _isAttacking;
        set
        {
            if (value && !_isAttacking) PlayAttackFeedback();
            _isAttacking = value;
        }
    }
    public Coroutine ActiveAttackCoroutine { get; set; }

    private bool _isPlayingStunAnim = false;
    private float _knockbackExpiry = 0f; // 넉백 중 DirectionIndicator 오작동 방지용 만료 시각 (Time.time 기준)

    protected virtual void Awake()
    {
        TryGetComponent(out _visualSquash); // 없으면 진짜 null이라 아래 != null 검사가 에디터·빌드에서 같다.
        _animator = GetComponentInChildren<Animator>();

        _stats = GetComponentInChildren<CharacterStat>();
        if (_stats != null) _stats.Setup();

        _nearestFinder = GetComponent<NearestTargetFinder>();
        _rb = GetComponent<Rigidbody2D>();
        _agent = GetComponent<NavMeshAgent>();
        _collider = GetComponent<Collider2D>();
        _sr = GetComponentInChildren<SpriteRenderer>();
        _pictureMotion = PixelActorMotion.Attach(gameObject, PixelActorMotion.Actor.Enemy);

        if (_agent != null)
        {
            _agent.updateRotation = false;
            _agent.updateUpAxis = false;

            // 땅으로 걷는 적은 물·구덩이 영역을 밟지 않는다. 날아다니는 적(Enemy_Flying)만 프리팹 마스크를 그대로 쓴다.
            if (gameObject.layer != Layers.EnemyFlying) _agent.areaMask &= Layers.GroundAreas;
        }

        SetupLayers();
    }

    protected virtual void Start()
    {
        // 오토배틀러 비활성화 상태에서는 적군의 모든 물리/타겟팅 판정(opponentLayer)에서 아군 미니언을 제외함
        if (GameManager.Instance != null && GameManager.Instance.testMode_DisableAutoBattle)
        {
            if (team == Team.Enemy)
            {
                opponentLayer.value &= ~(1 << Layers.Army);
            }
        }

        // 직접 배치된 개체라면 스스로 초기화 (스탯 및 브레인 생성)
        if (minionData != null && _runtimeBrain == null)
        {
            Initialize(minionData);
        }

        if (_nearestFinder != null)
        {
            _nearestFinder.targetLayer = opponentLayer;
        }
    }

    private PixelActorMotion _pictureMotion;

    public void PlayArrival(EnemyTier tier)
    {
        if (_visualSquash != null) _visualSquash.SetActorAmplitude(CameraSettingsSO.Instance?.enemyPoseStrength ?? .8f);
        _pictureMotion?.Descend(tier, _visualSquash, _sr, _stats != null ? _stats.Health : null);
    }

    protected virtual void Update()
    {
        if (_pictureMotion != null && _pictureMotion.IsDescending) return;
        if (!CanExecuteAI())
        {
            // [경직/기절/빙결 제동] 관성으로 인해 스르륵 미끄러지는 현상을 방지하기 위해 정지 처리
            if (_stats != null && _stats.Status != null && _stats.Status.IsActionBlocked)
            {
                // 경직 없이 걸린 빙결·기절도 진행 중인 공격을 끊는다. CancelAttack 이 Idle 을 재생하므로 Stun 재생보다 앞에 둔다.
                if (IsAttacking) CancelAttack();

                var blockedAgent = NavAgent;
                if (blockedAgent != null)
                {
                    blockedAgent.isStopped = true;
                    blockedAgent.velocity = Vector3.zero;
                }
                
                // 넉백 중(에이전트 임시 비활성화 상태)에는 속도 강제 리셋을 무시하여 넉백 물리 힘 보존
                if (_rb != null && (_agent == null || _agent.enabled))
                {
                    _rb.linearVelocity = Vector2.zero;
                }

                // 기절 애니메이션은 시작될 때 한 번만 재생 (매 프레임 재시작 방지)
                if (!_isPlayingStunAnim && _animator != null && _animator.runtimeAnimatorController != null)
                {
                    _animator.Play("Stun");
                    _isPlayingStunAnim = true;
                }
            }
            else if (_isPlayingStunAnim)
            {
                // 기절이 끝났으므로, 다음 UpdateAnimation 호출이 반드시 재생되도록 강제
                _isPlayingStunAnim = false;
                _lastState = (AIState)(-1);
            }
            return;
        }

        // 경직이 풀려 AI 동작이 재개되었으므로 에이전트 정지 상태 해제
        var resumeAgent = NavAgent;
        if (resumeAgent != null && resumeAgent.isStopped)
        {
            resumeAgent.isStopped = false;
        }

        if (_visualSquash != null)
        {
            _visualSquash.SetActorAmplitude(CameraSettingsSO.Instance?.enemyPoseStrength ?? .8f);
            _visualSquash.Locomotion(MoveVelocity.sqrMagnitude > .04f);
        }
        if (_runtimeBrain != null)
        {
            _runtimeBrain.Execute(this);
        }
    }

    protected virtual void SetupLayers()
    {
        if (team == Team.Ally)
        {
            myTeamLayer = Layers.PlayerArmy;
            opponentLayer = Layers.EnemyMask;
        }
        else
        {
            myTeamLayer = Layers.EnemyMask;
            opponentLayer = Layers.PlayerArmy;
        }
    }

    protected virtual bool CanExecuteAI()
    {
        if (!enabled) return false;
        // 사망 후 시체 파괴까지 브레인을 멈춘다. 프리팹의 behavioursToDisable 배선과 무관하게 막는다.
        if (_stats != null && _stats.IsDead) return false;

        // 공격 중(Telegraph 차오르는 중)일 때는 다른 행동 불가
        if (IsAttacking) return false;

        // 행동불가(기절/빙결/경직)면 AI 중단 — 플레이어 IsCCed 와 같은 단일 소스(IsActionBlocked).
        if (_stats != null && _stats.Status != null)
        {
            if (_stats.Status.IsActionBlocked)
                return false;
        }

        return true;
    }

    public virtual void Initialize(EnemyMinionDataSO data)
    {
        minionData = data;

        if (_stats != null) _stats.InitializeStats(data);
        detectRange = data.detectRange;

        AIPatternSO patternToUse = data.aiPattern;

        if (patternToUse == null && GameManager.Instance != null && GameManager.Instance.dataManager != null)
        {
            patternToUse = GameManager.Instance.dataManager.DEFAULT_AI_PATTERN;
        }

        if (patternToUse != null)
        {
            if (_runtimeBrain != null) Destroy(_runtimeBrain); // 재초기화 대비: 이전 클론 정리
            _runtimeBrain = Instantiate(patternToUse); // 엔티티별 클론 — 공유 인스턴스 상태 오염 방지
            _runtimeBrain.Init(this);
        }
        else
        {
            Debug.LogWarning($"[BaseEntity] {gameObject.name}: 사용 가능한 AI 패턴이 없습니다!");
        }

        if (_nearestFinder != null) _nearestFinder.targetLayer = opponentLayer;
    }

    protected virtual void OnDestroy()
    {
        // 브레인은 엔티티별로 Instantiate한 클론이므로 파괴 시 함께 정리한다 (ScriptableObject는 자동 해제되지 않음).
        if (_runtimeBrain != null) Destroy(_runtimeBrain);
    }

    protected virtual void HandleAIUpdate() { }
    protected bool IsTargetInvalid(Transform target)
    {
        if (target == null) return true;

        CharacterStat stat;
        if (target == _target && _targetStat != null)
        {
            stat = _targetStat; // 캐싱된 스탯 사용
        }
        else
        {
            stat = target.GetComponentInParent<CharacterStat>();
            if (stat == null) stat = target.GetComponentInChildren<CharacterStat>();
        }
        
        if (stat != null)
        {
            return stat.Health.IsDead || stat.Health.Invincible;
        }
        return false;
    }

    public bool IsFacingRight => (_sr != null && _sr.flipX);

    /// <summary>
    /// 유닛이 실제로 '진행하는' 방향(연속 각도). 스프라이트 좌우(flipX)와 무관하게 실제 이동 벡터를 준다.
    /// NavMeshAgent가 활성이면 그 velocity를, 아니면(넉백/대시 등 rb 직접 구동) Rigidbody2D 속도를 쓴다.
    /// 방향 인디케이터가 유닛의 '앞'을 나타내는 데 사용한다.
    /// </summary>
    public Vector2 MoveVelocity
    {
        get
        {
            if (Time.time < _knockbackExpiry) return Vector2.zero; // 넉백 중엔 방향 갱신용 속도를 주지 않음 (DirectionIndicator가 밀리는 방향으로 도는 문제 방지)

            if (_agent != null && _agent.isActiveAndEnabled)
            {
                Vector2 av = _agent.velocity;
                if (av.sqrMagnitude > 0.0001f) return av;
            }
            if (_rb != null) return _rb.linearVelocity;
            return Vector2.zero;
        }
    }

    public virtual void LookAtTarget(Transform t)
    {
        if (t == null) return;

        if (t.position.x - transform.position.x > 0.0f)
        {
            _sr.flipX = true;
        }
        else if (t.position.x - transform.position.x < 0.0f)
        {
            _sr.flipX = false;
        }
    }

    protected abstract void HandleNoTarget();

    // 매 프레임 혹은 상태 변경 시 호출 할 함수
    public virtual void UpdateAnimation(AIState state)
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return;

        // 공격 애니메이션 재생 중(IsAttacking)에는 AttackRoutine이 애니메이터를 직접 제어하므로
        // 여기서 간섭하면 안 됩니다. (기존에는 공격 시작 다음 프레임에 상태 변경이 뒤늦게 감지되어
        // Attack 애니메이션이 1프레임만 재생되고 바로 Idle로 덮어써지는 버그가 있었습니다.)
        if (IsAttacking) return;

        if (_lastState != state)
        {
            _lastState = state;

            // Attack 상태 진입 시 바로 Attack 애니메이션을 틀지 않고 대기(Idle) 모션을 취합니다.
            // 실제 Attack 애니메이션은 쿨타임이 차고 AttackRoutine이 실행될 때 한 번만 틉니다.
            string namedState=state==AIState.Attack ? nameof(AIState.Idle) : state.ToString();
            if(TryPlayState(namedState)) return;
            if(state==AIState.Follow && !TryPlayState("Move") && !TryPlayState("Walk"))
                TryPlayState(nameof(AIState.Idle));
        }
    }

    // Boss skills can own a named pose for several AI states.
    private bool TryPlayState(string stateName)
    {
        int state=UnityEngine.Animator.StringToHash(stateName);
        for(int layer=0;layer<_animator.layerCount;layer++)
        {
            if(!_animator.HasState(layer,state)) continue;
            _animator.Play(state,layer);
            return true;
        }
        return false;
    }

    /// <summary>
    /// 공격 애니메이션 종료 등, 강제로 애니메이션 상태를 다시 평가하게 만들고 싶을 때 호출합니다.
    /// (공격 중에는 UpdateAnimation이 아무것도 하지 않으므로, 공격이 끝난 직후 CurrentState가
    /// 공격 시작 전과 동일하면 Play가 호출되지 않아 마지막 공격 포즈에 멈춰있는 문제를 방지합니다.)
    /// </summary>
    public void ResetAnimationState()
    {
        _lastState = (AIState)(-1);
    }

    protected BaseHitBox _activeHitbox;
    public BaseHitBox ActiveHitbox => _activeHitbox;

    public virtual void SetActiveHitbox(BaseHitBox hitbox)
    {
        if (_activeHitbox != null && _activeHitbox != hitbox)
        {
            Destroy(_activeHitbox.gameObject);
        }
        _activeHitbox = hitbox;
    }

    public virtual void StartTelegraph(Transform target, float windupTime = 0.5f)
    {
        if (target == null) return;
        _target = target;

        if (telegraphPrefab != null)
        {
            Vector3 dir = (target.position - transform.position).normalized;
            // 몬스터가 공격 시전 중 이동할 때 판정 범위가 따라오도록 시전자(BaseEntity)의 하위 자식으로 붙임
            GameObject go = Instantiate(telegraphPrefab, transform.position, Quaternion.identity, transform);
            
            _activeHitbox = go.GetComponent<BaseHitBox>();
            if (_activeHitbox != null)
            {
                go.transform.localPosition = Vector3.zero; // 시전자 부모 좌표 중심으로 밀착 정렬

                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                go.transform.localRotation = Quaternion.Euler(0, 0, angle);

                DamageInfo info = BasicAttackInfo();

                // 몬스터는 localScale.x가 상시 양수이므로 스케일 X를 음수로 뒤집을 필요 없이 상시 양수 유지
                go.transform.localScale = new Vector3(_stats.ATKRANGE, _stats.ATKRANGE, 1f);

                // 전달받은 실제 애니메이션 이벤트 시간(windupTime)과 피아식별 정보(team)를 넘겨줍니다.
                _activeHitbox.Init(info, opponentLayer, attackHitActiveDuration, windupTime, this.team == Team.Ally);
            }
            else
            {
                Debug.LogError($"[BaseEntity] {telegraphPrefab.name}에 BaseHitBox가 없습니다!");
            }
        }
    }

    // 공격 실행 시 호출 (애니메이션 타격 프레임에 맞춰 호출됨)
    public virtual void ExecuteAttack(Transform target)
    {
        if (target == null) return;
        _target = target;

        if (_activeHitbox != null)
        {
            // 대기 중이던 장판의 선딜레이를 즉시 끝내고 타격을 가합니다.
            _activeHitbox.ForceActivate();
            _activeHitbox = null;
        }
        else if (telegraphPrefab == null)
        {
            // 리소스가 없으면 구형 방식으로 즉발 데미지
            ExecuteLegacyDamage();
        }
    }

    public void ExecuteLegacyDamage()
    {
        // 더 이상 애니메이션 이벤트로 불리지 않으므로 검사 코드 생략

        if (_target == null)
        {
            Debug.LogWarning($"{gameObject.name}: 공격 대상이 없는 상태에서 이벤트가 호출됨!");
            return;
        }

        // 타깃 루트에 스탯이 없으면 FlyingObject 레이어를 제외한 자식에서 찾는다.
        CharacterStat targetStat = _target.GetComponent<CharacterStat>();
        if (targetStat == null)
        {
            int flyingLayer = Layers.FlyingObject;
            foreach (var s in _target.GetComponentsInChildren<CharacterStat>())
            {
                if (s.gameObject.layer != flyingLayer)
                {
                    targetStat = s;
                    break;
                }
            }
        }

        if (targetStat != null)
        {
            targetStat.Health.TakeDamage(BasicAttackInfo());
        }

        _target = null;
    }

    /// <summary>평타 한 번의 피해(예고 장판·즉발 공용). 적중 감속은 적 데이터(EnemyMinionDataSO.onHitSlow)에서 싣는다 —
    /// CharacterHealth 가 공격자의 패턴 종류를 보지 않게 한다(X16-5a). 검사(DamagePipelineCheck)가 직접 부른다.</summary>
    internal DamageInfo BasicAttackInfo()
    {
        var info = new DamageInfo(_stats.ATK, DamageRules.FromAttackType(_stats.ATTACK_TYPE), gameObject, 1f);
        if (minionData != null)
        {
            info.slowReduction = minionData.onHitSlow;
            info.slowDuration = minionData.onHitSlowSeconds;
        }
        return info;
    }

    // 공격 취소 (경직 시 호출)
    public virtual void CancelAttack()
    {
        _target = null;
        
        if (ActiveAttackCoroutine != null)
        {
            StopCoroutine(ActiveAttackCoroutine);
            ActiveAttackCoroutine = null;
        }

        // 예고 표시처럼 공격 루틴이 만든 월드 오브젝트를 브레인이 직접 치우게 한다.
        // StopCoroutine 으로 끊긴 루틴은 자체 정리 코드가 실행되지 않는다.
        if (_runtimeBrain != null) _runtimeBrain.OnAttackCancelled(this);

        // 돌진처럼 공격 루틴이 꺼 둔 에이전트는 끊긴 루틴이 되살리지 못하므로 여기서 켠다.
        // 넉백 중에는 ReenableAgentAfterKnockback 이, 사망 뒤에는 아무도 켜지 않는다.
        // 공격 중이 아니면 에이전트를 끈 쪽이 따로 있다. ApplyKnockback 도 이 메서드를 부르므로, 여기서 켜면
        // 넉백 직전에 몸을 NavMesh 위 Transform 자리로 되돌려 이번 타격의 위치(접촉 넉백 보너스)가 사라진다.
        if (IsAttacking && _agent != null && !_agent.enabled && Time.time >= _knockbackExpiry && (_stats == null || !_stats.IsDead))
        {
            RestoreAgent();
            if (_rb != null) _rb.linearVelocity = Vector2.zero; // 끊긴 돌진 속도로 미끄러지지 않게
        }

        IsAttacking = false;

        if (_activeHitbox != null)
        {
            Destroy(_activeHitbox.gameObject);
            _activeHitbox = null;
        }

        if (_animator != null && _animator.runtimeAnimatorController != null)
        {
            _animator.Play("Idle"); // 애니메이션 강제 초기화
            _animator.speed = 1f; // 공격 취소 시 배속 강제 원복
            ResetAnimationState(); // _lastState도 함께 초기화하여 이후 상태 변화 시 재생 누락 방지
        }

        if (_runtimeBrain != null)
        {
            if (!HasFiredHitEvent)
            {
                // 타격 수행 전이므로 쿨타임을 채워두어 경직 해제 시 즉시 재시도하게 함
                AtkTimer = _stats != null ? _stats.AttackInterval : 0f;
            }
            else
            {
                // 이미 타격을 수행했으므로 정상 쿨타임 리셋
                _runtimeBrain.ResetAttackTimer(this);
            }
        }
    }

    // 넉백 경직과 넉백 만료(에이전트 재활성·방향 표시 정지)는 같은 시간이어야 한다 — 경직이 먼저 풀리면 밀리는 중에 AI 가 움직인다.
    // CharacterHealth 의 피격 경직 0.2초·플레이어 피격 경직 0.245초는 다른 목적이라 따로 둔다(X16-7d).
    private const float KnockbackRecover = 0.25f;

    // 넉백 적용
    public virtual void ApplyKnockback(Vector2 force)
    {
        if (_stats != null && _stats.Status != null && _stats.Status.HasSuperArmor) return; // 슈퍼아머 시 넉백 무시

        // 공격 취소 및 넉백 피격 경직(기존 평타 경직과 통일된 0.25초 경직 부여)
        CancelAttack();
        if (_stats != null && _stats.Status != null)
        {
            _stats.Status.ApplyStatus(StatusType.Hitstun, KnockbackRecover);
        }

        if (_rb != null)
        {
            // 넉백 중에는 DirectionIndicator가 밀려나는 방향을 진행 방향으로 오인하지 않도록 방지. 연타로 이어져도 높은 만료 시각으로 덮여쓰이도록 Max 사용.
            // 재활성 코루틴이 시작 즉시 이 값을 읽으므로 코루틴보다 먼저 갱신한다.
            _knockbackExpiry = Mathf.Max(_knockbackExpiry, Time.time + KnockbackRecover);

            // NavMeshAgent가 켜져 있으면 넉백을 방해하므로 임시 비활성화 처리. 이미 꺼져 있으면 앞선 넉백의 코루틴이 늘어난 만료 시각까지 기다린다.
            if (_agent != null && _agent.enabled)
            {
                _agent.enabled = false;
                StartCoroutine(ReenableAgentAfterKnockback());
            }

            _rb.linearVelocity = Vector2.zero; // 기존 속도 및 돌진 속도 리셋
            _rb.AddForce(force, ForceMode2D.Impulse);
        }
    }

    private System.Collections.IEnumerator ReenableAgentAfterKnockback()
    {
        while (Time.time < _knockbackExpiry) yield return null;
        if (_agent != null && !_agent.enabled) RestoreAgent();
    }

    /// <summary>꺼 둔 에이전트를 이 에이전트가 밟을 수 있는 가장 가까운 NavMesh 위(2유닛 안)로 옮겨 다시 켠다.</summary>
    private void RestoreAgent()
    {
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 2.0f, _agent.areaMask))
        {
            transform.position = navHit.position;
        }
        _agent.enabled = true;
        // 2유닛 밖으로 밀려났으면 에이전트가 NavMesh 에 올라가지 못한다. 그때 정지 명령은 경고만 낸다.
        if (_agent.isOnNavMesh) _agent.isStopped = false;
    }
}
