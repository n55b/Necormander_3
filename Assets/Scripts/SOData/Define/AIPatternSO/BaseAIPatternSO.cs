using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 일반적인 미니언의 표준 AI 패턴입니다.
/// 가까운 적을 추적하고 사거리 안에서 공격을 수행합니다.
/// </summary>
[CreateAssetMenu(fileName = "BaseAIPattern", menuName = "Necromancer/AI/BasePattern")]
public class BaseAIPatternSO : AIPatternSO
{
    private const float PlayerEscortDistance = 2f;

    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0f), Tooltip("사거리에서 이 거리만큼 더 접근한 뒤 공격합니다. 0이면 사거리 경계에서 공격합니다.")]
    private float attackRangeInset = 0.2f;
    [SerializeField, Min(0f), Tooltip("공격 사거리가 이 값 이상인 일반 적은 공격 대기 중 후퇴합니다. 돌진형은 제외됩니다.")]
    private float rangedFleeThreshold = 3f;
    [SerializeField, Min(0f), Tooltip("공격 대기 중 플레이어가 이 거리 안에 있으면 후퇴합니다.")]
    private float fleeTriggerDistance = 7f;
    [SerializeField, Min(0f), Tooltip("새 후퇴 목적지를 이 거리만큼 떨어진 곳에서 찾습니다.")]
    private float fleeStepDistance = 3.5f;
    [SerializeField, Min(0.01f), Tooltip("현재 목적지까지 남은 거리가 이 값보다 작으면 다음 후퇴 방향을 고릅니다.")]
    private float fleeArrivalDistance = 0.5f;
    [SerializeField, Range(0f, 180f), Tooltip("플레이어 반대 방향에서 좌우로 무작위 선택할 각도입니다. 0이면 바로 뒤로 물러납니다.")]
    private float fleeSpreadAngle = 90f;
    [SerializeField, Min(0.01f), Tooltip("공격 애니메이션이나 OnHitEvent가 없을 때 사용할 준비 시간입니다. 이벤트가 있으면 해당 시각을 따릅니다.")]
    private float fallbackAttackWindup = 1f;
    [SerializeField, Range(0.01f, 1f), Tooltip("공격 간격의 이 비율 안에 모션이 끝나도록 빠르게 재생합니다. 0.9는 90%입니다.")]
    private float attackAnimationIntervalRatio = 0.9f;
    [InspectorName("추격 경로 갱신 간격")]
    [SerializeField, Min(0.02f), Tooltip("추격 경로를 다시 요청하는 간격(초). 줄이면 빠르게 반응하지만 몬스터가 많을 때 경로 계산이 늘어납니다.")]
    private float chasePathRefreshInterval = 0.12f;
    [System.NonSerialized] private float _nextChasePathRefresh;
    [System.NonSerialized] private Transform _chasePathTarget;
    [System.NonSerialized] private Vector3 _chaseDestination;

    [Header("패턴 범용 설정")]
    [Tooltip("공격 루틴 시작 시 BaseEntity의 telegraphPrefab(장판)을 자동 생성할지 여부 (궁수, 마법사 등은 false로 설정)")]
    public bool spawnTelegraph = true;


    protected override void UpdateTargeting(BaseEntity entity)
    {
        entity.Target = entity.TargetFinder.FindNearest(entity.detectRange);
    }

    protected override void UpdateStateTransitions(BaseEntity entity)
    {
        Transform target = entity.Target;
        bool hasTarget = target != null;
        bool escorting = hasTarget && entity.team == Team.Ally && target.CompareTag("Player");
        float distance = hasTarget ? Vector2.Distance(entity.transform.position, target.position) : 0f;
        var stats = entity.Stats;
        AIState nextState = EnemyAIDecisions.StandardState(entity.CurrentState, entity.IsAttacking, hasTarget, escorting,
            distance, PlayerEscortDistance, (stats != null ? stats.ATKRANGE : 0f) - attackRangeInset,
            stats != null && entity.AtkTimer >= stats.AttackInterval);
        if (nextState != entity.CurrentState)
            entity.CurrentState = nextState;
    }

    protected override void OnIdle(BaseEntity entity)
    {
        StopNavAgent(entity);
    }

    protected override void OnFollow(BaseEntity entity)
    {
        var agent = entity.NavAgent;
        Transform target = entity.Target;
        if (agent == null || target == null) return;

        var stats = entity.Stats;
        bool rangedCooldown = entity.Brain is not ChargerAIPatternSO && stats.ATKRANGE >= rangedFleeThreshold
            && entity.AtkTimer < stats.AttackInterval;
        bool withinRetreatRange = rangedCooldown
            && Vector2.Distance(entity.transform.position, target.position) <= fleeTriggerDistance;
        // 사격 직후 남은 경로는 추격 경로다(_chasePathTarget). 그 남은 거리를 후퇴 진행으로 읽지 않고 곧바로 후퇴를 시작한다.
        bool retreatPathFinished = withinRetreatRange
            && (_chasePathTarget != null || (!agent.pathPending && agent.remainingDistance < fleeArrivalDistance));

        EnemyFollowAction action = EnemyAIDecisions.Follow(rangedCooldown, withinRetreatRange, retreatPathFinished);
        if (action == EnemyFollowAction.Wait)
        {
            StopNavAgent(entity);
            return;
        }

        agent.isStopped = false;
        agent.speed = stats.MOVESPEED;
        if (action == EnemyFollowAction.BeginRetreat)
        {
            _chasePathTarget = null;
            agent.SetDestination(CalculateFleeDestination(entity, fleeStepDistance));
        }
        else if (action == EnemyFollowAction.Chase)
        {
            ThrottledSetDestination(entity, target);
        }
    }

    /// <summary>
    /// 추격 경로 요청을 chasePathRefreshInterval 에 한 번으로 줄인다. 매 프레임 SetDestination 은 몹이 많을 때 경로 계산이 쌓인다.
    /// 대상이 바뀌면 곧바로 다시 잡고, 목적지가 거의 그대로이며 경로가 살아 있으면 요청을 건너뛴다.
    /// 요청한 대상·목적지는 _chasePathTarget·_chaseDestination 에 남는다(후퇴 판정과 검사가 읽는다).
    /// 엘리트 추격·추격 버스트도 이것을 쓴다. entity.NavAgent 는 에이전트가 NavMesh 위에 있을 때만 값이 있어 NavMesh 밖 경고가 나지 않는다.
    /// </summary>
    protected void ThrottledSetDestination(BaseEntity entity, Transform target)
    {
        var agent = entity.NavAgent;
        if (agent == null || target == null) return;
        bool newTarget = _chasePathTarget != target;
        if (!newTarget && Time.time < _nextChasePathRefresh) return;
        var destination = target.position;
        _nextChasePathRefresh = Time.time + Mathf.Max(.02f, chasePathRefreshInterval);
        if (!newTarget && (_chaseDestination - destination).sqrMagnitude < .0039f &&
            (agent.pathPending || (agent.hasPath && !agent.isPathStale && agent.pathStatus == NavMeshPathStatus.PathComplete)))
            return;
        if (agent.SetDestination(destination))
        {
            _chasePathTarget = target;
            _chaseDestination = destination;
        }
    }

    protected override void OnAttack(BaseEntity entity)
    {
        StopNavAgent(entity);

        // 단, 이미 공격을 실행 중(애니메이션 재생 중)이라면 중복 실행하지 않습니다.
        if (entity.IsAttacking) return;

        if (entity.AtkTimer >= entity.Stats.AttackInterval)
        {
            entity.AtkTimer = 0f;
            entity.IsAttacking = true; // 코루틴 대기 전 상태 잠금을 위해 선제적 true 처리!
            entity.ActiveAttackCoroutine = entity.StartCoroutine(AttackRoutine(entity));
        }
    }

    private RuntimeAnimatorController attackController;
    private float attackLength;
    private float? firstHitTime;
    private bool clipHasHit, clipHasEnd;

    private void ReadAttackClip(RuntimeAnimatorController controller)
    {
        // Override mappings can be edited in place without replacing the controller.
        if (controller == attackController && !(controller is AnimatorOverrideController)) return;
        attackController = controller;
        attackLength = 1f;
        firstHitTime = null;
        clipHasHit = clipHasEnd = false;
        bool foundFirst = false;
        foreach (var clip in controller.animationClips)
        {
            string name = clip.name;
            if (name.IndexOf("Attack", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (!foundFirst) attackLength = clip.length;
            bool receivesEvents = name.Contains("Attack");
            foreach (var evt in clip.events)
            {
                if (evt.functionName == "OnHitEvent")
                {
                    if (!foundFirst && !firstHitTime.HasValue) firstHitTime = evt.time;
                    clipHasHit |= receivesEvents;
                }
                if (receivesEvents && evt.functionName == "OnAttackEndEvent") clipHasEnd = true;
            }
            foundFirst = true;
        }
    }

    protected virtual System.Collections.IEnumerator AttackRoutine(BaseEntity entity)
    {
        entity.IsAttacking = true;
        entity.HasFiredHitEvent = false;
        entity.HasFiredAttackEndEvent = false;

        bool hasAnimator = entity.Animator != null && entity.Animator.runtimeAnimatorController != null;
        float windupTime = fallbackAttackWindup; // 초. 예고 히트박스 startDelay 와 실제 타격 대기가 함께 쓴다.

        if (hasAnimator) 
        {
            // 애니메이션 클립 길이를 동적으로 찾아서, 공격 속도보다 길다면 1.0배속보다 빠르게 틉니다.
            ReadAttackClip(entity.Animator.runtimeAnimatorController);
            float animLength = attackLength;

            // 공격 간격(AttackInterval)의 attackAnimationIntervalRatio 안에 모션이 끝나도록 배속을 올린다.
            // AtkTimer 는 공격 중 멈추므로 실제 주기는 모션 길이 + AttackInterval 이다(AIPatternSO.Execute 주석).
            float targetDuration = entity.Stats.AttackInterval * Mathf.Clamp(attackAnimationIntervalRatio, 0.01f, 1f);
            if (animLength > targetDuration && targetDuration > 0)
            {
                entity.Animator.speed = animLength / targetDuration;
            }
            else
            {
                entity.Animator.speed = 1f;
            }

            // 애니메이션 처음부터 강제 재시작 (루핑 방지 및 정확한 재생)
            entity.Animator.Play("Attack", -1, 0f);

            // 애니메이션 이벤트(OnHitEvent)의 정확한 발생 시간(windupTime)을 찾아 배속을 반영합니다.
            float eventTime = firstHitTime ?? fallbackAttackWindup;
            windupTime = eventTime / entity.Animator.speed;
        }

        // 텔레그래프 등 선딜레이 시작 시점의 처리를 가상 메서드로 분리
        OnWindupStart(entity, windupTime);

        // 애니메이션 이벤트를 우선 대기
        bool hasHitEvent = hasAnimator && clipHasHit;
        bool hasEndEvent = hasAnimator && clipHasEnd;

        // [1] Windup (선딜레이)
        if (hasHitEvent)
        {
            // 애니메이션 이벤트(OnHitEvent)를 기다린다. 이벤트가 끝내 안 오면 예고가 다 찬 뒤 0.5초에 타격한다.
            float timeout = windupTime + 0.5f;
            while (!entity.HasFiredHitEvent && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                OnWindupUpdate(entity);
                yield return null;
            }
        }
        else
        {
            // 이벤트가 없거나 애니메이터가 없으면 예고가 다 차는 시각(windupTime)에 타격한다.
            float timeout = windupTime;
            while (timeout > 0f)
            {
                timeout -= Time.deltaTime;
                OnWindupUpdate(entity);
                yield return null;
            }
        }

        // [2] Execution (타격)
        if (!entity.HasFiredHitEvent) entity.PlayAttackFeedback();
        // 적 데이터 공격음은 여기 한 곳에서 한 번 낸다(X22-6). 이벤트 유무·근접/원거리와 무관하다. 주인 = 적 데이터(제작실 재생 기록).
        var data = entity.MinionData;
        if (data != null && data.AttackSound != null)
            SoundClipGroup.PlayClip(data.AttackSound, entity.AttackSoundVolume, 1f, 128, data, "공격음");
        ExecuteBasicAttack(entity);
        entity.HasFiredHitEvent = true;

        // [3] Recovery (후딜레이)
        if (hasEndEvent)
        {
            // 애니메이션 이벤트(OnAttackEndEvent)가 올 때까지 대기 (최대 2초 타임아웃 방어코드)
            float timeout = 2.0f;
            while (!entity.HasFiredAttackEndEvent && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            // Fallback: 이벤트가 없거나 애니메이터가 없을 경우 임시 대기 (후딜레이 없음)
            yield return null;
        }

        if (hasAnimator)
        {
            entity.Animator.speed = 1f; // 공격 끝났으므로 원래 속도로 복구
        }

        entity.IsAttacking = false;
        entity.ActiveAttackCoroutine = null;
        // 공격 중 멈춰있던 애니메이션 상태 추적을 초기화하여, 공격 종료 직후
        // 다음 상태(Idle/Follow 등)가 정상적으로 재생되도록 강제합니다.
        entity.ResetAnimationState();
    }

    protected virtual void OnWindupStart(BaseEntity entity, float windupTime)
    {
        // 기본 근접 몹: 설정에 따라 둥근/네모난 장판 자동 생성
        if (spawnTelegraph)
        {
            entity.StartTelegraph(entity.Target, windupTime);
        }
    }

    protected virtual void OnWindupUpdate(BaseEntity entity)
    {
        // 선딜레이 동안 매 프레임 호출됩니다.
    }

    protected virtual void ExecuteBasicAttack(BaseEntity entity)
    {
        // 공용 검격음은 데이터 공격음이 없을 때만(있으면 AttackRoutine 이 이미 냈다).
        var data = entity.MinionData;
        if (entity.team == Team.Enemy && (data == null || data.AttackSound == null))
            PolishFeedback.PlaySound(FeedbackCue.EnemyMelee, entity.transform.position);
        // 기본값: 근접 공격 수행 (HitBox가 아닌 직접 데미지 부여 방식)
        ExecuteAttack(entity, entity.Target);
    }

    /// <summary>
    /// 대상 반대편의 설정된 각도 범위에서 후퇴 목적지(NavMesh 좌표)를 구합니다.
    /// </summary>
    protected Vector3 CalculateFleeDestination(BaseEntity entity, float fleeDistance)
    {
        if (entity.Target == null) return entity.transform.position;

        Vector3 dirToPlayer = (entity.Target.position - entity.transform.position).normalized;
        if (dirToPlayer == Vector3.zero) dirToPlayer = Vector3.right;

        float angleToPlayer = Mathf.Atan2(dirToPlayer.y, dirToPlayer.x) * Mathf.Rad2Deg;
        float randomOffset = Random.Range(-fleeSpreadAngle, fleeSpreadAngle);
        float finalAngle = (angleToPlayer + 180f + randomOffset) * Mathf.Deg2Rad;

        Vector3 randomDir = new Vector3(Mathf.Cos(finalAngle), Mathf.Sin(finalAngle), 0f);
        Vector3 fleeTarget = entity.transform.position + randomDir * fleeDistance;

        // 에이전트가 실제로 밟을 수 있는 영역만 본다(AllAreas 면 물·구덩이 위 지점을 골라 그 앞에서 멈춘다).
        if (NavMesh.SamplePosition(fleeTarget, out NavMeshHit hit, fleeDistance, entity.WalkableAreas))
        {
            return hit.position;
        }
        return fleeTarget;
    }
}
