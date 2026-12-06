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
        string firstNormal = null;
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
