using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
            var routine = (IEnumerator)Call(brain, "MiniChargeStabRoutine", entity, Vector2.right, 3f, 60f);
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

            foreach (string pattern in new[] { "Pattern3_GroundSlam", "RunShockwaveRing" })
            {
                var attack = pattern == "Pattern3_GroundSlam"
                    ? (IEnumerator)Call(brain, pattern, entity)
                    : (IEnumerator)Call(brain, pattern, entity, Vector2.zero, 10f);
                var handle = entity.StartCoroutine(attack);
                typeof(EliteChargerAIPatternSO).GetField("_specialPatternCoroutine", Private).SetValue(brain, handle);
                var markers = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                    .Where(r => r.name.StartsWith("Elite_Telegraph_") && r.gameObject != unrelated)
                    .Select(r => r.gameObject).ToArray();
                Check(markers.Length == 1, pattern + " creates a marker");
                entity.CancelAttack();
                Check(markers.All(o => o == null || !o.activeSelf), pattern + " stops and removes its marker");
            }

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
            brain.specialPatternInterval = 60f;
            entity.Target = target.transform;
            target.transform.position = Vector3.right * (stats.ATKRANGE + 1f);
            brain.Execute(entity);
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
            VerifyMiniCharge(origin + new Vector3(-3f, -3f, 0f), spawned);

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
        var flight = elite.StartCoroutine((IEnumerator)Call(brain, "MiniChargeStabRoutine", elite, Vector2.right, 3f, 60f));
        SetField(brain, "_basicAttackCoroutine", flight);
        Check(!agent.enabled, "the elite leap turns its agent off during the flight");
        elite.CancelAttack();
        Check(agent.enabled && agent.isOnNavMesh, "a leap cancelled mid-air re-enables the agent on the NavMesh");

        elite.transform.position = start;
        agent.Warp(start);
        var land = (Vector2)Call(brain, "ResolveLandingPoint", elite, (Vector2)start, Vector2.right, brain.miniChargeDistance);
        Check(land.x + brain.miniChargeCheckRadius <= wallBox.bounds.min.x + .01f && land.x > start.x,
            $"the leap lands short of the wall (landing {land.x - start.x:0.00} from start, wall face {wallBox.bounds.min.x - start.x:0.00})");

        var leap = (IEnumerator)Call(brain, "MiniChargeStabRoutine", elite, Vector2.right, 3f, 0f);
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
