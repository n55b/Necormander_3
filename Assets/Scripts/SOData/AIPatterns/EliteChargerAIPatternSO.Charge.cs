using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 해태의 돌진: 심판의 돌진(광폭화 연속 돌진, 스왑 파훼)과, 박치기가 함께 쓰는 돌진 한 벌(RunCharge).
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // --- 패턴 1: 심판의 돌진 (조준 → 강한 돌진. 스왑으로 끊거나 빗나가면 해태가 기절) ---
    // 광폭화하면 이어서 한 번 더 달린다. 이어지는 것은 빗나갔을 때뿐이다: 파훼·기둥 충돌은 잘 대응한 보상, 명중은 연달아 맞지 않게.
    // 연속 돌진에서 스왑으로 끊을 수 있는 것은 한 번뿐이다: 붉은색으로 시작하면 마지막, 청록으로 시작하면 처음.
    // 분노는 섬광 색과 상관없이 벽에 박힐 때마다 쌓인다. 붉은 돌진은 기둥으로 막아야 한다.
    private IEnumerator Pattern1_JudgementCharge(BaseEntity entity)
    {
        int count = _enraged ? Mathf.Max(1, enragedChargeCount) : 1;
        int swapAt = Random.value < enragedRedFirstChance ? count - 1 : 0;
        for (int i = 0; i < count; i++)
        {
            yield return BackOffFromWall(entity);
            if (entity.Stats != null && entity.Stats.IsDead) yield break;
            yield return AimedCharge(entity, i == 0 ? chargeWindup : enragedChargeWindup, i == count - 1, i == swapAt);
            if (_furyNow)
            {
                yield return FuryRoutine(entity);
                yield break;
            }
            if (!_chargeAgain) yield break;
        }
    }

    private static readonly float[] BackoffAngles = { 0f, 35f, -35f, 70f, -70f };

    /// <summary>
    /// 플레이어 쪽 벽이 너무 가까우면 돌진하기 전에 뒤로 뛰어 달릴 거리를 만든다. 피해도 기둥 파괴도 없다.
    /// 바로 뒤가 막혔으면 비스듬히라도 가장 넓은 쪽으로 간다. 앞이 기둥이면 원래 돌진이 막힐 자리라 물러나지 않는다.
    /// </summary>
    private IEnumerator BackOffFromWall(BaseEntity entity)
    {
        var body = entity.GetComponent<Collider2D>();
        Vector2 aim = GetAimDir(entity);
        if (chargeRunway <= 0f || chargeBackoffMax <= 0f) yield break;
        if (!TryGetChargeObstacle(body, aim, chargeRunway, Layers.WallObjectMask, out var front)) yield break;
        if (front.collider.TryGetComponent(out HaetaePillar _)) yield break;

        float need = Mathf.Min(chargeRunway - front.distance, chargeBackoffMax);
        Vector2 from = entity.transform.position, away = -aim;
        float best = 0f;
        foreach (float angle in BackoffAngles)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, angle) * -aim;
            float free = BackoffRoom(entity, body, from, dir, need);
            if (free <= best + 0.1f) continue;
            best = free;
            away = dir;
            if (best >= need - 0.05f) break;
        }
        if (best < 0.3f) yield break;

        ShowLabel(label_Pattern1Windup);
        PlayState(entity, animState_ChargeReady);
        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.Hop(entity.SpriteRenderer, 0.7f, chargeBackoffTime);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, from, aim + Vector2.up, 6);
        yield return SlideRoutine(entity, from, from + away * best, chargeBackoffTime);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 5);
    }

    // 몸이 벽·기둥에 닿지 않고 걸을 수 있는 땅에 설 수 있는 거리. 이미 닿아 있던 반대쪽 벽은 막지 않는다.
    private static float BackoffRoom(BaseEntity entity, Collider2D body, Vector2 from, Vector2 dir, float distance)
    {
        if (TryGetChargeObstacle(body, dir, distance + 0.1f, Layers.WallObjectMask, out var behind)) distance = Mathf.Min(distance, behind.distance - 0.1f);
        for (; distance > 0f; distance -= 0.25f)
            if (NavMesh.SamplePosition(from + dir * distance, out _, 0.3f, entity.WalkableAreas)) return distance;
        return 0f;
    }

    /// <param name="swappable">청록 섬광이 뜨고 스왑으로 끊을 수 있는 돌진인가. 아니면 붉은 섬광이 뜨고 피하거나 기둥으로 막아야 한다</param>
    private IEnumerator AimedCharge(BaseEntity entity, float windup, bool last, bool swappable)
    {
        _chargeAgain = false;
        _furyNow = false;
        ShowLabel(label_Pattern1Windup);

        // 3초 조준 내내 웅크린 포즈로 홀드한다. 1프레임이라 정지 화면이지만,
        // 방향 인디케이터 + 바닥 전조 게이지가 "언제/어디로"를 알려주므로 정보는 충분하다.
        PlayState(entity, animState_ChargeReady);

        RoomMetrics room = GetRoomMetrics(entity);

        float t = 0f;
        Vector2 chargeDir = GetAimDir(entity);
        // 스턴 등으로 코루틴이 끊겨도 OnAttackCancelled 에서 치울 수 있도록 인스턴스 필드에 보관.
        ClearChargeTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
        float scaledChargeWindup = windup;
        BossAttackIndicator.Begin(entity, scaledChargeWindup, chargeDir);
        bool counterFlashed = false;

        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        var body = entity.GetComponent<Collider2D>(); // 예고 레인 캐스트용. 매 프레임 찾지 않는다

        // 조준은 마지막 aimLockLeadTime 전에 고정한다. 바닥/방향/머리 위 게이지 모두 같은 chargeDir을 쓴다.
        bool aimLocked = false; // 조준 확정 신호는 추적이 끝나는 순간 한 번(CanTrackAim 은 순수 질의다).
        Vector3 hold = entity.transform.position; // 조준하는 동안 부딪혀 밀려도 이 자리를 지킨다
        var holdBody = entity.GetComponent<Rigidbody2D>();
        while (t < scaledChargeWindup)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                ClearChargeTelegraph();
                yield break;
            }

            t += Time.deltaTime;
            if (holdBody != null) holdBody.linearVelocity = Vector2.zero;
            Warp(entity, hold);
            if (CanTrackAim(t, scaledChargeWindup))
            {
                if (entity.Target != null)
                {
                    chargeDir = GetAimDir(entity);
                    entity.LookAtTarget(entity.Target);
                }
            }
            else if (!aimLocked) { aimLocked = true; PlayAimLock(entity); }

            // 레인은 플레이어에서 끊지 않고 통과시킨다. 어디까지 위험한지 다 보여야
            // 어느 쪽으로 피할지 판단이 된다. 대신 돌진 루프와 동일한 마스크·반지름으로
            // CircleCast 해서 실제로 막히는 지점까지만 그린다.
            float length = chargeTelegraphLength;
            if (room.found)
            {
                float exitDist = GetBoundsExitDistance(room.bounds, entity.transform.position, chargeDir);
                if (exitDist > 0f) length = Mathf.Min(length, exitDist);
            }

            if (TryGetChargeObstacle(body, chargeDir, length, Layers.WallObjectMask, out var laneBlock))
                length = ChargeLaneEnd(entity, chargeDir, laneBlock, chargeHitRadius, length);

            if (_chargeTelegraph == null)
            {
                _chargeTelegraph = CreateFallbackRect(BossTelegraph.DangerOutline(0.2f));
            }
            UpdateChargeTelegraph(_chargeTelegraph, entity.transform.position, chargeDir, length, chargeHitRadius * 2f, scaledChargeWindup > 0f ? t / scaledChargeWindup : 1f, scaledChargeWindup);
            dirIndicator?.SetAimOverride(chargeDir); // 충전 중 실시간 재조준을 인디케이터에도 반영 (돌진 개시 후 자동 만료 → 이동 방향 복귀)
            BossAttackIndicator.Aim(entity, chargeDir); // 예고 게이지도 같이 돌려준다 — 안 그러면 3초 내내 처음 방향만 가리킨다.

            // 대응 신호: 돌진 직전 뿔이 번쩍인다. 청록이면 스왑으로 끊을 수 있고, 빨강이면 피해야 한다.
            // 남은 시간을 그대로 넘겨 고리가 가운데에 닿는 순간과 돌진 개시가 같다.
            if (!counterFlashed && scaledChargeWindup - t <= counterWindow)
            {
                counterFlashed = true;
                float untilCharge = Mathf.Max(0f, scaledChargeWindup - t);
                CounterFlash.Show(entity, swappable ? CounterCue.SummonSwap : CounterCue.DodgeOnly, hornFlashOffset, untilCharge);
                if (swappable) _parry.Open(entity, untilCharge + counterGrace);
            }

            yield return null;
            if (_parry.Pressed) break;
        }

        BossAttackIndicator.Stop(entity);
        ClearChargeTelegraph();

        // [사망 체크] 조준 중 사망 시 강한 돌진 진입 차단
        if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
        {
            yield break;
        }

        if (_parry.Pressed)
        {
            yield return SwapParryRoutine(entity);
            yield break;
        }

        ShowLabel(label_Pattern1);

        // 강한 돌진. 이 패턴엔 '사거리'가 따로 없다. 방이 벽으로 둘러싸여 있으니 플레이어를 못 맞히면 결국 벽에 박는다.
        // MaxDuration 은 그게 어떤 이유로든(벽 콜라이더 누락 등) 안 일어났을 때 무한 돌진을 막는 안전장치일 뿐.
        // 방 경계는 조준 시작 때 잡은 room 이다 — 벽 콜라이더가 없거나 누락돼도 방 범위 안에서 멈춘다.
        yield return RunCharge(entity, chargeDir, new ChargeSpec
        {
            SpeedMultiplier = chargeSpeedMultiplier,
            MaxDuration = Mathf.Max(0.01f, wallChargeMaxDuration),
            HitRadius = chargeHitRadius,
            DamageMultiplier = 1f,
            Lookahead = 0.2f,
            BoundsPushback = 0.15f,
            WallPushback = 0.15f,
            PlayerPushback = 0.15f,
            BoundsBeforeStall = false,
        }, room.found ? room.bounds : (Bounds?)null);
        if (_chargeEnd == ChargeEnd.Dead) yield break;
        // 여유 시간 안에 끊었다. 먼저 플레이어나 벽에 부딪혔으면 Parried 가 아니라 그 결과를 따른다.
        if (_chargeEnd == ChargeEnd.Parried)
        {
            yield return SwapParryRoutine(entity);
            yield break;
        }
        _parry.Close();
        CounterFlash.Stop(entity);

        // [v1.5] 회피 성공 = 플레이어를 못 맞힌 것. 벽·경계에 박았든, 정지 감지로 끝났든, 안전장치 시간이 다 됐든
        // 빗나갔으면 무조건 기절을 준다. 방 구조나 방향 운 때문에 회피 보상을 못 받는 일이 없어야 한다.
        if (_chargeEnd != ChargeEnd.Player && entity.Stats != null && entity.Stats.Status != null)
        {
            // 기둥이 아닌 것에 박혔다. 다 쌓이면 기절도 남은 돌진도 없이 바로 분노한다. 제자리에서 막힌 돌진은 세지 않는다.
            if (!_chargeHitPillar && furyWallHits > 0 && _chargeRun >= furyMinRun)
            {
                _furyCount++;
                _furyGauge?.Set(_furyCount);
                if (_furyCount >= furyWallHits)
                {
                    _furyCount = 0;
                    _furyNow = true;
                    yield break;
                }
            }
            // 아직 돌진이 남았고 기둥에 막힌 것이 아니면 기절 없이 다시 조준한다.
            if (!last && !_chargeHitPillar)
            {
                _chargeAgain = true;
                yield break;
            }
            // 기둥에 막히면 부딪힌 반대쪽으로 크게 튕겨 나간 뒤 기절한다.
            if (_chargeHitPillar) yield return BumpOffPillar(entity, -chargeDir, pillarChargeRecoil, pillarChargeShake, 0.12f, 0.7f);
            if (entity.Stats.IsDead) yield break;
            // 고정 스턴이어야 한다. 일반 ApplyStatus 로 걸면 자기 슈퍼아머(999999)가 씹어버려서
            // 회피 보상이 아예 발생하지 않는다 — 이 패턴의 존재 이유가 사라진다.
            entity.Stats.Status.ApplyFixedStun(_chargeHitPillar ? pillarStunDuration : wallChargeStunDuration);
        }
    }

    /// <summary>
    /// 돌진 경로를 나타내는 빨간 직사각형 전조를 생성/갱신합니다. (보스 위치 기준 전방으로 length만큼)
    /// </summary>
    private void UpdateChargeTelegraph(GameObject telegraph, Vector2 origin, Vector2 direction, float length, float width, float progress, float windup)
        => BossTelegraph.UpdateRectWithFill(telegraph, origin, direction, length, width, progress, BossTelegraph.DangerFill(0.75f), windup);

    /// <summary>
    /// 스왑 파훼 성공. 누른 순간 해태가 굳고, 들어온 소환수의 진입 일격이 해태를 때리는 순간 폭발·타임 스톱·밀려남·기절이 함께 온다.
    /// 진입 일격이 다른 적을 골랐거나 빗나가면 예정 시각에서 잠깐 뒤에 터뜨린다.
    /// </summary>
    private IEnumerator SwapParryRoutine(BaseEntity entity)
    {
        const float MissWait = 0.12f;
        ClearLabel();
        if (entity.Animator != null) entity.Animator.speed = 0f;
        Vector3 hold = entity.transform.position;
        var body = entity.GetComponent<Rigidbody2D>();
        float late = 0f;
        while (!_parry.Landed && late < MissWait)
        {
            if (entity.Stats != null && entity.Stats.IsDead) { _parry.Close(); yield break; }
            if (body != null) body.linearVelocity = Vector2.zero;
            Warp(entity, hold);
            // 때리는 순간의 짧은 멈춤에도 흐르도록 실제 시간으로 잰다.
            if (Time.time >= _parry.HitBy && !HitStopManager.IsPaused) late += Time.unscaledDeltaTime;
            yield return null;
        }
        _parry.Close();
        if (entity.Animator != null) entity.Animator.speed = 1f;
        if (entity.Stats != null && entity.Stats.IsDead) yield break;

        CounterFlash.PlaySuccess(entity, CounterCue.SummonSwap, hornFlashOffset);
        if (swapParryRecoil > 0f) entity.StartCoroutine(RecoilRoutine(entity, -GetAimDir(entity), swapParryRecoil, 0.12f));
        if (entity.Stats != null && entity.Stats.Status != null) entity.Stats.Status.ApplyFixedStun(swapParryStunDuration);
    }

    // ==============================================================
    // 돌진 한 벌과 벽·기둥·플레이어 충돌 (박치기와 함께 쓴다)
    // ==============================================================

    /// <summary>돌진이 끝난 이유. 패턴 1은 Player 가 아니면(빗나감) 기절한다. Dead 는 루틴째 끝낸다.</summary>
    private enum ChargeEnd { Wall, OutOfBounds, Player, Stall, Timeout, Dead, Parried }

    /// <summary>
    /// ②일반 돌진과 패턴 1 강한 돌진이 서로 다른 값. 두 돌진의 정지 지점·반동은 손맛이라 한 값으로 합치지 않는다.
    /// </summary>
    private struct ChargeSpec
    {
        public float SpeedMultiplier;   // 보스 이동속도 대비
        public float MaxDuration;       // 일반 = 사거리, 강한 = 벽 콜라이더 누락 대비 안전장치
        public float HitRadius;         // 플레이어 판정 반경
        public float DamageMultiplier;  // ATK 대비 직격 피해
        public float Lookahead;         // 앞 판정 여유: 일반 0.15, 강한 0.2
        public float BoundsPushback;    // 방 경계를 벗어났을 때 뒤로 무르는 거리: 일반 0.3, 강한 0.15
        public float WallPushback;      // 벽 충돌 반동: 일반 0, 강한 0.15
        public float PlayerPushback;    // 플레이어 직격 반동: 일반 0, 강한 0.15
        public bool BoundsBeforeStall;  // 일반: 경계를 정지 감지보다 먼저, 벽 신호 없이 본다. 강한: 벽 충돌과 한 갈래(벽 신호 + 반동)
    }

    // 경계 밖에 있더라도 안쪽으로 달리는 중이면 막지 않는다. 벽보다 경계가 안쪽인 방에서는 앞 돌진이 경계를 살짝 넘어 끝나는데,
    // 위치만 보면 다음 돌진이 출발하자마자 끝난다.
    private static bool IsLeavingRoom(Bounds room, Vector2 at, Vector2 dir)
        => (at.x > room.max.x && dir.x >= 0f) || (at.x < room.min.x && dir.x <= 0f)
            || (at.y > room.max.y && dir.y >= 0f) || (at.y < room.min.y && dir.y <= 0f);

    private static Vector2 ClampToRoom(Bounds room, Vector2 at)
        => new Vector2(Mathf.Clamp(at.x, room.min.x, room.max.x), Mathf.Clamp(at.y, room.min.y, room.max.y));

    // 코루틴은 값을 돌려줄 수 없어 마지막 돌진의 끝난 이유를 여기 둔다(엔티티별 브레인 클론이라 섞이지 않는다).
    private ChargeEnd _chargeEnd;
    private bool _chargeHitPillar; // 마지막 돌진이 기둥을 부수고 멈췄는가
    private float _chargeRun;      // 마지막 돌진이 막히기까지 달린 거리(반동 전)

    private void ChargeInto(BaseEntity entity, Collider2D player, Vector2 dir, ChargeSpec spec, float pushback)
    {
        BossCombat.TryDamage(player, new DamageInfo(entity.Stats.ATK * spec.DamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
        _chargeEnd = ChargeEnd.Player;
        if (pushback > 0f) entity.transform.position = (Vector2)entity.transform.position - dir * pushback;
    }

    // 해태의 몸 충돌체는 발보다 위에 있어(중심 1, 반지름 1) 위쪽 벽에 발보다 2 먼저 걸린다. 그래서 바닥 경고 위에 서 있어도
    // 안 맞는 자리가 생긴다: 벽에 박아 플레이어 앞에서 멈추거나(Pinned), 벽을 따라 미끄러져 옆으로 지나친다(Grazed).
    private static bool IsTouchingWall(Collider2D body)
        => body != null && Physics2D.OverlapCircle(body.bounds.center, body.bounds.extents.x + 0.2f, Layers.WallMask) != null;

    /// <summary>벽을 따라 미끄러지느라 원래 길에서 벗어난 돌진이, 그 길 위에 서 있는 플레이어 옆을 지나는가.</summary>
    private bool TryGetGrazedPlayer(BaseEntity entity, Vector2 start, Vector2 dir, float radius, out Collider2D player)
    {
        player = null;
        if (wallHitReach <= 0f) return false;
        Vector2 at = entity.transform.position, moved = at - start;
        if (Mathf.Abs(moved.x * dir.y - moved.y * dir.x) < 0.15f) return false; // 길을 그대로 달리는 중이면 평소 판정이 맡는다
        var near = Physics2D.OverlapCircle(at, radius + 1f, Layers.PlayerMask);
        if (near == null) return false;
        Vector2 spot = near.bounds.center, offset = spot - start;
        if (Vector2.Dot(offset, dir) < 0f || Mathf.Abs(offset.x * dir.y - offset.y * dir.x) > radius) return false; // 빨간 길 밖
        if (Physics2D.Linecast(at, spot, Layers.WallObjectMask).collider != null) return false;
        player = near;
        return true;
    }

    /// <summary>벽에 박은 순간 돌진하던 길 바로 앞, 벽과의 사이에 서 있는 플레이어. 대시 중이면 피한 것이라 찾지 않는다.</summary>
    private bool TryGetPinnedPlayer(BaseEntity entity, Vector2 dir, float radius, out Collider2D player)
    {
        player = null;
        if (wallHitReach <= 0f) return false;
        Vector2 from = entity.transform.position;
        var hit = Physics2D.CircleCast(from, radius, dir, wallHitReach, Layers.PlayerMask);
        if (hit.collider == null) return false;
        if (Physics2D.Linecast(from, hit.collider.bounds.center, Layers.WallObjectMask).collider != null) return false; // 벽이나 기둥 너머
        player = hit.collider;
        return true;
    }

    /// <summary>
    /// 막히는 돌진의 바닥 경고 길이. 보통은 멈추는 곳까지, 벽이면 거기서 더 닿는 만큼(TryGetPinnedPlayer) 늘리되 바닥이 끝나는 곳을 넘지 않는다.
    /// travel 은 달리는 거리다. 벽에 닿기 전에 멈추는 박치기는 판정 반경까지만 그린다.
    /// </summary>
    private float ChargeLaneEnd(BaseEntity entity, Vector2 dir, RaycastHit2D block, float radius, float travel)
    {
        if (wallHitReach <= 0f || block.collider.gameObject.layer != Layers.Wall) return block.distance;
        float end = block.distance <= travel ? block.distance + radius + wallHitReach : travel + radius;
        var edge = Physics2D.Raycast(entity.transform.position, dir, end, Layers.WallObjectMask);
        return Mathf.Max(block.distance, edge.collider != null ? edge.distance : end);
    }

    /// <summary>
    /// 두 엘리트 돌진이 함께 쓰는 질주 루프: 에이전트 끄기·잔상·개시 신호 → 매 프레임 (사망·경계·정지 감지·벽(항아리 + 벽 신호)·플레이어)
    /// → 정지와 에이전트 복구. 끝난 이유는 _chargeEnd 에 남는다. 사망하면 에이전트를 되살리지 않고 곧바로 끝낸다(사망 처리가 맡는다).
    /// </summary>
    private IEnumerator RunCharge(BaseEntity entity, Vector2 dir, ChargeSpec spec, Bounds? roomBounds)
    {
        // 질주 개시. 루프 클립이라 돌진이 얼마나 길어지든 계속 굴러간다(두 돌진이 같은 '질주 중' 클립).
        PlayState(entity, animState_Charge);
        _chargeHitPillar = false;

        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.enabled = false;
        }

        var rb = entity.GetComponent<Rigidbody2D>();
        var body = entity.GetComponent<Collider2D>();
        float chargeSpeed = entity.Stats.MOVESPEED * spec.SpeedMultiplier;

        // [잔상] 돌진 동안만 잔상 방출 윈도우 오픈 (창은 자동 만료)
        if (entity.TryGetComponent(out DashAfterimage afterimage)) afterimage.BeginDash(spec.MaxDuration + 0.5f);
        PolishFeedback.Play(FeedbackCue.ChargeStart, entity.transform.position, dir);

        LayerMask playerMask = Layers.PlayerAndDashMask; // 대시 중인 플레이어도 감지해야 관통(멈춤·피해 없음)으로 처리한다
        LayerMask wallMask = Layers.WallObjectMask;
        var stall = new ChargeStallDetector(entity.transform.position);
        Vector2 runStart = entity.transform.position;
        _chargeRun = 0f;
        float elapsed = 0f;
        _chargeEnd = ChargeEnd.Timeout;

        while (elapsed < spec.MaxDuration)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                if (rb != null) rb.linearVelocity = Vector2.zero;
                _chargeEnd = ChargeEnd.Dead;
                yield break;
            }

            // 고리가 닿은 직후의 여유 시간에 스왑으로 끊었다. 창은 강한 돌진만 열므로 박치기는 여기 걸리지 않는다.
            if (_parry.Pressed) { _chargeEnd = ChargeEnd.Parried; break; }

            elapsed += Time.deltaTime;
            _chargeRun = Vector2.Dot((Vector2)entity.transform.position - runStart, dir);

            bool outOfBounds = roomBounds.HasValue && IsLeavingRoom(roomBounds.Value, entity.transform.position, dir);
            if (spec.BoundsBeforeStall && outOfBounds)
            {
                _chargeEnd = ChargeEnd.OutOfBounds;
                entity.transform.position = ClampToRoom(roomBounds.Value, (Vector2)entity.transform.position - dir * spec.BoundsPushback);
                break;
            }

            // [정지 감지] 아래 캐스트는 wallMask 에 잡히는 것만 본다. 그 밖의 무언가(구덩이 타일, 다른 레이어의 장애물 등)에
            // 물리적으로 막히면 캐스트는 아무것도 못 찾고 돌진이 시간 끝까지 벽에 갈린다. 그래서 '실제로 전진했는가'를 직접 본다.
            if (stall.IsStalled(entity.transform.position, chargeSpeed, Time.deltaTime))
            {
                _chargeEnd = ChargeEnd.Stall;
                // 구석에서는 벽 두 면에 끼어 벽 판정 없이 멈추기도 한다. 벽에 박은 것과 똑같이 본다.
                if (IsTouchingWall(body) && TryGetPinnedPlayer(entity, dir, spec.HitRadius, out var cornered)) ChargeInto(entity, cornered, dir, spec, spec.WallPushback);
                break;
            }

            if (rb != null) rb.linearVelocity = dir * chargeSpeed;

            float checkDist = chargeSpeed * Time.deltaTime + spec.Lookahead;
            // 벽/플레이어 우선순위 판정은 CheckChargeHit 하나(더 가까운 쪽 우선).
            var hitCheck = CheckChargeHit(entity, body, dir, spec.HitRadius, checkDist, wallMask, playerMask);

            if (hitCheck.WallBlocksFirst || outOfBounds)
            {
                // 몸이 벽에 먼저 걸려 벽에 붙은 플레이어 앞에서 멈췄다. 바로 앞에 있으면 맞은 것이다(가만히 서서 피하는 자리가 없게).
                if (hitCheck.WallBlocksFirst && hitCheck.Obstacle.gameObject.layer == Layers.Wall && TryGetPinnedPlayer(entity, dir, spec.HitRadius, out var pinned))
                {
                    PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
                    ChargeInto(entity, pinned, dir, spec, spec.WallPushback);
                    break;
                }
                // 판정이 앞을 미리 보고 멈추므로 벽까지 남은 틈도 달린 거리로 친다(프레임이 낮아도 같은 값).
                if (hitCheck.WallBlocksFirst && TryGetChargeObstacle(body, dir, checkDist, wallMask, out var gap)) _chargeRun += gap.distance;
                // 장애물이 폭탄 항아리면 터뜨린다(Object 레이어라 벽처럼 막는다).
                if (hitCheck.WallBlocksFirst) TrapBombBarrel.TryHit(hitCheck.Obstacle, new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject));
                if (hitCheck.WallBlocksFirst) _chargeHitPillar = HaetaePillar.TryBreak(hitCheck.Obstacle); // 박치기와 강한 돌진 모두 기둥을 부순다
                PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
                _chargeEnd = hitCheck.WallBlocksFirst ? ChargeEnd.Wall : ChargeEnd.OutOfBounds;
                float pushback = hitCheck.WallBlocksFirst ? spec.WallPushback : spec.BoundsPushback;
                if (pushback > 0f) entity.transform.position = (Vector2)entity.transform.position - dir * pushback;
                if (outOfBounds) entity.transform.position = ClampToRoom(roomBounds.Value, entity.transform.position);
                break;
            }

            // 대쉬(Player_Dash) 중인 플레이어는 관통(phase-through): 정지·반동·기절·피해 없이 돌진 지속.
            if (hitCheck.PlayerHittable)
            {
                ChargeInto(entity, hitCheck.PlayerHit.collider, dir, spec, spec.PlayerPushback);
                break;
            }
            if (TryGetGrazedPlayer(entity, runStart, dir, spec.HitRadius, out var grazed))
            {
                ChargeInto(entity, grazed, dir, spec, spec.PlayerPushback);
                break;
            }

            yield return null;
        }

        // 정지. 예전 강한 돌진은 반동 속도(-dir × 3)를 넣었지만 바로 여기서 0으로 덮여 효과가 없었다.
        if (rb != null) rb.linearVelocity = Vector2.zero;

        RestoreAgentAfterDash(entity, agent, wasAgentEnabled);
    }

    /// <summary>
    /// [정리] 벽과 플레이어를 모두 CircleCast로 검사해 더 가까운 쪽을 우선한다. 벽부터 무조건
    /// 검사하면 플레이어가 벽에 바짝 붙어 있을 때 항상 벽에 막힌 것으로 처리되는 사각지대가
    /// 생긴다(플레이어가 벽과 같거나 더 가까우면 맞아야 정상). 패턴 1 강한 돌진과 ②일반 돌진이
    /// 완전히 같은 로직을 썼던 걸 여기로 뽑아 중복을 없앴다.
    /// </summary>
    private readonly struct ChargeHitCheck
    {
        public readonly bool WallBlocksFirst;
        public readonly bool PlayerHittable;
        public readonly RaycastHit2D PlayerHit;
        public readonly Collider2D Obstacle;

        public ChargeHitCheck(bool wallBlocksFirst, bool playerHittable, RaycastHit2D playerHit, Collider2D obstacle)
        {
            WallBlocksFirst = wallBlocksFirst;
            PlayerHittable = playerHittable;
            PlayerHit = playerHit;
            Obstacle = obstacle;
        }
    }

    private static readonly RaycastHit2D[] ChargeObstacles = new RaycastHit2D[16];

    private static bool TryGetChargeObstacle(Collider2D body, Vector2 dir, float distance, LayerMask wallMask, out RaycastHit2D obstacle)
    {
        obstacle = default;
        if (body == null) return false;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(wallMask);
        int count = body.Cast(dir, filter, ChargeObstacles, distance);
        for (int i = 0; i < count; i++)
        {
            var hit = ChargeObstacles[i];
            if (hit.distance <= 0.001f)
            {
                Vector2 toWall = hit.collider.ClosestPoint(body.bounds.center) - (Vector2)body.bounds.center;
                // 출발부터 닿아 있던 뒤/옆 벽은 진행 방향을 막지 않는다.
                if (toWall.sqrMagnitude > 0.0001f && Vector2.Dot(toWall.normalized, dir) <= 0.001f) continue;
            }
            if (obstacle.collider == null || hit.distance < obstacle.distance) obstacle = hit;
        }
        return obstacle.collider != null;
    }

    /// <param name="body">엔티티 몸 콜라이더. 돌진 루프가 매 프레임 GetComponent 하지 않도록 루프 밖에서 한 번 찾아 넘긴다.</param>
    private static ChargeHitCheck CheckChargeHit(BaseEntity entity, Collider2D body, Vector2 dir, float radius, float checkDist, LayerMask wallMask, LayerMask playerMask)
    {
        // 벽은 실제 몸통(중심 오프셋 포함), 플레이어는 넓은 공격 범위로 따로 검사한다.
        TryGetChargeObstacle(body, dir, checkDist, wallMask, out var obstacleHit);
        RaycastHit2D playerHit = Physics2D.CircleCast(entity.transform.position, radius, dir, checkDist, playerMask);
        // [최적화] LayerMask.NameToLayer는 문자열 조회다. 이미 캐싱된 Layers.PlayerDash(정수 비교)를 쓴다.
        bool playerHittable = playerHit.collider != null && playerHit.collider.gameObject.layer != Layers.PlayerDash;
        bool wallBlocksFirst = obstacleHit.collider != null && (!playerHittable || obstacleHit.distance <= playerHit.distance);
        return new ChargeHitCheck(wallBlocksFirst, playerHittable, playerHit, obstacleHit.collider);
    }
}
