using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

/// <summary>실제 코루틴 중단을 검사한다. 씬/프리팹/저장 데이터는 저장하지 않는다.</summary>
public static class EliteTelegraphCleanupCheck
{
    private const string Pending = "EliteTelegraphCleanupCheck.Pending";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void RunBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Pending, true);
        Resume();
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Resume()
    {
        if (!Application.isBatchMode || !SessionState.GetBool(Pending, false)) return;
        EditorApplication.playModeStateChanged -= OnPlay;
        EditorApplication.playModeStateChanged += OnPlay;
    }

    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        SessionState.EraseBool(Pending);
        EditorApplication.playModeStateChanged -= OnPlay;
        try { Run(); EditorApplication.Exit(0); }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
    }

    [MenuItem("Tools/Combat/Verify Elite Telegraph Cleanup In Play Mode")]
    public static void Run()
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode required.");
        var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        var other = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        var go = new GameObject("Elite cleanup test");
        var entity = go.AddComponent<EnemyController>();
        entity.enabled = false;
        typeof(BaseEntity).GetField("_runtimeBrain", Private).SetValue(entity, brain);
        GameObject unrelated = null;
        try
        {
            // 실제 도약 코루틴을 시작한 뒤 사망 처리와 같은 CancelAttack 경로로 중단한다.
            var routine = (IEnumerator)Call(brain, "MiniChargeStabRoutine", entity, Vector2.right, 3f, 60f, brain.miniChargeDistance);
            var coroutine = entity.StartCoroutine(routine);
            typeof(EliteChargerAIPatternSO).GetField("_basicAttackCoroutine", Private).SetValue(brain, coroutine);
            var landing = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                .Where(r => r.name == "Elite_Telegraph_Ring" || r.name == "Elite_Telegraph_Circle")
                .Select(r => r.gameObject).ToArray();
            Check(landing.Length == 2, "actual leap creates outline and fill");
            unrelated = (GameObject)Call(other, "CreateFallbackRing", Color.blue);
            entity.CancelAttack();
            Check(landing.All(o => o == null || !o.activeSelf), "death/cancel hides both leap markers immediately");
            Check(unrelated.activeSelf, "another enemy's marker is preserved");
            entity.CancelAttack();
            Check(unrelated.activeSelf, "repeated cancellation is safe");

            var donut = entity.StartCoroutine((IEnumerator)Call(brain, "Pattern3_DonutBlast", entity));
            typeof(EliteChargerAIPatternSO).GetField("_specialPatternCoroutine", Private).SetValue(brain, donut);
            var markers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                .Where(r => r.name.StartsWith("Elite_Telegraph_") && r.gameObject != unrelated)
                .Select(r => r.gameObject).ToArray();
            Check(markers.Length == 2, "donut blast shows the first zone and its fill");
            entity.CancelAttack();
            Check(markers.All(o => o == null || !o.activeSelf), "a cancelled donut blast removes its markers");

            foreach (string shape in new[] { "CreateFallbackCircle", "CreateFallbackRect", "CreateFallbackRing" })
            {
                var visual = shape == "CreateFallbackCircle"
                    ? (GameObject)Call(brain, shape, Vector2.zero, 1f, Color.red)
                    : (GameObject)Call(brain, shape, Color.red);
                brain.OnAttackCancelled(entity);
                Check(visual == null || !visual.activeSelf, shape + " is cleaned on cancellation");
            }
            var pending = (GameObject)Call(brain, "CreateFallbackRing", Color.red);
            brain.Init(entity);
            Check(!pending.activeSelf, "reinitialization cleans remaining markers");

            // 끊긴 RunSpecialPattern 은 finally 를 실행하지 않는다. 특수 간격은 취소 경로가 다시 세야 한다.
            var scheduler = (BossActionScheduler)typeof(EliteChargerAIPatternSO).GetField("_scheduler", Private).GetValue(brain);
            SetField(scheduler, "_basicPhaseStart", Time.time - 100f);
            var special = entity.StartCoroutine((IEnumerator)Call(brain, "RunSpecialPattern", entity, 1));
            typeof(EliteChargerAIPatternSO).GetField("_specialPatternCoroutine", Private).SetValue(brain, special);
            entity.CancelAttack();
            Check(!entity.IsAttacking && !scheduler.ShouldTriggerSpecial(Time.time, 1f),
                "a cancelled special pattern restarts the special interval");

            VerifySpecialPriority(entity);
            VerifyEnemyRecovery();
            var last = (GameObject)Call(brain, "CreateFallbackRing", Color.red);
            Object.DestroyImmediate(brain);
            brain = null;
            Check(last == null || !last.activeSelf, "brain destruction cleans remaining markers");
            Debug.Log("[EliteTelegraphCleanupCheck] ALL CHECKS PASSED");
        }
        finally
        {
            entity.StopAllCoroutines();
            typeof(BaseEntity).GetField("_runtimeBrain", Private).SetValue(entity, null);
            if (brain != null) Object.DestroyImmediate(brain);
            Object.DestroyImmediate(other);
            if (unrelated != null) Object.DestroyImmediate(unrelated);
            Object.DestroyImmediate(go);
        }
    }

    private static void VerifySpecialPriority(BaseEntity entity)
    {
        const string path = "Assets/SOData/Enemy/Enemy AI Patterns/Elites/ChargerElitePattern.asset";
        var asset = AssetDatabase.LoadAssetAtPath<EliteChargerAIPatternSO>(path);
        Check(asset != null, "authored elite pattern loads");
        var brain = Object.Instantiate(asset);
        var target = new GameObject("Elite action target");
        var brainField = typeof(BaseEntity).GetField("_runtimeBrain", Private);
        var previous = brainField.GetValue(entity);
        try
        {
            var stats = entity.gameObject.AddComponent<CharacterStat>();
            typeof(BaseEntity).GetField("_stats", Private).SetValue(entity, stats);
            var sprite = entity.gameObject.AddComponent<SpriteRenderer>();
            typeof(BaseEntity).GetField("_sr", Private).SetValue(entity, sprite);
            brainField.SetValue(entity, brain);
            brain.Init(entity);
            brain.showPatternLabel = false;
            brain.pillarPrefab = null; // 개전 연출(기둥 세우기)을 건너뛰고 첫 판단부터 본다
            brain.specialPatternInterval = 60f;
            entity.Target = target.transform;
            target.transform.position = Vector3.right * (stats.ATKRANGE + 1f);
            // T19 A-126: 엘리트 방은 스폰·Init 뒤에 무작위 적에게 슈퍼아머 100 을 건다(EliteRoomEvent → NormalRoomEvent.ApplySuperArmor).
            // 엘리트의 첫 Execute 가 그 위에 superArmorGauge(999999)를 다시 써야 엘리트 슈퍼아머가 부서지지 않는다(Init 으로 옮기면 순서가 뒤집힌다).
            if (stats.Status == null) stats.Setup(); // AddComponent 로 붙인 스탯은 BaseEntity.Awake 의 Setup 을 거치지 않았다
            stats.Status.ApplySuperArmor(100f);
            brain.Execute(entity);
            Check(stats.Status.SuperArmorGauge == brain.superArmorGauge,
                $"the elite's first Execute raises the room's super armor 100 to its own gauge (got {stats.Status.SuperArmorGauge})");
            Check(entity.CurrentState == AIState.Follow, "elite chases outside basic attack range");

            target.transform.position = Vector3.right * .5f;
            entity.AtkTimer = stats.AttackInterval;
            brain.specialPatternInterval = 0f;
            brain.Execute(entity);
            Check(typeof(EliteChargerAIPatternSO).GetField("_specialPatternCoroutine", Private).GetValue(brain) != null
                && typeof(EliteChargerAIPatternSO).GetField("_basicAttackCoroutine", Private).GetValue(brain) == null
                && entity.AtkTimer == stats.AttackInterval, "scheduled special wins and leaves the basic timer intact");
        }
        finally
        {
            entity.CancelAttack();
            brainField.SetValue(entity, previous);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(brain);
        }
    }

    /// <summary>
    /// 공격이 끊긴 일반 적이 다시 움직이고, 얼린 적이 때리지 않고, 원거리 적이 사격 뒤 물러나는지
    /// 실제 NavMesh(2D 평면, 10x10)와 에이전트로 본다. 검사가 Update·OnFollow 를 직접 부르고 프레임은 진행하지 않는다.
    /// </summary>
    private static void VerifyEnemyRecovery()
    {
        var origin = new Vector3(5000f, 5000f, 0f);
        var sources = new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(10f, .1f, 10f),
                transform = Matrix4x4.TRS(new Vector3(0f, -.05f, 0f), Quaternion.identity, Vector3.one), area = 0 } };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Vector3.zero, new Vector3(20f, 20f, 20f)), Vector3.zero, Quaternion.identity);
        Check(data != null, "test NavMesh builds");
        var navMesh = NavMesh.AddNavMeshData(data, origin, Quaternion.Euler(-90f, 0f, 0f));
        var spawned = new List<Object>();
        try
        {
            // 돌진 중 피격: 돌진이 끈 에이전트를 취소 경로가 다시 켠다.
            var charger = ScriptableObject.CreateInstance<ChargerAIPatternSO>();
            spawned.Add(charger);
            SetField(charger, "windupTime", 0f); // 조준 없이 첫 프레임에 돌진한다
            SetField(charger, "showHeadIndicator", false);
            var dasher = SpawnEnemy("Charger cancel test", origin + Vector3.left * 2f, charger, spawned);
            var dashAgent = dasher.GetComponent<NavMeshAgent>();
            Check(dashAgent.isOnNavMesh, "test agent stands on the NavMesh");
            dasher.ActiveAttackCoroutine = dasher.StartCoroutine((IEnumerator)Call(charger, "AttackRoutine", dasher));
            Check(dasher.IsAttacking && !dashAgent.enabled, "a charge turns its agent off");
            dasher.CancelAttack();
            Check(dashAgent.enabled && dashAgent.isOnNavMesh && !dashAgent.isStopped
                && dasher.GetComponent<Rigidbody2D>().linearVelocity == Vector2.zero,
                "a charge cancelled by a hit re-enables the agent and stops the slide");
            dasher.ApplyKnockback(Vector2.right);
            Check(!dashAgent.enabled, "knockback keeps the agent off until it ends");
            dasher.CancelAttack();
            Check(!dashAgent.enabled, "a cancel during knockback leaves the agent to the knockback timer");

            // 경직 없이 건 빙결: 선딜 중인 공격이 끊겨 타격이 나가지 않는다.
            var melee = ScriptableObject.CreateInstance<BaseAIPatternSO>();
            spawned.Add(melee);
            var frozen = SpawnEnemy("Freeze cancel test", origin + Vector3.up * 2f, melee, spawned);
            frozen.IsAttacking = true;
            frozen.ActiveAttackCoroutine = frozen.StartCoroutine((IEnumerator)Call(melee, "AttackRoutine", frozen));
            frozen.Stats.Status.ApplyStatus(StatusType.Freeze, 1f);
            Check(frozen.IsAttacking && frozen.Stats.Status.IsActionBlocked, "freeze lands during the windup");
            Call(frozen, "Update");
            Check(!frozen.IsAttacking && frozen.ActiveAttackCoroutine == null,
                "freezing an enemy during its windup cancels the attack so it deals no damage");

            // 원거리 적: 추격 경로가 남은 채 사격하면 그 경로를 후퇴로 읽지 않고 물러난다.
            var ranged = ScriptableObject.CreateInstance<BaseAIPatternSO>();
            spawned.Add(ranged);
            SetField(ranged, "rangedFleeThreshold", 0f); // 사거리와 무관하게 원거리 규칙을 쓴다
            var archer = SpawnEnemy("Ranged retreat test", origin, ranged, spawned);
            var archerAgent = archer.GetComponent<NavMeshAgent>();
            var target = new GameObject("Ranged retreat target");
            spawned.Add(target);
            target.transform.position = origin + Vector3.right * 2f;
            archer.Target = target.transform;
            archer.AtkTimer = archer.Stats.AttackInterval;
            Call(ranged, "OnFollow", archer);
            Check(Vector2.Distance(archerAgent.destination, target.transform.position) < .1f, "a loaded ranged enemy chases the player");
            archer.AtkTimer = 0f; // 방금 쐈다
            Call(ranged, "OnFollow", archer);
            // 판정은 브레인 상태로 본다: 후퇴를 시작하면 추격 경로 표시(_chasePathTarget)를 지운다. 옛 코드는 남은 추격 경로를
            // 후퇴 진행으로 읽어(ContinueRetreat) 표시가 남는다. agent.destination 은 같은 프레임의 경로 요청 처리 시점에 따라 달라 쓰지 않는다.
            Check(ranged.GetType().GetField("_chasePathTarget", Private).GetValue(ranged) == null,
                "a ranged enemy that just fired retreats instead of finishing its chase path (destination " + archerAgent.destination + ")");

            VerifyAttackSound(origin + Vector3.down * 2f, spawned);
            VerifyRangedLane(origin + new Vector3(-4.5f, -4.5f, 0f)); // 합성 NavMesh(±5) 구석: 레인(→ +2)에 다른 검사 물체가 없다
            VerifyMiniCharge(origin + new Vector3(-3f, -3f, 0f), spawned);
            VerifyEliteChaseThrottle(origin, spawned);
            VerifyChargeEnds(origin);
            VerifyDonutDamage(origin);
            VerifyFury(origin);
            VerifyFuryCamera(origin);
            VerifyEnragedCharge(origin);
            VerifyDonutParry(origin);
            VerifyEnrageCharge(origin);
            VerifyCoreOrder();
            VerifyWallPin(origin);
            VerifyWallGraze(origin);
            VerifyHitWatch(origin);

            // 사망: 브레인은 멈추고, 취소 경로도 시체의 에이전트를 켜지 않는다.
            SetField(archer.Stats.Health, "isDead", true);
            archer.enabled = true;
            bool runs = (bool)Call(archer, "CanExecuteAI");
            archer.enabled = false;
            Check(!runs, "a dead enemy never runs its brain");
            archerAgent.enabled = false;
            archer.CancelAttack();
            Check(!archerAgent.enabled, "a dead enemy's agent stays off when its attack is cancelled");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
            navMesh.Remove();
            Object.DestroyImmediate(data);
        }
    }

    /// <summary>
    /// X19-2·X16-4c: 엘리트 도약 찍기. 체공 중에는 에이전트를 꺼서(켜 두면 착지 뒤 옛 자리로 튄다) Transform 이 몸을 옮기고,
    /// 끊기면 CancelAttack 이, 끝까지 가면 루틴이 에이전트를 NavMesh 위에 다시 켠다. 착지점은 벽 앞이고,
    /// 프리팹 없는 기본 판정에도 콜라이더가 있어야 피해가 난다. 체공 시간 0 으로 돌려 프레임 진행 없이 끝까지 본다.
    /// </summary>
    private static void VerifyMiniCharge(Vector3 start, List<Object> spawned)
    {
        // 착지점은 SkillCombatUtil.GetSafeDestination을 거치는데, 맵 생성기가 있으면 Ground 타일을 요구한다.
        // 합성 NavMesh·벽이 세상의 전부인 빈 씬(RunBatch)에서만 의미가 있으므로, 실제 던전 씬에서 메뉴로 돌리면 건너뛴다.
        if (MapGenerator.Instance != null)
        {
            Debug.Log("[EliteTelegraphCleanupCheck] NOTE: MapGenerator가 있는 씬이라 도약 찍기 검사를 건너뜀(빈 씬 RunBatch에서 확인).");
            return;
        }
        var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        spawned.Add(brain);
        brain.stabHitboxPrefab = null;
        var elite = SpawnEnemy("Elite leap test", start, brain, spawned);
        var agent = elite.GetComponent<NavMeshAgent>();
        var wall = new GameObject("Elite leap wall") { layer = Layers.Wall };
        spawned.Add(wall);
        wall.transform.position = start + Vector3.right * 2.5f;
        var wallBox = wall.AddComponent<BoxCollider2D>();
        wallBox.size = new Vector2(.2f, 4f);
        Physics2D.SyncTransforms();

        // 체공 중 피격: 꺼 둔 에이전트를 취소 경로가 켠다.
        elite.IsAttacking = true;
        var flight = elite.StartCoroutine((IEnumerator)Call(brain, "MiniChargeStabRoutine", elite, Vector2.right, 3f, 60f, brain.miniChargeDistance));
        SetField(brain, "_basicAttackCoroutine", flight);
        Check(!agent.enabled, "the elite leap turns its agent off during the flight");
        elite.CancelAttack();
        Check(agent.enabled && agent.isOnNavMesh, "a leap cancelled mid-air re-enables the agent on the NavMesh");

        elite.transform.position = start;
        agent.Warp(start);
        var land = (Vector2)Call(brain, "ResolveLandingPoint", elite, (Vector2)start, Vector2.right, brain.miniChargeDistance);
        Check(land.x + brain.miniChargeCheckRadius <= wallBox.bounds.min.x + .01f && land.x > start.x,
            $"the leap lands short of the wall (landing {land.x - start.x:0.00} from start, wall face {wallBox.bounds.min.x - start.x:0.00})");

        var leap = (IEnumerator)Call(brain, "MiniChargeStabRoutine", elite, Vector2.right, 3f, 0f, brain.miniChargeDistance);
        for (int i = 0; i < 16 && leap.MoveNext(); i++) { } // WaitForSeconds 는 수동 진행에서 건너뛴다
        Check(Vector2.Distance(elite.transform.position, land) < .05f, "the elite lands on the telegraphed point");
        Check(agent.enabled && agent.isOnNavMesh && !agent.hasPath, "a finished leap restores a stopped agent with no stale path");

        var hitbox = Object.FindObjectsByType<BaseHitBox>(FindObjectsSortMode.None)
            .FirstOrDefault(h => h.name == "Elite_Telegraph_Circle" && Vector2.Distance(h.transform.position, land) < .01f);
        Check(hitbox != null, "the leap spawns its fallback hitbox at the landing point");
        Check(hitbox.TryGetComponent(out CircleCollider2D circle) && circle.isTrigger && Mathf.Approximately(circle.radius, .5f),
            "the fallback leap hitbox has a radius-0.5 trigger collider so it can deal damage");
        brain.OnAttackCancelled(elite);
    }

    /// <summary>
    /// T19 A-125: 엘리트 추격도 일반 적과 같은 경로 갱신 간격(BaseAIPatternSO.chasePathRefreshInterval)을 쓴다. 옛 코드는 매 프레임
    /// SetDestination 을 불렀다. 검사는 프레임을 진행하지 않아 Time.time 이 같으므로, 대상이 2 움직여도 두 번째 요청은 건너뛰어
    /// 기록된 목적지(_chaseDestination)가 첫 요청 그대로여야 한다.
    /// </summary>
    private static void VerifyEliteChaseThrottle(Vector3 origin, List<Object> spawned)
    {
        var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        spawned.Add(brain);
        var elite = SpawnEnemy("Elite chase throttle test", origin + new Vector3(3f, -1f, 0f), brain, spawned);
        brain.Init(elite);
        var target = new GameObject("Elite chase target");
        spawned.Add(target);
        target.transform.position = origin + new Vector3(-3f, -1f, 0f);
        elite.Target = target.transform;
        var destination = typeof(BaseAIPatternSO).GetField("_chaseDestination", Private);
        Vector3 first = target.transform.position;
        Call(brain, "Chase", elite);
        Check(((Vector3)destination.GetValue(brain) - first).sqrMagnitude < .0001f, "elite chase requests a path to its target");
        target.transform.position += Vector3.up * 2f;
        Call(brain, "Chase", elite);
        Check(((Vector3)destination.GetValue(brain) - first).sqrMagnitude < .0001f,
            "elite chase re-paths at most once per refresh interval");
    }

    private enum ChargeLane { Wall, Player, DashingPlayer, Empty }

    /// <summary>
    /// T19: 돌진이 끝나는 모습의 특성 기록. 해태의 박치기와 심판의 돌진을 벽 앞·플레이어 앞·대시 중인 플레이어·빈 길에서,
    /// 일반 차저를 빈 길에서 프레임 진행 없이 민다. 물리가 돌지 않으니 처음 MoveSteps 걸음은 검사가 몸을 손으로 옮기고 그 뒤엔 세워 둔다
    /// (빈 길 = 막힘, 정지 감지가 끝낸다). 두 돌진의 반동은 다르다(박치기 0, 심판 0.15). 끝 모습이
    /// 0.05 안에서 같아야 한다. 심판의 돌진은 플레이어를 맞힐 때만 기절이 없다(빗나감 = 회피 보상).
    /// </summary>
    private static void VerifyChargeEnds(Vector3 origin)
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            Debug.Log("[EliteTelegraphCleanupCheck] NOTE: time is paused, charge end checks skipped");
            return;
        }
        const int MoveSteps = 3;
        int stallLimit = MoveSteps + Mathf.CeilToInt(ChargeStallDetector.StallGrace / dt) + 2;
        var dir = Vector2.left;
        foreach (bool strong in new[] { false, true })
            foreach (ChargeLane lane in Enum.GetValues(typeof(ChargeLane)))
            {
                string label = (strong ? "aimed charge" : "normal charge") + " / " + lane;
                var local = new List<Object>();
                try
                {
                    var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
                    local.Add(brain);
                    brain.normalChargeMinDistance = brain.normalChargeMaxDistance = 1000f; // 시간 초과가 막힘보다 한참 뒤라 끝난 이유가 갈린다
                    SetField(brain, "wallChargeMaxDuration", 200f * dt);
                    Vector3 start = origin + new Vector3(3f, 3f, 0f);
                    var elite = SpawnEnemy("Elite charge " + label, start, brain, local);
                    SetField(elite.Stats, "baseMoveSpeed", .5f); // 한 걸음을 작게: 합성 NavMesh(±5) 안에 머문다
                    elite.gameObject.AddComponent<CircleCollider2D>().radius = .5f; // 벽은 몸 콜라이더 캐스트로 본다
                    var aim = new GameObject("Elite charge aim");
                    local.Add(aim);
                    aim.transform.position = start + (Vector3)dir * 4f;
                    elite.Target = aim.transform; // 심판의 돌진은 조준 방향(GetAimDir)으로 나간다

                    int damage = 0;
                    if (lane == ChargeLane.Wall)
                    {
                        var wall = new GameObject("Elite charge wall") { layer = Layers.Wall };
                        local.Add(wall);
                        wall.transform.position = start + (Vector3)dir * .7f; // 몸(반경 0.5) 앞 0.1
                        wall.AddComponent<BoxCollider2D>().size = new Vector2(.2f, 3f);
                    }
                    else if (lane != ChargeLane.Empty)
                    {
                        var player = SpawnEnemy("Elite charge player", start + (Vector3)dir, null, local);
                        player.gameObject.layer = lane == ChargeLane.Player ? Layers.Player : Layers.PlayerDash;
                        player.gameObject.AddComponent<CircleCollider2D>().radius = .3f;
                        player.Stats.Health.OnIncomingDamage += _ => damage++; // BossCombat 관문(대시·무적)을 지나 TakeDamage 에 닿은 횟수
                    }
                    Physics2D.SyncTransforms();

                    var routine = strong
                        ? (IEnumerator)Call(brain, "AimedCharge", elite, 0f, true, true)
                        : (IEnumerator)Call(brain, "NormalChargeRoutine", elite, dir, 0f);
                    var frames = new Stack<IEnumerator>();
                    frames.Push(routine);
                    float step = elite.Stats.MOVESPEED * (strong ? brain.chargeSpeedMultiplier : brain.normalChargeSpeedMultiplier) * dt;
                    int frame = 0;
                    bool running;
                    while ((running = Step(frames)) && frame < stallLimit + 10)
                    {
                        frame++;
                        if (frame > MoveSteps) continue;
                        elite.transform.position += (Vector3)(dir * step);
                        Physics2D.SyncTransforms();
                    }

                    bool blocked = lane == ChargeLane.Wall || lane == ChargeLane.Player;
                    Check(!running && (blocked ? frame == 0 : frame >= MoveSteps && frame <= stallLimit),
                        $"{label} ends {(blocked ? "on the first frame" : "by the stall detector")} (frame {frame}, running {running})");
                    float pushback = strong && blocked ? .15f : 0f;
                    Vector2 expected = (Vector2)start + dir * (blocked ? -pushback : MoveSteps * step);
                    Check(Vector2.Distance(elite.transform.position, expected) < .05f,
                        $"{label} stops at {expected - (Vector2)start} from its start (got {(Vector2)elite.transform.position - (Vector2)start})");
                    Check(damage == (lane == ChargeLane.Player ? 1 : 0), $"{label} damages the player {damage} times");
                    bool stunned = elite.Stats.Status.HasStatus(StatusType.Stun);
                    Check(stunned == (strong && lane != ChargeLane.Player), $"{label} stun {stunned}");
                }
                finally
                {
                    foreach (var obj in local)
                        if (obj != null) Object.DestroyImmediate(obj);
                }
            }

        // 일반 차저도 같은 정지 감지를 쓴다: 막히면 곧바로 끝나고 자초한 기절(1.5초)이 붙는다.
        var spawned = new List<Object>();
        try
        {
            var charger = ScriptableObject.CreateInstance<ChargerAIPatternSO>();
            spawned.Add(charger);
            SetField(charger, "windupTime", 0f); // 조준 없이 첫 프레임에 오른쪽으로 돌진한다
            SetField(charger, "showHeadIndicator", false);
            SetField(charger, "maxChargeDuration", 200f * dt);
            var dasher = SpawnEnemy("Charger stall test", origin + new Vector3(-3f, 3f, 0f), charger, spawned);
            SetField(dasher.Stats, "baseMoveSpeed", .5f);
            var frames = new Stack<IEnumerator>();
            frames.Push((IEnumerator)Call(charger, "AttackRoutine", dasher));
            float step = dasher.Stats.MOVESPEED * (float)charger.GetType().GetField("chargeSpeedMultiplier", Private).GetValue(charger) * dt;
            int frame = 0;
            bool running;
            while ((running = Step(frames)) && frame < stallLimit + 10)
            {
                frame++;
                if (frame <= MoveSteps) dasher.transform.position += Vector3.right * step;
            }
            Check(!running && frame >= MoveSteps && frame <= stallLimit && dasher.Stats.Status.HasStatus(StatusType.Stun),
                $"a stalled charger charge ends and stuns itself (frame {frame}, running {running})");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    /// <summary>
    /// 해태의 분노: 돌진이 벽에 박힐 때마다 쌓이고 두 번째에 기절 없이 발동한다. 광폭화 연속 돌진은 벽에 박히면 기절 없이 이어진다.
    /// 하늘에 있는 동안은 무적·충돌 없음이고, 중간에 끊겨도 모두 돌아온다.
    /// </summary>
    private static void VerifyFury(Vector3 origin)
    {
        var spawned = new List<Object>();
        try
        {
            var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
            spawned.Add(brain);
            Vector3 start = origin + new Vector3(3f, 3f, 0f);
            var elite = SpawnEnemy("Fury elite", start, brain, spawned);
            var body = elite.gameObject.AddComponent<CircleCollider2D>();
            body.radius = .5f;
            typeof(BaseEntity).GetField("_sr", Private).SetValue(elite, elite.gameObject.AddComponent<SpriteRenderer>());
            var aim = new GameObject("Fury aim");
            spawned.Add(aim);
            aim.transform.position = start + Vector3.left * 4f;
            elite.Target = aim.transform;
            var wall = new GameObject("Fury wall") { layer = Layers.Wall };
            spawned.Add(wall);
            wall.transform.position = start + Vector3.left * .7f;
            wall.AddComponent<BoxCollider2D>().size = new Vector2(.2f, 3f);

            bool Charge(bool last)
            {
                elite.transform.position = start;
                elite.Stats.Status.RemoveStatus(StatusType.Stun);
                Physics2D.SyncTransforms();
                var frames = new Stack<IEnumerator>();
                frames.Push((IEnumerator)Call(brain, "AimedCharge", elite, 0f, last, true));
                for (int i = 0; i < 30 && Step(frames); i++) { }
                return elite.Stats.Status.HasStatus(StatusType.Stun);
            }
            object Field(string name) => typeof(EliteChargerAIPatternSO).GetField(name, Private).GetValue(brain);

            // 벽이 바로 앞이라 거의 못 달린 돌진은 세지 않는다. 기절과 연속 돌진은 그대로다.
            Check(Charge(true) && !(bool)Field("_furyNow") && (int)Field("_furyCount") == 0, "a charge blocked on the spot stuns but does not feed the fury");
            Check(!Charge(false) && (bool)Field("_chargeAgain") && (int)Field("_furyCount") == 0, "an enraged charge blocked on the spot chains without feeding the fury");

            // 벽까지 3.9(몸 앞면 기준)를 달린 돌진은 센다. 물리가 돌지 않으니 검사가 몸을 옮긴다.
            wall.transform.position = start + Vector3.left * 4.5f;
            elite.transform.position = start;
            elite.Stats.Status.RemoveStatus(StatusType.Stun);
            Physics2D.SyncTransforms();
            var run = new Stack<IEnumerator>();
            run.Push((IEnumerator)Call(brain, "AimedCharge", elite, 0f, true, true));
            for (int i = 0; i < 60 && Step(run); i++)
            {
                elite.transform.position += Vector3.left * .5f;
                Physics2D.SyncTransforms();
            }
            Check((int)Field("_furyCount") == 1 && (float)Field("_chargeRun") >= brain.furyMinRun, $"a charge that ran {Field("_chargeRun")} into a wall feeds the fury");
            SetField(brain, "_furyCount", 0);

            // 벽에 붙어 있으면 돌진 전에 물러난다. 뒤에도 벽이 있으면 그 앞에서 멈춘다.
            Vector3 corner = origin + new Vector3(-3f, 3f, 0f);
            aim.transform.position = corner + Vector3.left * 4f;
            wall.transform.position = corner + Vector3.left * .7f;
            float BackOff()
            {
                elite.transform.position = corner;
                Physics2D.SyncTransforms();
                var frames = new Stack<IEnumerator>();
                frames.Push((IEnumerator)Call(brain, "BackOffFromWall", elite));
                for (int i = 0; i < 5000 && Step(frames); i++) { }
                return elite.transform.position.x - corner.x;
            }
            float moved = BackOff();
            Check(Mathf.Abs(moved - (brain.chargeRunway - .1f)) < .3f, $"an elite against a wall backs off to make room for its charge (moved {moved:0.00})");
            Check(elite.GetComponent<NavMeshAgent>().enabled, "backing off restores the agent");
            var back = new GameObject("Fury back wall") { layer = Layers.Wall };
            spawned.Add(back);
            back.transform.position = corner + Vector3.right * 2.6f;
            back.AddComponent<BoxCollider2D>().size = new Vector2(.2f, 20f);
            moved = BackOff();
            Check(moved > .5f && moved <= 2.01f, $"backing off stops before the wall behind (moved {moved:0.00})");
            Object.DestroyImmediate(back);
            aim.transform.position = start + Vector3.left * 4f;
            wall.transform.position = start + Vector3.left * .7f;
            brain.furyMinRun = 0f; // 아래는 몇 번 박히면 발동하는지만 본다

            Check(Charge(true) && !(bool)Field("_furyNow") && (int)Field("_furyCount") == 1, "the first wall hit stuns and counts once");
            Check(!Charge(true) && (bool)Field("_furyNow") && (int)Field("_furyCount") == 0, "the second wall hit starts the fury without a stun and clears the count");
            Check(!Charge(false) && (bool)Field("_chargeAgain"), "an enraged charge that hits a wall chains into the next one without a stun");

            elite.IsAttacking = true;
            var fury = elite.StartCoroutine((IEnumerator)Call(brain, "FuryRoutine", elite));
            SetField(brain, "_specialPatternCoroutine", fury);
            Check(elite.Stats.Health.Invincible && !body.enabled, "the fury leap is invulnerable and has no collision");
            elite.CancelAttack();
            Check(!elite.Stats.Health.Invincible && body.enabled, "a cancelled fury restores damage and collision");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    /// <summary>
    /// 해태의 분노 카메라: 물러났다가 원래 화면으로 정확히 돌아오고, 공용 카메라의 값은 바꾸지 않는다.
    /// 분노가 끊기거나 아무도 돌려놓지 않아도 스스로 돌아온다.
    /// </summary>
    private static void VerifyFuryCamera(Vector3 origin)
    {
        var view = new GameObject("Fury view") { transform = { position = origin + Vector3.back * 10f } };
        var rigObject = new GameObject("Fury rig") { transform = { position = origin + new Vector3(3f, 2f, -10f) } };
        HaetaeFuryCamera shot = null;
        EliteChargerAIPatternSO brain = null;
        var spawned = new List<Object>();
        try
        {
            var camera = view.AddComponent<Camera>();
            camera.orthographic = true;
            var director = view.AddComponent<CinemachineBrain>();
            var rig = rigObject.AddComponent<CinemachineCamera>();
            var lens = rig.Lens;
            lens.OrthographicSize = 5.625f;
            rig.Lens = lens;
            rig.UpdateCameraState(Vector3.up, -1f);
            director.ManualUpdate();
            Vector3 home = view.transform.position;
            float homeSize = camera.orthographicSize;
            Check(Mathf.Abs(homeSize - 5.625f) < .001f, "the camera check starts from the shared camera");

            var play = typeof(HaetaeFuryCamera).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(m => m.Name == "Play");
            HaetaeFuryCamera Play(Vector2 floor, float maxSize) => (HaetaeFuryCamera)play.Invoke(null, new object[]
                { director, rig, new Bounds(origin, floor), maxSize, .25f, .4f, 3f });
            void Tick(float seconds) { Call(shot, "Tick", seconds); director.ManualUpdate(); }
            bool Home() => Vector3.Distance(view.transform.position, home) < .001f && Mathf.Abs(camera.orthographicSize - homeSize) < .001f;

            Check(Play(new Vector2(16f, 9f), 10f) == null, "a room that already fits the screen is not zoomed");

            shot = Play(new Vector2(28f, 18f), 10f);
            director.ManualUpdate();
            Check(Home(), "the fury camera starts exactly from the current view");
            Tick(.25f);
            Check(Mathf.Abs(camera.orthographicSize - 9f) < .01f && Vector2.Distance(view.transform.position, origin) < .01f,
                "the fury camera shows the whole floor (" + camera.orthographicSize + ")");
            shot.Return();
            Tick(.2f);
            Check(camera.orthographicSize > homeSize + .5f && camera.orthographicSize < 8.5f, "the fury camera eases back");
            Tick(.21f);
            Check(Home(), "the fury camera returns exactly to the shared view");
            Object.DestroyImmediate(shot.gameObject);

            shot = Play(new Vector2(60f, 40f), 10f);
            Tick(.25f);
            Check(Mathf.Abs(camera.orthographicSize - 10f) < .01f, "the fury camera never zooms past its limit");
            Tick(3f);
            Tick(.5f);
            Check(Home(), "a fury camera nobody returns comes back by itself");
            Object.DestroyImmediate(shot.gameObject);

            shot = Play(new Vector2(28f, 18f), 10f);
            Tick(.25f);
            Object.DestroyImmediate(shot.gameObject);
            director.ManualUpdate();
            Check(Home(), "destroying the fury camera restores the shared view at once");

            brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
            var elite = SpawnEnemy("Fury camera elite", origin, brain, spawned);
            Call(brain, "BeginAirborne", elite);
            shot = Play(new Vector2(28f, 18f), 10f);
            SetField(brain, "_furyCamera", shot);
            Tick(.25f);
            elite.CancelAttack();
            Tick(.41f);
            Check(Home(), "a cancelled fury returns the camera");
            Check(rig.Lens.OrthographicSize == 5.625f && rig.transform.position == origin + new Vector3(3f, 2f, -10f),
                "the shared camera itself is never changed");
        }
        finally
        {
            if (shot != null) Object.DestroyImmediate(shot.gameObject);
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
            if (brain != null) Object.DestroyImmediate(brain);
            Object.DestroyImmediate(view);
            Object.DestroyImmediate(rigObject);
        }
    }

    /// <summary>
    /// 광폭화 연속 돌진: 스왑으로 끊을 수 있는 것은 한 번뿐이고 순서는 확률로 정한다. 붉은 돌진은 스왑해도 끊기지 않고,
    /// 어느 쪽이든 벽에 박히면 분노가 쌓여 두 번이면 바로 발동한다.
    /// </summary>
    private static void VerifyEnragedCharge(Vector3 origin)
    {
        foreach (bool redFirst in new[] { true, false })
        foreach (bool swap in new[] { false, true })
        {
            var spawned = new List<Object>();
            try
            {
                string label = (redFirst ? "red-first" : "cyan-first") + (swap ? " with a swap: " : ": ");
                var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
                spawned.Add(brain);
                brain.enragedRedFirstChance = redFirst ? 1f : 0f;
                brain.chargeWindup = brain.enragedChargeWindup = .0001f;
                brain.chargeRunway = 0f;
                brain.furyMinRun = 0f;
                SetField(brain, "_enraged", true);
                Vector3 start = origin + new Vector3(3f, 3f, 0f);
                var elite = SpawnEnemy("Enraged elite", start, brain, spawned);
                elite.gameObject.AddComponent<CircleCollider2D>().radius = .5f;
                typeof(BaseEntity).GetField("_sr", Private).SetValue(elite, elite.gameObject.AddComponent<SpriteRenderer>());
                var aim = new GameObject("Enraged aim");
                spawned.Add(aim);
                aim.transform.position = start + Vector3.left * 4f;
                elite.Target = aim.transform;
                var wall = new GameObject("Enraged wall") { layer = Layers.Wall };
                spawned.Add(wall);
                wall.transform.position = start + Vector3.left * .7f;
                wall.AddComponent<BoxCollider2D>().size = new Vector2(.2f, 3f);
                var playerObject = new GameObject("Enraged player"); // 깨어나지 않게 끈 채로 붙인다. 이벤트를 부를 때만 쓴다
                spawned.Add(playerObject);
                playerObject.SetActive(false);
                playerObject.transform.position = start;
                var player = playerObject.AddComponent<PlayerSkillController>();
                void Swap() => ((Action<PlayerSkillController>)typeof(PlayerSkillController)
                    .GetField("Swapped", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))?.Invoke(player);
                object Field(string name) => typeof(EliteChargerAIPatternSO).GetField(name, Private).GetValue(brain);
                var parry = (ParryWindow)Field("_parry");

                Physics2D.SyncTransforms();
                var frames = new Stack<IEnumerator>();
                frames.Push((IEnumerator)Call(brain, "Pattern1_JudgementCharge", elite));
                Step(frames);
                Check(parry.IsOpen == !redFirst, label + "the first charge " + (redFirst ? "cannot" : "can") + " be broken by a swap");
                if (swap) Swap();
                if (swap && !redFirst)
                {
                    Check(parry.Pressed, label + "the swap is accepted");
                    typeof(ParryWindow).GetProperty("Landed").SetValue(parry, true);
                    for (int i = 0; i < 30 && Step(frames); i++) { }
                    Check(elite.Stats.Status.HasStatus(StatusType.Stun) && (int)Field("_furyCount") == 0 && !parry.IsOpen,
                        label + "it stuns, cancels the second charge and feeds no fury");
                    continue;
                }
                Check(!parry.Pressed, label + "the first charge goes on");
                for (int i = 0; i < 60 && (int)Field("_furyCount") == 0 && Step(frames); i++) { }
                Check((int)Field("_furyCount") == 1 && !elite.Stats.Status.HasStatus(StatusType.Stun), label + "the first wall hit feeds the fury and chains");
                Check(parry.IsOpen == redFirst, label + "the second charge " + (redFirst ? "can" : "cannot") + " be broken by a swap");
                for (int i = 0; i < 60 && !elite.Stats.Health.Invincible && Step(frames); i++) { }
                Check(elite.Stats.Health.Invincible && (int)Field("_furyCount") == 0, label + "the second wall hit starts the fury");
                elite.CancelAttack();
            }
            finally
            {
                foreach (var obj in spawned)
                    if (obj != null) Object.DestroyImmediate(obj);
            }
        }
    }

    private enum PinCase { Pinned, PinnedAtAnAngle, Dashing, Aside, BehindPot }

    /// <summary>
    /// 몸 충돌체가 발보다 위에 있어 위쪽 벽에 먼저 걸린다(프리팹과 같은 중심 1, 반지름 1). 벽에 붙은 플레이어도 맞아야 하고,
    /// 대시 중이거나 옆으로 비켜섰거나 앞이 벽이 아니라 사물이면 그대로 맞지 않는다. 심판의 돌진과 박치기 둘 다.
    /// </summary>
    private static void VerifyWallPin(Vector3 origin)
    {
        foreach (bool strong in new[] { true, false })
            foreach (PinCase pin in Enum.GetValues(typeof(PinCase)))
            {
                string label = (strong ? "aimed charge" : "headbutt") + " / " + pin;
                var spawned = new List<Object>();
                try
                {
                    var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
                    spawned.Add(brain);
                    brain.furyMinRun = 0f;
                    Vector3 start = origin + new Vector3(-3f, 0f, 0f);
                    var elite = SpawnEnemy("Pin elite " + label, start, brain, spawned);
                    var body = elite.gameObject.AddComponent<CircleCollider2D>();
                    body.radius = 1f;
                    body.offset = Vector2.up;
                    var wall = new GameObject("Pin wall") { layer = pin == PinCase.BehindPot ? Layers.ObjectLayer : Layers.Wall };
                    spawned.Add(wall);
                    wall.transform.position = start + Vector3.up * 2.6f; // 벽 앞면 2.1, 몸 윗면 2
                    wall.AddComponent<BoxCollider2D>().size = new Vector2(12f, 1f);
                    var player = SpawnEnemy("Pin player " + label, start + new Vector3(pin == PinCase.Aside ? 2.6f : pin == PinCase.PinnedAtAnAngle ? 2.6f : 0f, 1.9f, 0f), null, spawned);
                    player.gameObject.layer = pin == PinCase.Dashing ? Layers.PlayerDash : Layers.Player;
                    var feet = player.gameObject.AddComponent<BoxCollider2D>();
                    feet.size = new Vector2(1f, .2f);
                    feet.offset = new Vector2(0f, .1f);
                    int hits = 0;
                    player.Stats.Health.OnIncomingDamage += _ => hits++;
                    var aim = new GameObject("Pin aim");
                    spawned.Add(aim);
                    Vector3 toward = pin == PinCase.PinnedAtAnAngle ? new Vector3(2.6f, 1.9f, 0f) : Vector3.up * 4f; // 비스듬히(약 36도)
                    aim.transform.position = start + toward;
                    elite.Target = aim.transform;
                    Physics2D.SyncTransforms();

                    var frames = new Stack<IEnumerator>();
                    frames.Push(strong ? (IEnumerator)Call(brain, "AimedCharge", elite, 0f, true, true)
                        : (IEnumerator)Call(brain, "NormalChargeRoutine", elite, (Vector2)toward.normalized, 0f));
                    for (int i = 0; i < 30 && Step(frames); i++) { }
                    bool expected = pin == PinCase.Pinned || pin == PinCase.PinnedAtAnAngle;
                    Check(hits == (expected ? 1 : 0), $"{label} hits the player {hits} time(s)");
                    if (!strong) continue;
                    int fury = (int)typeof(EliteChargerAIPatternSO).GetField("_furyCount", Private).GetValue(brain);
                    Check(elite.Stats.Status.HasStatus(StatusType.Stun) == !expected && fury == (expected ? 0 : 1),
                        $"{label} {(expected ? "neither stuns nor feeds the fury" : "still stuns and feeds the fury")}");
                }
                finally
                {
                    foreach (var obj in spawned)
                        if (obj != null) Object.DestroyImmediate(obj);
                }
            }
    }

    /// <summary>벽을 따라 미끄러지는 돌진: 원래 길 위의 플레이어만 맞는다. 길을 벗어나지 않았거나, 플레이어가 길 밖이면 아니다.</summary>
    private static void VerifyWallGraze(Vector3 origin)
    {
        var spawned = new List<Object>();
        try
        {
            var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
            spawned.Add(brain);
            var elite = SpawnEnemy("Graze elite", origin, brain, spawned);
            var player = SpawnEnemy("Graze player", origin, null, spawned);
            player.gameObject.layer = Layers.Player;
            player.gameObject.AddComponent<BoxCollider2D>().size = new Vector2(1f, .2f);
            Vector2 start = origin, dir = new Vector2(4f, 1.9f).normalized;
            bool Grazed(Vector2 eliteAt, Vector2 playerAt, int layer)
            {
                elite.transform.position = start + eliteAt;
                player.transform.position = start + playerAt;
                player.gameObject.layer = layer;
                Physics2D.SyncTransforms();
                return (bool)Call(brain, "TryGetGrazedPlayer", elite, start, dir, 1.5f, null);
            }
            Check(Grazed(new Vector2(3.8f, 0f), new Vector2(4f, 1.9f), Layers.Player), "a charge sliding along a wall hits the player standing in its lane");
            Check(!Grazed(new Vector2(3.8f, 0f), new Vector2(4f, 1.9f), Layers.PlayerDash), "a dashing player is not grazed");
            Check(!Grazed(new Vector2(3.8f, 0f), new Vector2(3.8f, -1f), Layers.Player), "a player outside the lane is not grazed");
            Check(!Grazed(dir * 2f, dir * 2f + new Vector2(-1f, 1.9f), Layers.Player), "a charge that keeps to its lane uses only its normal reach");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    /// <summary>기본 공격이 닿았는지: 막은 것도 닿은 것이다. 독이나 다른 적의 피해, 회피, 무적은 닿은 것이 아니다.</summary>
    private static void VerifyHitWatch(Vector3 origin)
    {
        var spawned = new List<Object>();
        try
        {
            var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
            spawned.Add(brain);
            var elite = SpawnEnemy("Watch elite", origin, brain, spawned);
            var other = SpawnEnemy("Watch other", origin + Vector3.right, null, spawned);
            var player = SpawnEnemy("Watch player", origin + Vector3.up, null, spawned);
            var health = player.Stats.Health;
            var mine = new DamageInfo(.01f, DamageType.Physical, elite.gameObject);

            bool Touched(Action hit)
            {
                Call(brain, "BeginHitWatch", elite, health);
                hit();
                return (bool)Call(brain, "EndHitWatch");
            }
            Check(Touched(() => health.TakeDamage(mine)), "a plain hit counts as touched");
            player.Stats.Status.SetShield(brain, 50f);
            float before = health.CurHP;
            Check(Touched(() => health.TakeDamage(mine)) && health.CurHP == before, "a hit absorbed by a shield counts as touched");
            player.Stats.Status.SetShield(brain, 0f);
            health.SetHitBlocks(1);
            Check(Touched(() => health.TakeDamage(mine)), "a hit cancelled by a hit block counts as touched");
            health.HitGuard = _ => true;
            Check(Touched(() => health.TakeDamage(mine)), "a hit taken by item lives counts as touched");
            health.HitGuard = null;
            Check(!Touched(() => { health.TakeDamage(new DamageInfo(.01f, DamageType.Physical, other.gameObject)); health.TakeDamage(new DamageInfo(.01f, DamageType.Fixed, null)); }),
                "damage from another enemy or without an attacker is not the elite's hit");
            SetField(player.Stats, "baseEvasion", 1f);
            Check(!Touched(() => health.TakeDamage(new DamageInfo(.01f, DamageType.Physical, elite.gameObject) { category = DamageCategory.BasicAttack })), "an evaded hit is not touched");
            SetField(player.Stats, "baseEvasion", 0f);
            var guard = new object();
            health.AddInvulnerable(guard);
            Check(!Touched(() => health.TakeDamage(mine)), "a hit during invulnerability is not touched");
            health.RemoveInvulnerable(guard);
            Call(brain, "BeginHitWatch", elite, health);
            elite.CancelAttack();
            health.TakeDamage(mine);
            Check(!(bool)Call(brain, "EndHitWatch"), "a cancelled attack stops watching the player");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    /// <summary>도넛 파훼: 주황 섬광 때 6칸 안에서 스킬을 누르기만 하면 바로 기절한다. 스킬이 맞았는지는 보지 않는다.
    /// 나가던 폭발은 기절에 끊기지 않고 끝까지 터지며, 다른 이유로 끊기면 함께 멈춘다.</summary>
    private static void VerifyDonutParry(Vector3 origin)
    {
        foreach (var (distance, flashed, expected) in new[] { (3.5f, true, true), (5.9f, true, true), (6.5f, true, false), (3.5f, false, false) })
        {
            var spawned = new List<Object>();
            try
            {
                var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
                spawned.Add(brain);
                brain.donutWindup = flashed ? .5f : 5f; // 섬광은 0.75초 전에 뜬다: 짧으면 첫 프레임에, 길면 아직 안 뜬다
                Vector3 center = origin + new Vector3(-4f, 1f, 0f);
                var elite = SpawnEnemy("Donut parry elite", center, brain, spawned);
                typeof(BaseEntity).GetField("_sr", Private).SetValue(elite, elite.gameObject.AddComponent<SpriteRenderer>());
                var playerObject = new GameObject("Donut parry player");
                spawned.Add(playerObject);
                playerObject.SetActive(false);
                playerObject.transform.position = center + Vector3.right * distance;
                var player = playerObject.AddComponent<PlayerSkillController>();

                var frames = new Stack<IEnumerator>();
                frames.Push((IEnumerator)Call(brain, "Pattern3_DonutBlast", elite));
                Step(frames);
                ((Action<PlayerSkillController>)typeof(PlayerSkillController)
                    .GetField("SkillCast", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))?.Invoke(player);
                bool running = Step(frames);
                bool stunned = elite.Stats.Status.HasStatus(StatusType.Stun);
                Check(stunned == expected && running != expected,
                    $"a skill pressed at {distance} (flash {flashed}) {(expected ? "breaks the donut at once" : "does not break the donut")}");
                bool Waves() => typeof(EliteChargerAIPatternSO).GetField("_donutWaves", Private).GetValue(brain) != null;
                Check(Waves() == expected, $"the outward blasts {(expected ? "go on by themselves" : "stay part of the attack")} at {distance} (flash {flashed})");
                elite.CancelAttack();
                Check(Waves() == expected, "the stun of the parry does not stop the outward blasts");
                if (!expected) continue;
                elite.Stats.Status.RemoveStatus(StatusType.Stun);
                elite.CancelAttack();
                Check(!Waves(), "a cancel without a stun stops the outward blasts");
            }
            finally
            {
                foreach (var obj in spawned)
                    if (obj != null) Object.DestroyImmediate(obj);
            }
        }
    }

    /// <summary>광폭화 전환이 끝나면 핵심 패턴 간격을 기다리지 않고 같은 흐름에서 연속 돌진을 조준한다.</summary>
    private static void VerifyEnrageCharge(Vector3 origin)
    {
        var spawned = new List<Object>();
        try
        {
            var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
            spawned.Add(brain);
            brain.enrageWindup = .0001f;
            Vector3 start = origin + new Vector3(3f, 3f, 0f);
            var elite = SpawnEnemy("Enrage elite", start, brain, spawned);
            typeof(BaseEntity).GetField("_sr", Private).SetValue(elite, elite.gameObject.AddComponent<SpriteRenderer>());
            var aim = new GameObject("Enrage aim");
            spawned.Add(aim);
            aim.transform.position = start + Vector3.left * 4f;
            brain.Init(elite);
            elite.Target = aim.transform;
            SetField(brain, "_enraged", true);
            object Field(string name) => typeof(EliteChargerAIPatternSO).GetField(name, Private).GetValue(brain);

            var frames = new Stack<IEnumerator>();
            frames.Push((IEnumerator)Call(brain, "RunSpecialPattern", elite, 4));
            bool aiming = false;
            for (int i = 0; i < 10 && !aiming && Step(frames); i++) aiming = (Object)Field("_chargeTelegraph") != null;
            Check(aiming && (bool)Field("_isBusy") && (int)Field("_lastCore") == 0, "the enrage goes straight into the chained charge");
            elite.CancelAttack();
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    /// <summary>핵심 패턴 순서: 첫 패턴은 돌진, 같은 패턴은 두 번까지, 4번 동안 안 나온 패턴은 다음에 반드시, 비중은 대략 돌진 절반.</summary>
    private static void VerifyCoreOrder()
    {
        const int Draws = 20000;
        var counts = new int[3];
        var absence = new int[3];
        int last = -1, streak = 0, longestStreak = 0, longestAbsence = 0;
        var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        try
        {
            for (int i = 0; i < Draws; i++)
            {
                int next = (int)Call(brain, "NextCorePattern");
                if (i == 0) Check(next == 0, "the first core pattern is the charge");
                counts[next]++;
                streak = next == last ? streak + 1 : 1;
                last = next;
                longestStreak = Mathf.Max(longestStreak, streak);
                for (int p = 0; p < 3; p++) absence[p] = p == next ? 0 : absence[p] + 1;
                longestAbsence = Mathf.Max(longestAbsence, absence.Max());
            }
        }
        finally { Object.DestroyImmediate(brain); }
        Check(longestStreak == 2, $"a core pattern repeats at most twice in a row (longest {longestStreak})");
        Check(longestAbsence == 4, $"no core pattern stays away for more than 4 picks (longest {longestAbsence})");
        float Share(int pattern) => counts[pattern] / (float)Draws;
        Check(Share(0) > .38f && Share(0) < .52f && Mathf.Abs(Share(1) - Share(2)) < .02f,
            $"core pattern shares: charge {Share(0):P1}, pound {Share(1):P1}, donut {Share(2):P1}");
    }

    /// <summary>도넛 폭발은 그 칸을 딛은 플레이어만 한 번 때린다. 방금 터진 안쪽 칸·바깥 칸과 대시 중인 플레이어는 맞지 않는다.</summary>
    private static void VerifyDonutDamage(Vector3 origin)
    {
        foreach (var (distance, dashing, expected) in new[] { (4.5f, false, 1), (1.5f, false, 0), (7.5f, false, 0), (4.5f, true, 0) })
        {
            var spawned = new List<Object>();
            try
            {
                var brain = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
                spawned.Add(brain);
                Vector3 center = origin + new Vector3(-4f, 1f, 0f);
                var elite = SpawnEnemy("Donut caster", center, brain, spawned);
                elite.opponentLayer = 1 << Layers.Player;
                var player = SpawnEnemy("Donut player", center + Vector3.right * distance, null, spawned);
                player.gameObject.AddComponent<CircleCollider2D>().radius = .3f;
                player.gameObject.layer = dashing ? Layers.PlayerDash : Layers.Player;
                Physics2D.SyncTransforms();
                int hits = 0;
                player.Stats.Health.OnIncomingDamage += _ => hits++;
                Call(brain, "DealDonutDamage", elite, (Vector2)center, 3f, 6f);
                Check(hits == expected, $"donut zone 3-6 hits a player at {distance} (dashing {dashing}) {expected} time(s), got {hits}");
            }
            finally
            {
                foreach (var obj in spawned)
                    if (obj != null) Object.DestroyImmediate(obj);
            }
        }
    }

    /// <summary>
    /// 코루틴을 프레임 진행 없이 한 프레임(가장 안쪽 yield 하나)만큼 민다. Unity 처럼 중첩 IEnumerator 는 같은 프레임에 안으로 들어가고,
    /// WaitForSeconds 같은 대기는 한 프레임으로 친다. 끝까지 갔으면 false.
    /// </summary>
    private static bool Step(Stack<IEnumerator> frames)
    {
        while (frames.Count > 0)
        {
            var top = frames.Peek();
            if (!top.MoveNext()) { frames.Pop(); continue; }
            if (top.Current is IEnumerator inner) { frames.Push(inner); continue; }
            return true;
        }
        return false;
    }

    /// <summary>
    /// X22-6: 적 공격음은 공격 루틴의 타격 순간 한 곳에서만 난다. 데이터에 공격음이 있으면 그것 하나(문 = SoundClipGroup.Played,
    /// 주인 = 적 데이터)이고 근접 검격(88)은 대신 나지 않는다. 옛 코드는 OnHitEvent 에서만 공격음을 내서, 이벤트 없는
    /// 이 합성 적은 공격음 0번에 검격 1번이었다. PolishFeedback.PlaySound 는 SoundManager 가 있어야 울리므로 없으면 잠시 만든다.
    /// </summary>
    private static void VerifyAttackSound(Vector3 position, List<Object> spawned)
    {
        var manager = SoundManager.Instance;
        if (manager == null)
        {
            var host = new GameObject("Attack sound test SoundManager");
            spawned.Add(host);
            manager = host.AddComponent<SoundManager>();
        }
        float volume = manager.globalSfxVolume;
        manager.globalSfxVolume = 1f; // 저장된 옵션 음량이 0이면 풀이 재생을 거절해 두 수가 모두 0이 된다

        var swing = ScriptableObject.CreateInstance<BaseAIPatternSO>();
        spawned.Add(swing);
        swing.spawnTelegraph = false;
        SetField(swing, "fallbackAttackWindup", 0f); // 애니메이터 없는 적: 선딜 없이 바로 타격까지 간다
        var data = ScriptableObject.CreateInstance<EnemyMinionDataSO>();
        spawned.Add(data);
        data.AttackSound = AudioClip.Create("Attack sound test clip", 441, 1, 44100, false);
        spawned.Add(data.AttackSound);
        // 플레이어가 있으면 그 자리에서 휘두른다: 검격(88)은 들리는 거리(24) 밖이면 SoundPlayed 전에 걸러져
        // '검격 0번'이 늘 참이 된다(공격음과 검격이 함께 나는 A-021 이중 재생을 못 잡는다). Target 이 없어 피해는 없다.
        var player = PolishFeedback.Player;
        if (player != null) position = player.transform.position;
        var swinger = SpawnEnemy("Attack sound test", position, swing, spawned);
        typeof(BaseEntity).GetField("minionData", Private).SetValue(swinger, data);

        int attackPlays = 0, meleePlays = 0;
        Action<AudioClip, Object, string> played = (clip, owner, _) => { if (clip == data.AttackSound && owner == data) attackPlays++; };
        Action<FeedbackCue, AudioClip> cue = (c, _) => { if (c == FeedbackCue.EnemyMelee) meleePlays++; };
        SoundClipGroup.Played += played;
        PolishFeedback.SoundPlayed += cue;
        try
        {
            var routine = (IEnumerator)Call(swing, "AttackRoutine", swinger);
            for (int i = 0; i < 16 && routine.MoveNext(); i++) { }
            Check(!swinger.IsAttacking, "the synthetic attack routine runs to the end");
            Check(attackPlays == 1 && meleePlays == 0,
                $"an enemy with an attack sound plays it once and no generic melee cue (attack {attackPlays}, melee {meleePlays})");
        }
        finally
        {
            SoundClipGroup.Played -= played;
            PolishFeedback.SoundPlayed -= cue;
            if (manager != null) manager.globalSfxVolume = volume;
        }
    }

    /// <summary>
    /// X27A-4: 원거리 적의 발사 예고 레인. 윈드업 동안 매 프레임 쏘는 레이가 결과 배열을 새로 받지 않고(호출당 GC 할당 0),
    /// 가장 가까운 벽에서 끊긴다. 다시 쓰는 List 결과는 거리순을 약속하지 않으므로 벽 두 개로 최소 거리를 확인한다.
    /// </summary>
    private static void VerifyRangedLane(Vector3 origin)
    {
        // 벽이 뒤 검사(도약·돌진)의 캐스트에 끼지 않도록 이 검사의 물체는 여기서 바로 지운다.
        var spawned = new List<Object>();
        try
        {
            var brain = ScriptableObject.CreateInstance<RangedAIPatternSO>();
            spawned.Add(brain);
            SetField(brain, "launchOffset", 0f); // 발사점 = 몸 위치라 레인 길이를 벽까지의 거리로 바로 읽는다
            var archer = SpawnEnemy("Ranged lane test", origin, brain, spawned);
            var target = new GameObject("Ranged lane target");
            spawned.Add(target);
            target.transform.position = origin + Vector3.right * 6f;
            archer.Target = target.transform;
            foreach (float x in new[] { 4f, 2f }) // 먼 벽을 먼저 만든다: 결과 순서가 생성 순서를 따라도 첫 결과가 가장 가깝지 않다
            {
                var wall = new GameObject("Ranged lane wall " + x) { layer = Layers.Wall };
                spawned.Add(wall);
                wall.transform.position = origin + Vector3.right * x;
                wall.AddComponent<BoxCollider2D>().size = new Vector2(.5f, 4f);
            }
            Physics2D.SyncTransforms();
            var update = (Action<BaseEntity>)Delegate.CreateDelegate(typeof(Action<BaseEntity>), brain,
                typeof(RangedAIPatternSO).GetMethod("OnWindupUpdate", Private));
            Action windup = () => update(archer);
            windup(); // 첫 호출이 레인 그림을 만들고 결과 목록 용량을 잡는다
            var lane = (GameObject)typeof(RangedAIPatternSO).GetField("_shotTelegraph", Private).GetValue(brain);
            if (lane != null) spawned.Add(lane);
            // 소환 뒤 에이전트가 NavMesh 위로 몸을 옮길 수 있어 기대 길이는 실제 발사점에서 가까운 벽 앞면(origin.x + 1.75)까지 잰다.
            Vector2 from = archer.transform.position, aim = ((Vector2)target.transform.position - from).normalized;
            float expected = (origin.x + 1.75f - from.x) / aim.x;
            Check(lane != null && Mathf.Abs(lane.transform.localScale.x - expected) < .02f,
                "the ranged shot lane stops at the nearest wall (length " + (lane != null ? lane.transform.localScale.x : -1f) + ", expected " + expected + ")");
            if (!PlaytestRegressionCheck.GcAllocsAvailable("RangedOnWindupUpdate")) return;
            int allocs = PlaytestRegressionCheck.GcAllocs(windup);
            Debug.Log($"[Performance] gc-alloc RangedOnWindupUpdate={allocs}");
            Check(allocs == 0, $"a ranged windup frame allocates no GC memory ({allocs})");
        }
        finally
        {
            foreach (var obj in spawned)
                if (obj != null) Object.DestroyImmediate(obj);
        }
    }

    private static EnemyController SpawnEnemy(string name, Vector3 position, AIPatternSO brain, List<Object> spawned)
    {
        var go = new GameObject(name);
        spawned.Add(go);
        go.transform.position = position;
        go.AddComponent<Rigidbody2D>().gravityScale = 0f;
        go.AddComponent<NavMeshAgent>(); // BaseEntity.Awake 가 찾도록 먼저 붙인다
        // 프리팹은 setDoneActions 를 직렬화해 두지만 AddComponent 는 null 로 둔다. BaseEntity.Awake 의 Setup 이 이것을 부른다.
        SetField(go.AddComponent<CharacterStat>(), "setDoneActions", new UnityEngine.Events.UnityEvent());
        var entity = go.AddComponent<EnemyController>();
        entity.enabled = false; // 검사가 Update 를 직접 부른다
        typeof(BaseEntity).GetField("_runtimeBrain", Private).SetValue(entity, brain);
        // Awake 예외는 AddComponent 가 삼킨다. 반쯤 초기화된 적(_agent 없음)으로 검사가 이어지지 않게 여기서 멈춘다.
        Check(entity.NavAgent != null && entity.Stats.Status != null && entity.Stats.Health != null, name + " initializes like a spawned enemy");
        return entity;
    }

    private static void SetField(object target, string name, object value)
        => target.GetType().GetField(name, Private).SetValue(target, value);

    private static object Call(object target, string method, params object[] args)
        => target.GetType().GetMethod(method, Private).Invoke(target, args);

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("[EliteTelegraphCleanupCheck] FAIL: " + label);
        Debug.Log("[EliteTelegraphCleanupCheck] PASS: " + label);
    }
}
