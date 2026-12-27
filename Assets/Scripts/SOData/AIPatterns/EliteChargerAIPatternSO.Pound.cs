using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// 바닥 내려찍기와 해태의 분노. 붉은 원이 차오르고 방 전체를 때리는 부분을 함께 쓴다.
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // --- 패턴 2: 바닥 내려찍기 ---
    private IEnumerator Pattern2_GroundPound(BaseEntity entity)
    {
        ShowLabel(label_Pound);
        StopNavAgent(entity);
        PlayState(entity, animState_Slam, poundWindup, matchAnimSpeedToWindup);

        Vector2 center = entity.transform.position;
        RoomMetrics room = GetRoomMetrics(entity);
        float reach = room.found ? SlamReach(room.bounds, center, 0f) : poundFallbackReach;

        // 붉은 원이 해태에게서 시작해 맵 끝까지 차오른다. 서 있는 기둥의 뒤는 비워 둔다(숨을 수 있는 자리).
        var shelters = FindShelters(center);
        var slots = PickPillarSlots(entity);
        var marks = new List<GameObject>();
        MarkPillarSpots(entity, slots, marks);
        float nextDust = 0f;
        yield return PoundWarning(entity, center, reach, shelters, poundWindup, t =>
        {
            if (t < nextDust) return;
            nextDust += .3f;
            DustAtSpots(entity, slots);
        });
        foreach (var mark in marks) DestroyPatternObject(mark);
        if (entity.Stats == null || entity.Stats.IsDead) yield break;

        PlayPoundImpact(entity, poundCameraShake);
        // 기둥 자리에 있던 플레이어는 밀려나 내려찍기를 피한 것으로 친다(기둥 피해만 받는다).
        bool playerOnPillar = RaisePillars(entity, slots, true);
        DealRoomDamage(entity, room, center, reach, playerOnPillar, shelters, poundDamageMultiplier);
        yield return new WaitForSeconds(poundRecovery);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    /// <summary>
    /// 붉은 바닥이 center 에서 맵 끝까지 차오르는 예고. 기둥 뒤는 비워 두고, 끝나기 직전에 붉은 섬광(회피만 가능)이 뜬다.
    /// 해태는 그동안 center 를 지킨다. 바닥 내려찍기와 해태의 분노가 함께 쓴다.
    /// </summary>
    private IEnumerator PoundWarning(BaseEntity entity, Vector2 center, float reach, List<Shelter> shelters, float windup, System.Action<float> onTick)
    {
        var sectors = BuildPoundSectors(center, shelters, reach);
        var holdBody = entity.GetComponent<Rigidbody2D>();
        GameObject rim = null; // 퍼지는 분홍 테두리. 숨을 곳이 있을 때는 그 빈 곳을 가로지르므로 그리지 않는다
        if (shelters.Count == 0)
        {
            rim = CreateFallbackRing(BossTelegraph.DangerOutline(0.7f));
            rim.transform.position = center;
            rim.transform.localScale = Vector3.zero;
        }

        BossAttackIndicator.Begin(entity, windup); // 사방 — 방향 없음
        bool dodgeFlashed = false;
        for (float t = 0f; t < windup;)
        {
            t += Time.deltaTime;
            float progress = Mathf.Clamp01(t / windup);
            var size = Vector3.one * (reach * 2f * progress);
            var cue = PixelVectorShape.ThreatCue(progress, windup);
            HoldAt(entity, holdBody, center); // 밀리면 그늘과 몸이 어긋난다
            foreach (var sector in sectors)
            {
                if (sector.Mark == null) continue;
                sector.Mark.transform.localScale = Vector3.one * (Mathf.Min(reach * progress, sector.Reach) * 2f);
                PixelVectorShape.SetThreatCue(sector.Mark.GetComponent<SpriteRenderer>(), cue);
            }
            if (rim != null) { rim.transform.localScale = size; PixelVectorShape.SetThreatCue(rim.GetComponent<SpriteRenderer>(), cue); }
            onTick?.Invoke(t);
            // 회피 신호: 고리는 내려찍는 순간에 맞춰 닫힌다.
            if (!dodgeFlashed && windup - t <= dodgeFlashLead)
            {
                dodgeFlashed = true;
                CounterFlash.Show(entity, CounterCue.DodgeOnly, bellFlashOffset, windup - t);
            }
            yield return null;
        }
        BossAttackIndicator.Stop(entity); // 섬광은 고리가 닿은 반짝임까지 보이고 스스로 꺼진다
        foreach (var sector in sectors) DestroyPatternObject(sector.Mark);
        DestroyPatternObject(rim);
    }

    private struct PoundSector { public GameObject Mark; public float Reach; }

    private List<PoundSector> BuildPoundSectors(Vector2 center, List<Shelter> shelters, float reach)
    {
        var sectors = new List<PoundSector>();
        Color fill = BossTelegraph.DangerFill(0.3f);
        if (shelters.Count == 0)
        {
            sectors.Add(new PoundSector { Mark = CreateFallbackCircle(center, 0f, fill), Reach = reach });
            return sectors;
        }
        foreach (var part in SplitAroundShelters(shelters, reach))
        {
            // 조각마다 테두리가 생기면 해태에게서 뻗는 선이 어지럽다. 칠만 하고 선은 긋지 않아 기둥 뒤의 빈 곳만 도드라지게 한다.
            sectors.Add(new PoundSector { Mark = CreateCone(center, part.x, part.y, fill, PixelVectorShape.Stroke.None), Reach = part.z });
        }
        return sectors;
    }

    /// <summary>
    /// 방 안의 모든 대상에게 한 번씩. 대시 중(Player_Dash)인 플레이어는 opponentLayer 에 없어 맞지 않는다.
    /// 기둥 뒤에 있으면 맞지 않고, 플레이어를 막아 준 기둥은 부서진다(대시로 피했거나 소환수만 숨었으면 그대로다). 분노는 그 뒤 남은 기둥도 모두 부순다.
    /// </summary>
    private void DealRoomDamage(BaseEntity entity, RoomMetrics room, Vector2 center, float reach, bool sparePlayer, List<Shelter> shelters, float multiplier)
    {
        Vector2 boxCenter = room.found ? (Vector2)room.bounds.center : center;
        Vector2 boxSize = room.found ? (Vector2)room.bounds.size : Vector2.one * (reach * 2f);
        var info = new DamageInfo(entity.Stats.ATK * multiplier, DamageType.Physical, entity.gameObject, bypassGuard: true);
        var done = new HashSet<CharacterHealth>();
        const float ShelterMargin = 0.15f; // 경계에 걸친 플레이어는 숨은 것으로 봐 준다
        HaetaePillar spent = null;
        foreach (var hit in Physics2D.OverlapBoxAll(boxCenter, boxSize, 0f, entity.opponentLayer))
        {
            bool isPlayer = hit.gameObject.layer == Layers.Player;
            if (sparePlayer && isPlayer) continue;
            Vector2 at = hit.attachedRigidbody != null ? hit.attachedRigidbody.position : (Vector2)hit.transform.position;
            var blocker = BlockingPillar(shelters, center, at, ShelterMargin);
            if (blocker != null)
            {
                if (isPlayer) spent = blocker;
                continue;
            }
            var health = SkillCombatUtil.Find<CharacterHealth>(hit);
            if (health == null || !done.Add(health)) continue;
            BossCombat.TryDamage(hit, info);
        }
        if (spent != null) spent.Break();
    }

    /// <summary>
    /// 방 어디에도 안전지대를 남기지 않는 반경: center 에서 방 경계 네 모서리 중 가장 먼 곳까지 + 여유(thickness). 걸을 수 있는 바닥보다 넓다.
    /// </summary>
    internal static float SlamReach(Bounds room, Vector2 center, float thickness)
    {
        float dx = Mathf.Max(center.x - room.min.x, room.max.x - center.x);
        float dy = Mathf.Max(center.y - room.min.y, room.max.y - center.y);
        return new Vector2(dx, dy).magnitude + thickness;
    }

    private void PlayPoundImpact(BaseEntity entity, float shake)
    {
        PolishFeedback.PlaySound(FeedbackCue.ChargeShockwave, entity.transform.position);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, entity.transform.position);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 14);
        if (shake > 0f) entity.StartCoroutine(PoundShakeRoutine(shake));
    }

    // 쾅(위아래) → 옆으로 되튐 → 잔진동. 한 번의 흔들림은 짧은 왕복 하나라, 이어 붙여야 땅이 울리는 느낌이 난다.
    private static IEnumerator PoundShakeRoutine(float strength)
    {
        ShakeOnce(Vector2.up, strength);
        yield return new WaitForSeconds(.12f);
        ShakeOnce(new Vector2(1f, .4f), strength * .6f);
        yield return new WaitForSeconds(.12f);
        ShakeOnce(new Vector2(-.5f, 1f), strength * .3f);
    }

    // ==============================================================
    // 해태의 분노: 돌진을 기둥으로 막지 못한 벌. 도약 → 사라짐 → 맵 중앙에 내려찍기가 한 호흡에 이어진다.
    // 내려찍으면 있던 기둥이 모두 부서지고 새 기둥(furyRaisePillars)이 솟는다.
    // ==============================================================
    private IEnumerator FuryRoutine(BaseEntity entity)
    {
        const float SkyHeight = 14f, FallTime = 0.12f;
        _furyNow = false;
        ShowLabel(label_Fury);
        StopNavAgent(entity);

        // 도약: 박힌 자리에서 그대로 솟구친다.
        BeginAirborne(entity);
        PlayState(entity, animState_Stab, furyLeapTime * 3f, matchAnimSpeedToWindup);
        PolishFeedback.Play(FeedbackCue.ChargeStart, entity.transform.position, Vector2.up);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 16);
        ShakeOnce(Vector2.up, 1f);
        BeginFuryCamera();
        entity.TryGetComponent(out PixelActorMotion picture);
        Vector2 from = entity.transform.position;
        var body = entity.GetComponent<Rigidbody2D>();
        for (float t = 0f; t < furyLeapTime;)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / furyLeapTime);
            HoldAt(entity, body, from);
            if (picture != null) picture.SetLift(entity.SpriteRenderer, SkyHeight * p * p);
            yield return null;
        }

        // 사라짐: 하늘에 있는 동안 맵 중앙으로 옮긴다.
        HideInSky(entity);
        RoomMetrics room = GetRoomMetrics(entity);
        Vector2 center = room.found ? (Vector2)room.bounds.center : _arenaCenter;
        for (float t = 0f; t < furyHangTime; t += Time.deltaTime)
        {
            HoldAt(entity, body, center);
            yield return null;
        }
        HoldAt(entity, body, center);

        // 내려찍기: 붉은 원이 다 차기 직전에 하늘에서 떨어진다.
        float reach = room.found ? SlamReach(room.bounds, center, 0f) : poundFallbackReach;
        var shelters = FindShelters(center);
        // 새로 솟을 기둥 자리를 미리 보여 준다. 지금 서 있는 기둥은 곧 부서지지만 그 뒤에 숨은 플레이어가 있을 수 있어 떨어진 자리를 고른다.
        var slots = PickPillarSlots(entity, furyRaisePillars);
        var marks = new List<GameObject>();
        MarkPillarSpots(entity, slots, marks);
        float nextDust = 0f;
        bool falling = false;
        yield return PoundWarning(entity, center, reach, shelters, furyWindup, t =>
        {
            if (t >= nextDust) { nextDust += .3f; DustAtSpots(entity, slots); }
            float left = furyWindup - t;
            if (left > FallTime) return;
            if (!falling)
            {
                falling = true;
                ShowFromSky();
                PlayState(entity, animState_Stab, FallTime, matchAnimSpeedToWindup);
            }
            float p = Mathf.Clamp01(1f - left / FallTime);
            if (picture != null) picture.SetLift(entity.SpriteRenderer, SkyHeight * (1f - p));
        });
        foreach (var mark in marks) DestroyPatternObject(mark);
        EndAirborne();
        if (entity.Animator != null) entity.Animator.speed = 1f;
        if (entity.Stats == null || entity.Stats.IsDead) yield break;

        PlayPoundImpact(entity, furyCameraShake);
        if (HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(0.12f);
        for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i < 10; i++)
            {
                float angle = (i + ring * 0.5f) * Mathf.PI * 0.2f;
                var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                WorldSparkField.Emit(WorldSparkField.Kind.Dust, center + outward * (ring * 1.8f), outward + Vector2.up * 0.5f, 3);
            }
        DealRoomDamage(entity, room, center, reach, false, shelters, furyDamageMultiplier);
        foreach (var pillar in _pillars) if (pillar != null) pillar.Break(); // 막아 준 뒤에 모두 부서진다
        RaisePillars(entity, slots, false); // 다음 돌진을 막을 기둥을 남긴다. 분노 피해와 겹치지 않게 기둥 피해는 주지 않는다
        _furyGauge?.Set(0);
        ClearLabel();
        yield return new WaitForSeconds(furyRecovery);
    }

    // 하늘에 있는 동안: 피해·충돌·길찾기를 끈다. 코루틴이 끊겨도 EndAirborne 이 모두 되돌린다(OnAttackCancelled·OnDestroy).
    private BaseEntity _airborne;
    private readonly object _airborneInvulnerable = new object();
    private readonly List<SpriteRenderer> _hiddenSprites = new List<SpriteRenderer>();
    private Collider2D _airborneBody;
    private Canvas _airborneCanvas;
    private bool _airborneAgent;
    private HaetaeFuryCamera _furyCamera;

    // 하늘에 있는 동안만 넓게 본다. 돌려놓는 것은 EndAirborne 이 맡으므로 내려찍는 순간이든 끊긴 순간이든 똑같이 돌아온다.
    private void BeginFuryCamera()
    {
        if (!furyCameraZoom) return;
        float airTime = furyLeapTime + furyHangTime + furyWindup;
        _furyCamera = HaetaeFuryCamera.Play(furyCameraMaxSize, furyCameraOut, furyCameraReturn, Mathf.Max(3f, airTime + 1f));
    }

    private void BeginAirborne(BaseEntity entity)
    {
        EndAirborne();
        _airborne = entity;
        if (entity.Stats != null && entity.Stats.Health != null) entity.Stats.Health.AddInvulnerable(_airborneInvulnerable);
        _airborneBody = entity.GetComponent<Collider2D>();
        if (_airborneBody != null) _airborneBody.enabled = false;
        var agent = entity.GetComponent<NavMeshAgent>();
        _airborneAgent = agent != null && agent.enabled;
        if (_airborneAgent) agent.enabled = false;
    }

    private void HideInSky(BaseEntity entity)
    {
        // 체력바와 분노 표시는 솟구치는 동안 남겨, 다 찬 표시가 번쩍이는 것이 보이게 한다.
        _airborneCanvas = entity.GetComponentInChildren<Canvas>();
        if (_airborneCanvas != null) _airborneCanvas.enabled = false;
        _furyGauge?.SetVisible(false);
        foreach (var sprite in entity.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sprite.enabled) continue;
            sprite.enabled = false;
            _hiddenSprites.Add(sprite);
        }
    }

    private void ShowFromSky()
    {
        foreach (var sprite in _hiddenSprites) if (sprite != null) sprite.enabled = true;
        _hiddenSprites.Clear();
    }

    private void EndAirborne()
    {
        if (ReferenceEquals(_airborne, null)) return;
        var entity = _airborne;
        _airborne = null;
        if (_furyCamera != null) _furyCamera.Return();
        _furyCamera = null;
        ShowFromSky();
        if (entity == null) return;
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.SetLift(entity.SpriteRenderer, 0f);
        if (entity.Stats != null && entity.Stats.Health != null) entity.Stats.Health.RemoveInvulnerable(_airborneInvulnerable);
        if (_airborneBody != null) _airborneBody.enabled = true;
        if (_airborneCanvas != null) _airborneCanvas.enabled = true;
        _furyGauge?.SetVisible(true);
        RestoreAgentAfterDash(entity, entity.GetComponent<NavMeshAgent>(), _airborneAgent);
    }
}
