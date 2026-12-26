using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 해태의 기본 공격: ①찍기 ②박치기 ③휩쓸기 ④뒷발차기와 연속기.
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // ==============================================================
    // 기본 공격 3종
    // ==============================================================
    // 기본/특수 선택 로직은 BossActionScheduler(_scheduler)로 이관됨 (기존 PickBasicAttack/DrawFromSpecialPool 대체)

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

        // 예전엔 여기서 곧바로 Play("Attack") 을 불렀다. 이제 공격마다 전용 모션이 있으므로
        // '어떤 공격인지 정해진 뒤'에 재생해야 한다 — 그래서 스테이트 재생을 아래 분기로 내렸다.
        float windup = atkIndex == 0 ? stabWindup : atkIndex == 1 ? normalChargeWindup : atkIndex == 2 ? sweepWindup : backKickWindup;
        float radius = atkIndex == 0 ? stabRadius : atkIndex == 1 ? normalChargeHitRadius : sweepRadius;
        string labelText = atkIndex == 0 ? label_Stab : atkIndex == 1 ? label_NormalCharge : atkIndex == 2 ? label_Sweep : label_BackKick;

        ShowLabel(labelText);

        Vector2 dir = atkIndex == BackKick ? BackDir(entity) : GetAimDir(entity);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        // 기본 공격은 분기가 갈려도 전부 windup 끝에 판정이 난다(찍기=착지, 돌진=개시, 휩쓸기=히트박스 delay).
        // 그래서 분기 앞에서 한 번만 켜면 된다.
        BossAttackIndicator.Begin(entity, windup, dir);

        if (atkIndex == 0)
        {
            // ① 약한 돌진 (v1.2): 제자리 판정 대신 실제로 짧은 거리를 전진하며 찍습니다.
            // 도약(웅크림) → 착지 찍기가 windup 안에 다 들어가도록 클립을 windup 길이에 맞춰 늘립니다.
            PlayState(entity, animState_Stab, windup, matchAnimSpeedToWindup);
            yield return MiniChargeStabRoutine(entity, dir, radius, windup, leapDistance > 0f ? leapDistance : miniChargeDistance);
        }
        else if (atkIndex == 1)
        {
            // ② 일반 돌진: 일반 차저의 직선형 고속 돌진. 데미지가 낮고, 벽/플레이어에 닿거나
            // 정한 거리(normalChargeMinDistance~MaxDistance)를 다 가면 멈춥니다.
            yield return NormalChargeRoutine(entity, dir, windup);
        }
        else if (atkIndex == 3)
        {
            // ④ 뒷발차기: 돌아보지 않고 등 뒤 부채꼴을 찬다.
            yield return BackKickRoutine(entity, dir, windup);
        }
        else
        {
            // ③ 휩쓸기: 보스 자신을 중심으로 원형 범위
            PlayState(entity, animState_Sweep, windup, matchAnimSpeedToWindup);

            Vector2 spawnPos = entity.transform.position;

            GameObject hitboxObj = sweepHitboxPrefab != null
                ? TrackPatternObject(GameObject.Instantiate(sweepHitboxPrefab, spawnPos, Quaternion.Euler(0, 0, angle)))
                : CreateFallbackCircle(spawnPos, 0.5f, BossTelegraph.DangerFill(0.35f));

            hitboxObj.transform.localScale = Vector3.one * radius;

            BaseHitBox hb = EnsureHitBox(hitboxObj);

            DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, 1f);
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

        // [수정 26/08/01] 연출 정리를 후딜레이 '앞'으로 옮겼다.
        // 예전엔 후딜레이(1초)가 끝난 뒤에야 애니메이션과 패턴 라벨을 껐다. 그래서 돌진이 벽이나
        // 플레이어에 막혀 일찍 끝나면, 실제로는 멈춰 있는데도 그 1초 동안 공격 애니메이션이 계속
        // 재생되고 머리 위 라벨도 "돌진"인 채로 남아서 "벽에 머리 박고도 계속 밀고 나간다"로 보였다.
        // 특수 패턴(RunSpecialPattern)은 후딜레이가 없어 곧바로 정리되니 멀쩡해 보였던 것뿐이다.
        // 후딜레이 자체는 '연속 즉시 시전 방지'용이므로 IsAttacking 만 붙잡고 있으면 된다.
        if (entity.Animator != null) entity.Animator.speed = 1f;
        entity.ResetAnimationState();

        // ResetAnimationState 는 _lastState 만 비운다 — 실제 Play 는 UpdateAnimation 이 하는데
        // 그건 IsAttacking 동안 early-return 이고, 애초에 CanExecuteAI 가 막아서 호출조차 안 된다.
        // 즉 아래 후딜레이(1초) 내내 마지막 공격 클립이 그대로 남는다. 돌진 클립(Dash_Attack)은 '루프'라
        // 그동안 멈춰 선 채로 제자리 질주하는 그림이 된다. 그래서 여기서 직접 Idle 로 되돌린다.
        //
        // 단, 루프 클립일 때만 그렇게 한다. 배속 기준이 타격 프레임으로 바뀌면서 단발
        // 클립은 판정 순간에 아직 뒷부분(마무리 동작)이 남아 있는데, 여기서 Idle 을 강제하면 때린
        // 즉시 자세가 툭 끊긴다. 그냥 두면 후딜레이 동안 마무리가 재생되고, 후딜레이가 끝나면
        // UpdateAnimation 이 (ResetAnimationState 덕에) 알아서 Idle/Follow 로 되돌린다.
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
    // ① 도약 찍기 (v2.0)
    // "제자리에서 웅크렸다가 짧게 돌진" 에서 "즉시 도약해서 오래 떠 있다가 착지" 로 바꿨다.
    // 예비동작 시간(stabWindup)이 통째로 체공 시간이 되고, 회피 정보는 착지 지점에 그리는 원이 준다.
    // ==============================================================
    /// <summary>
    /// 즉시 도약해서 <paramref name="airTime"/> 동안 날아간 뒤 착지하며 찍는다.
    ///
    /// 착지 예고는 두 겹이다 — <b>테두리 링</b>이 '어디에 (얼마만큼)', 그 안에서 <b>차오르는 원</b>이
    /// '언제' 를 알려준다. 둘 다 실제 히트박스와 <b>같은 스케일 값</b>을 쓴다(둘 다 지름 기준 유닛 스프라이트라,
    /// 히트박스 프리팹을 바꿔도 예고와 판정이 같이 움직인다).
    ///
    /// 몸이 쪼그라드는 연출(옛 ScaleCoroutine)은 뺐다. 해태 아트의 Jump_Attack 클립에 도약 웅크림이
    /// 이미 들어 있어 이중으로 적용됐고, 루트 스케일을 만지는 방식이라 콜라이더·그림자·HP바·인디케이터까지
    /// 같이 줄었다. 게다가 추적되지 않는 entity.StartCoroutine 이라 공격 취소·패턴 정리가 끊지 못해
    /// 쪼그라든 채로 남는 경로가 있었다.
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
        // ②일반 돌진과 같은 규칙: 끄고 날아간 뒤 착지점에서 되살린다. 중간에 끊기면 BaseEntity.CancelAttack 이 켠다.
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

        // 착지 타격은 예고한 그 자리 그대로다. 예전엔 진행 방향으로 0.6 밀어서 스폰했는데,
        // 그러면 "착지 지점에 원을 그린다" 는 약속이 깨진다.
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        GameObject hitboxObj = stabHitboxPrefab != null
            ? TrackPatternObject(GameObject.Instantiate(stabHitboxPrefab, land, Quaternion.Euler(0f, 0f, angle)))
            : CreateFallbackCircle(land, 0.5f, BossTelegraph.DangerFill(0.35f));
        hitboxObj.transform.localScale = Vector3.one * radius;

        BaseHitBox hb = EnsureHitBox(hitboxObj);

        DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, 1f, bypassGuard: true);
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
    /// ② 일반 돌진 (v1.35 신규): 일반 차저가 가진 직선형 고속 돌진입니다. 미니 돌진 찍기보다
    /// 빠르고 멀리 가지만, 패턴 1의 강한 돌진보다는 약하고 데미지도 낮습니다. 벽·장애물에 막히면
    /// 그 자리에서 멈춥니다.
    /// </summary>
    private IEnumerator NormalChargeRoutine(BaseEntity entity, Vector2 dir, float windup)
    {
        // 다른 기본 공격들과 통일된 예비동작: 짧은 직선 전조를 표시합니다.
        ClearChargeTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
        _chargeTelegraph = CreateFallbackRect(BossTelegraph.DangerOutline(0.2f));

        // 예비동작 = 웅크려 조준하는 1프레임 포즈. 정지 화면이라 배속은 건드리지 않는다
        // (예비동작 정보는 바닥 전조 게이지와 방향 인디케이터가 준다).
        PlayState(entity, animState_ChargeReady);

        // 웅크렸다 튀어나가는 스케일 연출(ScaleCoroutine)은 제거했다. 해태 아트에 예비동작이
        // 들어오면서 이중 적용이 됐고, 루트 스케일을 만지는 방식이라 콜라이더·그림자·HP바까지 같이 줄었다.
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
            dirIndicator?.SetAimOverride(dir); // 충전 중 실시간 재조준을 인디케이터에도 반영 (돌진 개시 후 자동 만료 → 이동 방향 복귀)
            // 레인은 플레이어를 통과시키되, 벽/장애물에 막히는 지점까지만 그린다.
            // (아래 돌진 루프와 동일한 마스크·반지름이라 예고와 실제 정지 지점이 일치)
            float ncLength = travel + normalChargeHitRadius;
            if (TryGetChargeObstacle(body, dir, ncLength, Layers.WallObjectMask, out var ncBlock))
                ncLength = ChargeLaneEnd(entity, dir, ncBlock, normalChargeHitRadius, travel);

            UpdateChargeTelegraph(_chargeTelegraph, entity.transform.position, dir, ncLength, normalChargeHitRadius * 2f, windup > 0f ? wt / windup : 1f, windup);

            yield return null;
        }
        ClearChargeTelegraph();
        // 보스 규칙: 게이지는 판정(=돌진 개시) 직후에 끈다. 예전엔 돌진이 끝난 뒤 BasicAttackRoutine 에서야
        // 꺼져서 달리는 내내 가득 찬 게이지가 머리 위에 남아 있었다. (Stop 은 중복 호출해도 안전)
        BossAttackIndicator.Stop(entity);

        // [사망 체크] 조준 중 사망 시 질주 진입 차단
        if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
        {
            yield break;
        }

        // 방 경계 안전장치 (벽 충돌 감지를 놓치고 통과해버리는 경우 대비)
        RoomMetrics room = GetRoomMetrics(entity);
        // 벽에 닿으면 그냥 멈춘다(반동 0). 패턴 1과 달리 기절은 없다(기본 공격이라 리스크가 없어야 함).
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
