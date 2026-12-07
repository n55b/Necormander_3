using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

/// <summary>무효 프리팹 회귀 검사. 임시 데이터/미리보기 씬만 사용하고 원본 에셋은 저장하지 않는다.</summary>
public static class RoomPrefabCheck
{
    [MenuItem("Tools/Map/Verify Room Prefab References")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");

        var scene = EditorSceneManager.NewPreviewScene();
        var randomState = Random.state;
        var data = ScriptableObject.CreateInstance<RoomPrefabDataSO>();
        var tuning = ScriptableObject.CreateInstance<MapGenerationDataSO>();
        var diagnostics = new List<string>();
        void OnLog(string message, string stack, LogType type)
        {
            if (message.StartsWith("[MapPrefab]")) diagnostics.Add(message);
        }
        Application.logMessageReceived += OnLog;
        try
        {
            data.name = "RoomPrefabCheck (temporary)";
            var valid = new GameObject("Valid room", typeof(RoomInstance));
            SceneManager.MoveGameObjectToScene(valid, scene);
            foreach (var direction in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
            {
                var anchor = new GameObject("Anchor", typeof(RoomAnchor));
                anchor.transform.SetParent(valid.transform, false);
                anchor.GetComponent<RoomAnchor>().direction = direction;
            }
            var destroyed = new GameObject("Destroyed room");
            Object.DestroyImmediate(destroyed);
            Check(destroyed == null && !ReferenceEquals(destroyed, null), "Unity fake-null 재현");

            var source = new List<GameObject> { null, destroyed, valid };
            data.roomEntries = new List<RoomPrefabEntry>
            {
                null,
                new RoomPrefabEntry { roomType = RoomType.Spawn, prefabs = source },
                new RoomPrefabEntry { roomType = RoomType.Normal, prefabs = source },
                new RoomPrefabEntry { roomType = RoomType.Shop, prefabs = source },
                new RoomPrefabEntry { roomType = RoomType.Augment, prefabs = new List<GameObject> { destroyed } },
                new RoomPrefabEntry { roomType = RoomType.EnhanceShop, prefabs = new List<GameObject> { null } },
            };
            foreach (var type in new[] { RoomType.Spawn, RoomType.Normal, RoomType.Shop, RoomType.Augment, RoomType.EnhanceShop })
            {
                var candidates = data.GetValidPrefabs(type);
                Check(candidates.Count == 1 && candidates[0] == valid, $"{type}: 필터/폴백");
                candidates.Clear();
            }
            Check(source.Count == 3 && ReferenceEquals(source[1], destroyed), "원본 등록 목록 보존");

            tuning.totalRoomCount = 5;
            tuning.minNormalRooms = 2;
            tuning.shopCount = 1;
            tuning.augmentRoomCount = 1;
            // 방 5칸(시작·일반 2·상점·증강)만 세는 검사다. 식당 칸(기본 1, 보상방 모양을 빌림)은 이 목록에 보상방이 없어 놓을 자리가 없으니 뺀다.
            tuning.enhanceShopCount = tuning.eliteCount = tuning.rewardCount = tuning.restaurantCount = 0;
            var planner = new DungeonLayoutPlanner(tuning, data);
            for (int seed = 0; seed < 16; seed++)
            {
                Check(planner.TryPlan(DungeonLayoutMode.Normal, 1, null, new System.Random(seed),
                    "floor=1 attempt=1 frame=0", out var layout, out string error) && layout.Rooms.Count == 5 &&
                    layout.Doors.Count >= 4, $"seed={seed}: spawn, normal and special rooms connected ({error})");
            }
            data.roomEntries[2].prefabs = new List<GameObject> { null, destroyed };
            Check(!planner.TryPlan(DungeonLayoutMode.Normal, 1, null, new System.Random(15), null,
                out _, out _), "No usable normal rooms returns a planning failure.");
            var missingEntrance = new GameObject("Tutorial room missing entrance");
            SceneManager.MoveGameObjectToScene(missingEntrance, scene);
            tuning.tutorialRooms = new List<GameObject> { valid, missingEntrance };
            Check(!planner.TryPlan(DungeonLayoutMode.Tutorial, 0, null, new System.Random(15), null,
                out _, out string tutorialError) && tutorialError.Contains("entrance"),
                "A disconnected tutorial is rejected before applying the layout.");

            // 같은 층 중복 금지: 서로 다른 일반 맵이 충분하면 일반 2칸 + 증강(일반 맵 폴백) 1칸이 모두 다른 맵이어야 한다.
            var distinct = new List<GameObject>();
            for (int i = 0; i < 4; i++)
            {
                var room = Object.Instantiate(valid);
                room.name = "Unique normal " + i;
                SceneManager.MoveGameObjectToScene(room, scene);
                distinct.Add(room);
            }
            data.roomEntries[2].prefabs = distinct;
            int reuseWarnings = 0;
            void OnReuse(string message, string stack, LogType type)
            {
                if (message.StartsWith("[MapGenerator] 같은 층에")) reuseWarnings++;
            }
            Application.logMessageReceived += OnReuse;
            try
            {
                for (int seed = 0; seed < 16; seed++)
                {
                    Check(planner.TryPlan(DungeonLayoutMode.Normal, 1, null, new System.Random(100 + seed),
                        null, out var layout, out var error), $"unique seed={seed}: {error}");
                    var roomPrefabs = layout.Rooms.Select(room => room.Prefab)
                        .Where(prefab => distinct.Contains(prefab)).ToArray();
                    Check(roomPrefabs.Length == 3 && roomPrefabs.Distinct().Count() == 3,
                        $"unique seed={seed}: normal and augment use distinct prefabs");
                }
            }
            finally { Application.logMessageReceived -= OnReuse; }
            Check(reuseWarnings == 0, "맵이 충분하면 재사용 경고 없음");

            data.roomEntries = null;
            Check(data.GetValidPrefabs(RoomType.Spawn).Count == 0, "등록 목록 null");
            data.roomEntries = new List<RoomPrefabEntry> { new RoomPrefabEntry { roomType = RoomType.Spawn } };
            Check(data.GetValidPrefabs(RoomType.Spawn).Count == 0, "프리팹 목록 null");
            Check(diagnostics.Any(s => s.Contains("prefabs[0] state=Null")) &&
                diagnostics.Any(s => s.Contains("prefabs[1] state=Missing/Destroyed")) &&
                diagnostics.Any(s => s.Contains("floor=") && s.Contains("attempt=") && s.Contains("frame=")),
                "무효 슬롯/상태/생성 상황 로그");
            Debug.Log("[MapPrefabCheck] PASS: null/destroyed filtering, fallback, source preservation, " +
                "16 placement seeds, all-invalid failure, no duplicate map per floor and diagnostics. No assets/scenes saved.");
        }
        finally
        {
            Application.logMessageReceived -= OnLog;
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(data);
            Object.DestroyImmediate(tuning);
            Random.state = randomState;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[MapPrefabCheck] FAIL: " + message);
    }
}
