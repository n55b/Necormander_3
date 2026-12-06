using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class WorkshopTrial
{
    internal static WorkshopCatalog Library;
    internal static WorkshopRoom Draft;
    // 시험에 쓰는 방 문서. 방 편집의 Draft와 분리해 시험장이 편집 중인 방을 덮지 않는다.
    internal static WorkshopRoom Stage { get; private set; }
    internal const string ArenaId = "a7e2a7e2a7e2a7e2a7e2a7e2a7e2a7e2";
    internal static Vector2 View;
    internal static int Zoom = 1;
    internal static Vector3? Cursor;
    internal static bool Active { get; private set; }
    internal static string SaveFolder { get; private set; }
    private static UnityEngine.Random.State previousRandom;
    private static LightingPreview previousLook, previousBase;   // 마을 시험의 편집기가 Base를 바꾸므로 Active와 함께 되돌린다
    internal static WorkshopVillage Village { get; private set; }
    internal static WorkshopFloor FloorTest { get; private set; }
    internal static bool RoomTest => Active && FloorTest == null;
    internal static int Seed => FloorTest?.seed ?? Stage.seed;
    // Only a single-room test replaces a room; floor tests play the saved prefabs as they are.
    internal static WorkshopRoom RoomAt(Vector2Int cell) => RoomTest && cell==Vector2Int.zero ? Stage : null;
    internal static bool ReturnToFloor;
    // Test-only option chosen in the battle panel. Kept in player prefs, never written into the room.
    private const string WalkModeKey = "Workshop.WalkMode";
    internal static bool WalkMode
    {
        get => PlayerPrefs.GetInt(WalkModeKey, 0) == 1;
        set { PlayerPrefs.SetInt(WalkModeKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }
    // 시험장·적 시험(콘텐츠 시험, Stage.id==ArenaId)은 걷기 모드를 무시한다. 방 시험(Stage=편집 중인 방)은 그대로다.
    internal static bool Walking => RoomTest && WalkMode && Stage?.id != ArenaId;
    // 방 하나 시험에서 보스방·엘리트 방에 나올 상대. 제작실 전투 설정에서 고르며 방에는 저장하지 않는다.
    // 보스방은 이 보스가 나오고, 엘리트 방은 null이면 게임처럼 엘리트 목록에서 무작위로 나온다.
    internal static EnemyMinionDataSO TrialFoe;
    internal static bool CanRestart => Active && Village == null && !UnityNote.SceneLoader.IsLoading;
    // Loads the same test again: same room, start point, seed and options, everything back to its first state.
    internal static bool Restart()
    {
        if (!CanRestart) return false;
        var cursor = Cursor; var floor = FloorTest;
        End();
        return Begin(cursor, floor);
    }
    internal static DungeonLayout PlannedFloor { get; private set; }
    internal static EnemyMinionDataSO PlannedElite { get; private set; }
    private static bool previousTutorial;
    internal static readonly Stack<string> Undo = new(), Redo = new();
    // 실행 취소 깊이. 스냅샷 하나가 방 문서 전체(압축 JSON)라 끝없이 쌓지 않는다. 깊이가 느는 곳은 편집 끝(EndStroke) 하나다.
    internal const int UndoLimit = 200;
    internal static void PushUndo(string snapshot)
    {
        if (Undo.Count >= UndoLimit)
        {
            // Stack은 위(최근)부터 열거한다: 최근 UndoLimit-1개를 남기고 가장 오래된 것을 버린다.
            var kept = Undo.Take(UndoLimit - 1).Reverse().ToArray();
            Undo.Clear();
            foreach (var entry in kept) Undo.Push(entry);
        }
        Undo.Push(snapshot);
    }
    // 콘텐츠 시험이 넣는 (문서 id, 개수): 아이템은 주머니에 넣고, 적은 시험장에 소환한다. 소환수는 개수 자리에 칸 번호(1 활성·2 대기)다.
    // 장비는 개수 1(단계는 장비의 upgradeStage, EquipmentInstance.Roll)이다.
    // WorkshopReturn이 플레이어 준비 뒤 처리한다. 방·층·적 방 시험은 비운다.
    internal static readonly List<(string id,int count)> Loadout = new();
    // 시험 소환수 두 칸(문서 id). null = 기본(칸 1 = 소환수 화면에서 고른 소환수, 칸 2 = 자동 짝), "" = 비움.
    // 소환수 화면 [시험 짝]과 시험 도구막대의 소환수 패널이 고치고, 시험을 오가도 남는다.
    internal static readonly string[] Pair = new string[2];
    public const string SceneName = "LevelWorkshop";
    public const string ScenePath = "Assets/Scenes/LevelWorkshop.unity";

    public static bool Available =>
#if UNITY_EDITOR
        UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(ScenePath)!=null;
#else
        Application.CanStreamedLevelBeLoaded(SceneName);
#endif

    public static bool Open()
    {
        return Application.isPlaying && SceneManager.GetActiveScene().path != ScenePath &&
            !UnityNote.SceneLoader.IsLoading && Available && UnityNote.SceneLoader.Load(SceneName);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        SceneManager.sceneLoaded -= Loaded;
        Village=null; PlannedFloor=null; PlannedElite=null; Active=false; FloorTest=null; ReturnToFloor=false; Library=null; Draft=null; Stage=null; Zoom=1; Cursor=null; TrialFoe=null;
        Undo.Clear(); Redo.Clear(); Loadout.Clear(); Pair[0]=Pair[1]=null;
    }
    internal static bool Play(Vector3? cursor)
    {
        Stage=Draft; Loadout.Clear();
        return Begin(cursor,null);
    }
    // 전투 없는 빈 방(첫 inPool Spawn 원본) 가운데에 플레이어, 오른쪽 1.5~3 유닛 걸을 수 있는 칸에 허수아비. 문서는 저장하지 않는다.
    internal static bool PlayArena()
    {
        var template=Library.rooms.First(r=>r.type==RoomType.Spawn && r.inPool);
        var dummy=Library.Dummy ?? throw new InvalidDataException("허수아비가 카탈로그에 없습니다. Tools > 제작실 > 원본 카탈로그 다시 굽기를 실행하세요.");
        var root=template.room.transform;
        var ground=WorkshopCatalog.Map(root,0);
        var wall=WorkshopCatalog.Map(root,1); var blocked=WorkshopCatalog.Map(root,3);
        bool Walkable(Vector3Int c)=>ground.HasTile(c) && wall?.HasTile(c)!=true && blocked?.HasTile(c)!=true;   // WorkshopPreview.Walkable과 같은 규칙
        Vector3 Local(Vector3Int c)=>root.InverseTransformPoint(ground.GetCellCenterWorld(c));
        var cells=new List<Vector3>();
        foreach (var c in ground.cellBounds.allPositionsWithin) if (Walkable(c)) cells.Add(Local(c));
        var middle=root.InverseTransformPoint(ground.transform.TransformPoint(ground.localBounds.center));
        var start=cells.OrderBy(p=>Vector2.Distance(p,middle)).First();                 // 가운데에서 가장 가까운 바닥
        var spot=cells.Where(p=>p.x>start.x && Vector2.Distance(p,start) is >= 1.5f and <= 3f)
            .OrderBy(p=>Vector2.Distance(p,start)).Select(p=>(Vector3?)p).FirstOrDefault() ?? start+Vector3.right*1.5f;
        var arena=new WorkshopRoom{id=ArenaId,title="시험장",template=template.id,baseRevision=template.revision};
        arena.pieces.Add(new WorkshopRoom.Piece{id="dummy",catalog=dummy.id,local=spot});
        Stage=arena;
        return Begin(start,null);
    }
    // 엘리트·보스 하나와 싸우는 방 시험(몬스터 화면 F6). 전용 방이 있으면 그 원본, 없으면 그 종류의 첫 inPool 원본.
    // 상대는 방 시험과 같은 TrialFoe·PrepareFoe가 넣는다. 방 편집의 시험은 Play 전에 TrialFoe를 다시 정하므로 덮어써도 된다.
    internal static bool PlayFoe(EnemyMinionDataSO foe)
    {
        var type=foe.tier==EnemyTier.Boss ? RoomType.Boss : RoomType.Elite;
        var template=(foe.dedicatedRoomPrefab!=null ? Library.rooms.FirstOrDefault(r=>r.room!=null && r.room.gameObject==foe.dedicatedRoomPrefab) : null)
            ?? Library.rooms.FirstOrDefault(r=>r.type==type && r.inPool)
            ?? throw new InvalidDataException((type==RoomType.Boss ? "보스" : "엘리트")+" 방 원본이 카탈로그에 없습니다.");
        Stage=new WorkshopRoom{id=ArenaId,title="시험장",template=template.id,baseRevision=template.revision};
        TrialFoe=foe; Loadout.Clear();
        return Begin(null,null);
    }
    // F6 시험의 방 조립(MapGenerator가 시험 방 칸에 부른다). 자동 점검 '방 · 조립 일치'가 같은 길로 저장 쪽과 비교한다.
    internal static void Assemble(WorkshopRoom doc, Transform room) =>
        WorkshopGeometry.Assemble(doc, room, Library, Library.FindRoom(doc.template).tutorialOrder > 0, true);
    internal static bool PlayFloor(WorkshopFloor settings){ Loadout.Clear(); return Begin(null,settings); }
    private static bool Begin(Vector3? cursor, WorkshopFloor floor)
    {
        if (Active || UnityNote.SceneLoader.IsLoading) return false;
        if (floor == null) Stage.Validate(Library);
        if (floor!=null)
        {
            PlannedFloor=floor.Preview(Library,out var elite); PlannedElite=elite;
        }
        Village=floor?.scenario==WorkshopFloor.Scenario.Village ? WorkshopVillage.Load() : null;
        FloorTest=floor; ReturnToFloor=floor!=null;
        previousTutorial=TutorialFlow.IsRunning;
        TutorialFlow.IsRunning=floor?.scenario==WorkshopFloor.Scenario.Tutorial;
        Cursor=cursor;
        previousLook=LightingPreview.Active; previousBase=LightingPreview.Base; previousRandom=UnityEngine.Random.state;
        // 시험 세이브 폴더 하나를 시작마다 비운다: 다시 하기(End+Begin)도 빈 세이브로 시작하고, 이전 실행·충돌이 남긴 폴더도 여기서 치운다.
        // 검증 격리 복사본은 제품 이름이 달라(Invoke-UnityVerification.ps1) temporaryCachePath를 공유하지 않는다. SaveSystem.Save가 폴더를 다시 만든다.
        SaveFolder=Path.Combine(Application.temporaryCachePath,"WorkshopTrial");
        try { if (Directory.Exists(SaveFolder)) Directory.Delete(SaveFolder,true); }
        catch (IOException e) { Debug.LogWarning($"[WorkshopTrial] 시험 세이브 폴더를 비우지 못했습니다: {e.Message}"); }
        catch (UnauthorizedAccessException e) { Debug.LogWarning($"[WorkshopTrial] 시험 세이브 폴더를 비우지 못했습니다: {e.Message}"); }
#if UNITY_EDITOR || LEVEL_WORKSHOP
        if (ProjectContentStore.Authoring) DraftStore.Preview(true);   // 미저장 초안으로 시험한다. End가 저장값으로 되돌린다
#endif
        Active=true;
        SceneManager.sceneLoaded+=Loaded;
        UnityEngine.Random.InitState(Seed);
        if (UnityNote.SceneLoader.Load(floor?.scenario==WorkshopFloor.Scenario.Village ? "VillageScene" : "BattleScene")) return true;
        End();
        return false;
    }
    private static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode!=LoadSceneMode.Single) return;
        if (scene.name!=SceneName && scene.name!="StartScene")
        {
            if (Village!=null && scene.name!="VillageScene") { LightingPreview.Active=previousLook; LightingPreview.Base=previousBase; }
#if UNITY_EDITOR || LEVEL_WORKSHOP
            var hud=new GameObject("Workshop test controls");
            hud.AddComponent<WorkshopReturn>();
#endif
        }
        else End();
    }
    private static void End()
    {
        SceneManager.sceneLoaded-=Loaded;
        UnityEngine.Random.state=previousRandom; LightingPreview.Active=previousLook; LightingPreview.Base=previousBase;
        TutorialFlow.IsRunning=previousTutorial;
        Village=null; PlannedFloor=null; PlannedElite=null; Active=false; FloorTest=null;
#if UNITY_EDITOR || LEVEL_WORKSHOP
        DraftStore.Preview(false);
#endif
    }

    internal static DungeonLayout Layout()
    {
        var source=Library.FindRoom(Stage.template);
        var neighbors=Library.rooms.First(r=>r.type==RoomType.Spawn && r.inPool);
        var directions=source.room.GetComponentsInChildren<RoomAnchor>(true).Select(a=>a.direction)
            .Concat(Stage.exits.Select(e=>e.direction)).Distinct().Where(RoomConnectivity.IsCardinal).ToList();
        var rooms=new List<DungeonLayout.Room> { new(Vector2Int.zero,source.type,source.room.gameObject,directions) };
        var links=new List<DungeonLayout.Door>();
        foreach (var direction in directions)
        {
            if (!neighbors.room.GetComponentsInChildren<RoomAnchor>(true).Any(a=>a.direction==-direction)) continue;
            links.Add(new DungeonLayout.Door(0,rooms.Count));
            rooms.Add(new DungeonLayout.Room(direction,RoomType.Spawn,neighbors.room.gameObject,new[]{-direction}));
        }
        return new DungeonLayout(DungeonLayoutMode.Normal,rooms,links);
    }
    internal static void PositionPlayer(MapGenerator generator, PlayerController player)
    {
        var room=generator.AllRooms[0];
        var anchor=room.anchors.FirstOrDefault(a=>a.isUsed);
        Vector3 pos=room.transform.position+(Vector3)room.centerOffset;
        if (Cursor.HasValue) pos=room.transform.TransformPoint(Cursor.Value);
        else if (anchor!=null) pos=anchor.transform.position-(Vector3)(Vector2)anchor.direction*2;
        if (NavMesh.SamplePosition(pos,out var hit,4,Layers.GroundAreas)) pos=hit.position;
        player.TeleportTo(pos);
        generator.SetCurrentRoom(room);
        if (Walking)
        {
            // Walk mode: the room counts as cleared, so neither the start nor the centre trigger begins combat.
            room.isCleared = true; room.hasBeenVisited = true;
            generator.DrawRoomOnMinimap(room);
            return;
        }
        if (room.roomType is RoomType.Elite or RoomType.Boss) PrepareFoe(room);
        if (RoomConnectivity.IsCombat(room.roomType)) room.StartCombatEvent();
        else room.ForceEnter();
    }

    // A single room is tested as floor 1, and floor 1 has no boss and skips elite fights. So the opponent chosen
    // in the workshop is put on the room's event here, before combat starts, and an elite room is played as the
    // first floor that keeps its elite fight. Only the test scene changes; the room prefab and the game data do not.
    private static void PrepareFoe(RoomInstance room)
    {
        if (!RoomTest) return;
        if (room.roomType == RoomType.Boss)
        {
            var boss = room.GetComponent<BossRoomEvent>();
            if (boss != null && TrialFoe != null) SetEventField(boss, "specificBossData", TrialFoe);
            return;
        }
        var elite = room.GetComponent<EliteRoomEvent>();
        if (elite == null) return;
        if (TrialFoe != null) SetEventField(elite, "forcedElite", TrialFoe);
        var game = GameManager.Instance;
        var settings = game != null ? game.CurrentStageMapData : null;
        if (settings == null || !elite.SkipEncounterForCurrentFloor) return;
        for (int floor = 1; floor <= 99; floor++)
        {
            var tuning = settings.GetTuningForFloor(floor);
            if (tuning != null && tuning.skipEliteEncounter) continue;
            game.currentFloor = floor;
            return;
        }
    }

    // The room events keep these as serialized private fields (set per prefab); the test sets them on its own copy.
    private static void SetEventField(Component target, string name, object value)
    {
        var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        if (field == null) { Debug.LogWarning("[WorkshopTrial] 시험 상대를 넣을 칸이 없습니다 · " + target.GetType().Name + "." + name); return; }
        field.SetValue(target, value);
    }
}
