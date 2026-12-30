using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 해태의 기본 공격: ①찍기 ②박치기 ③휩쓸기 ④뒷발차기와 연속기.
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // ==============================================================
    // 기본 공격 4종과 연속기
    // ==============================================================
    // ①②③의 순서는 BossActionScheduler 가 고른다(바로 앞 공격은 다시 고르지 않는다). ④ 뒷발차기는 앞 공격에 이어서만 나온다.

    private const int Stab = 0, Headbutt = 1, Sweep = 2, BackKick = 3; // 뒷발차기는 순번 밖

    /// <summary>기본 공격 하나. 빗나갔으면 플레이어 위치에 맞춰 하나를 더 이을 수 있다(최대 2번). 끝나면 쉰다.</summary>
    private IEnumerator BasicAttackRoutine(BaseEntity entity, float leapDistance = 0f)
    {
        entity.IsAttacking = true;
        int attack = Stab;
        if (leapDistance > 0f) _scheduler.NoteBasic(Stab);
        else attack = _scheduler.NextBasic();

        BeginHitWatch(entity, PlayerHealth());
        yield return BasicSwing(entity, attack, leapDistance);

        // 판정은 공격이 끝난 뒤 한두 프레임 늦게 날 수 있다. 틈을 두고 맞았는지와 플레이어 위치를 함께 본다.
        yield return new WaitForSeconds(comboLinkDelay);
        bool hitPlayer = EndHitWatch();
        int next = PickFollowUp(entity, attack, leapDistance > 0f, hitPlayer);
        // 이을 공격이 없으면 쉰다. 쉬는 동안 돌아보지 않으므로, 때리러 등 뒤로 들어온 플레이어를 찬다.
        // 방금 맞은 플레이어에게는 빠져나갈 시간을 조금 준다.
        for (float t = comboLinkDelay; next < 0 && t < basicAttackPostDelay; t += Time.deltaTime)
        {
            if (t >= (hitPlayer ? backKickGraceAfterHit : 0f) && WantsBackKick(entity, attack)) next = BackKick;
            else yield return null;
        }
        _justComboed = next >= 0;
        if (next >= 0)
        {
            if (next != BackKick)
            {
                entity.LookAtTarget(entity.Target);
                _scheduler.NoteBasic(next);
            }
            yield return BasicSwing(entity, next, 0f);
            yield return new WaitForSeconds(comboRest);
        }

        entity.IsAttacking = false;
        _basicAttackCoroutine = null;
    }

    private static CharacterHealth PlayerHealth()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        return player != null && player.Stat != null ? player.Stat.Health : null;
    }

    // 기본 공격이 플레이어에게 닿았는지 본다. 체력을 비교하면 보호막·피격 무효로 막은 것은 빗나감이 되고,
    // 피했어도 독이나 다른 적에게 깎이면 맞은 것이 된다. 그래서 해태가 준 피해가 도착했는지를 직접 듣는다.
    private CharacterHealth _watched;
    private GameObject _watchedAttacker;
    private bool _touched, _touchedBefore, _lastHitMine;

    private void BeginHitWatch(BaseEntity entity, CharacterHealth player)
    {
        EndHitWatch();
        if (player == null) return;
        _watched = player;
        _watchedAttacker = entity.gameObject;
        player.OnIncomingDamage += OnWatchedHit;
        player.TakeDamageEvent += OnWatchedResult;
    }

    /// <returns>지켜보는 동안 해태의 공격이 플레이어에게 닿았는가. 막은 것도 닿은 것이고, 회피(MISS)와 무적은 아니다.</returns>
    private bool EndHitWatch()
    {
        if (!ReferenceEquals(_watched, null))
        {
            _watched.OnIncomingDamage -= OnWatchedHit;
            _watched.TakeDamageEvent -= OnWatchedResult;
        }
        bool touched = _touched;
        _watched = null;
        _watchedAttacker = null;
        _touched = _touchedBefore = _lastHitMine = false;
        return touched;
    }

    // 회피 판정보다 먼저 불린다. 회피였으면 바로 뒤의 OnWatchedResult 가 되돌린다.
    private void OnWatchedHit(DamageInfo info)
    {
        _lastHitMine = info.attacker != null && info.attacker == _watchedAttacker && info.amount > 0f && !_watched.Invincible;
        if (!_lastHitMine) return;
        _touchedBefore = _touched;
        _touched = true;
    }

    private void OnWatchedResult(int amount, DamageType type, DamagePopupKind kind, bool critical)
    {
        if (_lastHitMine && kind == DamagePopupKind.Miss) _touched = _touchedBefore;
    }

    /// <summary>
    /// 이어 칠 공격. 없으면 -1. 첫 공격이 맞았거나(연달아 맞으면 너무 아프다) 기둥에 막혔거나(기둥을 쓴 보상) 핵심 패턴 차례면 잇지 않는다.
    /// 찍기·박치기 뒤에만 잇는다. 휩쓸기는 몸이 반대로 돌아간 그림으로 끝나 보이는 앞뒤가 flipX 와 어긋난다.
    /// </summary>
    private int PickFollowUp(BaseEntity entity, int attack, bool leaped, bool hitPlayer)
    {
        if (hitPlayer || !CanFollowUp(entity, attack)) return -1;
        if (WantsBackKick(entity, attack)) return BackKick;
        if (_justComboed || Random.value >= (_enraged ? enragedComboChance : comboChance)) return -1;

        float distance = Vector2.Distance(entity.transform.position, entity.Target.position);
        if (attack == Headbutt || leaped) return distance <= sweepRadius * 0.5f ? Sweep : -1;
        return distance <= normalChargeMaxDistance ? Headbutt : -1;
    }

    private bool CanFollowUp(BaseEntity entity, int attack)
        => (attack == Stab || attack == Headbutt) && !_swingBlocked
            && entity.Target != null && entity.Stats != null && !entity.Stats.IsDead
            && !_scheduler.ShouldTriggerSpecial(Time.time, PatternInterval);

    // 돌아보기 전에 물어야 한다. 돌아본 뒤에는 플레이어가 늘 앞에 있다.
    private bool WantsBackKick(BaseEntity entity, int attack)
        => useBackKick && CanFollowUp(entity, attack) && IsTargetBehind(entity);

    private static Vector2 BackDir(BaseEntity entity) => entity.IsFacingRight ? Vector2.left : Vector2.right;

    /// <summary>플레이어가 지금 보는 방향의 등 뒤, 뒷발차기가 닿는 범위 안에 있는가.</summary>
    private bool IsTargetBehind(BaseEntity entity)
    {
        Vector2 offset = entity.Target.position - entity.transform.position;
        return offset.magnitude <= backKickLength && InBackKickFan(offset, BackDir(entity));
    }

    // 부채꼴의 안쪽 원과 양옆 선. 바닥 그림(PixelVectorShape 의 Fan)과 같은 식이다. 바깥 반지름은 부르는 쪽이 본다.
    private bool InBackKickFan(Vector2 offset, Vector2 dir)
    {
        float along = Vector2.Dot(offset, dir);
        float across = Mathf.Abs(offset.x * dir.y - offset.y * dir.x);
        return along >= 0f && offset.magnitude >= backKickInnerRadius
            && across <= backKickInnerRadius + along * Mathf.Tan(backKickAngle * 0.5f * Mathf.Deg2Rad);
    }

    private IEnumerator BasicSwing(BaseEntity entity, int atkIndex, float leapDistance)
    {
        _swingBlocked = false;
        entity.HasFiredHitEvent = false;
        entity.HasFiredAttackEndEvent = false;

        // 공격마다 모션이 달라 애니메이션은 아래 분기에서 재생한다.
        float windup = atkIndex == 0 ? stabWindup : atkIndex == 1 ? normalChargeWindup : atkIndex == 2 ? sweepWindup : backKickWindup;
        float radius = atkIndex == 0 ? stabRadius : atkIndex == 1 ? normalChargeHitRadius : sweepRadius;
        string labelText = atkIndex == 0 ? label_Stab : atkIndex == 1 ? label_NormalCharge : atkIndex == 2 ? label_Sweep : label_BackKick;

        ShowLabel(labelText);

        Vector2 dir = atkIndex == BackKick ? BackDir(entity) : GetAimDir(entity);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        // 기본 공격은 분기가 갈려도 전부 windup 끝에 판정이 난다(찍기=착지, 박치기=출발, 휩쓸기·뒷발차기=타격).
        // 그래서 분기 앞에서 한 번만 켜면 된다.
        BossAttackIndicator.Begin(entity, windup, dir);

        if (atkIndex == 0)
        {
            // ① 찍기: 바로 뛰어올라 앞으로 날아가 착지하며 찍는다. windup 이 통째로 체공 시간이다.
            // 찍는 프레임이 착지 순간에 오도록 재생 속도를 맞춘다.
            PlayState(entity, animState_Stab, windup, matchAnimSpeedToWindup);
            yield return MiniChargeStabRoutine(entity, dir, radius, windup, leapDistance > 0f ? leapDistance : miniChargeDistance);
        }
        else if (atkIndex == 1)
        {
            // ② 박치기: 웅크렸다가 정면으로 짧게 들이받는다. 벽·기둥·플레이어에 닿거나
            // 정한 거리(normalChargeMinDistance~MaxDistance)를 다 가면 멈춘다.
            yield return NormalChargeRoutine(entity, dir, windup);
        }
        else if (atkIndex == 3)
        {
            // ④ 뒷발차기: 돌아보지 않고 등 뒤 부채꼴을 찬다.
            yield return BackKickRoutine(entity, dir, windup);
        }
        else
        {
            // ③ 휩쓸기: 해태를 중심으로 한 원형 범위
            PlayState(entity, animState_Sweep, windup, matchAnimSpeedToWindup);

            Vector2 spawnPos = entity.transform.position;

            GameObject hitboxObj = sweepHitboxPrefab != null
                ? TrackPatternObject(GameObject.Instantiate(sweepHitboxPrefab, spawnPos, Quaternion.Euler(0, 0, angle)))
                : CreateFallbackCircle(spawnPos, 0.5f, BossTelegraph.DangerFill(0.35f));

            hitboxObj.transform.localScale = Vector3.one * radius;

            BaseHitBox hb = EnsureHitBox(hitboxObj);

            DamageInfo info = new DamageInfo(entity.Stats.ATK * sweepDamageMultiplier, DamageType.Physical, entity.gameObject, 1f);
            hb.Init(info, entity.opponentLayer, impactHitActiveDuration, windup, entity.team == Team.Ally);

            float t = 0f;
            bool soundStarted = false;
            while (t < windup)
            {
                t += Time.deltaTime;
                if (!soundStarted && t >= Mathf.Max(0f, windup - sweepSoundLead))
                {
                    PolishFeedback.PlaySound(FeedbackCue.EliteSweep, entity.transform.position);
                    soundStarted = true;
                }
                yield return null;
            }
            if (!soundStarted) PolishFeedback.PlaySound(FeedbackCue.EliteSweep, entity.transform.position);
        }

        BossAttackIndicator.Stop(entity);
        entity.HasFiredHitEvent = true;

        // 연출은 쉬는 시간(BasicAttackRoutine) 앞에서 정리한다. 뒤로 미루면 박치기가 벽에 막혀 일찍 끝났을 때
        // 멈춰 있는데도 달리는 그림과 이름표가 남아 계속 밀고 나가는 것처럼 보인다.
        if (entity.Animator != null) entity.Animator.speed = 1f;
        entity.ResetAnimationState();

        // ResetAnimationState 는 '다음에 새로 재생하라'는 표시만 남긴다. 실제 재생은 쉬는 시간이 끝나야 하므로
        // 그동안 마지막 클립이 남는다. 달리는 클립(Dash_Attack)은 루프라 제자리에서 계속 달리는 그림이 되니 Idle 로 바꾼다.
        // 한 번만 재생되는 클립은 그대로 둔다. 쉬는 동안 마무리 동작이 나오는데, 여기서 끊으면 때리자마자 자세가 툭 바뀐다.
        if (entity.Animator != null && entity.Animator.GetCurrentAnimatorStateInfo(0).loop)
            PlayState(entity, "Idle");

        ClearLabel();
    }

    // ==============================================================
    // ④ 뒷발차기
    // ==============================================================
    private IEnumerator BackKickRoutine(BaseEntity entity, Vector2 dir, float windup)
    {
        PlayState(entity, animState_BackKick, windup, matchAnimSpeedToWindup);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, half = backKickAngle * 0.5f;
        // 옅은 부채꼴이 범위 전체, 진한 부채꼴이 몸에서 바깥으로 차오르며 차는 순간을 알린다.
        GameObject zone = CreateCone(entity.transform.position, angle, half, BossTelegraph.DangerFill(0.15f), PixelVectorShape.Stroke.Highlight);
        GameObject fill = CreateCone(entity.transform.position, angle, half, BossTelegraph.DangerFill(0.4f), PixelVectorShape.Stroke.None);
        float inner = Mathf.Min(backKickInnerRadius, backKickLength);
        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        for (float t = 0f; t < windup;)
        {
            t += Time.deltaTime;
            float progress = Mathf.Clamp01(t / windup);
            dirIndicator?.SetAimOverride(dir);
            var cue = PixelVectorShape.ThreatCue(progress, windup);
            foreach (var mark in new[] { zone, fill })
            {
                if (mark == null) continue;
                mark.transform.position = entity.transform.position;
                float outer = Mathf.Max(0.01f, mark == zone ? backKickLength : Mathf.Lerp(inner, backKickLength, progress));
                mark.transform.localScale = Vector3.one * (outer * 2f);
                var paint = mark.GetComponent<SpriteRenderer>();
                PixelVectorShape.SetFan(paint, mark == zone ? PixelVectorShape.Stroke.Highlight : PixelVectorShape.Stroke.None, half, inner / outer);
                PixelVectorShape.SetThreatCue(paint, cue);
            }
            yield return null;
        }
        DestroyPatternObject(zone);
        DestroyPatternObject(fill);
        if (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead) yield break;

        // 예고한 부채꼴과 같은 크기로 한 번 때린다. 대시 중인 플레이어는 opponentLayer 에 없어 맞지 않는다.
        Vector2 origin = entity.transform.position;
        DealWhere(entity, origin, backKickLength, at => InBackKickFan(at - origin, dir),
            new DamageInfo(entity.Stats.ATK * backKickDamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
        PolishFeedback.Play(FeedbackCue.ChargeStart, origin + dir, dir);
        PolishFeedback.PlaySound(FeedbackCue.EliteSweep, origin);
    }

    // ==============================================================
    // ① 찍기
    // 예비동작 시간(stabWindup)이 통째로 체공 시간이고, 어디로 피할지는 착지 지점에 그리는 원이 알려 준다.
    // ==============================================================
    /// <summary>
    /// 즉시 도약해서 <paramref name="airTime"/> 동안 날아간 뒤 착지하며 찍는다. 먼 거리 도약(distance 가 큰 경우)도 여기서 한다.
    /// 날아가는 길에 기둥이 있으면 기둥을 부수고 튕겨 나오며 찍기가 취소된다.
    ///
    /// 착지 예고는 두 겹이다 — <b>테두리 링</b>이 '어디에 (얼마만큼)', 그 안에서 <b>차오르는 원</b>이
    /// '언제' 를 알려준다. 둘 다 실제 히트박스와 <b>같은 스케일 값</b>을 쓴다(둘 다 지름 기준 유닛 스프라이트라,
    /// 히트박스 프리팹을 바꿔도 예고와 판정이 같이 움직인다).
    /// 웅크리는 몸짓은 Jump_Attack 클립에 들어 있다. 루트 스케일을 바꾸면 콜라이더·그림자·HP바까지 같이 변하니 건드리지 않는다.
    /// </summary>
    private IEnumerator MiniChargeStabRoutine(BaseEntity entity, Vector2 dir, float radius, float airTime, float distance)
    {
        Vector2 start = entity.transform.position;
        Vector2 land = ResolveLandingPoint(entity, start, dir, distance);
        // 멀리 뛸수록 크게 찍는다. radius 는 이름과 달리 지름이라 두 배로 더한다.
        radius += Mathf.Max(0f, Vector2.Distance(start, land) - miniChargeDistance) * stabRadiusPerDistance * 2f;
        HaetaePillar blocker = FindPillarOnPath(start, land, out float blockedAt);
        bool bumped = false;

        // 체공 중엔 Transform 이 몸을 옮긴다. 에이전트를 켜 둔 채 옮기면 착지 뒤 에이전트가 옛 자리 기준으로 몸을 되돌린다.
        // ②박치기와 같은 규칙: 끄고 날아간 뒤 착지점에서 되살린다. 중간에 끊기면 BaseEntity.CancelAttack 이 켠다.
        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.enabled = false;
        }

        GameObject ringMark = CreateFallbackRing(BossTelegraph.DangerOutline(0.6f));
        ringMark.transform.position = land;
        ringMark.transform.localScale = Vector3.one * radius;

        GameObject fillMark = CreateFallbackCircle(land, 0f, BossTelegraph.DangerFill(0.35f));

        // 잔상은 체공 내내. (창은 자동 만료 — 슈퍼아머라 넉백 오발동 없음)
        if (entity.TryGetComponent(out DashAfterimage afterimage)) afterimage.BeginDash(airTime + 0.3f);

        try
        {
            float t = 0f;
            while (t < airTime)
            {
                t += Time.deltaTime;
                float f = Mathf.Clamp01(t / airTime);
                Vector2 at = Vector2.Lerp(start, land, SkillCombatUtil.EvaluateMotionProgress(miniChargeMovementCurve, f));
                if (blocker != null && !blocker.IsBroken && Vector2.Distance(start, at) >= blockedAt)
                {
                    bumped = true;
                    break;
                }
                entity.transform.position = at;
                var cue = PixelVectorShape.ThreatCue(f, airTime);
                if (ringMark != null) PixelVectorShape.SetThreatCue(ringMark.GetComponent<SpriteRenderer>(), cue);
                if (fillMark != null)
                {
                    fillMark.transform.localScale = Vector3.one * (radius * f);
                    PixelVectorShape.SetThreatCue(fillMark.GetComponent<SpriteRenderer>(), cue);
                }
                yield return null;
            }
            if (!bumped) entity.transform.position = land;
        }
        finally
        {
            // 강제 중단에서는 finally가 실행되지 않을 수 있으므로 취소 경로에서도 명시적으로 회수한다.
            DestroyPatternObject(ringMark);
            DestroyPatternObject(fillMark);
        }
        if (bumped)
        {
            // 날아가던 길에 기둥이 있었다: 기둥을 부수고 튕겨 나온다. 찍기는 취소되고 피해도 없다.
            BossAttackIndicator.Stop(entity);
            blocker.Break();
            PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
            _swingBlocked = true;
            yield return BumpOffPillar(entity, -dir, basicPillarRecoil, basicPillarShake, 0.06f, 0.35f);
            RestoreAgentAfterDash(entity, agent, wasAgentEnabled);
            PlayState(entity, "Idle");
            yield break;
        }
        RestoreAgentAfterDash(entity, agent, wasAgentEnabled);

        // 착지 타격은 예고 원을 그린 바로 그 자리에 낸다.
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        GameObject hitboxObj = stabHitboxPrefab != null
            ? TrackPatternObject(GameObject.Instantiate(stabHitboxPrefab, land, Quaternion.Euler(0f, 0f, angle)))
            : CreateFallbackCircle(land, 0.5f, BossTelegraph.DangerFill(0.35f));
        hitboxObj.transform.localScale = Vector3.one * radius;

        BaseHitBox hb = EnsureHitBox(hitboxObj);

        DamageInfo info = new DamageInfo(entity.Stats.ATK * stabDamageMultiplier, DamageType.Physical, entity.gameObject, 1f, bypassGuard: true);
        hb.Init(info, entity.opponentLayer, impactHitActiveDuration, leapImpactDelay, entity.team == Team.Ally);

        yield return new WaitForSeconds(leapImpactDelay);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, entity.transform.position);
        PlayStabImpact(land, radius * 0.5f, Vector2.Distance(start, land));
        // 찍은 자리에 걸친 기둥은 함께 부서진다(찍기에는 영향이 없다).
        foreach (var hit in Physics2D.OverlapCircleAll(land, radius * 0.5f, Layers.ObjectMask)) HaetaePillar.TryBreak(hit);
    }

    /// <summary>start 에서 land 까지 날아가는 길을 막는 가장 가까운 기둥과, 부딪히기까지의 거리. 없으면 null.</summary>
    private HaetaePillar FindPillarOnPath(Vector2 start, Vector2 land, out float distance)
    {
        distance = 0f;
        Vector2 path = land - start;
        float length = path.magnitude;
        if (length < 0.01f) return null;
        foreach (var hit in Physics2D.CircleCastAll(start, miniChargeCheckRadius, path / length, length, Layers.ObjectMask))
        {
            if (!hit.collider.TryGetComponent(out HaetaePillar pillar) || pillar.IsBroken) continue;
            // 출발할 때 이미 붙어 있던 기둥은 앞에 있을 때만 막는다.
            if (hit.distance <= 0.001f && Vector2.Dot((Vector2)pillar.transform.position - start, path) <= 0f) continue;
            distance = hit.distance;
            return pillar;
        }
        return null;
    }

    // 찍기 착지: 멀리 뛸수록 세게 흔들리고 흙먼지가 판정 둘레를 따라 넓게 인다.
    private void PlayStabImpact(Vector2 land, float radius, float traveled)
    {
        float far = Mathf.InverseLerp(miniChargeDistance, Mathf.Max(miniChargeDistance + 0.01f, leapMaxDistance), traveled);
        ShakeOnce(Vector2.up, Mathf.Lerp(stabCameraShake, leapCameraShake, far));
        if (far > 0.05f && HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(0.05f * far);
        int spots = Mathf.RoundToInt(radius * 4f);
        for (int i = 0; i < spots; i++)
        {
            float angle = i * Mathf.PI * 2f / spots;
            var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            WorldSparkField.Emit(WorldSparkField.Kind.Dust, land + outward * (radius * 0.8f), outward + Vector2.up * 0.5f, 2);
        }
    }

    /// <summary>
    /// 도약이 실제로 내려앉을 지점. 벽에 막히면 그 앞, 방 밖으로 나가면 경계 안으로 당긴다.
    /// <b>이동 전에</b> 확정해야 한다 — 착지 예고 원을 거기 그려야 하기 때문이다.
    /// </summary>
    private Vector2 ResolveLandingPoint(BaseEntity entity, Vector2 start, Vector2 dir, float distance)
    {
        // 항아리·소품(Object)도 도약을 막아야 한다. GetSafeDestination 은 벽만 보므로 거리부터 여기서 줄인다.
        // 기둥은 여기서 막지 않는다. 날아가다 부딪히는 처리는 FindPillarOnPath 가 맡는다.
        foreach (var obstacleHit in Physics2D.CircleCastAll(start, miniChargeCheckRadius, dir, distance, Layers.WallObjectMask))
        {
            if (obstacleHit.collider.TryGetComponent(out HaetaePillar _)) continue;
            distance = Mathf.Max(0.1f, obstacleHit.distance - 0.1f);
            break; // 가까운 순서로 온다
        }

        // 물·구덩이 위에는 내려앉지 않는다(플레이어 대시와 같은 착지 판정). 갈 땅이 없으면 제자리 찍기가 된다.
        Vector2 end = SkillCombatUtil.GetSafeDestination(start, dir, distance, miniChargeCheckRadius);

        // 방 경계 안전장치 (벽 콜라이더를 놓치고 통과해버리는 경우 대비)
        RoomMetrics room = GetRoomMetrics(entity);
        if (room.found)
        {
            end = new Vector2(
                Mathf.Clamp(end.x, room.bounds.min.x, room.bounds.max.x),
                Mathf.Clamp(end.y, room.bounds.min.y, room.bounds.max.y));
        }

        return end;
    }

    /// <summary>박치기로 나갈 거리: 플레이어를 조금 지나치게, 최소~최대 사이.</summary>
    private float HeadbuttDistance(BaseEntity entity)
    {
        if (entity.Target == null) return normalChargeMinDistance;
        float wanted = Vector2.Distance(entity.transform.position, entity.Target.position) + normalChargeOvershoot;
        return Mathf.Clamp(wanted, normalChargeMinDistance, Mathf.Max(normalChargeMinDistance, normalChargeMaxDistance));
    }

    /// <summary>
    /// ② 박치기: 웅크려 조준한 뒤 플레이어를 조금 지나치는 거리만큼 짧게 들이받는다. 심판의 돌진과 같은 달리기(RunCharge)를 쓰지만
    /// 느리고 짧고 덜 아프며, 막혀도 기절하지 않는다. 벽에는 그대로 멈추고, 기둥에는 부수고 조금 튕겨 나온다.
    /// </summary>
    private IEnumerator NormalChargeRoutine(BaseEntity entity, Vector2 dir, float windup)
    {
        // 예비동작 동안 나갈 길을 바닥에 표시한다.
        ClearChargeTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
        _chargeTelegraph = CreateFallbackRect(BossTelegraph.DangerOutline(0.2f));

        // 예비동작 = 웅크려 조준하는 1프레임 포즈. 정지 화면이라 배속은 건드리지 않는다
        // (예비동작 정보는 바닥 전조 게이지와 방향 인디케이터가 준다).
        PlayState(entity, animState_ChargeReady);

        // 판정은 몸 앞 반경까지 닿으므로 예고도 그만큼 길게 그린다.
        float travel = HeadbuttDistance(entity);


        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        var body = entity.GetComponent<Collider2D>(); // 예고 레인 캐스트용. 매 프레임 찾지 않는다
        float wt = 0f;
        bool aimLocked = false; // 조준 확정 신호는 추적이 끝나는 순간 한 번(CanTrackAim 은 순수 질의다).
        while (wt < windup)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                ClearChargeTelegraph();
                yield break;
            }

            wt += Time.deltaTime;
            if (CanTrackAim(wt, windup))
            {
                // 방향과 거리를 함께 쫓다가 함께 고정한다. 바닥 경고도 그 거리만큼만 그린다.
                if (entity.Target != null) { dir = GetAimDir(entity); travel = HeadbuttDistance(entity); }
            }
            else if (!aimLocked) { aimLocked = true; PlayAimLock(entity); }
            BossAttackIndicator.Aim(entity, dir);
            dirIndicator?.SetAimOverride(dir); // 조준하는 동안 방향 표시도 함께 돌린다(달리기 시작하면 저절로 이동 방향으로 돌아간다)
            // 경고는 플레이어를 지나 그리되 벽·장애물에 막히는 곳에서 끊는다. 벽이면 실제로 더 닿는 만큼(ChargeLaneEnd) 늘린다.
            float ncLength = travel + normalChargeHitRadius;
            if (TryGetChargeObstacle(body, dir, ncLength, Layers.WallObjectMask, out var ncBlock))
                ncLength = ChargeLaneEnd(entity, dir, ncBlock, normalChargeHitRadius, travel);

            UpdateChargeTelegraph(_chargeTelegraph, entity.transform.position, dir, ncLength, normalChargeHitRadius * 2f, windup > 0f ? wt / windup : 1f, windup);

            yield return null;
        }
        ClearChargeTelegraph();
        // 머리 위 게이지는 달리기 시작할 때 끈다. 안 그러면 달리는 내내 가득 찬 채로 남는다(Stop 은 여러 번 불러도 된다).
        BossAttackIndicator.Stop(entity);

        // [사망 체크] 조준 중 사망 시 질주 진입 차단
        if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
        {
            yield break;
        }

        // 방 경계 안전장치 (벽 충돌 감지를 놓치고 통과해버리는 경우 대비)
        RoomMetrics room = GetRoomMetrics(entity);
        // 벽에 닿으면 그 자리에서 멈춘다(반동 0). 심판의 돌진과 달리 기절도 분노도 없다.
        yield return RunCharge(entity, dir, new ChargeSpec
        {
            SpeedMultiplier = normalChargeSpeedMultiplier,
            MaxDuration = travel / Mathf.Max(0.01f, entity.Stats.MOVESPEED * normalChargeSpeedMultiplier),
            HitRadius = normalChargeHitRadius,
            DamageMultiplier = normalChargeDamageMultiplier,
            Lookahead = 0.15f,
            BoundsPushback = 0.3f,
            WallPushback = 0f,
            PlayerPushback = 0f,
            BoundsBeforeStall = true,
        }, room.found ? room.bounds : (Bounds?)null);
        if (_chargeHitPillar && _chargeEnd == ChargeEnd.Wall)
        {
            _swingBlocked = true;
            yield return BumpOffPillar(entity, -dir, basicPillarRecoil, basicPillarShake, 0.06f, 0.35f);
        }
    }
}
