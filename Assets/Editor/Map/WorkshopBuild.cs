using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class WorkshopBuild
{
    private const string PreviousStartScene = "Workshop.PreviousPlayModeStartScene";
    private const string PlayMenu = "Tools/제작실/플레이 모드에서 열기";
    private const string CatalogPath=WorkshopCatalog.AssetPath;
    // 배치물(적·소품·함정) 프리팹 폴더. 굽기와 카탈로그 감시기(WorkshopCatalogWatcher)가 같이 본다: 감시하지 않는 폴더의 프리팹을 지우면 빈 배치물이 남는다.
    internal static readonly string[] PieceFolders = { "Assets/Prefabs/Enemy", "Assets/Prefabs/Map/Objects", "Assets/Prefabs/Traps" };
    // Unity tile palettes the level workshop's tile tab copies, layout included. Every tile in them can be painted,
    // whether or not a room uses it yet. Add a palette here to bring its tiles into the workshop.
    internal static readonly string[] Palettes = { "Assets/Resources/Sprites/Tile/Field_Tilemap/Field_Tilemap.prefab" };

    [InitializeOnLoadMethod]
    private static void RestoreStartSceneAfterLaunch()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode) RestoreStartScene();
        };
    }

    private static void RestoreStartScene()
    {
        string previous = SessionState.GetString(PreviousStartScene, "unset");
        if (previous == "unset") return;
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null :
            AssetDatabase.LoadAssetAtPath<SceneAsset>(AssetDatabase.GUIDToAssetPath(previous));
        SessionState.EraseString(PreviousStartScene);
    }

    // 컴파일 오류 등으로 플레이 진입이 거절되면 대기 표시(자동 점검·소환수 시험)와 바꾼 시작 씬이 남아,
    // 다음 평범한 Play가 제작실에서 시작해 점검을 돌린다(D2-072·073). 약 10틱 뒤에도 진입 중이 아니면 forget으로 지운다.
    // 진입하면 도메인 재로드가 이 콜백을 지우고, 재로드가 없거나 느린 진입이면 isPlayingOrWillChangePlaymode가 참이라 아무것도 하지 않는다.
    internal static void ForgetIfPlayRefused(Action forget)
    {
        int ticks = 0;
        void Tick()
        {
            if (++ticks < 10) return;
            EditorApplication.update -= Tick;
            if (!EditorApplication.isPlayingOrWillChangePlaymode) forget();
        }
        EditorApplication.update += Tick;
    }

    [MenuItem(PlayMenu, true)]
    internal static bool CanOpenInPlayMode() =>
        !EditorApplication.isCompiling && !EditorApplication.isUpdating &&
        (EditorApplication.isPlaying ? EditorApplication.isPlayingOrWillChangePlaymode &&
            !UnityNote.SceneLoader.IsLoading && SceneManager.GetActiveScene().path != WorkshopTrial.ScenePath :
            !EditorApplication.isPlayingOrWillChangePlaymode);

    [MenuItem(PlayMenu)]
    internal static void OpenInPlayMode()
    {
        if (!CanOpenInPlayMode()) return;
        if (EditorApplication.isPlaying)
        {
            WorkshopTrial.Open();
            return;
        }
        var workshop = AssetDatabase.LoadAssetAtPath<SceneAsset>(WorkshopTrial.ScenePath);
        if (workshop == null) { Debug.LogError("제작실 씬을 찾을 수 없습니다. " + WorkshopTrial.ScenePath); return; }
        var previous = EditorSceneManager.playModeStartScene;
        SessionState.SetString(PreviousStartScene, previous == null ? string.Empty :
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(previous)));
        EditorSceneManager.playModeStartScene = workshop;
        EditorApplication.EnterPlaymode();
        ForgetIfPlayRefused(() => { SessionState.EraseBool(WorkshopSelfCheck.PendingKey); RestoreStartScene(); });
    }
    [MenuItem("Tools/제작실/원본 카탈로그 다시 굽기")]
    public static void Bake()
    {
        var library=AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(CatalogPath);
        if (library==null)
        {
            library=ScriptableObject.CreateInstance<WorkshopCatalog>();
            AssetDatabase.CreateAsset(library,CatalogPath);
        }
        library.generation=AssetDatabase.LoadAssetAtPath<MapGenerationDataSO>("Assets/SOData/Map/MapGenerationData.asset");
        library.playerPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab");
        library.dialogueTable=AssetDatabase.LoadAssetAtPath<DialogueTableSO>("Assets/SOData/Dialogue/DialogueTable.asset");
        library.editableFonts=new[] {("Small","Galmuri9"),("Body","Galmuri11"),("Micro","Galmuri7"),
            ("Emphasis","Galmuri11-Bold"),("Large","Galmuri14")}.Select(pair=>new WorkshopCatalog.EditableFont {
                bitmap=AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Resources/PixelFonts/"+pair.Item1+".asset"),
                source=AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/"+pair.Item2+".ttf")
            }).ToArray();
        var pool=AssetDatabase.LoadAssetAtPath<RoomPrefabDataSO>("Assets/SOData/Map/RoomPrefabData.asset");
        library.roomPool=pool;
        const string ManagerPath="Assets/Prefabs/GameManager.prefab";
        var managerPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(ManagerPath);
        if (managerPrefab==null) throw new FileNotFoundException("원본 카탈로그 굽기: GameManager 프리팹이 없습니다 · "+ManagerPath,ManagerPath);
        var manager=managerPrefab.GetComponentInChildren<DataManager>(true);
        if (manager==null) throw new InvalidDataException("원본 카탈로그 굽기: GameManager 프리팹에 DataManager가 없습니다 · "+ManagerPath);
        library.clusters=manager.ENEMY_CLUSTERS.Where(c=>c!=null && c.enemies!=null &&
            c.enemies.Exists(e=>e.enemyData!=null && e.count>0)).Distinct()
            .OrderBy(c=>c.name,StringComparer.Ordinal).Select(c=>new WorkshopCatalog.Cluster {
                id=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(c)), asset=c
            }).ToArray();
        var templates=new List<WorkshopCatalog.Template>();
        var tileSet=new HashSet<TileBase>();
        foreach (var id in AssetDatabase.FindAssets("t:Prefab",new[]{WorkshopPrefabs.Root}).OrderBy(AssetDatabase.GUIDToAssetPath,StringComparer.Ordinal))
        {
            string path=AssetDatabase.GUIDToAssetPath(id);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var room=prefab.GetComponent<RoomInstance>();
            if (room==null) continue;
            var entry=pool.roomEntries.FirstOrDefault(e=>e.prefabs.Contains(prefab));
            templates.Add(new WorkshopCatalog.Template { id=id,title=prefab.name,room=room,
                revision=Revision(path),inPool=entry!=null,
                type=entry?.roomType ?? room.roomType, tutorialOrder=library.generation.tutorialRooms.IndexOf(prefab)+1 });
            foreach (var map in prefab.GetComponentsInChildren<Tilemap>(true))
            {
                var tiles=new TileBase[map.GetUsedTilesCount()]; map.GetUsedTilesNonAlloc(tiles);
                foreach(var tile in tiles) if(tile!=null) tileSet.Add(tile);
            }
        }
        var paletteTiles=PaletteTiles();
        foreach (var cell in paletteTiles) tileSet.Add(cell.tile);
        var village=EditorSceneManager.OpenPreviewScene("Assets/Scenes/VillageScene.unity");
        try
        {
            library.villageActors=village.GetRootGameObjects().SelectMany(go=>go.GetComponentsInChildren<NPCBase>(true))
                .Select(npc=>new SerializedObject(npc).FindProperty("workshopId").stringValue)
                .Where(id=>!string.IsNullOrEmpty(id)).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        }
        finally { EditorSceneManager.ClosePreviewScene(village); }
        library.rooms=templates.ToArray();
        foreach (var id in AssetDatabase.FindAssets("t:WorkshopTerrainTile"))
            tileSet.Add(AssetDatabase.LoadAssetAtPath<WorkshopTerrainTile>(AssetDatabase.GUIDToAssetPath(id)));
        library.tiles=tileSet.Select(t=>{
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(t,out string guid,out long local);
            return new WorkshopCatalog.TileEntry { id=guid+"-"+local,tile=t };
        }).OrderBy(t=>t.id,StringComparer.Ordinal).ToArray();
        var tileIds=library.tiles.ToDictionary(t=>t.tile,t=>t.id);
        library.paletteCells=paletteTiles.Select(c=>new WorkshopCatalog.PaletteCell { palette=c.palette,tile=tileIds[c.tile],x=c.x,y=c.y }).ToArray();
        library.pieces=AssetDatabase.FindAssets("t:Prefab",PieceFolders)
            .OrderBy(AssetDatabase.GUIDToAssetPath,StringComparer.Ordinal).Select(id=>{
                string path=AssetDatabase.GUIDToAssetPath(id);
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // 허수아비는 전투 없는 시험장에 바로 서 있어야 하므로 소품으로 둔다(적 배치물은 전투 방의 비활성 묶음에만 들어간다).
                bool dummy=prefab.name==WorkshopCatalog.DummyName;
                return new WorkshopCatalog.Piece { id=id,prefab=prefab,enemy=path.StartsWith("Assets/Prefabs/Enemy/") && !dummy,
                    trap=path.StartsWith("Assets/Prefabs/Traps/") };
            }).Where(p=>!p.enemy || (p.prefab.name.StartsWith("Monster ") && p.prefab.GetComponentInChildren<BaseEntity>(true)!=null))
            .OrderBy(p=>p.prefab.name==WorkshopCatalog.DummyName)   // 소품 팔레트 맨 뒤: 기본 소품(props[0])과 검사 기대가 바뀌지 않게
            .ToArray();
        library.assets=WorkshopCatalog.BakeAssets(library.playerPrefab);
        library.pouchPreview=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/PouchUI.prefab");
        // 자동 재기준이 이 굽기를 부르므로 사용자가 저장하지 않은 다른 에셋까지 저장하지 않는다.
        EditorUtility.SetDirty(library); AssetDatabase.SaveAssetIfDirty(library);
        if (!File.Exists(WorkshopTrial.ScenePath))
        {
            if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                EditorSceneManager.OpenScene("Assets/Scenes/StartScene.unity");
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var root=new GameObject("Level Workshop"); SceneManager.MoveGameObjectToScene(root,scene);
            root.AddComponent<RoomWorkshopWindow>().catalog=library;
            var events=new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            SceneManager.MoveGameObjectToScene(events,scene);
            EditorSceneManager.SaveScene(scene,WorkshopTrial.ScenePath); EditorSceneManager.CloseScene(scene,true);
            if(previous.IsValid()) SceneManager.SetActiveScene(previous);
        }
        WorkshopCatalogWatcher.AssetsDirty=false;   // 그림·손·음원 후보를 방금 구웠다. 다음 플레이 전 점검은 그 뒤에 바뀐 것이 있을 때만 다시 스캔한다
        Debug.Log($"[Workshop] {templates.Count} templates, {library.tiles.Length} tiles ({library.paletteCells.Length} in palettes), {library.pieces.Length} pieces");
    }

    // Each painted cell of the listed palettes, placed from the palette's top-left used cell.
    // The palette prefab is only read; its bounds are measured here rather than compressed on the asset.
    internal static List<(string palette,TileBase tile,int x,int y)> PaletteTiles()
    {
        var result=new List<(string,TileBase,int,int)>();
        foreach (var path in Palettes)
        {
            var palette=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (palette==null) { Debug.LogWarning("[Workshop] 타일 팔레트를 찾을 수 없습니다: "+path); continue; }
            var cells=new List<(TileBase tile,Vector3Int at)>();
            foreach (var map in palette.GetComponentsInChildren<Tilemap>(true))
                foreach (var at in map.cellBounds.allPositionsWithin)
                {
                    var tile=map.GetTile(at);
                    if (tile!=null) cells.Add((tile,at));
                }
            if (cells.Count==0) continue;
            int left=cells.Min(c=>c.at.x), top=cells.Max(c=>c.at.y);
            foreach (var (tile,at) in cells) result.Add((palette.name,tile,at.x-left,top-at.y));
        }
        return result;
    }
    // Hierarchy paths in a draft refer to this exact authored base and its nested prefabs.
    internal static string Revision(string roomPath)
    {
        using var hash=SHA256.Create();
        foreach (var dependency in AssetDatabase.GetDependencies(roomPath).Where(p=>p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.Ordinal))
        {
            // Git checks prefabs out as LF or CRLF depending on the machine. Hash the LF form so every checkout agrees.
            var bytes=System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(dependency).Replace("\r\n","\n"));
            hash.TransformBlock(bytes,0,bytes.Length,null,0);
        }
        hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
        return BitConverter.ToString(hash.Hash).Replace("-","");
    }
    internal const string WorkshopProfilePath="Assets/Settings/Build Profiles/Workshop Windows.asset";
    // 빌드 도중 Unity가 죽으면 finally가 돌지 않아 ProjectSettings에 'Level Workshop'이 남고 세이브·PlayerPrefs 경로가 바뀐다.
    // 바꾸기 전 원래 이름을 Library에 적어 두고, 다음 에디터 로드에서 남아 있으면 되돌린다.
    private const string PendingPlayerNames="Library/WorkshopBuild.PlayerNames.txt";

    [InitializeOnLoadMethod]
    private static void RestorePlayerNamesAfterCrash()
    {
        if (!File.Exists(PendingPlayerNames)) return;
        var names=File.ReadAllLines(PendingPlayerNames);
        if (names.Length>=2) { PlayerSettings.companyName=names[0]; PlayerSettings.productName=names[1]; }
        File.Delete(PendingPlayerNames);
    }

    // 정의(LEVEL_WORKSHOP·UNIVERSAL_PROFILING_NO_ALLOC)와 대상은 Workshop Windows 프로필이 정한다. 활성 프로필(배포 DEMO_BUILD)이 섞이지 않는다.
    // UNIVERSAL_PROFILING_NO_ALLOC: URP의 카메라별 샘플러 캐시가 렌더한 미리보기 카메라마다 키를 남기지 않게 한다.
    // 이 프로필을 활성으로 만들지 않는다. 활성이면 에디터에도 LEVEL_WORKSHOP이 붙는다.
    [MenuItem("Tools/제작실/Windows 제작판 빌드")]
    public static void BuildWindows()
    {
        Bake();
        var profile=AssetDatabase.LoadAssetAtPath<UnityEditor.Build.Profile.BuildProfile>(WorkshopProfilePath)
            ?? throw new FileNotFoundException(WorkshopProfilePath);
        // 매 빌드마다 현재 빌드 설정 장면 + 시험 장면으로 다시 채운다. 내용이 같으면 저장해도 차이가 없다.
        profile.overrideGlobalScenes=true;
        profile.scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).Append(WorkshopTrial.ScenePath).Distinct()
            .Select(path=>new EditorBuildSettingsScene(path,true)).ToArray();
        // ponytail: 회사·제품명은 프로필의 '플레이어 설정 사용자 지정'(공개 API 없음, Build Profiles 창에서만 설정)으로 옮기면 이 교체가 사라진다.
        // 그 전까지는 전역 PlayerSettings를 잠시 바꾸고 Library 기록으로 충돌 뒤 복구를 보장한다.
        string product=PlayerSettings.productName, company=PlayerSettings.companyName;
        File.WriteAllLines(PendingPlayerNames,new[]{company,product});
        try
        {
            PlayerSettings.companyName="Necromander";
            PlayerSettings.productName="Level Workshop";
            var options=new BuildPlayerWithProfileOptions { buildProfile=profile, locationPathName="Builds/LevelWorkshop/Windows/NecromanderWorkshop.exe" };
            if(BuildPipeline.BuildPlayer(options).summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException("Workshop player build failed.");
        }
        finally
        {
            PlayerSettings.productName=product; PlayerSettings.companyName=company;
            File.Delete(PendingPlayerNames);
        }
    }
}
