using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class DungeonLayoutCheck
{
    private const string Running = "DungeonLayoutCheck.Running";
    private const string Sweeping = "DungeonLayoutCheck.DashSweep";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static IEnumerator checks;
    private static double deadline;

    static DungeonLayoutCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
            bool sweep = SessionState.GetBool(Sweeping, false);
            checks = sweep ? SweepSeeds() : Verify();
            deadline = EditorApplication.timeSinceStartup + (sweep ? 1800 : 300);
            EditorApplication.update += Tick;
        };
    }

    public static void Run()
    {
        Require(Application.isBatchMode && PlayerSettings.companyName == "NecromanderVerification",
            "Use the isolated verification runner.");
        EditorSceneManager.OpenScene("Assets/Scenes/StartScene.unity");
        SessionState.SetBool(Running, true);
        EditorApplication.EnterPlaymode();
    }

    /// <summary>여러 시드의 층에서 대시 벽 검사만 넓게 돌린다(조사용, 수동 실행).</summary>
    public static void RunDashSweep()
    {
        SessionState.SetBool(Sweeping, true);
        Run();
    }

    private static void Tick()
    {
        int exit;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Dungeon verification timed out.");
            if (checks.MoveNext()) return;
            Debug.Log("[DungeonLayoutCheck] PASS");
            exit = 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.update -= Tick;
        SessionState.EraseBool(Running);
        SessionState.EraseBool(Sweeping);
        EditorApplication.Exit(exit);
    }

    private static IEnumerator Verify()
    {
        Application.runInBackground = true;
        var settings = AssetDatabase.LoadAssetAtPath<MapGenerationDataSO>("Assets/SOData/Map/MapGenerationData.asset");
        int bossFloor = settings.floorBosses.First(entry => entry != null && entry.boss != null).floor;
        while (UnityNote.SceneLoader.IsLoading) yield return null;

        RoomInstance oldRoom = null;
        string firstNormal = null, firstWave = null;
        var cases = new[]
        {
            (mode: DungeonLayoutMode.Tutorial, floor: 0, seed: 907),
            (mode: DungeonLayoutMode.Normal, floor: 1, seed: 907),
            (mode: DungeonLayoutMode.Normal, floor: 1, seed: 907),
            (mode: DungeonLayoutMode.EliteArena, floor: 2, seed: 613),
            (mode: DungeonLayoutMode.Boss, floor: bossFloor, seed: 2718),
        };
        foreach (var scenario in cases)
        {
            var load = LoadFloor(scenario.mode, scenario.floor, scenario.seed);
            while (load.MoveNext()) yield return load.Current;
            Require(oldRoom == null, "previous floor objects have been unloaded");

            var map = MapGenerator.Instance;
            VerifyScene(map);
            // 같은 시드를 다시 불러온 층은 배치가 같다(아래 LayoutSignature가 확인). 무거운 대시·벽 비비기 조사는 처음 한 번만 한다.
            if (scenario.mode != DungeonLayoutMode.Normal || firstNormal == null)
            {
                VerifyDashWalls(map, $"{scenario.mode} seed={scenario.seed}", 24);
                VerifyWallSlide(map, $"{scenario.mode} seed={scenario.seed}", 16);
            }
            if (scenario.mode == DungeonLayoutMode.Normal)
            {
                var shop = map.AllRooms.FirstOrDefault(r => r.roomType == RoomType.Shop || r.roomType == RoomType.EnhanceShop);
                if (shop != null)
                {
                    Require(!shop.AllowsSprint, "unvisited shop has no sprint");
                    shop.FinishShopVisit();
                    Require(shop.AllowsSprint && !shop.CanSprintAt(shop.transform.position + Vector3.right * 10000),
                        "completed shop sprint ends outside its floor");
                }
                var combat = map.AllRooms.First(r => r.roomType == RoomType.Normal);
                Require(!combat.AllowsSprint, "unfinished combat room has no sprint");
            }
            oldRoom = map.AllRooms[0];
            int roomCount = map.AllRooms.Count;
            int doorCount = map.CurrentGridLayout.Doors.Count;

            switch (scenario.mode)
            {
                case DungeonLayoutMode.Tutorial:
                    Require(map.AllRooms.Count == settings.tutorialRooms.Count, "tutorial has its authored rooms");
                    var portal = map.AllRooms.Last().GetComponentInChildren<FloorProceedPortal>(true);
                    Require(portal != null && portal.Interact(GameManager.Instance.PLAYERCONTROLLER.gameObject),
                        "tutorial final portal accepts an interaction");
                    yield return null;
                    while (UnityNote.SceneLoader.IsLoading) yield return null;
                    Require(TutorialFlow.Completed && !TutorialFlow.IsRunning &&
                        SceneManager.GetActiveScene().name == "VillageScene" && GameManager.Instance.IsPlayerReady,
                        "tutorial exit loads the village and records completion");
                    Debug.Log("[DungeonLayoutCheck] Tutorial exit loaded VillageScene.");
                    break;
                case DungeonLayoutMode.Normal:
                    string signature = LayoutSignature(map);
                    if (firstNormal == null)
                    {
                        firstNormal = signature;
                        VerifyDoorTravel(map);
                        var mapTeleport = VerifyMapTeleport(map);
                        while (mapTeleport.MoveNext()) yield return mapTeleport.Current;
                        var shop = VerifyShop(map);
                        while (shop.MoveNext()) yield return shop.Current;
                    }
                    else
                    {
                        Require(firstNormal == signature, "same seed reproduces room assets, coordinates, doors and elite");
                        var rebuild = VerifyRebuild(map, scenario.seed);
                        while (rebuild.MoveNext()) yield return rebuild.Current;
                        oldRoom = map.AllRooms[0];
                    }
                    // 같은 시드면 첫 일반 방의 웨이브 구성과 스폰 자리도 같다(방 난수 RoomInstance.SpawnRandom).
                    // LoadFloor가 매번 전역 난수를 흔들므로 전역 Random을 쓰면 여기서 갈린다.
                    var wave = new List<string>();
                    var spawnWave = WaveSignature(map, wave);
                    while (spawnWave.MoveNext()) yield return spawnWave.Current;
                    string waveSignature = string.Join("|", wave);
                    if (firstWave == null)
                    {
                        firstWave = waveSignature;
                        var split = VerifySplitStaysInRoom(map);
                        while (split.MoveNext()) yield return split.Current;
                    }
                    else Require(firstWave == waveSignature, $"same seed reproduces the first wave: {firstWave} vs {waveSignature}");
                    break;
                case DungeonLayoutMode.EliteArena:
                    Require(map.AllRooms.Count == 2 && map.AllRooms.Count(room => room.roomType == RoomType.Elite) == 1 &&
                        map.FloorElite != null, "elite arena contains a configured encounter");
                    break;
                case DungeonLayoutMode.Boss:
                    var boss = map.AllRooms.Single(room => room.roomType == RoomType.Boss);
                    Require((boss.TryGetComponent(out BossRoomEvent bossEvent) ? bossEvent.PrewarmBossData : null) == settings.GetBossForFloor(bossFloor),
                        "boss arena uses the authored boss for the floor");
                    var finish=VerifyBossFinish(boss);
                    while(finish.MoveNext()) yield return finish.Current;
                    break;
            }
            Debug.Log($"[DungeonLayoutCheck] {scenario.mode} seed={scenario.seed}: {roomCount} rooms / {doorCount} linked doors");
        }
    }

    private static IEnumerator LoadFloor(DungeonLayoutMode layout, int floor, int seed)
    {
        TutorialFlow.IsRunning = layout == DungeonLayoutMode.Tutorial;
        void Configure(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "BattleScene") return;
            SceneManager.sceneLoaded -= Configure;
            var manager = Object.FindFirstObjectByType<GameManager>();
            manager.currentFloor = floor;
            manager.debugEliteArena = layout == DungeonLayoutMode.EliteArena;
            manager.testMode_DisableAutoBattle = true;
            Object.FindFirstObjectByType<MapGenerator>().SetNextLayoutSeed(seed);
        }
        // The seed enters through MapGenerator. Vary the unrelated global random stream each load.
        for (int i = 0; i < 20; i++) _ = UnityEngine.Random.value;
        SceneManager.sceneLoaded += Configure;
        Require(UnityNote.SceneLoader.Load("BattleScene"), "BattleScene can reload for each case");
        yield return null;
        while (UnityNote.SceneLoader.IsLoading && string.IsNullOrEmpty(GameManager.Instance?.InitializationError))
            yield return null;
        Require(GameManager.Instance != null && GameManager.Instance.IsPlayerReady &&
            GameManager.Instance.currentFloor == floor, $"{layout} scene ready: {GameManager.Instance?.InitializationError}");
        var map = MapGenerator.Instance;
        Require(map.LastLayoutSeed == seed && map.CurrentGridLayout?.Mode == layout,
            "generator honors explicit seed and mode");
    }

    /// <summary>실제 대시가 Wall을 넘지 않는다. 물은 건널 수 있다.</summary>
    private static void VerifyDashWalls(MapGenerator map, string label, int startsPerRoom)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var failures = DashWallSweep.Run(map, startsPerRoom, out int dashes);
        failures.AddRange(DashWallSweep.DoorReach(map));
        foreach (var failure in failures.Take(60)) Debug.LogWarning("[DashWallSweep] " + failure);
        Debug.Log($"[DungeonLayoutCheck] {label}: {dashes} dashes, {failures.Count} wall crossings ({watch.Elapsed.TotalSeconds:0.0}s)");
        Require(failures.Count == 0, $"{label}: dash crossed a wall {failures.Count} times");
    }

    /// <summary>벽·물가·사물에 붙어 4방향으로 걷거나 벽을 따라 대시할 때 작은 턱·이음매에 멈추지 않는다.</summary>
    private static void VerifyWallSlide(MapGenerator map, string label, int startsPerRoom)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var snags = DashWallSweep.Slide(map, startsPerRoom, .2f, out int walks);
        foreach (var snag in snags.Take(40)) Debug.LogWarning("[WallSlide] " + snag);
        Debug.Log($"[DungeonLayoutCheck] {label}: {walks} wall walks, {snags.Count} snags ({watch.Elapsed.TotalSeconds:0.0}s)");
        Require(snags.Count == 0, $"{label}: movement snagged {snags.Count} times");
    }

    private static IEnumerator SweepSeeds()
    {
        Application.runInBackground = true;
        while (UnityNote.SceneLoader.IsLoading) yield return null;
        var settings = AssetDatabase.LoadAssetAtPath<MapGenerationDataSO>("Assets/SOData/Map/MapGenerationData.asset");
        int bossFloor = settings.floorBosses.First(entry => entry != null && entry.boss != null).floor;
        var cases = new List<(DungeonLayoutMode mode, int floor, int seed)>
            { (DungeonLayoutMode.Tutorial, 0, 907), (DungeonLayoutMode.EliteArena, 2, 613), (DungeonLayoutMode.Boss, bossFloor, 2718) };
        for (int seed = 1; seed <= 10; seed++) cases.Add((DungeonLayoutMode.Normal, 1 + seed % 2, seed * 7919));
        int dashes = 0, crossed = 0, walks = 0, snagged = 0;
        var rooms = new HashSet<string>();
        foreach (var (mode, floor, seed) in cases)
        {
            var load = LoadFloor(mode, floor, seed);
            while (load.MoveNext()) yield return load.Current;
            var map = MapGenerator.Instance;
            foreach (var room in map.AllRooms) rooms.Add(room.name);
            VerifyWaterCells(map, $"{mode} seed={seed}");
            var failures = DashWallSweep.Run(map, 60, out int floorDashes);
            failures.AddRange(DashWallSweep.DoorReach(map));
            var snags = DashWallSweep.Slide(map, 40, .2f, out int floorWalks);
            dashes += floorDashes; crossed += failures.Count; walks += floorWalks; snagged += snags.Count;
            foreach (var failure in failures.Take(80)) Debug.LogWarning($"[DashWallSweep] {mode} seed={seed} " + failure);
            foreach (var snag in snags.Take(60)) Debug.LogWarning($"[WallSlide] {mode} seed={seed} " + snag);
            Debug.Log($"[DashWallSweep] {mode} floor={floor} seed={seed}: {floorDashes} dashes, {failures.Count} wall crossings; {floorWalks} wall walks, {snags.Count} snags");
            yield return null;
        }
        Debug.Log($"[DashWallSweep] TOTAL {dashes} dashes, {crossed} wall crossings; {walks} wall walks, {snagged} snags; rooms: {string.Join(", ", rooms.OrderBy(r => r))}");
        // 벽은 절대 장벽이라 넘으면 실패한다. 걷기 멈춤(snag)은 아직 남은 턱을 찾는 조사 결과라 경고와 TOTAL 줄의 개수로만 남긴다.
        Require(crossed == 0, $"dash crossed a wall {crossed} times");
    }

    private static IEnumerator VerifyBossFinish(RoomInstance room)
    {
        var encounter=room.GetComponent<BossRoomEvent>();
        var player=GameManager.Instance.PLAYERCONTROLLER;
        player.GetComponent<Rigidbody2D>().position=room.transform.position+(Vector3)room.centerOffset;
        room.ForceEnter();
        encounter.OnPlayerEnter(room);
        var field=typeof(BossRoomEvent).GetField("_activeBoss",Private);
        GameObject boss=null;
        float deadline=Time.realtimeSinceStartup+9;
        while(boss==null && Time.realtimeSinceStartup<deadline) {boss=field.GetValue(encounter) as GameObject;yield return null;}
        Require(boss!=null,"authored boss spawned in its room");
        var health=boss.GetComponentInChildren<CharacterHealth>();
        Require(health!=null && health.MaxHP>0,"live boss has a damage receiver");
        var camera=PixelArtUpscaleRig.RenderCamera;
        for(int i=0;i<12;i++) yield return null;
        PresentationRegressionCheck.SaveFrame(camera.targetTexture,"BossBeforeFinish");
        var info=new DamageInfo(health.MaxHP*8,DamageType.Fixed,player.gameObject,category:DamageCategory.BasicAttack,bypassGuard:true);
        info.feedbackComboFinish=true;
        // 최종 보스 층의 체크포인트(층 포탈이 쓰는 것과 같은 저장)를 두고, 클리어가 런을 끝내는지 본다.
        Require(GameManager.Instance.SaveCurrentState() && SaveSystem.SaveExists(),"boss floor checkpoint is written before the finish");
        int portalsBefore=Object.FindObjectsByType<FloorProceedPortal>(FindObjectsSortMode.None).Length;
        bool confirmed=false;
        void Defeated() => confirmed=true;
        encounter.OnBossCombatClear.AddListener(Defeated);
        try
        {
            deadline=Time.realtimeSinceStartup+30;
            float nextStrike=0;
            int strikes=0; bool captured=false;
            while(!confirmed && Time.realtimeSinceStartup<deadline)
            {
                if(health!=null && !health.IsDead && !health.Invincible && Time.time>=nextStrike)
                {
                    info.amount=health.MaxHP*8;
                    health.TakeDamage(info);
                    nextStrike=Time.time+.45f;
                    strikes++;
                }
                yield return null;
                if(!captured && strikes>0 && health!=null && health.IsDead)
                { PresentationRegressionCheck.SaveFrame(camera.targetTexture,"BossFinisher"); captured=true; }
            }
            Debug.Log($"[DungeonLayoutCheck] Boss encounter took {strikes} finishing strikes across its phases.");
            Require(confirmed && room.isCleared,"boss finisher reaches encounter clear");
            Require(!SaveSystem.SaveExists(),"game clear retires the run checkpoint");
            Require(Object.FindObjectsByType<FloorProceedPortal>(FindObjectsSortMode.None).Length==portalsBefore && HitStopManager.IsPaused,
                "final boss ends the run with the clear panel only: no next-floor portal, time paused");
        }
        finally {if(encounter!=null) encounter.OnBossCombatClear.RemoveListener(Defeated);}
    }

    private static void VerifyScene(MapGenerator map)
    {
        var layout = map.CurrentGridLayout;
        Require(layout.Rooms.Count == map.AllRooms.Count && NavMesh.CalculateTriangulation().indices.Length > 0,
            "all planned rooms exist with baked navigation");
        int stampedLayers = 0;
        for (int i = 0; i < layout.Rooms.Count; i++)
        {
            var expected = layout.Rooms[i];
            var room = map.AllRooms[i];
            Require(room.gridPosition == expected.Cell && room.roomType == expected.Type &&
                room.name == expected.Prefab.name + "(Clone)", $"room applied at {expected.Cell}");
            if (room.groundTilemap == null) continue;
            foreach (var cell in room.groundTilemap.cellBounds.allPositionsWithin)
            {
                var tile = room.groundTilemap.GetTile(cell);
                if (tile == null) continue;
                Require(map.GroundTileAt(room.groundTilemap.GetCellCenterWorld(cell)) == tile, $"ground copied at {expected.Cell}");
                stampedLayers++;
                break;
            }
        }
        Require(stampedLayers > 0, "generated floor contains at least one stamped ground layer");
        VerifyRoomCoordinates(map);
        VerifyWaterCells(map, layout.Mode.ToString());
        VerifyArrowTraps(map, layout.Mode.ToString());
        Require(map.AllRooms.Sum(room => map.GetConnectedRooms(room).Count) == 2 * layout.Doors.Count,
            "minimap graph matches the planned number of doors");
        foreach (var pair in layout.Doors)
        {
            var from = map.AllRooms[pair.From];
            var to = map.AllRooms[pair.To];
            Require(map.GetConnectedRooms(from).Contains(to) && map.GetConnectedRooms(to).Contains(from),
                "runtime graph has both directions");
            Require(RoomConnectivity.TryGetFacingAnchors(from, to, false, out var a, out var b), "anchors in live rooms face");
            var source = a.GetComponent<DoorController>();
            var destination = b.GetComponent<DoorController>();
            Require(source != null && destination != null && GetDestination(source) == destination &&
                GetDestination(destination) == source && a.GetComponents<BoxCollider2D>().Any(box => box.isTrigger),
                "paired teleporters are installed");
        }
    }

    // 방 좌표 계약: WorldSize는 roomSize(타일맵 로컬 칸)의 월드 크기(Grid 배율 0.5, 칸 하나 이내), WorldBounds는 WorldCenter를 품고,
    // RoomAt은 현재 방이 다른 방이어도 그 방의 중앙을 그 방으로 답한다.
    private static void VerifyRoomCoordinates(MapGenerator map)
    {
        var current = map.CurrentRoom;
        try
        {
            foreach (var room in map.AllRooms)
            {
                Vector2 expected = (Vector2)room.roomSize * .5f, size = room.WorldSize;
                Require(Mathf.Abs(size.x - expected.x) <= .51f && Mathf.Abs(size.y - expected.y) <= .51f,
                    $"{room.name}: WorldSize {size} is roomSize {room.roomSize} in world units");
                Require(room.WorldBounds.Contains(room.WorldCenter), $"{room.name}: WorldBounds contains WorldCenter");
                var other = map.AllRooms.FirstOrDefault(r => r != room);
                if (other != null) map.SetCurrentRoom(other);
                Require(map.RoomAt(room.WorldCenter) == room,
                    $"{room.name}: RoomAt(center) finds its own room while current is {(other != null ? other.name : "none")}");
            }
        }
        finally { map.SetCurrentRoom(current); }
    }

    // 물·구덩이만 있는 칸(땅 타일 없이 Unsteppable 타일만 있는 칸) 안에서는 땅 영역 표본이 나오지 않는다.
    // 반경 .2는 칸 반폭(.25)보다 작아 이웃 칸의 땅은 잡히지 않는다. 물 칸이 없는 시드는 NOTE만 남긴다.
    private static void VerifyWaterCells(MapGenerator map, string label)
    {
        int water = 0;
        foreach (var room in map.AllRooms)
        {
            var unsteppable = room.unsteppableTilemap;
            if (unsteppable == null) continue;
            foreach (var cell in unsteppable.cellBounds.allPositionsWithin)
            {
                if (!unsteppable.HasTile(cell)) continue;
                Vector3 center = unsteppable.GetCellCenterWorld(cell);
                var ground = room.groundTilemap;
                if (ground != null && ground.HasTile(ground.WorldToCell(center))) continue;
                water++;
                if (NavMesh.SamplePosition(center, out var hit, .2f, Layers.GroundAreas))
                    Require(unsteppable.WorldToCell(hit.position) != cell,
                        $"{label} {room.name}: ground-area sample lands inside water cell {cell} at {hit.position}");
            }
        }
        if (water == 0) Debug.Log($"[DungeonLayoutCheck] NOTE {label}: no water-only cells on this floor");
        else Debug.Log($"[DungeonLayoutCheck] {label}: {water} water-only cells keep ground samples out");
    }

    // 화살 함정의 발사 자리는 함정이 놓인 방의 월드 범위 안이다. 겨냥 사각형을 roomSize(월드의 2배)로 잡으면 문 틈으로 빠진 광선이
    // 벽을 못 찾고 방 밖 빈 공간에서 쐈다(X19-4). 방 프리팹에는 함정이 거의 없어(제작실 배치만) 쓰인 문 바로 안쪽(ArrivalPoint)에
    // 시험 함정을 놓는다. 문 틈 쪽 광선이 꼭 나오도록 시드를 고정해 200번 뽑고, 끝나면 전역 Random 상태를 되돌린다.
    private static void VerifyArrowTraps(MapGenerator map, string label)
    {
        var spawnAt = typeof(TrapArrow).GetMethod("GetArrowSpawnPosition", Private);
        var wall = (Tilemap)typeof(MapGenerator).GetField("globalWallTilemap", Private).GetValue(map);
        var room = map.AllRooms.FirstOrDefault(r => r.anchors.Any(a => a != null && a.isUsed));
        Require(room != null, $"{label}: a room with a used door exists for the arrow-trap check");
        var anchor = room.anchors.First(a => a != null && a.isUsed);
        var probe = new GameObject("ArrowTrapProbe").AddComponent<TrapArrow>();
        probe.transform.position = anchor.ArrivalPoint(wall);
        var saved = UnityEngine.Random.state;
        try
        {
            for (int seed = 0; seed < 200; seed++)
            {
                UnityEngine.Random.InitState(seed);
                var at = (Vector2)spawnAt.Invoke(probe, new object[] { room });
                Require(room.WorldBounds.Contains(at), $"{label} {room.name}: arrow trap by door {anchor.name} (seed {seed}) fires from {at} outside {room.WorldBounds}");
            }
        }
        finally
        {
            UnityEngine.Random.state = saved;
            Object.Destroy(probe.gameObject);
        }
    }

    // 첫 일반 방(증강 방 제외)의 전투를 시작하고 소환이 끝나면 (적 데이터, 스폰 자리 0.1 반올림)을 정렬해 담는다.
    // 적은 등장 직후 움직이므로 위치는 스폰 순간의 자리(_spawnedEnemyPositions, _activeEnemies와 같은 순서로 쌓인다)를 쓴다.
    private static IEnumerator WaveSignature(MapGenerator map, List<string> signature)
    {
        var room = map.AllRooms.First(r => r.roomType == RoomType.Normal);
        var normal = room.GetComponent<NormalRoomEvent>();
        var pending = typeof(NormalRoomEvent).GetField("_isSpawnPending", Private);
        room.StartCombatEvent();
        float deadline = Time.realtimeSinceStartup + 15;
        do yield return null;
        while (((bool)pending.GetValue(normal) || ActiveEnemies(normal).Count == 0) && Time.realtimeSinceStartup < deadline);
        var enemies = ActiveEnemies(normal);
        var spawned = (List<Vector3>)typeof(NormalRoomEvent).GetField("_spawnedEnemyPositions", Private).GetValue(normal);
        Require(!(bool)pending.GetValue(normal) && enemies.Count > 0 && enemies.Count == spawned.Count,
            $"{room.name}: the first wave finished spawning ({enemies.Count} enemies, {spawned.Count} spawn points)");
        for (int i = 0; i < enemies.Count; i++)
        {
            var data = enemies[i] != null && enemies[i].TryGetComponent(out BaseEntity entity) ? entity.MinionData : null;
            signature.Add($"{(data != null ? data.name : "?")}@{Mathf.Round(spawned[i].x * 10) / 10:0.0},{Mathf.Round(spawned[i].y * 10) / 10:0.0}");
        }
        signature.Sort(StringComparer.Ordinal);
        Debug.Log($"[DungeonLayoutCheck] {room.name} wave: {string.Join("|", signature)}");
    }

    private static List<GameObject> ActiveEnemies(Component roomEvent)
        => (List<GameObject>)roomEvent.GetType().GetField("_activeEnemies", Private)?.GetValue(roomEvent) ?? new List<GameObject>();

    // 분열 적(사자탈)이 이웃 방 쪽 가장자리에서 죽어도 분열체는 죽은 자리의 방(MapGenerator.RoomAt)에 묶이고,
    // 일반 스폰과 같은 길(DataManager.CreateUnit: 초기화·증강 페널티)로 나온다.
    private static IEnumerator VerifySplitStaysInRoom(MapGenerator map)
    {
        var data = GameManager.Instance.dataManager;
        var lion = data.ENEMY_MINION_DATA.Concat(data.ELITE_MINION_DATA ?? new List<EnemyMinionDataSO>()).FirstOrDefault(d =>
            d != null && d.aiPattern is DualSplitAIPatternSO p && p.splitPrefabA != null && p.splitPrefabB != null &&
            d.minionPrefab != p.splitPrefabA && d.minionPrefab != p.splitPrefabB);
        Require(lion != null, "the minion registry has a dual split enemy");
        var pattern = (DualSplitAIPatternSO)lion.aiPattern;
        var splitData = new[] { pattern.splitPrefabA, pattern.splitPrefabB }
            .Select(prefab => prefab.TryGetComponent(out BaseEntity e) ? e.MinionData : null).ToArray();
        Require(splitData.All(d => d != null), "both split prefabs carry their enemy data");

        var combat = map.AllRooms.First(r => r.roomType == RoomType.Normal);
        var normals = map.AllRooms.Where(r => r.roomType == RoomType.Normal && map.GetConnectedRooms(r).Count > 0).ToArray();
        var room = normals.FirstOrDefault(r => r != combat) ?? normals.First();
        var neighbor = map.GetConnectedRooms(room).First();
        // 이웃 방 중앙에 가장 가까운, 실제로 설 수 있는 바닥 칸.
        Vector3 at = Vector3.zero;
        float best = float.MaxValue;
        foreach (var cell in room.groundTilemap.cellBounds.allPositionsWithin)
        {
            if (!room.groundTilemap.HasTile(cell)) continue;
            Vector3 world = room.groundTilemap.GetCellCenterWorld(cell);
            float distance = ((Vector2)world - neighbor.WorldCenter).sqrMagnitude;
            if (distance >= best || !room.IsFloorAt(world) || !NavMesh.SamplePosition(world, out var hit, .3f, Layers.GroundAreas)) continue;
            best = distance;
            at = hit.position;
        }
        Require(best < float.MaxValue, $"{room.name} has a floor cell toward {neighbor.name}");

        var reference = data.CreateUnit(splitData[0], at + Vector3.down * 3f);
        float baseMaxHp = reference.GetComponentInChildren<CharacterHealth>().MaxHP;
        Object.Destroy(reference);
        ActiveAugment.Apply(new AugmentOffer { penalty = new AugmentPenalty { tier = AugmentTier.P1, kind = AugmentPenaltyKind.EnemyMaxHp, value = 50f } });
        try
        {
            map.SetCurrentRoom(room);
            var unit = data.CreateUnit(lion, at);
            room.RegisterEnemy(unit);
            var health = unit.GetComponentInChildren<CharacterHealth>();
            // 등장 연출이나 무적 창에 막힐 수 있으니 죽을 때까지 몇 번 친다.
            float deadline = Time.realtimeSinceStartup + 5;
            while (!health.IsDead && Time.realtimeSinceStartup < deadline)
            {
                health.TakeDamage(new DamageInfo(health.MaxHP * 8, DamageType.Fixed, GameManager.Instance.PLAYERCONTROLLER.gameObject, bypassGuard: true));
                for (int i = 0; i < 10 && !health.IsDead; i++) yield return null;
            }
            Require(health.IsDead, $"the dual split enemy {lion.name} dies");
            for (int i = 0; i < 3; i++) yield return null;

            var mine = ActiveEnemies(room.GetComponent<NormalRoomEvent>()).Where(e => e != null && e != unit).ToArray();
            var theirs = neighbor.TryGetComponent<IRoomEvent>(out var other) ? ActiveEnemies((Component)other) : new List<GameObject>();
            var splits = mine.Select(e => e.GetComponent<BaseEntity>()).Where(e => e != null && splitData.Contains(e.MinionData)).ToArray();
            Require(splits.Length == 2 && !theirs.Any(e => e != null && splits.Any(s => s.gameObject == e)),
                $"both splits join {room.name}, none join {neighbor.name} ({splits.Length} in room)");
            // 분열 프리팹이 다른 적의 데이터를 공유해도(Monster Mask → Small Lion) 몸은 각자의 분열 프리팹이어야 한다.
            string Body(BaseEntity e) => e.name.Replace("(Clone)", "").Trim();
            Require(splits.Any(s => Body(s) == pattern.splitPrefabA.name) && splits.Any(s => Body(s) == pattern.splitPrefabB.name),
                $"splits use both bodies {pattern.splitPrefabA.name}+{pattern.splitPrefabB.name} (got {string.Join(", ", splits.Select(s => s.name))})");
            foreach (var split in splits)
            {
                var splitHealth = split.GetComponentInChildren<CharacterHealth>();
                Require(splitHealth != null && splitHealth.MaxHP > baseMaxHp * 1.4f,
                    $"split {split.name} carries the augment penalty ({(splitHealth != null ? splitHealth.MaxHP : 0)} vs {baseMaxHp})");
            }
            Debug.Log($"[DungeonLayoutCheck] Split enemies stay in {room.name} next to {neighbor.name}.");
        }
        finally { ActiveAugment.ClearPenalty(); }
    }

    private static DoorController GetDestination(DoorController door)
        => (DoorController)typeof(DoorController).GetField("_destinationDoor", Private).GetValue(door);

    private static string LayoutSignature(MapGenerator map)
    {
        var rooms = map.CurrentGridLayout.Rooms.Select(room =>
            $"{room.Cell}:{room.Type}:{room.Prefab.name}");
        var doors = map.CurrentGridLayout.Doors.Select(door => $"{door.From}-{door.To}");
        return string.Join("|", rooms.Concat(doors)) + "|" + map.FloorElite?.name;
    }

    private static void VerifyDoorTravel(MapGenerator map)
    {
        var start = map.AllRooms[0];
        var neighbor = map.GetConnectedRooms(start).First();
        Require(RoomConnectivity.TryGetFacingAnchors(start, neighbor, false, out var anchor, out _), "spawn has a neighbor");
        var door = anchor.GetComponent<DoorController>();
        var moved = (bool)typeof(DoorController).GetMethod("DoTeleport", Private)
            .Invoke(door, new object[] { GameManager.Instance.PLAYERCONTROLLER });
        var hud = GetHudMap();
        Require(moved && map.CurrentRoom == neighbor && hud != null &&
            hud.Cast<RectTransform>().Any(child => child.gameObject.activeSelf &&
                child.name == $"RoomUI_{neighbor.name}" && child.anchoredPosition == Vector2.zero),
            "door movement updates the room and minimap focus");
        // 보간 몸(Player Melee.prefab m_Interpolate)과 Physics2D 자동 동기화 끔 때문에 transform만 옮기면 몸(rb)은 다음 물리 단계까지
        // 옛 방에 남는다. 순간이동은 몸·표시·속도를 함께 옮긴다(PlayerController.TeleportTo, X19-8).
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var body = player.GetComponent<Rigidbody2D>();
        Require(body.position == (Vector2)player.transform.position && body.linearVelocity == Vector2.zero,
            $"door movement moves the body with the transform: rb {body.position} transform {player.transform.position} v {body.linearVelocity}");
    }

    // 지도 클릭 이동은 문과 같은 규칙을 쓴다(X19-9·X24-4): 로딩 중에는 움직이지 않고, 암전 동안 입력이 막히며, 끝나면 풀리고
    // 현재 방이 목적지로 바뀐다. 내린 자리는 플레이어 몸이 설 수 있는 땅이다(방 중앙이 막혔으면 문 도착 지점).
    // 전체 지도 버튼의 onClick으로 부른다. 지금 방(문 이동으로 들어온 이웃)에서 처음 방(시작 방, 방문함)으로 간다.
    private static IEnumerator VerifyMapTeleport(MapGenerator map)
    {
        var player = GameManager.Instance.PLAYERCONTROLLER;
        foreach (var room in map.AllRooms)
        {
            Vector2 arrival = map.SafeArrival(room, player);
            Require(player.IsSafeStandPoint(arrival) && map.RoomAt(arrival) == room,
                $"{room.name}: map arrival {arrival} is safe ground inside the room");
        }
        var target = map.AllRooms[0];
        Require(map.CurrentRoom != target && Fader.FullScreenFader != null, "map teleport starts away from its target with a fader");
        // 앞 단계(문 이동)의 페이드가 끝난 뒤에 잰다. 아래 '페이드가 시작되지 않음' 판정이 그 페이드를 잡지 않게 한다.
        var running = typeof(Fader).GetField("_running", Private);
        float settle = Time.realtimeSinceStartup + 5f;
        while (running.GetValue(Fader.FullScreenFader) != null && Time.realtimeSinceStartup < settle) yield return null;
        Button FindButton()
        {
            UIBasedMiniMap.Instance.RefreshMap();
            var full = (RectTransform)typeof(UIBasedMiniMap).GetField("fullMapContainer", Private).GetValue(UIBasedMiniMap.Instance);
            var marker = full.Cast<RectTransform>().FirstOrDefault(child => child.name == $"RoomUI_{target.name}");
            Require(marker != null && marker.TryGetComponent(out Button button) && button.interactable,
                "visited start room has a full-map travel button");
            return marker.GetComponent<Button>();
        }

        var loader = UnityNote.SceneLoader.Instance;
        var loading = typeof(UnityNote.SceneLoader).GetField("_isLoading", Private);
        Require(loader != null && loading != null, "scene loader exists to force a loading state");
        Vector3 before = player.transform.position;
        var current = map.CurrentRoom;
        loading.SetValue(loader, true);
        try { FindButton().onClick.Invoke(); }
        finally { loading.SetValue(loader, false); }
        // 옛 코드도 암전 뒤에야 옮겼으므로 위치·방만으로는 관문을 못 본다. 페이드가 시작되지 않았는지도 직접 본다.
        bool fading = running.GetValue(Fader.FullScreenFader) != null;
        Require(player.transform.position == before && map.CurrentRoom == current && !player.IsInputBlocked && !fading,
            "map travel is ignored while a scene is loading");

        FindButton().onClick.Invoke();
        Require(player.IsInputBlocked, "map travel blocks input during the fade");
        float deadline = Time.realtimeSinceStartup + 5f;
        while (player.IsInputBlocked && Time.realtimeSinceStartup < deadline) yield return null;
        var body = player.GetComponent<Rigidbody2D>();
        Require(!player.IsInputBlocked && map.CurrentRoom == target, "map travel releases input and enters the target room");
        Require(player.IsSafeStandPoint(player.transform.position) && body.position == (Vector2)player.transform.position,
            $"map travel lands on safe ground with the body: rb {body.position} transform {player.transform.position}");
        Debug.Log("[DungeonLayoutCheck] Map travel gating and landing passed.");
    }

    private static IEnumerator VerifyShop(MapGenerator map)
    {
        var shop = map.AllRooms.First(room => room.roomType == RoomType.Shop);
        var npc = shop.GetComponentInChildren<ShopNPC>();
        Require(shop.GetComponent<ShopRoomEvent>() != null && npc != null && npc.Stock.Count > 0 &&
            npc.Interact(GameManager.Instance.PLAYERCONTROLLER.gameObject) && ShopPopupUI.IsOpen,
            "generated shop initializes stock and opens its popup");
        var popup = ShopPopupUI.Ensure();
        float opened = Time.realtimeSinceStartup + .25f;
        while (Time.realtimeSinceStartup < opened) yield return null;
        Canvas.ForceUpdateCanvases();
        var canvas = popup.GetComponent<Canvas>();
        var display = PixelViewport.CalculateDisplayRect(Screen.width, Screen.height);
        Require(canvas != null && !canvas.pixelPerfect && canvas.worldCamera == PixelArtUpscaleRig.RenderCamera &&
            canvas.worldCamera.targetTexture.width == display.width &&
            canvas.worldCamera.targetTexture.height == display.height,
            "dynamically opened shop renders at the viewport resolution");
        var labels = popup.GetComponentsInChildren<TextMeshProUGUI>().Where(label => !string.IsNullOrWhiteSpace(label.text)).ToArray();
        Require(labels.Length > 3, "shop renders generated item names, prices and buttons");
        foreach (var label in labels) PresentationRegressionCheck.VerifyPixelLabel(label);
        var descriptions = popup.GetComponentsInChildren<ScrollRect>();
        Require(descriptions.Length > 0 && descriptions.All(scroll => scroll.content != null &&
            scroll.viewport.GetComponent<RectMask2D>() != null), "shop descriptions stay in their masked card area");
        PresentationRegressionCheck.SaveFrame(canvas.worldCamera.targetTexture, "ShopTypography");
        var longDescription = descriptions[0];
        longDescription.content.GetComponent<TextMeshProUGUI>().text = string.Join("\n", Enumerable.Repeat("상품 설명", 15));
        Canvas.ForceUpdateCanvases();
        yield return null;
        var wheel = PresentationRegressionCheck.VerifyWheelStep(longDescription, "shop description");
        while (wheel.MoveNext()) yield return wheel.Current;
        popup.Close();
        Require(!ShopPopupUI.IsOpen, "shop closes after interaction");
        Debug.Log("[DungeonLayoutCheck] Shop stock and popup passed.");
    }

    private static IEnumerator VerifyRebuild(MapGenerator map, int seed)
    {
        string signature = LayoutSignature(map);
        var previousRooms = map.AllRooms.ToArray();
        var previousMarkers = GetHudMap().Cast<RectTransform>()
            .Where(child => child.name.StartsWith("RoomUI_", StringComparison.Ordinal)).ToArray();
        var ground = (Tilemap)typeof(MapGenerator).GetField("globalGroundTilemap", Private).GetValue(map);
        var spareCell = ground.cellBounds.max + new Vector3Int(16, 16, 0);
        spareCell.z = 0;
        var sample = ground.GetUsedTilesCount();
        var tiles = new TileBase[sample];
        ground.GetUsedTilesNonAlloc(tiles);
        ground.SetTile(spareCell, tiles.First(tile => tile != null));
        map.SetNextLayoutSeed(seed);
        map.StartCoroutine(map.GenerateMapCoroutine());
        while (!map.IsMapGenerationCompleted) yield return null;
        yield return null;

        Require(previousRooms.All(room => room == null) && previousMarkers.All(marker => marker == null) &&
            !ground.HasTile(spareCell), "same-scene rebuild removes previous rooms, minimap markers and tiles");
        Require(LayoutSignature(map) == signature, "same-scene rebuild reproduces the requested layout");
        VerifyScene(map);
        Debug.Log("[DungeonLayoutCheck] Same-scene cleanup and regeneration passed.");
    }

    private static RectTransform GetHudMap()
        => (RectTransform)typeof(UIBasedMiniMap).GetField("hudMapContainer", Private).GetValue(UIBasedMiniMap.Instance);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[DungeonLayoutCheck] " + message);
    }
}
