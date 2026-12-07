using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 플레이어를 포착하면 머리 위 예고 게이지를 채우며 실시간으로 조준한 뒤 고속 돌진하는 몬스터 AI 패턴입니다.
/// 벽이나 플레이어에 충돌하면 자신은 1.5초간 기절(Stun)하고, 플레이어 충돌 시 피해를 입힙니다.
/// 꺼져 있던 조준선과 바닥 돌진 레인은 게이지가 대신해 퇴역했다(A12, Legacy/Runtime/SOData/AIPatterns/ChargerAimLane.cs.txt).
/// </summary>
[CreateAssetMenu(fileName = "ChargerAIPattern", menuName = "Necromancer/AI/ChargerPattern")]
public class ChargerAIPatternSO : BaseAIPatternSO
{
    [Header("돌진 설정")]
    [Tooltip("조준 기준점의 높이(월드 단위). 돌진 방향은 이 지점에서 대상으로 잰다.")]
    [SerializeField] private float launchOffset = 0.5f;
    [SerializeField] private float windupTime = 1.0f; // 돌진 준비 시간 (락온 유지 시간)
    [SerializeField] private float telegraphFlashLeadTime = 0.35f;
    [Tooltip("돌진 안전 타임아웃. 최대 돌진 거리(= 돌진속도 x 이 시간)를 정한다.")]
    [SerializeField] private float maxChargeDuration = 3.0f;
    [Header("머리 위 예고 게이지 (보스와 동일)")]
    [Tooltip("보스와 같은 머리 위 인디케이터(Enemy 프리팹 Canvas/CounterPanel)를 돌진 준비 시간 동안 채운다. 가득 차는 순간 = 돌진 개시.")]
    [SerializeField] private bool showHeadIndicator = true;
    [Tooltip("게이지 색. 보스 규칙상 무채색 = '카운터 불가'. 보스의 도약(counterNoneColor)과 같은 값.")]
    [SerializeField] private Color headIndicatorColor = new Color(0.75f, 0.75f, 0.78f);

    // 피격/스턴으로 공격이 끊길 때. StopCoroutine 은 루틴 뒷정리를 실행하지 않는다.
    public override void OnAttackCancelled(BaseEntity entity)
    {
        base.OnAttackCancelled(entity);
        BossAttackIndicator.Stop(entity);
    }

 // [예고 문법] 돌진 개시 몇 초 전에 예고 플래시를 터뜨릴지 (전 몬스터 공통 반응 시간)

    [SerializeField] private float chargeSpeedMultiplier = 3.0f; // 기본 이속 대비 돌진 배수
    [SerializeField, Range(0.1f, 1.5f)] private float wallStopRadiusRatio = 0.55f; // 돌진 중 벽/장애물 감지용 CircleCast 반지름. 값을 낮추면 벽에 더 가까이 붙은 뒤에 멈춤
    [SerializeField, Range(0f, 0.3f)] private float wallCheckDistanceBuffer = 0.15f; // 벽 감지 거리에 매 프레임 고정으로 더해지는 여유값. 낮추면 벽에 더 붙어서 멈춤
    [SerializeField, Range(0.05f, 0.5f)] private float stuckPushCheckRadius = 0.12f; // 이 반경 안에 NavMesh가 없으면 "끼인 것"으로 보고 반동으로 밀어서 뺀다. 평범한 벽 정지는 그냥 멈춘다.

    /// <summary>
    /// [피드백 반영] 돌진이 벽/장애물에 막혀 멈출 때 호출한다. 예전엔 매번 반동(역방향 속도 +
    /// 좌표 오프셋)을 줘서 밀림 효과가 과했다. 이제는 NavMesh에서 움직일 수 없는 곳(끼임)일
    /// 때만 밀어서 빼주고, 정상적으로 걸을 수 있는 자리에서 멈춘 거라면 그냥 제자리에 세운다.
    /// </summary>
    private void ResolveChargeStop(BaseEntity entity, Vector2 chargeDir, Rigidbody2D rb)
    {
        bool stuckOffMesh = !NavMesh.SamplePosition(entity.transform.position, out _, stuckPushCheckRadius, entity.WalkableAreas);
        if (stuckOffMesh)
        {
            if (rb != null)
            {
                rb.linearVelocity = -chargeDir * 3f;
            }
            entity.transform.position = (Vector2)entity.transform.position - chargeDir * 0.15f;
        }
        else if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
        }
    }

    protected override void UpdateTargeting(BaseEntity entity)
    {
        // T25 타깃 규칙: 유효한 타깃은 유지한다(무효 타깃은 AIPatternSO.Execute 가 이 호출 전에 비운다). 없으면 플레이어
        // (사거리 무한 전제, 매 프레임 태그 검색 대신 GameManager 가 쥔 플레이어), 플레이어도 없으면 가장 가까운 상대.
        if (entity.Target != null) return;
        entity.Target = PlayerTarget();
        if (entity.Target == null) base.UpdateTargeting(entity);
    }

    protected override System.Collections.IEnumerator AttackRoutine(BaseEntity entity)
    {
        entity.IsAttacking = true;
        entity.HasFiredHitEvent = false;
        entity.HasFiredAttackEndEvent = false;

        // Attack 애니메이션 재생 (기존엔 누락되어 있어 돌진 중 Attack 애니메이션이 재생되지 않았음)
        if (entity.Animator != null && entity.Animator.runtimeAnimatorController != null)
        {
            entity.Animator.speed = 1f;
            entity.Animator.Play("Attack", -1, 0f);
        }

        // [1] 선딜레이 대기 (플레이어를 실시간으로 조준 록온)
        float timeout = windupTime;
        Vector2 chargeDir = Vector2.right;
        var telegraphVfb = entity.GetComponentInChildren<CharacterVisualFeedback>();
        bool telegraphFlashFired = false;

        // 방향 인디케이터: 돌진 충전 중엔 멈춰 있어도(이동 velocity≈0) 실시간 재조준 방향을 가리키게 오버라이드.
        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();

        // [보스와 동일한 인디케이터] 돌진 준비 시간을 그대로 넘겨 게이지가 가득 차는 순간 = 돌진 개시.
        if (showHeadIndicator)
        {
            Vector2 initialDir = entity.Target != null
                ? (Vector2)entity.Target.position - (Vector2)entity.transform.position
                : Vector2.zero;
            BossAttackIndicator.Begin(entity, windupTime, initialDir, headIndicatorColor);
        }

        while (timeout > 0f)
        {
            if (entity.Target == null) break;
            timeout -= Time.deltaTime;

            // [예고 플래시] 돌진 개시 leadTime초 전, 하데스식 흰색 번쩍으로 타이밍 신호 (일반 몬스터 = 1펄스)
            if (!telegraphFlashFired && timeout <= telegraphFlashLeadTime)
            {
                telegraphFlashFired = true;
                telegraphVfb?.PlayTelegraphFlash(1);
            }


            Vector2 spawnPos = (Vector2)entity.transform.position + (Vector2.up * launchOffset);
            chargeDir = ((Vector2)entity.Target.position - spawnPos).normalized;

            // 차지 준비 중 실시간 플립: 본래의 LookAtTarget 공통 메서드를 사용하여 SpriteRenderer.flipX를 실시간 제어
            entity.LookAtTarget(entity.Target);
            if (showHeadIndicator) BossAttackIndicator.Aim(entity, chargeDir); // 보스 해태 조준 돌진과 같은 방식: 매 프레임 재조준
            dirIndicator?.SetAimOverride(chargeDir); // 인디케이터도 실시간 조준 방향으로 (돌진 개시 후엔 자동 만료 → 이동 방향 복귀)

            yield return null;
        }

        if (showHeadIndicator) BossAttackIndicator.Stop(entity);

        // [2] 돌진 돌입
        PolishFeedback.PlaySound(FeedbackCue.ChargeStart, entity.transform.position);
        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.enabled = false;
        }

        // 물리 충돌은 계속 필요하다 (제거: 벽 뚫기를 물리적으로 막기 위해 isTrigger=false 고수, Collider2D 자체는 안 건드림)
        var rb = entity.GetComponent<Rigidbody2D>();
        float chargeSpeed = entity.Stats.MOVESPEED * chargeSpeedMultiplier;

        // [잔상] 돌진 구간에서만 잔상 방출 윈도우를 엽니다 (평타 넉백 등에는 잔상이 안 나오도록 명시적 제어).
        // 코루틴이 스턴/사망으로 끊겨도 윈도우가 자동 만료되므로 잔상이 켜진 채 남지 않습니다.
        entity.TryGetComponent(out DashAfterimage afterimage);
        if (afterimage != null) afterimage.BeginDash(maxChargeDuration + 0.5f);

        float chargeElapsed = 0f;

        // 물리 scale.x를 뒤흔들지 않고, 스프라이트 flipX만 돌진 물리 진행 방향에 정확히 동기화
        var entitySR = entity.GetComponentInChildren<SpriteRenderer>();
        if (entitySR != null)
        {
            if (chargeDir.x > 0.01f) entitySR.flipX = true;
            else if (chargeDir.x < -0.01f) entitySR.flipX = false;
        }

        LayerMask wallMask = Layers.WallObjectMask; // 장애물(기둥 등)은 "Object" 레이어 — 엘리트 차저와 동일하게 벽+장애물 모두 감지
        LayerMask playerMask = Layers.PlayerMask;
        LayerMask hitMask = wallMask | playerMask;

        bool hasHitObstacle = false;
        // [버그 수정] 맵 경계 등 CircleCast가 못 잡는 콜라이더에 막혀도 실제 이동량으로 직접 판정한다(엘리트 차저와 같은 ChargeStallDetector).
        var stallDetector = new ChargeStallDetector(entity.transform.position);

        while (chargeElapsed < maxChargeDuration)
        {
            chargeElapsed += Time.deltaTime;

            // [정지 감지] 벽 CircleCast가 못 잡는 장애물(맵 경계 등)에 막혀도, 실제로
            // 전진하지 못하고 있으면 곧바로 벽에 부딪힌 것으로 처리한다.
            if (stallDetector.IsStalled(entity.transform.position, chargeSpeed, Time.deltaTime))
            {
                hasHitObstacle = true;
                ResolveChargeStop(entity, chargeDir, rb);
                break;
            }
            if (rb != null)
            {
                rb.linearVelocity = chargeDir * chargeSpeed;
            }

            // 돌진 시작 0.15초 이후부터 벽/플레이어 충돌 감지 ( Stun 판정 목적 )
            if (chargeElapsed > 0.15f)
            {
                float checkDistance = chargeSpeed * Time.deltaTime + wallCheckDistanceBuffer;
                RaycastHit2D hit = Physics2D.CircleCast(entity.transform.position, wallStopRadiusRatio, chargeDir, checkDistance, hitMask);
                if (hit.collider != null)
                {
                    hasHitObstacle = true;
                    
                    // 플레이어에 닿은 경우 데미지
                    if (((1 << hit.collider.gameObject.layer) & playerMask) != 0)
                    {
                        var playerHealth = hit.collider.GetComponentInChildren<CharacterHealth>();
                        if (playerHealth == null) playerHealth = hit.collider.GetComponentInParent<CharacterHealth>();
                        if (playerHealth != null)
                        {
                            DamageInfo chargeDmg = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, bypassGuard: true);
                            playerHealth.TakeDamage(chargeDmg);
                        }
                    }
                    else
                    {
                        // 돌진에 부딪힌 폭탄 항아리는 터진다.
                        TrapBombBarrel.TryHit(hit.collider, new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject));
                        // 벽/정적 장애물에 충돌한 경우: NavMesh에서 못 움직이는 곳(끼임)일 때만 밀어서 뺀다.
                        ResolveChargeStop(entity, chargeDir, rb);
                    }
                    break;
                }
            }

            yield return null;
        }

        // 돌진 정지
        if (afterimage != null) afterimage.EndDash(); // [잔상] 돌진 종료와 함께 잔상 방출 윈도우 닫기

        if (rb != null) rb.linearVelocity = Vector2.zero;
        
        if (wasAgentEnabled && agent != null)
        {
            // NavMesh 영역 바깥 탈출 Stuck 방지를 위해 재배치 보증
            Vector3 finalPos = entity.transform.position;
            if (NavMesh.SamplePosition(finalPos, out NavMeshHit navHit, 2.0f, entity.WalkableAreas))
            {
                entity.transform.position = navHit.position;
            }
            agent.enabled = true;
            agent.isStopped = false;
        }

        entity.IsAttacking = false;

        // [버그 수정] 충돌했다면 1.5초간 기절 처리. ApplyFixedStun 사용: 이건 남이 거는 CC가 아니라
        // 자기 돌진으로 자초한 그로기라, 슈퍼아머나 스턴 종료 후 3초 내성에 씹혀서 안 걸리면 안 된다
        // (일반 ApplyStatus 는 그 둘을 다 통과시켜서 스턴이 조용히 무시될 수 있었다).
        if (hasHitObstacle && entity.Stats != null && entity.Stats.Status != null)
        {
            PolishFeedback.PlaySound(FeedbackCue.ChargeWall, entity.transform.position);
            entity.Stats.Status.ApplyFixedStun(1.5f);
        }
    }
}
