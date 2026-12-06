using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>원본 방 정렬 및 복구한 타일의 로드/병합 회귀 검사. 에셋/현재 씬을 저장하지 않는다.</summary>
public static class RoomTilemapCheck
{
    private const string Rooms = "Assets/Prefabs/Map/Room Map Prefabs";

    [MenuItem("Tools/Diagnostics/Verify Room Tilemaps")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");
        int rooms = 0, renderers = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Rooms }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab.GetComponent<RoomInstance>() == null) continue;
            rooms++;
            foreach (var renderer in prefab.GetComponentsInChildren<TilemapRenderer>(true))
            {
                string layer; int order;
                switch (renderer.name)
                {
                    case "Ground": layer = "Ground"; order = 0; break;
                    case "Wall": layer = "Ground"; order = 2; break;
                    case "Shadow": layer = "Shadow"; order = 0; break;
                    case "Unsteppable": layer = "Ground"; order = -1; break;
                    default: continue; // Object 등 비병합 맵에는 역할별 규칙을 강요하지 않는다.
                }
                Check(renderer.sortingLayerName == layer && renderer.sortingOrder == order,
                    prefab.name + "/" + renderer.name + ": sorting");
                renderers++;
            }
        }

        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            // Room_Shop은 타일맵 칸이 모두 비어 있어 Initialize처럼 이름으로 잇는 경로를 함께 본다.
            var shop = Spawn(Rooms + "/Shop/Variants/Room_Shop.prefab", preview);
            VerifyMerge(shop.GetComponent<RoomInstance>(), preview);
            // 지금 방들은 Shadow 칸이 비어 있으므로 바닥 칸 하나에 색·뒤집기를 넣어 보존을 본다.
            var normal = Spawn(Rooms + "/Normal/Variants/Room_Normal 1.prefab", preview).GetComponent<RoomInstance>();
            var ground = normal.groundTilemap;
            var decoratedCell = OccupiedCells(ground).First(cell => ground.GetTile(cell) is Tile);
            ground.SetTile(new TileChangeData(decoratedCell, ground.GetTile(decoratedCell), Color.magenta,
                Matrix4x4.Scale(new Vector3(-1, 1, 1))), ignoreLockFlags: true);
            VerifyMerge(normal, preview, requireTint: true);
            var tutorial = Spawn(Rooms + "/Tutorial/Tutorial_04.prefab", preview);
            var room = tutorial.GetComponent<RoomInstance>();
            Check(room.shadowTilemap == null, "Tutorial_04: no Object-as-Shadow reference");
            var objectMap = tutorial.GetComponentsInChildren<Tilemap>(true).Single(t => t.name == "Object");
            Check(objectMap.gameObject.activeSelf && objectMap.GetComponent<Collider2D>() != null,
                "Tutorial_04: Object and collider preserved");
            VerifyMerge(room, preview);
            Check(objectMap.gameObject.activeSelf, "Tutorial_04: merge must not disable Object");
            VerifyDoorGraph(preview);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        Debug.Log($"[RoomTilemapCheck] PASS: {rooms} room prefabs / {renderers} terrain renderers; " +
            "Room_Shop, Room_Normal 1 and Tutorial_04 stamping and erasure with persistent tiles/sprites; " +
            "tint, objects and door rules preserved.");
    }

    private static GameObject Spawn(string path, Scene scene) =>
        (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);

    private static void VerifyMerge(RoomInstance room, Scene preview, bool requireTint = false)
    {
        var all = room.GetComponentsInChildren<Tilemap>(true);
        // Initialize도 null일 때만 동일 이름으로 자동 연결한다. 런타임 전투/콜라이더 초기화는 실행하지 않는다.
        Tilemap Named(Tilemap wired, string name) => wired != null ? wired : all.FirstOrDefault(t => t.name == name);
        room.groundTilemap = Named(room.groundTilemap, "Ground");
        room.wallTilemap = Named(room.wallTilemap, "Wall");
        room.shadowTilemap = Named(room.shadowTilemap, "Shadow");
        room.unsteppableTilemap = Named(room.unsteppableTilemap, "Unsteppable");
        var sources = new[] { room.groundTilemap, room.wallTilemap, room.shadowTilemap, room.unsteppableTilemap };
        var targets = new Tilemap[4];
        var positions = new Vector3Int[4][];
        for (int i = 0; i < sources.Length; i++)
        {
            var gridRoot = new GameObject("CheckGrid", typeof(Grid));
            SceneManager.MoveGameObjectToScene(gridRoot, preview);
            var source = sources[i];
            if (source != null)
            {
                var sourceGrid = source.layoutGrid;
                // Room_Shop은 0.5 배율을 Grid가 아니라 타일맵에 둔다. 셀이 그대로 겹치도록 타일맵의 월드 변환을 따른다.
                gridRoot.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                gridRoot.transform.localScale = source.transform.lossyScale;
                var grid = gridRoot.GetComponent<Grid>();
                grid.cellSize = sourceGrid.cellSize;
                grid.cellGap = sourceGrid.cellGap;
                grid.cellLayout = sourceGrid.cellLayout;
                grid.cellSwizzle = sourceGrid.cellSwizzle;
            }
            var target = new GameObject("CheckTarget", typeof(Tilemap)).GetComponent<Tilemap>();
            SceneManager.MoveGameObjectToScene(target.gameObject, preview);
            target.transform.SetParent(gridRoot.transform, false);
            targets[i] = target;
            positions[i] = source == null ? Array.Empty<Vector3Int>() :
                OccupiedCells(source).ToArray();
            foreach (var pos in positions[i])
            {
                var tile = source.GetTile(pos);
                Check(tile != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(tile)), room.name + ": missing tile at " + pos);
                var sprite = source.GetSprite(pos);
                Check(sprite != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(sprite)), room.name + ": missing sprite at " + pos);
            }
        }
        bool foundTint = false;
        room.MergeTilesToGlobal(targets[0], targets[1], targets[2], targets[3]);
        for (int i = 0; i < sources.Length; i++)
        {
            foreach (var pos in positions[i])
            {
                var destination = targets[i].WorldToCell(sources[i].CellToWorld(pos));
                var tile = sources[i].GetTile(pos);
                Check(targets[i].GetTile(destination) == tile, room.name + ": stamp mismatch at " + pos);
                var color = sources[i].GetColor(pos);
                foundTint |= color != Color.white;
                Check(targets[i].GetColor(destination) == color, room.name + ": cell tint mismatch at " + pos);
                if (tile is Tile)
                {
                    Check(targets[i].GetTransformMatrix(destination) == sources[i].GetTransformMatrix(pos),
                        room.name + ": cell transform mismatch at " + pos);
                }
            }
            Check(OccupiedCells(targets[i]).Count() == positions[i].Length,
                room.name + ": stamp must not collapse cells " + i);
        }
        if (requireTint) Check(foundTint, room.name + ": expected at least one authored cell tint");

        int populatedLayer = Array.FindIndex(positions, cells => cells.Length > 0);
        Check(populatedLayer >= 0, room.name + ": at least one terrain layer to erase");
        var populatedMap = targets[populatedLayer];
        var edge = populatedMap.cellBounds.max;
        var sentinel = new Vector3Int(edge.x + 2, edge.y + 2, positions[populatedLayer][0].z);
        var sentinelTile = populatedMap.GetTile(positions[populatedLayer][0]);
        populatedMap.SetTile(sentinel, sentinelTile);
        room.EraseTilesFromGlobal(targets[0], targets[1], targets[2], targets[3]);
        Check(OccupiedCells(populatedMap).SequenceEqual(new[] { sentinel }) && populatedMap.GetTile(sentinel) == sentinelTile,
            room.name + ": erase preserves cells outside the room");
        for (int i = 0; i < targets.Length; i++)
            if (i != populatedLayer)
                Check(!OccupiedCells(targets[i]).Any(), room.name + ": erase removes stamped tiles " + i);
    }

    // 생성이 실제로 쓰는 규칙(RoomConnectivity.PairDoors → HasAccess)을 배치 계획 방으로 직접 본다.
    private static void VerifyDoorGraph(Scene preview)
    {
        static DungeonLayout.Room Planned(RoomType type, int x, params Vector2Int[] doors) =>
            new(new Vector2Int(x, 0), type, null, doors);
        bool Reaches(DungeonLayout.Room[] rooms, bool stopAtEncounters) =>
            RoomConnectivity.HasAccess(rooms, RoomConnectivity.PairDoors(rooms), stopAtEncounters);

        var spawn = Planned(RoomType.Spawn, 0, Vector2Int.right);
        var middle = Planned(RoomType.Normal, 1, Vector2Int.left, Vector2Int.right);
        Check(!Reaches(new[] { spawn, middle, Planned(RoomType.Shop, 2, Vector2Int.up) }, true),
            "A neighboring shop requires a facing door");
        var shop = Planned(RoomType.Shop, 2, Vector2Int.left);
        Check(Reaches(new[] { spawn, middle, shop }, true), "The shop is reachable through a normal room");
        var elite = Planned(RoomType.Elite, 1, Vector2Int.left, Vector2Int.right);
        Check(!Reaches(new[] { spawn, elite, shop }, true),
            "Normal and boss floors cannot route through an elite room");
        Check(Reaches(new[] { spawn, Planned(RoomType.Boss, 1, Vector2Int.left) }, true),
            "An elite or boss room itself is reachable");
        Check(Reaches(new[] { spawn, elite, shop }, false),
            "Tutorial and elite-arena layouts do not stop at encounters");

        RoomInstance CreateRoom(RoomType type, int x, params Vector2Int[] directions)
        {
            var root = new GameObject(type.ToString());
            SceneManager.MoveGameObjectToScene(root, preview);
            var room = root.AddComponent<RoomInstance>();
            room.roomType = type;
            room.gridPosition = new Vector2Int(x, 0);
            foreach (var direction in directions)
            {
                var child = new GameObject("Door Anchor");
                child.transform.SetParent(root.transform, false);
                var anchor = child.AddComponent<RoomAnchor>();
                anchor.direction = direction;
                room.anchors.Add(anchor);
            }
            return room;
        }

        var liveMiddle = CreateRoom(RoomType.Normal, 1, Vector2Int.left, Vector2Int.right);
        var liveExit = CreateRoom(RoomType.Shop, 2, Vector2Int.left);
        Check(RoomConnectivity.TryGetFacingAnchors(liveMiddle, liveExit, true, out _, out _), "Live rooms find facing anchors");
        liveMiddle.anchors[1].isUsed = true;
        Check(!RoomConnectivity.TryGetFacingAnchors(liveMiddle, liveExit, true, out _, out _),
            "Live doors cannot reuse a consumed anchor");
    }

    private static IEnumerable<Vector3Int> OccupiedCells(Tilemap map)
    {
        foreach (var cell in map.cellBounds.allPositionsWithin)
            if (map.HasTile(cell)) yield return cell;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[RoomTilemapCheck] FAIL: " + message);
    }
}
