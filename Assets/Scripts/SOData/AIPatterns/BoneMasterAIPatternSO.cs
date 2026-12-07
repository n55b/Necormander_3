using System.Collections;
using UnityEngine;

/// <summary>
/// 본 마스터 페이즈 1 AI. 0830 수정안 기준 — 기본 공격과 특수 패턴이 하나로 통합돼서
/// <b>보스 패턴은 아래 셋뿐이다.</b> 어느 것을 쓸지는 <see cref="OnAttack"/> 이 거리로 고른다.
///
///   근거리(closeRange 이내)  → 휩쓸기 / 찌르기
///   중거리(midRange 이내)    → 찌르기 / 도약
///   원거리(engageRange 이내) → 도약 &amp; 내려찍기 (착지 지점 타원, 카운터 없음)
///
/// 같은 패턴을 두 번 연속으로는 쓰지 않는다(원거리 도약만 예외). BoneMasterBrainBase.PickMove 참조.
///
/// 삭제된 것: 박치기 돌격(버그 다발), 견갑 찌르기 3연타(페이즈2의 2연타로 이동),
/// 카운터 전용 패턴(위 세 패턴의 전조에 흡수).
///
/// 카운터는 이제 별도 패턴이 아니라 <b>전조의 성질</b>이다 — 찌르기·휩쓸기의 예고 동안
/// 인디케이터가 노랑(진짜: 때리면 패턴 취소)이나 빨강(페이크: 때리면 즉시 시전)으로 찬다.
/// 확률은 <see cref="fakeCounterChance"/>, 매 전조마다 독립 추첨.
///
/// [핵심 버그 수정 1] NavMeshAgent가 붙어있는 상태에서 entity.transform.position을 직접 대입하면
/// 에이전트 내부 상태와 어긋나 나중에 "튕기는" 버그가 생긴다. WarpTo()로 통일했다.
///
/// [핵심 버그 수정 2] 패턴 도중 CurrentState가 외부에서 바뀌면 즉시 중단하는 방어 코드가
/// 모든 패턴 루프에 들어가 있다 — 없으면 경직이 씹히거나 죽은 보스가 계속 때린다.
/// </summary>
[CreateAssetMenu(fileName = "BoneMasterAIPattern", menuName = "Necromancer/AI/BoneMasterPattern")]
public class BoneMasterAIPatternSO : BoneMasterBrainBase
{
    // 공통 칸(거리 구간·사거리·카운터 전조·애니메이션 스테이트)과 패턴 선택·도약은 BoneMasterBrainBase. 여기는 1페이즈만의 것.
    [Header("★ 추격 제한 (1페이즈)")]
    [Tooltip("engageRange 밖에서 이 시간(초) 넘게 쫓아다니면 거리와 무관하게 패턴을 강행한다. " +
             "그 거리에선 도약이 뽑히므로, 도망만 다니는 플레이어에게 보스가 뛰어든다.")]
    public float chaseTimeLimit = 2f;

    [Header("스폰 연출")]
    public float startupDelay = 2f;

    private float _chaseStartTime = -100f;
    private float _activationTime = -100f;


    public override void Init(BaseEntity entity)
    {
        base.Init(entity);
        _chaseStartTime = Time.time;

        // 스폰 직후 startupDelay(기본 2초) 동안은 아무 패턴도 뽑지 않고 가만히 대기한다.
        // 예전엔 스폰과 동시에 바로 돌진이 뽑힐 수 있어서, 플레이어가 상황을 인지하기도 전에
        // 돌진 -> 경직까지 순식간에 지나가버리는 문제가 있었다.
        _activationTime = Time.time + startupDelay;
        _controller.SetStateText("...", Color.gray);
    }

    protected override void UpdateStateTransitions(BaseEntity entity)
    {
        if (entity.Target == null || _controller.IsGroggy)
        {
            entity.CurrentState = AIState.Idle;
            return;
        }

        float now = Time.time;
        if (now < _activationTime)
        {
            entity.CurrentState = AIState.Idle;
            _chaseStartTime = now;
            return;
        }

        float distance = Vector2.Distance(entity.transform.position, entity.Target.position);
        bool recoveryLocked = now < _specialLockUntil;
        bool inRange = distance <= engageRange;
        bool chaseTimeRemaining = now - _chaseStartTime < Mathf.Max(0f, chaseTimeLimit);

        entity.CurrentState = EnemyAIDecisions.BoneMasterPhaseOne(recoveryLocked, inRange, chaseTimeRemaining);
        if (recoveryLocked) _chaseStartTime = now;
        if (entity.CurrentState == AIState.Follow) _controller.SetStateText("추격 중...");
    }

    /// <summary>
    /// 다음 패턴까지의 간격을 건다. 추격 제한시간도 여기서 같이 리셋한다 —
    /// "패턴이 끝난 시점"이 곧 "추격이 시작된 시점"이다.
    /// </summary>
    protected override void ArmNextAttack()
    {
        base.ArmNextAttack();
        _chaseStartTime = Time.time;
    }

    /// <summary>
    /// 휩쓸기 — 플레이어 쪽을 조준하고(=전조 · 카운터 타이밍), 살짝 전진하며 반원으로 쓸어버린다.
    ///
    /// 판정 중심은 <b>전진이 끝난 위치</b>다. 그래서 바닥 부채꼴도 처음부터 그 자리에 그린다 —
    /// 제자리에 그렸다가 전진하면 예고가 거짓말이 된다.
    /// </summary>
    protected override IEnumerator BasicAttack_Sweep(BaseEntity entity)
    {
        StopNavAgent(entity);
        _controller.HardStopMovement();

        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        Vector2 origin = entity.transform.position;
        Vector2 dir = SafeDirTo(entity, origin, entity.Target);
        float radius = sweepRadius;
        float windup = basicAttackWindup;

        Vector2 stepEnd = origin + dir * SlideDistance(origin, dir, sweepStepDistance);

        var kind = RollTelegraph(counterable: true, out Color col);
        _controller.SetStateText("휩쓸기", col);

        var tele = new BossCounterTelegraph.Result();
        _controller.PrepareAttack(animState_Sweep, tele, FeedbackCue.BossSweep);
        if (tele.Hijacked) { FinishBasicAttack(entity); yield break; }
        dir = SafeDirTo(entity, origin, entity.Target);
        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        stepEnd = origin + dir * SlideDistance(origin, dir, sweepStepDistance);
        GameObject telegraph = BoneMasterTelegraphUtil.SpawnCone(entity, stepEnd, dir, radius, sweepHalfAngle, col);

        // 마지막 aimLockLeadTime 동안은 방향 고정. 게이지와 실제 판정은 같은 dir/stepEnd를 사용한다.
        bool aimLocked = false;
        yield return BossCounterTelegraph.Run(entity, _controller.CounterGauge, windup, dir, kind, col,
                                              counterGaugeAmount, tele, fakeHealPerHit: fakeCounterHealPerHit,
                                              onTick: () =>
                                              {
                                                  Warp(entity, origin);
                                                  if (CanTrackAim(tele.Elapsed, windup))
                                                  {
                                                      dir = AimToward(entity, dir, origin, sweepTurnSpeed);
                                                      if (entity.Target != null) entity.LookAtTarget(entity.Target);
                                                  }
                                                  else if (!aimLocked) { aimLocked = true; PlayAimLock(entity); }
                                                  stepEnd = origin + dir * SlideDistance(origin, dir, sweepStepDistance);
                                                  BoneMasterTelegraphUtil.UpdateCone(
                                                      telegraph, stepEnd, dir,
                                                      windup > 0.0001f ? tele.Elapsed / windup : 1f, windup);
                                                  BossAttackIndicator.Aim(entity, dir);
                                              });
        if (telegraph != null) Object.Destroy(telegraph);

        if (tele.Hijacked) { FinishBasicAttack(entity); yield break; }
        if (tele.Countered) { CancelByCounter(entity); yield break; }

        float tail = _controller.ReleaseAttack();
        float hitAt = Time.time;
        var info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, category: DamageCategory.EnemyBoss);
        BossCombat.DealCone(stepEnd, dir, radius, sweepHalfAngle, entity.opponentLayer, info);

        // 전진 — 빨강도 원래 예고 시간을 모두 기다린 뒤 시작한다.
        // [주의] 전진 거리가 0 이면 루프를 아예 건너뛴다. 그냥 돌면 제자리에서 sweepStepDuration 만큼
        // 시간만 흘러서, 인디케이터가 가득 찬 뒤 그만큼 늦게 판정이 나간다(= 게이지가 거짓말을 한다).
        if ((stepEnd - origin).sqrMagnitude > 0.0001f)
        {
            float st = 0f;
            float stepDur = Mathf.Max(0.01f, sweepStepDuration);
            while (st < stepDur)
            {
                st += Time.deltaTime;
                Warp(entity, Vector2.Lerp(origin, stepEnd, SkillCombatUtil.EvaluateMotionProgress(sweepStepCurve, st / stepDur)));
                yield return null;
            }
            Warp(entity, stepEnd);
        }

        yield return new WaitForSeconds(Mathf.Max(basicAttackRecovery, tail - (Time.time - hitAt)));
        FinishBasicAttack(entity);
    }

    /// <summary>
    /// 찌르기 — 플레이어 쪽을 조준하고(=전조 · 카운터 타이밍), 창을 내밀며 미끄러져 돌진한다.
    ///
    /// 돌진 거리는 항상 <see cref="thrustDashDistance"/> 고정이다(벽이 가까우면 그 직전까지).
    /// 판정 레인은 <b>미끄러지기 전 origin</b> 기준 전체 길이 — 바닥 전조가 보여준 범위와 정확히 같다.
    /// </summary>
    protected override IEnumerator BasicAttack_Thrust(BaseEntity entity)
    {
        StopNavAgent(entity);
        _controller.HardStopMovement();

        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        Vector2 origin = entity.transform.position;
        Vector2 dir = SafeDirTo(entity, origin, entity.Target);
        float length = basicThrustLength;
        float width = basicThrustWidth;
        float windup = basicAttackWindup;

        var kind = RollTelegraph(counterable: true, out Color col);
        _controller.SetStateText("찌르기", col);

        var tele = new BossCounterTelegraph.Result();
        _controller.PrepareAttack(animState_Thrust, tele, FeedbackCue.BossThrust);
        if (tele.Hijacked) { FinishBasicAttack(entity); yield break; }
        dir = SafeDirTo(entity, origin, entity.Target);
        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        GameObject telegraph = BoneMasterTelegraphUtil.SpawnLane(
            entity, origin, dir, length, width, col, laneTelegraphPrefab, windup);
        yield return BossCounterTelegraph.Run(entity, _controller.CounterGauge, windup, dir, kind, col,
                                              counterGaugeAmount, tele, fakeHealPerHit: fakeCounterHealPerHit,
                                              onTick: () => Warp(entity, origin));
        if (telegraph != null) Object.Destroy(telegraph);

        if (tele.Hijacked) { FinishBasicAttack(entity); yield break; }
        if (tele.Countered) { CancelByCounter(entity); yield break; }

        // 타격 그림/판정/예고 종료는 같은 프레임. 이동 시간만큼 피해가 늦어지지 않는다.
        float tail = _controller.ReleaseAttack();
        float hitAt = Time.time;
        var info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, category: DamageCategory.EnemyBoss);
        BossCombat.DealLane(origin, dir, length, width, entity.opponentLayer, info);
        float slide = SlideDistance(origin, dir, thrustDashDistance);
        Vector2 slideEnd = origin + dir * slide;
        float dt = 0f;
        float dur = Mathf.Max(0.01f, thrustDashDuration);
        while (dt < dur)
        {
            dt += Time.deltaTime;
            Warp(entity, Vector2.Lerp(origin, slideEnd, SkillCombatUtil.EvaluateMotionProgress(thrustMovementCurve, dt / dur)));
            yield return null;
        }
        Warp(entity, slideEnd);

        yield return new WaitForSeconds(Mathf.Max(basicAttackRecovery, tail - (Time.time - hitAt)));
        FinishBasicAttack(entity);
    }
}
