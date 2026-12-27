using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 도넛 폭발.
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // ==============================================================
    // 패턴 3: 도넛 폭발. 해태에게서 바깥으로 한 칸씩 차례로 터진다. 칸끼리 겹치지 않아 방금 터진 안쪽 칸이 안전하다.
    // 주황 섬광 때 소환수 스킬을 누르면 해태는 바로 기절하지만, 바깥으로 나가는 폭발은 끝까지 터진다(DonutWavesRoutine).
    // 되돌아오는 폭발(광폭화)만 사라진다. 파훼해도 첫 폭발을 피하고 안쪽으로 들어가야 기절한 해태를 때릴 수 있다.
    // 기둥은 막아 주지도, 부서지지도 않는다(숨기와 돌진 유도에 쓸 기둥을 남겨 둔다).
    // ==============================================================
    // 광폭화하면 바깥까지 다 터진 뒤 방향을 바꿔 안쪽으로 더 빠르게 되돌아온다(가장 바깥 칸은 다시 터지지 않는다).
    // 되돌아올 때도 '방금 터진 칸'이 안전하므로 이번에는 바깥으로 한 칸 나가면 산다.
    private int DonutSteps => _enraged ? Mathf.Max(1, donutCount) * 2 - 1 : Mathf.Max(1, donutCount);
    private int DonutRingOf(int step) => step < donutCount ? step : donutCount * 2 - 2 - step;
    private float DonutGapBefore(int step) => step < donutCount ? donutInterval : step == donutCount ? donutTurnPause : donutReturnInterval;
    private float DonutBlastAt(int step)
    {
        float at = donutWindup;
        for (int i = 1; i <= step; i++) at += DonutGapBefore(i);
        return at;
    }

    // 둘째 폭발부터의 예고 시간. 되돌아올 때도 두 칸씩만 보이게 간격에 맞춰 줄인다.
    private float DonutLead(int step) => step == 0 ? donutWindup : step <= donutCount ? donutWarnLead : Mathf.Min(donutWarnLead, donutReturnInterval * 2f);

    private IEnumerator Pattern3_DonutBlast(BaseEntity entity)
    {
        ShowLabel(label_Donut);
        StopNavAgent(entity);
        PlayState(entity, animState_Slam, donutWindup, matchAnimSpeedToWindup);

        Vector2 center = entity.transform.position;
        var holdBody = entity.GetComponent<Rigidbody2D>();
        int count = DonutSteps;
        var zones = new GameObject[count]; // 터질 칸 전체(옅게)
        var fills = new GameObject[count]; // 안쪽에서 차오르는 채움. 다 차는 순간 터진다
        int next = 0;
        bool flashed = false;

        BossAttackIndicator.Begin(entity, donutWindup); // 사방 — 방향 없음
        for (float t = 0f; next < count;)
        {
            t += Time.deltaTime;
            HoldAt(entity, holdBody, center);
            DrawDonutWarnings(zones, fills, center, next, t);

            // 파훼 신호: 첫 폭발 직전 방울이 주황으로 번쩍인다. 고리가 가운데에 닿는 순간 첫 칸이 터진다.
            if (!flashed && donutWindup - t <= counterWindow)
            {
                flashed = true;
                float untilBlast = Mathf.Max(0f, donutWindup - t);
                CounterFlash.Show(entity, CounterCue.SummonSkill, bellFlashOffset, untilBlast);
                _parry.Open(entity, untilBlast + counterGrace, bySkill: true);
            }

            if (t >= DonutBlastAt(next))
            {
                if (entity.Stats == null || entity.Stats.IsDead) yield break;
                if (next == 0) BossAttackIndicator.Stop(entity);
                BlastStep(entity, center, zones, fills, next++);
                if (next < count) PlayState(entity, animState_Slam, DonutGapBefore(next), matchAnimSpeedToWindup); // 폭발마다 다시 내려찍는다
            }

            yield return null;
            if (!_parry.Pressed) continue;

            // 섬광 때 스킬을 눌렀다: 바로 기절하고, 나가던 폭발은 따로 돌려 끝까지 터뜨린다. 스킬이 맞았는지는 보지 않는다.
            if (entity.Stats == null || entity.Stats.IsDead) yield break;
            _parry.Close();
            BossAttackIndicator.Stop(entity);
            int outward = Mathf.Min(count, Mathf.Max(1, donutCount));
            for (int step = outward; step < count; step++) { DestroyPatternObject(zones[step]); DestroyPatternObject(fills[step]); }
            System.Array.Resize(ref zones, outward);
            System.Array.Resize(ref fills, outward);
            _donutWaves = entity.StartCoroutine(DonutWavesRoutine(entity, center, zones, fills, next, t));
            ClearLabel();
            if (entity.Animator != null) entity.Animator.speed = 1f;
            CounterFlash.PlaySuccess(entity, CounterCue.SummonSkill, bellFlashOffset);
            if (entity.Stats.Status != null) entity.Stats.Status.ApplyFixedStun(skillParryStunDuration);
            yield break;
        }

        yield return new WaitForSeconds(poundRecovery);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    private Coroutine _donutWaves; // 파훼한 뒤에도 바깥으로 나가는 폭발

    /// <summary>
    /// 파훼로 해태가 기절한 뒤에도 남은 폭발을 원래 시간대로 터뜨린다. 해태의 공격이 아니라 따로 돌아 기절에 끊기지 않는다.
    /// 공격이 끊길 때 바닥 경고가 함께 치워져도 다음 프레임에 다시 그려진다. 해태가 죽으면 그 자리에서 멈춘다.
    /// </summary>
    private IEnumerator DonutWavesRoutine(BaseEntity entity, Vector2 center, GameObject[] zones, GameObject[] fills, int next, float t)
    {
        while (next < zones.Length && entity.Stats != null && !entity.Stats.IsDead)
        {
            t += Time.deltaTime;
            DrawDonutWarnings(zones, fills, center, next, t);
            if (t >= DonutBlastAt(next)) BlastStep(entity, center, zones, fills, next++);
            yield return null;
        }
        foreach (var zone in zones) DestroyPatternObject(zone);
        foreach (var fill in fills) DestroyPatternObject(fill);
        _donutWaves = null;
    }

    private void StopDonutWaves(BaseEntity entity)
    {
        if (_donutWaves != null && entity != null) entity.StopCoroutine(_donutWaves);
        _donutWaves = null;
    }

    private void BlastStep(BaseEntity entity, Vector2 center, GameObject[] zones, GameObject[] fills, int step)
    {
        DestroyPatternObject(zones[step]);
        DestroyPatternObject(fills[step]);
        BlastDonut(entity, center, DonutRingOf(step));
    }

    // 아직 안 터진 칸의 경고를 시각 t 에 맞춘다.
    private void DrawDonutWarnings(GameObject[] zones, GameObject[] fills, Vector2 center, int next, float t)
    {
        for (int step = next; step < zones.Length; step++)
        {
            float lead = DonutLead(step);
            float left = DonutBlastAt(step) - t;
            if (left > lead) break;
            UpdateDonutWarning(ref zones[step], ref fills[step], center, DonutRingOf(step), Mathf.Clamp01(1f - left / lead), lead);
        }
    }

    private void UpdateDonutWarning(ref GameObject zone, ref GameObject fill, Vector2 center, int ring, float progress, float windup)
    {
        float inner = donutRingWidth * ring, outer = inner + donutRingWidth;
        if (zone == null)
        {
            zone = CreateFallbackCircle(center, 0f, BossTelegraph.DangerFill(0.12f));
            ShapeBand(zone, inner, outer);
            fill = CreateFallbackCircle(center, 0f, BossTelegraph.DangerFill(0.12f));
        }
        if (fill == null) return;
        var cue = PixelVectorShape.ThreatCue(progress, windup);
        var filling = fill.GetComponent<SpriteRenderer>();
        ShapeBand(fill, inner, Mathf.Lerp(inner, outer, progress), PixelVectorShape.Stroke.None); // 테두리는 칸 표시(zone) 하나만
        filling.color = BossTelegraph.DangerFill(Mathf.Lerp(0.12f, 0.4f, progress)); // 먼저 터질 칸일수록 진하다
        PixelVectorShape.SetThreatCue(filling, cue);
        PixelVectorShape.SetThreatCue(zone.GetComponent<SpriteRenderer>(), cue);
    }

    /// <summary>원 표시를 안쪽 반지름 inner, 바깥 반지름 outer 인 도넛으로 바꾼다. inner 가 0이면 꽉 찬 원.</summary>
    private static void ShapeBand(GameObject mark, float inner, float outer, PixelVectorShape.Stroke stroke = PixelVectorShape.Stroke.Highlight)
    {
        outer = Mathf.Max(outer, 0.01f);
        mark.transform.localScale = new Vector3(outer * 2f, outer * 2f, 1f);
        PixelVectorShape.SetGeometry(mark.GetComponent<SpriteRenderer>(),
            inner > 0.01f ? PixelVectorShape.Kind.Ring : PixelVectorShape.Kind.Ellipse, stroke, inner / outer);
    }

    private void BlastDonut(BaseEntity entity, Vector2 center, int ring)
    {
        float inner = donutRingWidth * ring, outer = inner + donutRingWidth;
        PolishFeedback.PlaySound(FeedbackCue.ChargeShockwave, center);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, center);
        ShakeOnce(ring % 2 == 0 ? Vector2.up : Vector2.down, donutCameraShake);

        // 칸을 따라 빙 둘러 흙이 튄다.
        float middle = (inner + outer) * 0.5f;
        int spots = Mathf.Clamp(Mathf.RoundToInt(middle * 2.5f), 6, 24);
        for (int i = 0; i < spots; i++)
        {
            float angle = (i + ring * 0.5f) * Mathf.PI * 2f / spots;
            var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            WorldSparkField.Emit(WorldSparkField.Kind.Dust, center + outward * middle, outward + Vector2.up, 3);
        }
        entity.StartCoroutine(DonutFlashRoutine(center, inner, outer));
        DealDonutDamage(entity, center, inner, outer);
    }

    // 터진 칸이 하얗게 번쩍인 뒤 바깥으로 밀려나며 사라진다.
    private IEnumerator DonutFlashRoutine(Vector2 center, float inner, float outer)
    {
        const float Duration = 0.24f;
        GameObject flash = CreateFallbackCircle(center, 0f, Color.white);
        var paint = flash.GetComponent<SpriteRenderer>();
        for (float t = 0f; t < Duration && flash != null; t += Time.deltaTime)
        {
            float p = t / Duration;
            ShapeBand(flash, Mathf.Lerp(inner, outer, p * p), outer + 0.25f * p, PixelVectorShape.Stroke.None);
            Color color = Color.Lerp(new Color(1f, 0.95f, 0.9f), BossTelegraph.DangerFill(1f), p);
            color.a = 0.85f * (1f - p);
            paint.color = color;
            yield return null;
        }
        DestroyPatternObject(flash);
    }

    /// <summary>
    /// 안쪽 반지름 inner ~ 바깥 반지름 outer 칸에 발을 딛고 있는 대상에게 한 번씩. 대시 중(Player_Dash)인 플레이어는
    /// opponentLayer 에 없어 맞지 않는다. 칸 안의 폭탄 항아리는 터진다.
    /// </summary>
    private void DealDonutDamage(BaseEntity entity, Vector2 center, float inner, float outer)
    {
        const float EdgeMargin = 0.1f; // 경계에 걸친 플레이어는 피한 것으로 봐 준다
        DealWhere(entity, center, outer, at =>
        {
            float distance = Vector2.Distance(center, at);
            return (inner <= 0f || distance >= inner + EdgeMargin) && distance <= outer - EdgeMargin;
        }, new DamageInfo(entity.Stats.ATK * donutDamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
    }
}
