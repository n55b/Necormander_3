using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// 생성된 층의 각 방 가장자리에서 실제 플레이어 대시(MeleeDodgeController → 물리)를 16방향으로 실행해
/// 벽을 넘은 착지를 찾는다. 물(Unsteppable)을 건너는 착지는 정상이다.
/// 판정: 출발 칸에서 벽 없는 Ground·물 칸만 밟아 닿을 수 없는 칸에 내렸거나, 다른 방에 내렸거나, 벽 안에서 끝났으면 실패.
/// </summary>
public static class DashWallSweep
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static List<string> Run(MapGenerator map, int maxStartsPerRoom, out int dashes)
    {
        var failures = new List<string>();
        dashes = 0;
        var ground = (Tilemap)typeof(MapGenerator).GetField("globalGroundTilemap", Any).GetValue(map);
        var wall = (Tilemap)typeof(MapGenerator).GetField("globalWallTilemap", Any).GetValue(map);
        var water = (Tilemap)typeof(MapGenerator).GetField("globalUnsteppableTilemap", Any).GetValue(map);
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var dodge = player.GetComponent<MeleeDodgeController>();
        var rb = player.GetComponent<Rigidbody2D>();
        var body = player.GetComponent<Collider2D>();
        var health = player.Stat.Health;
        var charges = typeof(MeleeDodgeController).GetField("_currentCharges", Any);
        var effect = typeof(MeleeDodgeController).GetField("dashEffectPrefab", Any);
        var step = typeof(MeleeDodgeController).GetMethod("FixedUpdate", Any);
        object savedEffect = effect.GetValue(dodge);
        string savedTag = player.tag;
        var savedMode = Physics2D.simulationMode;
        Vector2 savedPosition = rb.position;
        bool savedInvincible = health.Invincible;
        // 문 순간이동·방 입장 트리거는 Player 태그로 거른다. 대시 판정만 보도록 잠시 뗀다.
        player.tag = "Untagged";
        effect.SetValue(dodge, null);
        Physics2D.simulationMode = SimulationMode2D.Script;
        try
        {
            Vector2 size = (Vector2)body.bounds.size;
            Vector2 offset = player.transform.TransformVector(body.offset);
            // 그림을 따라 만든 벽 충돌체가 칸 일부만 덮는 벽 칸(절벽 밑단 등)은 빈 부분에 들어설 수 있다.
            var wallShape = wall.GetComponent<CompositeCollider2D>();
            bool Covered(Vector3Int c)
            {
                Vector2 center = wall.GetCellCenterWorld(c);
                float q = wall.cellSize.x * Mathf.Abs(wall.transform.lossyScale.x) * .35f;
                foreach (var o in new[] { Vector2.zero, new Vector2(-q, -q), new Vector2(q, -q), new Vector2(-q, q), new Vector2(q, q) })
                    if (wallShape == null || !wallShape.OverlapPoint(center + o)) return false;
                return true;
            }
            bool Passable(Vector3Int c) => wall.HasTile(c) ? !Covered(c) : ground.HasTile(c) || water.HasTile(c);
            foreach (var room in map.AllRooms)
            {
                var cells = ((HashSet<Vector2Int>)typeof(RoomInstance).GetField("_myTiles", Any).GetValue(room))
                    .Select(c => new Vector3Int(c.x, c.y, 0))
                    .Where(c => ground.HasTile(c) && !wall.HasTile(c))
                    .OrderBy(c => c.x).ThenBy(c => c.y).ToList();
                var starts = cells.Where(c =>
                {
                    Vector2 feet = ground.GetCellCenterWorld(c);
                    if (!SkillCombatUtil.IsSafeBoxLanding(feet, size)) return false;
                    for (int x = -4; x <= 4; x++)
                        for (int y = -4; y <= 4; y++)
                            if (!ground.HasTile(c + new Vector3Int(x, y, 0)) || wall.HasTile(c + new Vector3Int(x, y, 0))) return true;
                    return false;
                }).ToList();
                int stride = Mathf.Max(1, Mathf.CeilToInt(starts.Count / (float)Mathf.Max(1, maxStartsPerRoom)));
                for (int s = 0; s < starts.Count; s += stride)
                {
                    var origin = starts[s];
                    // 출발 칸에서 벽을 밟지 않고 닿는 칸(물 포함). 대시 최대 4.5 유닛보다 넉넉한 반경만 본다.
                    var reach = new HashSet<Vector3Int> { origin };
                    var queue = new Queue<Vector3Int>(reach);
                    while (queue.Count > 0)
                    {
                        var c = queue.Dequeue();
                        foreach (var d in new[] { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down })
                        {
                            var n = c + d;
                            if (Mathf.Abs(n.x - origin.x) > 16 || Mathf.Abs(n.y - origin.y) > 16) continue;
                            if (Passable(n) && reach.Add(n)) queue.Enqueue(n);
                        }
                    }
                    Vector2 start = ground.GetCellCenterWorld(origin);
                    for (int i = 0; i < 16; i++)
                    {
                        float angle = i * Mathf.PI / 8f;
                        var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        rb.position = start - offset;
                        player.transform.position = rb.position;
                        rb.linearVelocity = Vector2.zero;
                        Physics2D.SyncTransforms();
                        if ((s / stride + i) % 2 == 1)
                        {
                            // 절반은 가장 가까운 막힌 쪽으로 걸어 붙은 자리에서 출발한다.
                            var lean = new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right }
                                .OrderBy(d => Physics2D.BoxCast(rb.position + offset, size, 0f, d, 3f, Physics2D.GetLayerCollisionMask(Layers.Player)) is var h && h.collider != null ? h.distance : 99f).First();
                            for (int t = 0; t < 12; t++) { rb.linearVelocity = lean * 6f; Physics2D.Simulate(Time.fixedDeltaTime); }
                            rb.linearVelocity = Vector2.zero;
                        }
                        Vector2 from = rb.position + offset;
                        health.Invincible = true;
                        charges.SetValue(dodge, dodge.MaxCharges);
                        Vector2 planned = player.GetSafeDashPosition(rb.position, dir, 4.5f) + offset;
                        if (!dodge.TryDash(dir, -1f)) { failures.Add($"{room.name} {start} dir{i}: TryDash refused"); continue; }
                        for (int t = 0; t < 60 && dodge.IsDashing; t++)
                        {
                            step.Invoke(dodge, null);
                            Physics2D.Simulate(Time.fixedDeltaTime);
                        }
                        health.Invincible = true;
                        rb.linearVelocity = Vector2.zero;
                        Physics2D.Simulate(Time.fixedDeltaTime);
                        dashes++;
                        Vector2 end = rb.position + offset;
                        var endCell = ground.WorldToCell(end);
                        string problem = null;
                        if (!room.ContainsCell((Vector2Int)endCell)) problem = "left the room";
                        else if (!reach.Contains(endCell)) problem = "crossed a barrier";
                        else if (Physics2D.OverlapBox(end, size * .8f, 0f, Layers.WallMask) != null) problem = "ended inside a Wall collider";
                        if (problem == null) continue;
                        failures.Add($"{room.name} {problem}: start {from} dir {i * 22.5f}° end {end} planned {planned} " +
                            $"path [{Describe(room, ground, wall, water, from, end)}]");
                    }
                }
            }
        }
        finally
        {
            Physics2D.simulationMode = savedMode;
            effect.SetValue(dodge, savedEffect);
            player.tag = savedTag;
            Restore(player, rb, savedPosition);
            health.Invincible = savedInvincible;
        }
        return failures;
    }

    /// <summary>조사가 끝나면 플레이어를 시작 자리로 돌려 뒤의 검사가 조사 중 마지막 착지(다른 방일 수 있다)에서 시작하지 않게 한다.</summary>
    private static void Restore(PlayerController player, Rigidbody2D rb, Vector2 position)
    {
        rb.position = position;
        player.transform.position = position;
        rb.linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();
    }

    /// <summary>
    /// 벽·사물에 붙어 4방향으로 걷는 실제 이동(PlayerController.FixedUpdate → 물리)이 멈추는 곳을 찾는다.
    /// 멈춘 자리 앞이 비었으면(이음매) 또는 옆으로 slideLimit 이하만 비키면 지나갈 수 있으면(작은 돌출) 실패.
    /// 붙은 자리에서 벽을 따라 대시해도 한 칸도 못 가면 실패.
    /// </summary>
    public static List<string> Slide(MapGenerator map, int maxStartsPerRoom, float slideLimit, out int walks)
    {
        var failures = new List<string>();
        walks = 0;
        var ground = (Tilemap)typeof(MapGenerator).GetField("globalGroundTilemap", Any).GetValue(map);
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var dodge = player.GetComponent<MeleeDodgeController>();
        var rb = player.GetComponent<Rigidbody2D>();
        var body = player.GetComponent<Collider2D>();
        var health = player.Stat.Health;
        var input = typeof(PlayerController).GetField("moveInput", Any);
        var tick = typeof(PlayerController).GetMethod("FixedUpdate", Any);
        var reset = typeof(PlayerController).GetMethod("ResetLocomotion", Any);
        var charges = typeof(MeleeDodgeController).GetField("_currentCharges", Any);
        var dashTick = typeof(MeleeDodgeController).GetMethod("FixedUpdate", Any);
        var effect = typeof(MeleeDodgeController).GetField("dashEffectPrefab", Any);
        object savedEffect = effect.GetValue(dodge);
        string savedTag = player.tag;
        var savedMode = Physics2D.simulationMode;
        Vector2 savedPosition = rb.position;
        bool savedInvincible = health.Invincible;
        player.tag = "Untagged";
        effect.SetValue(dodge, null);
        Physics2D.simulationMode = SimulationMode2D.Script;
        float dt = Time.fixedDeltaTime;
        try
        {
            Vector2 size = (Vector2)body.bounds.size;
            Vector2 offset = player.transform.TransformVector(body.offset);
            int mask = Physics2D.GetLayerCollisionMask(Layers.Player);
            var axes = new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            RaycastHit2D Cast(Vector2 feet, Vector2 dir, float distance, float shrink)
            {
                foreach (var hit in Physics2D.BoxCastAll(feet, size - Vector2.one * shrink * 2f, 0f, dir, distance, mask))
                    if (!hit.collider.isTrigger && hit.collider != body) return hit;
                return default;
            }
            void Place(Vector2 feet)
            {
                rb.position = feet - offset;
                player.transform.position = rb.position;
                rb.linearVelocity = Vector2.zero;
                reset.Invoke(player, new object[] { Vector2.zero, true });
                Physics2D.SyncTransforms();
            }
            void Walk(Vector2 move, int steps)
            {
                input.SetValue(player, move);
                for (int i = 0; i < steps; i++) { tick.Invoke(player, null); Physics2D.Simulate(dt); }
                input.SetValue(player, Vector2.zero);
            }
            foreach (var room in map.AllRooms)
            {
                var cells = ((HashSet<Vector2Int>)typeof(RoomInstance).GetField("_myTiles", Any).GetValue(room))
                    .Select(c => new Vector3Int(c.x, c.y, 0)).Where(c => ground.HasTile(c))
                    .OrderBy(c => c.x).ThenBy(c => c.y).ToList();
                var starts = new List<(Vector2 feet, Vector2 into)>();
                foreach (var c in cells)
                {
                    Vector2 feet = ground.GetCellCenterWorld(c);
                    if (!SkillCombatUtil.IsSafeBoxLanding(feet, size)) continue;
                    foreach (var n in axes)
                    {
                        var hit = Cast(feet, n, .6f, .02f);
                        if (hit.collider != null) { starts.Add((feet, n)); break; }
                    }
                }
                int stride = Mathf.Max(1, Mathf.CeilToInt(starts.Count / (float)Mathf.Max(1, maxStartsPerRoom)));
                for (int s = 0; s < starts.Count; s += stride)
                {
                    var (start, into) = starts[s];
                    Place(start);
                    Walk(into, 12);
                    Vector2 flush = rb.position + offset;
                    var side = new Vector2(-into.y, into.x);
                    foreach (var along in new[] { side, -side })
                    foreach (var press in new[] { 0f, .35f })
                    {
                        walks++;
                        health.Invincible = true;
                        Place(flush);
                        Vector2 move = (along + into * press).normalized;
                        input.SetValue(player, move);
                        float best = 0f; int slow = 0; Vector2 last = flush;
                        var trail = new Queue<string>();
                        for (int i = 0; i < 45; i++)
                        {
                            tick.Invoke(player, null);
                            trail.Enqueue($"v{rb.linearVelocity}");
                            if (trail.Count > 4) trail.Dequeue();
                            Physics2D.Simulate(dt);
                            Vector2 now = rb.position + offset;
                            float progress = Vector2.Dot(now - last, along);
                            last = now;
                            if (i < 6) { best = Mathf.Max(best, progress); continue; }
                            best = Mathf.Max(best, progress);
                            slow = progress < best * .25f ? slow + 1 : 0;
                            if (slow < 5) continue; // 0.1초 넘게 앞으로 못 가면 멈춘 것(모서리 비키기는 그보다 짧다)
                            // 멈춘 자리. 벽에서 조금 떨어진 위치에서 앞을 본다.
                            Vector2 probe = now - into * .04f;
                            var ahead = Cast(probe, along, .2f, .015f);
                            string kind = null;
                            float clear = -1f;
                            if (ahead.collider == null) kind = "seam (nothing ahead)";
                            else
                            {
                                foreach (float sign in new[] { -1f, 1f })
                                    for (float d = .02f; d <= .5f && clear < 0f; d += .02f)
                                    {
                                        Vector2 shifted = probe + into * sign * d;
                                        if (Cast(probe, into * sign, d, .015f).collider != null) break;
                                        if (Cast(shifted, along, .2f, .015f).collider == null &&
                                            map.HasGroundSupport(shifted + along * .2f, size)) clear = d;
                                    }
                                // 탐침 상자는 몸보다 0.015 작고 물리 접촉 여유·비킴 단위(0.02)도 있어 필요한 비킴을 0.05쯤 적게 잰다. 한계 바로 밑은 빼고 센다.
                                if (clear >= 0f && clear + .05f <= slideLimit) kind = $"small corner ({clear:0.00} sidestep)";
                            }
                            if (kind != null)
                            {
                                var contacts = new ContactPoint2D[8];
                                int count = rb.GetContacts(contacts);
                                string touching = string.Join("+", contacts.Take(count).Select(p =>
                                    $"{Path(p.collider.transform)}[{LayerMask.LayerToName(p.collider.gameObject.layer)}] n{p.normal}"));
                                failures.Add($"{room.name} walk {along} press {press}: stalled at {now} — {kind}; last {string.Join(" ", trail)}; " +
                                    $"ahead {(ahead.collider != null ? Path(ahead.collider.transform) : "-")}; contacts {touching}");
                            }
                            break;
                        }
                        input.SetValue(player, Vector2.zero);
                    }
                    // 붙은 자리에서 벽을 따라 대시: 앞이 1.5 이상 비어 있으면 적어도 한 칸은 가야 한다.
                    foreach (var along in new[] { side, -side })
                    {
                        Place(flush);
                        // 대시는 접촉 허용치보다 얇은 턱만 무시한다(그보다 깊은 턱은 걷기만 비켜 간다).
                        var ahead = Cast(flush, along, 1.5f, SkillCombatUtil.ContactTolerance);
                        if (ahead.collider != null || !map.HasGroundSupport(flush + along * 1.5f, size)) continue;
                        health.Invincible = true;
                        charges.SetValue(dodge, dodge.MaxCharges);
                        if (!dodge.TryDash(along, -1f)) continue;
                        for (int t = 0; t < 60 && dodge.IsDashing; t++) { dashTick.Invoke(dodge, null); Physics2D.Simulate(dt); }
                        float went = Vector2.Dot(rb.position + offset - flush, along);
                        if (went < .5f)
                        {
                            Place(flush);
                            var near = Physics2D.OverlapBoxAll(flush, size + Vector2.one * .2f, 0f, mask).Where(c => c != body && !c.isTrigger)
                                .Select(c => $"{c.name}:{body.Distance(c).distance:0.0000}");
                            failures.Add($"{room.name} dash {along} from flush {flush} went only {went:0.00}; bounds {body.bounds.size.x:0.0000}x{body.bounds.size.y:0.0000}; gaps {string.Join(",", near)}; " +
                                $"safe {SkillCombatUtil.IsSafeBoxLanding(flush, size)} wallTile {map.HasWallInBounds(flush, size)} ground {map.HasGroundSupport(flush, size)}");
                        }
                    }
                }
            }
        }
        finally
        {
            input.SetValue(player, Vector2.zero);
            Physics2D.simulationMode = savedMode;
            effect.SetValue(dodge, savedEffect);
            player.tag = savedTag;
            reset.Invoke(player, new object[] { Vector2.zero, true });
            Restore(player, rb, savedPosition);
            health.Invincible = savedInvincible;
        }
        return failures;
    }

    /// <summary>
    /// 문 순간이동 판정은 벽에 뚫린 통로(입구 칸과 양옆 한 칸) 앞에서만 닿아야 한다.
    /// 통로 옆 벽에 붙어 선 자리에서 판정에 닿으면, 벽을 따라 걷거나 대시하다 옆 방으로 넘어간다.
    /// </summary>
    public static List<string> DoorReach(MapGenerator map)
    {
        var failures = new List<string>();
        var ground = (Tilemap)typeof(MapGenerator).GetField("globalGroundTilemap", Any).GetValue(map);
        var wall = (Tilemap)typeof(MapGenerator).GetField("globalWallTilemap", Any).GetValue(map);
        var player = GameManager.Instance.PLAYERCONTROLLER;
        Vector2 size = player.GetComponent<Collider2D>().bounds.size;
        foreach (var room in map.AllRooms)
            foreach (var door in room.GetComponentsInChildren<DoorController>(true))
            {
                var anchor = door.GetComponent<RoomAnchor>();
                var trigger = door.GetComponents<BoxCollider2D>().FirstOrDefault(b => b.isTrigger);
                if (anchor == null || trigger == null) continue;
                var mouth = wall.WorldToCell(anchor.transform.position);
                var side = new Vector3Int(-anchor.direction.y, anchor.direction.x, 0);
                Vector2 center = wall.GetCellCenterWorld(mouth);
                Vector2 lateral = ((Vector2)wall.GetCellCenterWorld(mouth + side) - center);
                float halfOpening = lateral.magnitude * 1.5f;
                Vector2 axis = lateral.normalized;
                float halfBox = Mathf.Abs(Vector2.Dot(size * .5f, new Vector2(Mathf.Abs(axis.x), Mathf.Abs(axis.y))));
                var bounds = trigger.bounds;
                var cell0 = ground.WorldToCell(center);
                for (int x = -10; x <= 10; x++)
                    for (int y = -10; y <= 10; y++)
                    {
                        var cell = cell0 + new Vector3Int(x, y, 0);
                        Vector2 feet = ground.GetCellCenterWorld(cell);
                        if (!room.ContainsCell((Vector2Int)cell) || !SkillCombatUtil.IsSafeBoxLanding(feet, size)) continue;
                        var box = new Bounds(new Vector3(feet.x, feet.y, bounds.center.z), new Vector3(size.x, size.y, 1f));
                        if (!box.Intersects(bounds)) continue;
                        float offset = Mathf.Abs(Vector2.Dot(feet - center, axis));
                        if (offset - halfBox < halfOpening) continue;
                        failures.Add($"{room.name} {door.name}: standing at {feet} beside the opening ({offset - halfBox:0.00} past its {halfOpening:0.00} half-width) touches the teleport trigger {bounds.min}..{bounds.max}");
                    }
            }
        return failures;
    }

    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    /// <summary>경로 위에서 처음 만난 통행 불가 칸과 그 칸에 그림이 있는 방 타일맵 이름.</summary>
    private static string Describe(RoomInstance room, Tilemap ground, Tilemap wall, Tilemap water, Vector2 from, Vector2 to)
    {
        var seen = new List<string>();
        Vector3Int last = new Vector3Int(int.MinValue, 0, 0);
        for (float d = 0; d <= 1f; d += .02f)
        {
            Vector2 p = Vector2.Lerp(from, to, d);
            var c = ground.WorldToCell(p);
            if (c == last) continue;
            last = c;
            string kind = wall.HasTile(c) ? "W" : ground.HasTile(c) ? "." : water.HasTile(c) ? "~" : "void";
            if (kind == ".") continue;
            var art = room.GetComponentsInChildren<Tilemap>(false)
                .Where(t => t.HasTile(t.WorldToCell(p))).Select(t => t.name);
            var colliders = Physics2D.OverlapPointAll(p).Where(col => !col.isTrigger)
                .Select(col => $"{col.name}/{LayerMask.LayerToName(col.gameObject.layer)}");
            seen.Add($"{c.x},{c.y}:{kind} art={string.Join("+", art)} col={string.Join("+", colliders)}");
        }
        return string.Join(" | ", seen);
    }
}
