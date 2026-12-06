using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Keeps the workshop catalog in step with the room prefabs so a deleted, renamed or re-created
// prefab never leaves a stale entry behind (the cause of the empty-room crashes in the workshop lists).
// 굽기가 읽는 배치물 프리팹(WorkshopBuild.PieceFolders)·타일 팔레트·지형 붓도 같이 본다: 지운 소품이 카탈로그에 빈 배치물로 남지 않게.
// 그림·손·음원 후보(assets)는 플레이 시작 전에 비교하되, 그 입력이 바뀐 세션에서만 전체 스캔(BakeAssets)을 한다(AssetsDirty).
internal sealed class WorkshopCatalogWatcher : AssetPostprocessor
{
    private const string AssetsDirtyKey = "Workshop.AssetsDirty";
    private static bool queued;
    // 방 저장(WorkshopPrefabs.Save)은 프리팹을 가져오며 지연 굽기를 걸고(Queue) 바로 굽는다(RebuildCatalog). 그 뒤 지연 굽기는 건너뛴다(D2-023).
    private static bool baked;
    // IsStale이 BakeAssets를 돌린 횟수. 자동 점검(RoomWorkshopWindow.SelfCheck.cs CatalogChecks)이 이름으로 읽는다.
    internal static int assetScans;

    // 세션 기본값은 true: 에디터를 켠 뒤 첫 Play는 늘 비교한다. 굽기(WorkshopBuild.Bake)와 같다고 본 비교가 내린다.
    internal static bool AssetsDirty
    {
        get => SessionState.GetBool(AssetsDirtyKey, true);
        set => SessionState.SetBool(AssetsDirtyKey, value);
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        var paths = imported.Concat(deleted).Concat(moved).Concat(movedFrom).ToArray();
        if (paths.Any(FeedsAssets)) AssetsDirty = true;
        if (paths.Any(FeedsBake)) Queue();
    }

    private static bool Under(string path, string folder) => path.StartsWith(folder + "/", StringComparison.Ordinal);
    private static bool Is(string path, string extension) => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    // Bake가 읽는 방·배치물 프리팹, 팔레트, 지형 붓(.terrainbrush = WorkshopTerrainTile).
    private static bool FeedsBake(string path) =>
        Is(path, ".prefab") && (Under(path, WorkshopPrefabs.Root) || WorkshopBuild.PieceFolders.Any(folder => Under(path, folder)))
        || WorkshopBuild.Palettes.Contains(path) || Is(path, ".terrainbrush");

    // WorkshopCatalog.BakeAssets의 입력과 짝이다(한쪽을 바꾸면 다른 쪽도): SOData·Resources SO의 Sprite 칸과 그 시트 그림,
    // 손 AOC와 플레이어 몸, Resources/Sound 음원, 적 몸(Prefabs/Enemy). 카탈로그 자신은 굽기가 저장하므로 뺀다.
    // 런타임 스크립트도 넣는다: 키 집합이 바인딩 표(ProjectParameterBindings)와 리플렉션으로 찾는 Sprite 칸에 달려 있다.
    private static bool FeedsAssets(string path) =>
        path != WorkshopCatalog.AssetPath && (
            Is(path, ".asset") && (Under(path, "Assets/SOData") || Under(path, "Assets/Resources"))
            || Under(path, "Assets/Resources/Sound") || Is(path, ".overrideController") || Under(path, WorkshopCatalog.BodyFolder)
            || path == "Assets/Prefabs/Player Melee.prefab"
            || Is(path, ".png") || Is(path, ".aseprite") || Is(path, ".ase") || Is(path, ".psd")
            || Is(path, ".cs") && Under(path, "Assets/Scripts"));

    internal static void Queue()
    {
        baked = false;
        if (queued) return;
        queued = true;
        Schedule();
    }

    private static void Schedule() => EditorApplication.delayCall += () =>
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Schedule(); return; }
        queued = false;
        if (baked) { baked = false; return; }
        Rebuild("방·배치물 프리팹 변경");
    };

    [InitializeOnLoadMethod]
    private static void CheckBeforePlay()
    {
        // The workshop saves prefabs during play and needs the catalog rebuilt at once to keep editing.
        WorkshopPrefabs.RebuildCatalog = () => { WorkshopBuild.Bake(); baked = true; };
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode && IsStale()) Rebuild("플레이 시작 전 점검");
        };
    }

    internal static bool IsStale()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath);
        if (catalog == null || catalog.rooms == null || catalog.pieces == null || catalog.assets == null) return true;
        if (catalog.rooms.Any(room => room == null || room.room == null) || catalog.pieces.Any(p => p == null || p.prefab == null)
            || catalog.assets.Any(a => a == null || a.asset == null)) return true;
        // 방 목록은 GUID로 먼저 비교하고, 폴더에 방이 아닌 프리팹이 있어 다를 때만 프리팹을 열어 거른다.
        var known = catalog.rooms.Select(room => room.id).OrderBy(guid => guid, StringComparer.Ordinal).ToArray();
        var current = AssetDatabase.FindAssets("t:Prefab", new[] { WorkshopPrefabs.Root }).OrderBy(guid => guid, StringComparer.Ordinal).ToArray();
        if (!current.SequenceEqual(known) && !current.Where(guid =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                return prefab != null && prefab.GetComponent<RoomInstance>() != null;
            }).SequenceEqual(known)) return true;
        if (!AssetsDirty) return false;
        assetScans++;
        if (!catalog.assets.Select(a => a.key).SequenceEqual(WorkshopCatalog.BakeAssets(catalog.playerPrefab).Select(a => a.key))) return true;
        AssetsDirty = false;   // 굽기와 같다. 다르면 이어지는 굽기가 내린다
        return false;
    }

    private static void Rebuild(string reason)
    {
        try
        {
            WorkshopBuild.Bake();
            Debug.Log("[Workshop] 카탈로그 자동 갱신 · " + reason);
        }
        catch (Exception error)
        {
            // 경고로 두면 콘솔에 묻혀 낡은 카탈로그로 제작실이 열린다(D2-078).
            Debug.LogError("[Workshop] 카탈로그 자동 갱신 실패 · " + reason);
            Debug.LogException(error);
        }
    }
}
