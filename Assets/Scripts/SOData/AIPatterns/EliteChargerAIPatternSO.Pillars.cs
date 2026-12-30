using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 해태의 기둥: 세울 자리 고르기, 세우기, 부딪혀 튕겨 나가기, 기둥 뒤 숨기.
// 인스펙터 값과 상태는 EliteChargerAIPatternSO.cs 에 모여 있다.
public partial class EliteChargerAIPatternSO
{
    // ==============================================================
    // 기둥 자리
    // ==============================================================
    private Vector2 PillarSpot(BaseEntity entity, int slot)
    {
        RoomInstance room = GetCurrentRoom(entity);
        Vector2 center = room != null ? room.WorldCenter : _arenaCenter;
        float angle = (90f - 360f / PillarSlots * slot) * Mathf.Deg2Rad;
        return center + new Vector2(Mathf.Cos(angle) * pillarRing.x, Mathf.Sin(angle) * pillarRing.y);
    }

    private bool IsStanding(int slot) => _pillars[slot] != null && !_pillars[slot].IsBroken;

    /// <summary>지금 비어 있고, 양 옆자리에도 기둥(또는 이번에 고른 자리)이 없고, 벽·장애물에 겹치지 않는 자리인가.</summary>
    private bool CanStand(BaseEntity entity, int slot, List<int> chosen)
    {
        for (int step = -1; step <= 1; step++)
        {
            int near = (slot + step + PillarSlots) % PillarSlots;
            if (IsStanding(near) || chosen.Contains(near)) return false;
        }
        return Physics2D.OverlapCircle(PillarSpot(entity, slot), pillarSpotRadius, Layers.WallObjectMask | Layers.UnsteppableMask) == null;
    }

    /// <summary>부족한 만큼만(최대 2개까지) 새 자리를 고른다.</summary>
    private List<int> PickPillarSlots(BaseEntity entity)
    {
        int missing = MaxPillars;
        for (int i = 0; i < PillarSlots; i++) if (IsStanding(i)) missing--;
        return PickPillarSlots(entity, missing);
    }

    /// <summary>지금 서 있는 기둥과 떨어진 새 자리를 count 개 고른다. 알맞은 자리가 없으면 덜 고른다.</summary>
    private List<int> PickPillarSlots(BaseEntity entity, int count)
    {
        var chosen = new List<int>();
        if (pillarPrefab == null) return chosen;
        var open = new List<int>();
        while (count-- > 0)
        {
            open.Clear();
            for (int i = 0; i < PillarSlots; i++) if (CanStand(entity, i, chosen)) open.Add(i);
            if (open.Count == 0) break;
            chosen.Add(open[Random.Range(0, open.Count)]);
        }
        return chosen;
    }

    // 붉은 원 위에서도 보이도록 한 단계 앞에 분홍 원(테두리 + 채움)을 그린다.
    private void MarkPillarSpots(BaseEntity entity, List<int> slots, List<GameObject> marks)
    {
        foreach (int slot in slots)
        {
            Vector2 spot = PillarSpot(entity, slot);
            float diameter = pillarSpotRadius * 2f;
            marks.Add(TrackPatternObject(BossTelegraph.SpawnCircle(spot, diameter, BossTelegraph.DangerOutline(0.6f), 14, "Elite_Telegraph_Pillar")));
            marks.Add(TrackPatternObject(BossTelegraph.SpawnRing(spot, diameter, BossTelegraph.DangerOutline(1f), 15, "Elite_Telegraph_Pillar", boundaryOnly: true)));
        }
    }

    private void DustAtSpots(BaseEntity entity, List<int> slots)
    {
        foreach (int slot in slots) WorldSparkField.Emit(WorldSparkField.Kind.Dust, PillarSpot(entity, slot), Vector2.up, 3);
    }

    /// <summary>고른 자리에 기둥을 세운다. 그 자리에 있던 플레이어는 밀려나고, harmful 이면 그 자리에 있던 플레이어와 해태가 pillarRiseDamage 를 받는다.</summary>
    /// <returns>플레이어가 기둥 자리에 있었는가(내려찍기 피해 대신 기둥 피해만 받는다).</returns>
    private bool RaisePillars(BaseEntity entity, List<int> slots, bool harmful)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        bool caught = false;
        foreach (int slot in slots)
        {
            Vector2 spot = PillarSpot(entity, slot);
            bool onSpot = !caught && player != null && Vector2.Distance(player.transform.position, spot) <= pillarSpotRadius;
            var pillar = Instantiate(pillarPrefab, spot, Quaternion.identity);
            _pillars[slot] = pillar;
            if (onSpot)
            {
                caught = true;
                if (harmful && player.TryGetComponent(out Collider2D playerBody))
                    BossCombat.TryDamage(playerBody, new DamageInfo(pillarRiseDamage, DamageType.Fixed, entity.gameObject, bypassGuard: true));
            }
            pillar.Rise(entity, onSpot ? player : null);

            if (harmful && Vector2.Distance(entity.transform.position, spot) <= pillarSpotRadius && entity.Stats != null && entity.Stats.Health != null)
                entity.Stats.Health.TakeDamage(new DamageInfo(pillarRiseDamage, DamageType.Fixed, pillar.gameObject));
        }
        return caught;
    }

    // --- 개전 연출: 내려찍어 3시·9시에 기둥을 세운다. 피해는 없다 ---
    private IEnumerator OpeningRoutine(BaseEntity entity)
    {
        ShowLabel(label_Opening);
        StopNavAgent(entity);
        var slots = new List<int>();
        foreach (int slot in new[] { 2, 6 }) if (CanStand(entity, slot, slots)) slots.Add(slot);
        yield return RaisePillarsHarmlessly(entity, slots, openingWindup);
    }

    // --- 광폭화 전환: 내려찍어 부족한 기둥을 채운다. 피해는 없다 ---
    private IEnumerator EnrageRoutine(BaseEntity entity)
    {
        ShowLabel(label_Enrage);
        StopNavAgent(entity);
        yield return RaisePillarsHarmlessly(entity, PickPillarSlots(entity), enrageWindup);
    }

    private IEnumerator RaisePillarsHarmlessly(BaseEntity entity, List<int> slots, float windup)
    {
        PlayState(entity, animState_Slam, windup, matchAnimSpeedToWindup);
        var marks = new List<GameObject>();
        MarkPillarSpots(entity, slots, marks);
        float nextDust = 0f;
        for (float t = 0f; t < windup; t += Time.deltaTime)
        {
            if (t >= nextDust) { nextDust += .25f; DustAtSpots(entity, slots); }
            yield return null;
        }
        foreach (var mark in marks) DestroyPatternObject(mark);
        if (entity.Stats != null && entity.Stats.IsDead) yield break;
        PlayPoundImpact(entity, poundCameraShake);
        RaisePillars(entity, slots, false);
        yield return new WaitForSeconds(poundRecovery);
    }

    /// <summary>
    /// 기둥에 부딪혀 뒤로 튕겨 나간다: 짧은 멈춤과 흔들림 → 부딪힌 자세 그대로 통통 튀며 밀려남.
    /// 튀는 것은 몸 그림뿐이고 판정은 바닥을 따라 움직인다.
    /// </summary>
    private IEnumerator BumpOffPillar(BaseEntity entity, Vector2 dir, float distance, float shake, float stop, float hop)
    {
        float duration = 0.18f + 0.08f * distance;
        if (entity.Animator != null) entity.Animator.speed = 0f;
        ShakeOnce(-dir, shake);
        if (HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(stop);
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.Hop(entity.SpriteRenderer, hop, duration);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, dir + Vector2.up, 8);
        yield return RecoilRoutine(entity, dir, distance, duration);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 5);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    // ==============================================================
    // 기둥 뒤 그늘: 해태에게서 본 각도로 정한다. 붉은 바닥(BuildPoundSectors)과 판정(BlockingPillar)이 같은 목록을 쓴다.
    // 해태는 예고 동안 움직이지 않고 기둥도 그대로라 시작할 때 한 번만 잰다.
    // ==============================================================
    private struct Shelter { public HaetaePillar Pillar; public float Angle, Half, Distance; }

    private List<Shelter> FindShelters(Vector2 center)
    {
        var shelters = new List<Shelter>();
        if (!pillarsShelter) return shelters;
        foreach (var pillar in _pillars)
        {
            if (pillar == null || pillar.IsBroken) continue;
            Vector2 offset = (Vector2)pillar.transform.position + Vector2.up * 0.3f - center; // 받침의 가운데
            float distance = offset.magnitude;
            if (distance < 0.5f) continue; // 해태와 겹친 기둥은 막아 주지 못한다
            shelters.Add(new Shelter
            {
                Pillar = pillar,
                Distance = distance,
                Angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg,
                Half = Mathf.Min(shelterMaxAngle, Mathf.Asin(Mathf.Clamp01(shelterHalfWidth / distance)) * Mathf.Rad2Deg),
            });
        }
        return shelters;
    }

    /// <summary>point 를 막아 주는 기둥. 둘이 겹쳐 막으면 해태에게 가까운(먼저 맞는) 쪽. 없으면 null.</summary>
    private static HaetaePillar BlockingPillar(List<Shelter> shelters, Vector2 center, Vector2 point, float margin)
    {
        Vector2 offset = point - center;
        float distance = offset.magnitude;
        if (distance < 0.01f) return null;
        float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
        float slack = Mathf.Asin(Mathf.Clamp01(margin / distance)) * Mathf.Rad2Deg;
        HaetaePillar best = null;
        float bestDistance = float.MaxValue;
        foreach (var shelter in shelters)
        {
            if (shelter.Pillar == null || shelter.Pillar.IsBroken || distance <= shelter.Distance || shelter.Distance >= bestDistance) continue;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, shelter.Angle)) > shelter.Half + slack) continue;
            best = shelter.Pillar;
            bestDistance = shelter.Distance;
        }
        return best;
    }

    /// <summary>각도를 그늘의 경계로 나눈 조각들(가운데 각도, 절반 각도, 닿는 거리). 그늘 쪽 조각은 기둥까지만 닿는다.</summary>
    private static List<Vector3> SplitAroundShelters(List<Shelter> shelters, float reach)
    {
        var edges = new List<float>();
        foreach (var shelter in shelters)
        {
            edges.Add(Mathf.Repeat(shelter.Angle - shelter.Half, 360f));
            edges.Add(Mathf.Repeat(shelter.Angle + shelter.Half, 360f));
        }
        edges.Sort();
        var parts = new List<Vector3>();
        for (int i = 0; i < edges.Count; i++)
        {
            float width = i + 1 < edges.Count ? edges[i + 1] - edges[i] : edges[0] + 360f - edges[i];
            if (width < 0.05f) continue;
            float middle = edges[i] + width * 0.5f;
            float limit = reach;
            foreach (var shelter in shelters)
                if (Mathf.Abs(Mathf.DeltaAngle(middle, shelter.Angle)) <= shelter.Half) limit = Mathf.Min(limit, shelter.Distance);
            parts.Add(new Vector3(middle, width * 0.5f, limit));
        }
        return parts;
    }
}
