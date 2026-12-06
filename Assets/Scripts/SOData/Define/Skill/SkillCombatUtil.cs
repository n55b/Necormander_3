using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어/미니언 스킬들이 공유하는 전투 판정·이동 유틸리티.
/// 기존에 여러 스킬 SO에 복붙돼 있던 PushEnemy / 벽 클램프 / 조준 / 이동 / 스탯 해석을 일원화한다.
/// </summary>
public static class SkillCombatUtil
{
    /// <summary>공격자 GameObject 가 적(Enemy)인지 판정한다. (CharacterStat.IsEnemy 우선, 없으면 Enemy 레이어)</summary>
    public static bool IsEnemyAttacker(GameObject attacker)
    {
        if (attacker == null) return false;
        // 첫 고리는 TryGetComponent다(에디터의 GetComponent는 없을 때 가짜 null이라 ??가 넘어가지 않는다).
        var stat = attacker.TryGetComponent(out CharacterStat own) ? own : attacker.GetComponentInParent<CharacterStat>();
        if (stat != null) return stat.IsEnemy;
        return attacker.layer == Layers.Enemy;
    }

    /// <summary>CharacterHealth 로부터 CharacterStat 을 3단 폴백으로 해석한다.</summary>
    public static CharacterStat ResolveStat(CharacterHealth health)
    {
        if (health == null) return null;
        return health.TryGetComponent(out CharacterStat own) ? own
            : health.GetComponentInParent<CharacterStat>()
            ?? health.GetComponentInChildren<CharacterStat>();
    }

    /// <summary>Collider2D 로부터 CharacterHealth 를 해석한다. (자식 우선, 없으면 부모)</summary>
    public static CharacterHealth ResolveHealth(Collider2D col)
    {
        if (col == null) return null;
        return col.GetComponentInChildren<CharacterHealth>() ?? col.GetComponentInParent<CharacterHealth>();
    }

    /// <summary>
    /// 컴포넌트가 속한 실제 캐릭터 Transform. 튜토리얼처럼 몬스터 프리팹이 방 아래에 배치돼도
    /// transform.root(=방)를 반환하지 않는다.
    /// </summary>
    public static Transform ResolveEntityTransform(Component source)
    {
        if (source == null) return null;
        var entity = source.TryGetComponent(out BaseEntity own) ? own
            : source.GetComponentInParent<BaseEntity>()
            ?? source.GetComponentInChildren<BaseEntity>();
        return entity != null ? entity.transform : source.transform;
    }

    /// <summary>
    /// fromWorld 기준 마우스 조준 방향(월드, 정규화). 포인터를 읽지 못하거나(마우스 없음·화면 밖) 포인터가 fromWorld와 겹치면
    /// Vector2.zero를 돌려준다. 호출자가 그때 쓸 방향(예: 대상 쪽)을 정한다.
    /// </summary>
    public static Vector2 GetAimDir(Vector2 fromWorld)
    {
        if (Mouse.current == null || !PixelViewport.TryPointerToWorld(Mouse.current.position.ReadValue(), out var mouse)) return Vector2.zero;
        return (mouse - fromWorld).normalized;
    }

    /// <summary>Wall 콜라이더와 타일 모두로 제동한다. 물은 이동 중 통과 가능하므로 검사하지 않는다.</summary>
    public static Vector2 ClampToWall(Vector2 from, Vector2 dir, float distance, float radius = 0.4f)
    {
        if (distance <= 0f || dir.sqrMagnitude < 0.000001f) return from;
        dir.Normalize();
        radius = Mathf.Max(0f, radius);
        float allowed = distance;
        foreach (var hit in Physics2D.CircleCastAll(from, radius, dir, distance, Layers.WallMask))
        {
            Vector2 away = from - hit.collider.ClosestPoint(from);
            if (hit.distance == 0f && away.sqrMagnitude > 0.000001f && Vector2.Dot(dir, away) >= 0f)
                continue;
            allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - 0.01f));
        }
        if (MapGenerator.Instance != null)
            allowed = Mathf.Min(allowed, MapGenerator.Instance.GetDistanceBeforeWall(from, dir, distance, radius));
        return from + dir * allowed;
    }

    /// <summary>
    /// 좌표 텔레포트(Lerp) 이동이 벽을 통과하거나 바닥 없는 곳에 착지하지 않도록 제동한 목적지를 반환한다.
    /// from→목적지 사이에 벽 콜라이더 또는 Wall 타일이 있으면 그 벽면 앞(radius 만큼 여유)에서 하드 정지한다.
    /// 벽은 맵(방)을 감싸는 경계라 무조건 막는다.
    ///
    /// Unsteppable은 뛰어넘을 수 있지만 착지점에는 Ground가 있어야 한다. Ground 아래에 물이 겹친 셀은 허용한다.
    ///
    /// 몸통 폭과 Ground 안쪽으로 보정된 최종 경로까지 검사한다.
    /// </summary>
    public static Vector2 GetSafeDestination(Vector2 from, Vector2 dir, float distance, float radius = 0.3f)
    {
        if (dir == Vector2.zero || distance <= 0f) return from;
        dir = dir.normalized;
        Vector2 allowedTarget = ClampToWall(from, dir, distance, radius);
        float allowedDistance = Vector2.Distance(from, allowedTarget);
        MapGenerator map = MapGenerator.Instance;
        if (map == null) return allowedTarget;
        // 목적지가 물 단독 셀이면 진행선 위의 가장 가까운 안전 Ground까지 착지점을 뒤로 당긴다.
        const float Step = 0.1f;
        for (float d = allowedDistance; d > 0f; d -= Step)
        {
            Vector2 candidate = from + dir * d;
            if (!map.TryGetGroundLandingPoint(candidate, radius, out Vector2 landingPoint)) continue;
            Vector2 travel = landingPoint - from;
            Vector2 checkedLanding = ClampToWall(from, travel, travel.magnitude, radius);
            if ((checkedLanding - landingPoint).sqrMagnitude < 0.000001f) return landingPoint;
        }
        return from;
    }

    /// <summary>플레이어 발 박스 기준 벽 검사. 원형 근사로 좁은 길을 막거나 모서리를 통과하지 않는다.</summary>
    public static Vector2 ClampBoxToWall(Vector2 center, Vector2 delta, Vector2 size)
    {
        float distance = delta.magnitude;
        if (distance < .00001f) return center;
        Vector2 dir = delta / distance;
        float allowed = distance;
        // 벽·사물에 기대 선 몸은 접촉 허용치만큼 파고들어 있어, 나란히 놓인 다음 충돌체의 모서리가 그만큼 앞을 막는 것처럼 보인다.
        // 그 정도 턱은 무시하고 쓸어 본다(타일 판정과 같은 허용치).
        Vector2 sweep = Vector2.Max(Vector2.zero, size - Vector2.one * ContactTolerance * 2f);
        foreach (var hit in Physics2D.BoxCastAll(center, sweep, 0f, dir, distance, Layers.WallMask))
        {
            if (hit.collider.isTrigger) continue;
            Vector2 away = center - hit.collider.ClosestPoint(center);
            if (hit.distance == 0f && away.sqrMagnitude > .000001f && Vector2.Dot(dir, away) >= 0f) continue;
            allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - .01f));
        }
        var map = MapGenerator.Instance;
        if (map != null)
        {
            // 콜라이더가 아직 합쳐지지 않은 타일도 관통하지 않는다.
            const float step = .05f;
            int steps = Mathf.CeilToInt(allowed / step);
            for (int i = 1; i <= steps; i++)
            {
                float d = Mathf.Min(i * step, allowed);
                if (!map.HasWallInBounds(center + dir * d, size)) continue;
                allowed = Mathf.Max(0f, d - step);
                break;
            }
        }
        return center + dir * allowed;
    }

    /// <summary>
    /// 물리는 벽·물가에 기대 선 몸을 약 0.005 파고든 채 둔다. 벽·물·Ground 판정은 이만큼의 겹침을 무시한다.
    /// 이보다 엄격하면 벽·물가에 붙어 선 자리가 '벽 안·물 위'로 읽혀 벽을 따라 대시가 0칸이 되고, 벽에 닿은 대시가 뒤로 튕긴다.
    /// </summary>
    public const float ContactTolerance = .01f;

    public static bool IsSafeBoxLanding(Vector2 center, Vector2 size)
    {
        var map = MapGenerator.Instance;
        if (map != null && !map.HasGroundSupport(center, size)) return false;
        Vector2 core = Vector2.Max(Vector2.zero, size - Vector2.one * ContactTolerance * 2f);
        // 대시는 폭탄 항아리를 통과하지만(충돌체가 Player_Dash 제외) 그 안에서 멈추면 걷기 레이어로 돌아올 때 밀려나므로 착지로 받지 않는다.
        foreach (var col in Physics2D.OverlapBoxAll(center, core, 0f, Layers.WallMask | Layers.UnsteppableMask | Layers.ObjectMask))
            if (!col.isTrigger && (col.gameObject.layer != Layers.ObjectLayer || TrapBombBarrel.IsPot(col))) return false;
        return true;
    }

    public static Vector2 GetSafeBoxDestination(Vector2 center, Vector2 direction, float distance, Vector2 size)
    {
        if (direction.sqrMagnitude < .000001f || distance <= 0f) return center;
        Vector2 dir = direction.normalized;
        float allowed = Vector2.Distance(center, ClampBoxToWall(center, dir * distance, size));
        // 건널 수 있으면 건너편 안쪽, 없으면 출발한 땅의 끝에서 정지한다.
        for (float d = allowed; d > 0f; d -= .025f)
        {
            Vector2 candidate = center + dir * d;
            if (IsSafeBoxLanding(candidate, size)) return candidate;
        }
        return center;
    }

    /// <summary>
    /// 이동 그래프: X=경과 시간 비율, Y=이동 거리 비율. 시작/끝과 0~1 범위를 고정하여
    /// 곡선을 편집해도 정해진 사거리 밖으로 나가지 않는다. 빈 곡선은 기존 등속 이동이다.
    /// </summary>
    public static float EvaluateMotionProgress(AnimationCurve curve, float time01)
    {
        float t = Mathf.Clamp01(time01);
        if (t <= 0f || t >= 1f || curve == null || curve.length < 2) return t;
        float value = curve.Evaluate(t);
        return float.IsNaN(value) || float.IsInfinity(value) ? t : Mathf.Clamp01(value);
    }

    /// <summary>mover 를 from→to 로 duration 동안 Lerp 이동시킨다.</summary>
    public static IEnumerator MoveOverTime(Transform mover, Vector2 from, Vector2 to, float duration)
    {
        if (duration <= 0f) { if (mover != null) mover.position = to; yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            if (mover == null) yield break;
            mover.position = Vector2.Lerp(from, to, t / duration);
            yield return null;
        }
        if (mover != null) mover.position = to;
    }

    /// <summary>
    /// 적을 pushDir 로 force 만큼 duration 동안 밀어낸다.
    /// 슈퍼아머면 아머만 깎고 종료, 아니면 벽에 클램프하며 이동.
    /// 기존 5개 스킬(Tetsuzanko/FlickerJab/GuardBreak/NeedleSobat/Leap)에 복붙돼 있던 로직을 통합한 것.
    ///
    /// applyVulnerability 인자는 삭제됐다 — 취약 시스템 자체가 없어졌다.
    /// 슈퍼아머는 여전히 밀기를 막는다(= 강인함).
    /// </summary>
    /// <summary>플레이어 진영이 적을 밀치거나 끌어당길 때 발생. 발동형 버프(투지) 등이 구독한다.</summary>
    public static event System.Action OnEnemyDisplaced;
    /// <summary>밀침/끌기가 실제로 일어났음을 알린다. 자체 이동 로직(Gather/GroundSmash)은 직접 호출한다.</summary>
    public static void NotifyEnemyDisplaced() => OnEnemyDisplaced?.Invoke();

    public static IEnumerator PushEnemy(Transform enemy, Vector2 pushDir, float force, float duration,
                                        float superArmorDamage = 30f, System.Action onWallHit = null)
    {
        if (enemy == null) yield break;

        // 넉백 경직 및 돌진/공격 인터럽트: 수동 Lerp 이동을 타므로 물리 힘은 0으로 전달(충돌 예방)
        var entity = enemy.TryGetComponent(out BaseEntity own) ? own : enemy.GetComponentInChildren<BaseEntity>();
        if (entity != null) entity.ApplyKnockback(Vector2.zero);

        var status = enemy.GetComponentInChildren<CharacterStatus>() ?? enemy.GetComponentInParent<CharacterStatus>();
        if (status != null)
        {
            if (status.HasSuperArmor) { status.DamageSuperArmor(superArmorDamage); yield break; }
        }

        NotifyEnemyDisplaced(); // 밀침 성공(슈퍼아머 제외) → 발동형 버프 트리거

        float elapsed = 0f;
        Vector2 startPos = enemy.position;
        Vector2 targetPos = startPos + pushDir * force;
        // 벽뿐 아니라 낭떠러지(Unsteppable)도 넉백을 제동한다 — 적이 못 밟는 곳으로 밀려나지 않도록.
        int obstacleMask = Layers.WallMask | Layers.UnsteppableMask;

        // 몬스터 콜라이더 크기로 충돌 반지름 산정
        var enemyCol = enemy.GetComponent<Collider2D>();
        float checkRadius = 0.3f;
        if (enemyCol != null)
        {
            if (enemyCol is CircleCollider2D circle) checkRadius = circle.radius * enemy.localScale.x;
            else checkRadius = Mathf.Max(enemyCol.bounds.extents.x, enemyCol.bounds.extents.y);
        }

        while (elapsed < duration)
        {
            if (enemy == null) yield break;
            elapsed += Time.deltaTime;
            float t = elapsed / duration;

            Vector2 nextPos = Vector2.Lerp(startPos, targetPos, t);
            Vector2 moveDir = nextPos - (Vector2)enemy.position;
            float moveDist = moveDir.magnitude;

            if (moveDist > 0.001f)
            {
                RaycastHit2D hit = Physics2D.CircleCast(enemy.position, checkRadius, moveDir.normalized, moveDist, obstacleMask);
                if (hit.collider != null)
                {
                    // 충돌 지점에서 벽 바깥 법선 방향으로 반지름+안전오차만큼 밀착
                    enemy.position = hit.point + hit.normal * (checkRadius * 1.02f);
                    onWallHit?.Invoke(); // 벽에 처박힘 → 철산고 등 추가 효과
                    yield break;
                }
                enemy.position = nextPos;
            }
            yield return null;
        }

        if (enemy != null)
        {
            Vector2 moveDir = targetPos - (Vector2)enemy.position;
            float moveDist = moveDir.magnitude;
            if (moveDist > 0.001f)
            {
                RaycastHit2D hit = Physics2D.CircleCast(enemy.position, checkRadius * 0.9f, moveDir.normalized, moveDist, obstacleMask);
                enemy.position = hit.collider != null ? (Vector2)hit.centroid : targetPos;
            }
        }
    }
}
