using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>방 이벤트와 문 암전의 실패 규칙을 편집 모드에서 확인한다. 미리보기 씬만 쓰고 에셋·씬·세이브를 저장하지 않는다.
/// 상점·상자 없는 보상방 입장은 방 클리어 알림(클리어 회복·연출)을 내지 않는다. 엘리트 소환이 실패한 방은 클리어되지 않는다.
/// 문 이동 암전 콜백이 예외를 던져도 페이드인과 완료 콜백(입력 복구)이 이어진다.
/// 공용 규칙(X20): 전투 방 집합, 층 군집 풀 해석, 빈 스폰 칸 캐시, 증강 보상이 상자에 실리는 순서, 엘리트 클리어의 상자·포탈,
/// 방 밖에서 생긴 적(분열체)의 방 등록.</summary>
public static class RoomEventRuleCheck
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Boom = "[RoomEventRuleCheck] 검사가 일부러 던진 암전 콜백 예외";

    [MenuItem("Tools/Map/Verify Room Event Rules")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");
        var scene = EditorSceneManager.NewPreviewScene();
        var oldManager = GameManager.Instance;
        var oldMap = MapGenerator.Instance;
        int notified = 0;
        void Count(RoomInstance _) => notified++;
        // 매니저가 없으면 엘리트 풀·층 엘리트가 비어 소환이 실패한다.
        GameManager.Instance = null;
        MapGenerator.Instance = null;
        RoomInstance.OnAnyRoomCleared += Count;
        try
        {
            var shop = Room<ShopRoomEvent>(scene, RoomType.Shop);
            shop.GetComponent<ShopRoomEvent>().OnPlayerEnter(shop);
            Check(shop.isCleared && notified == 0, "상점 입장은 문만 열고 방 클리어 알림(클리어 회복·연출)을 내지 않는다");

            var reward = Room<RewardRoomEvent>(scene, RoomType.Reward);
            reward.GetComponent<RewardRoomEvent>().OnPlayerEnter(reward);
            Check(reward.isCleared && notified == 0, "상자 없는 보상방 입장도 방 클리어 알림을 내지 않는다");

            var elite = Room<EliteRoomEvent>(scene, RoomType.Elite);
            var fight = elite.GetComponent<EliteRoomEvent>();
            var portal = Spawn(scene, "Elite portal");
            portal.SetActive(false);
            typeof(EliteRoomEvent).GetField("portalObject", Private).SetValue(fight, portal);
            fight.OnPlayerEnter(elite);
            Drain((IEnumerator)typeof(EliteRoomEvent).GetMethod("DelayedSpawnElite", Private).Invoke(fight, new object[] { elite }));
            typeof(EliteRoomEvent).GetMethod("Update", Private).Invoke(fight, null);
            Check(!elite.isCleared && !portal.activeSelf && notified == 0,
                "엘리트 소환이 실패하면 방을 클리어하지 않는다(보상 상자·다음 층 포탈 없음)");

            var fader = Spawn(scene, "Door fade").AddComponent<Fader>();
            var routine = typeof(Fader).GetMethod("FadeOutInRoutine", Private);
            var args = new object[routine.GetParameters().Length];
            bool completed = false;
            args[0] = new Fader.Reaction { duration = 0f, holdDuration = 0f };
            args[1] = (Action)(() => throw new InvalidOperationException(Boom));
            args[2] = (Action)(() => completed = true);
            try { Drain((IEnumerator)routine.Invoke(fader, args)); }
            catch (InvalidOperationException e) when (e.Message == Boom) { }
            Check(completed, "문 이동 암전 콜백이 예외를 던져도 페이드인과 완료 콜백(입력 복구)이 이어진다");

            VerifyCombatRooms();
            VerifyClusterPool();
            VerifySpawnCellCache(scene);
            VerifyAugmentRewardRidesInBox(scene);
            VerifyEliteClearOpensBoxAndPortal(scene);
            VerifyRegisteredEnemyHoldsRoom<NormalRoomEvent>(scene, RoomType.Normal);
            VerifyRegisteredEnemyHoldsRoom<EliteRoomEvent>(scene, RoomType.Elite);

            Debug.Log("[RoomEventRuleCheck] PASS: shop/reward entry without clear notice, failed elite spawn stays uncleared, blackout exception still completes the fade, " +
                      "combat room set, floor cluster pool, empty spawn-cell cache, augment reward in its box, elite box and portal, registered split enemies.");
        }
        finally
        {
            ActiveAugment.ResetAll();
            RoomInstance.OnAnyRoomCleared -= Count;
            GameManager.Instance = oldManager;
            MapGenerator.Instance = oldMap;
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    // 전투 트리거를 다는 방과 입장 즉시 이벤트를 여는 방은 정확히 여집합이다. 새 방 타입은 여기서 어느 쪽인지 정해야 한다.
    private static void VerifyCombatRooms()
    {
        foreach (RoomType type in Enum.GetValues(typeof(RoomType)))
            Check(RoomConnectivity.IsCombat(type) == (type is RoomType.Normal or RoomType.Elite or RoomType.Boss or RoomType.Augment),
                "전투 방 집합은 일반·엘리트·보스·증강이다: " + type);
    }

    // 층 군집 풀은 null을 걸러 쓰고, 비었거나 null뿐이면 등록부를 쓴다. 등록부가 비어도 층 풀이 있으면 웨이브가 나온다.
    private static void VerifyClusterPool()
    {
        var map = ScriptableObject.CreateInstance<MapGenerationDataSO>();
        var a = ScriptableObject.CreateInstance<EnemyClusterSO>();
        var b = ScriptableObject.CreateInstance<EnemyClusterSO>();
        try
        {
            map.floorTuning.Add(new MapGenerationDataSO.FloorTuningEntry { floor = 1, clusterPool = new List<EnemyClusterSO> { a, null } });
            map.floorTuning.Add(new MapGenerationDataSO.FloorTuningEntry { floor = 3, clusterPool = new List<EnemyClusterSO> { null } });
            var empty = new List<EnemyClusterSO>();
            var registry = new List<EnemyClusterSO> { b };
            var floor1 = map.ClustersForFloor(1, empty);
            Check(map.HasClusterPool(1) && floor1.Count == 1 && floor1[0] == a, "층 풀은 null을 걸러 등록부가 비어도 쓴다");
            Check(!map.HasClusterPool(2) && map.ClustersForFloor(2, registry) == registry, "층 조절표가 없으면 등록부");
            Check(!map.HasClusterPool(3) && map.ClustersForFloor(3, registry) == registry, "null뿐인 층 풀은 등록부");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(map);
            UnityEngine.Object.DestroyImmediate(a);
            UnityEngine.Object.DestroyImmediate(b);
        }
    }

    // 스폰 칸이 0개인 방(바닥 타일맵 없음)도 결과를 기억한다. 적마다 타일맵을 다시 훑지 않는다.
    private static void VerifySpawnCellCache(Scene scene)
    {
        var room = Room<NormalRoomEvent>(scene, RoomType.Normal);
        var normal = room.GetComponent<NormalRoomEvent>();
        var build = typeof(NormalRoomEvent).GetMethod("BuildFloorSpawnCells", Private);
        var revision = typeof(NormalRoomEvent).GetField("spawnCellRevision", Private);
        int before = (int)revision.GetValue(normal);
        build.Invoke(normal, new object[] { room });
        build.Invoke(normal, new object[] { room });
        Check((int)revision.GetValue(normal) == before + 1, "빈 스폰 칸 결과도 캐시한다(두 번째 호출은 다시 훑지 않음)");
    }

    // 증강 보상은 고른 카드마다 꺼내 그 방 상자에 싣는다. 전역에 남겨 두면 증강 방이 둘일 때 상자끼리 보상이 엇갈린다.
    private static void VerifyAugmentRewardRidesInBox(Scene scene)
    {
        var first = new AugmentReward { kind = AugmentRewardKind.Gold, value = 1 };
        var second = new AugmentReward { kind = AugmentRewardKind.HealPercent, value = 2 };
        ActiveAugment.Apply(new AugmentOffer { reward = first });
        Check(ActiveAugment.TakePendingReward() == first && ActiveAugment.TakePendingReward() == null, "꺼낸 보상은 비워진다");
        ActiveAugment.Apply(new AugmentOffer { reward = second });
        Check(ActiveAugment.TakePendingReward() == second, "다음 카드의 보상이 따로 나온다");

        var room = Room<NormalRoomEvent>(scene, RoomType.Augment);
        var template = Spawn(scene, "Reward box template").AddComponent<RoomRewardBox>();
        var box = RoomRewardBox.SpawnFor(room, template.gameObject, null, Vector3.zero, first);
        KeepInPreview(scene);
        Check(box != null && box != template && box.Augment == first, "상자가 넘겨받은 증강 보상을 들고 있다");
    }

    // 엘리트 방 클리어: 상자 하나가 방 중앙에 놓이고 방 안의 포탈이 켜진다.
    private static void VerifyEliteClearOpensBoxAndPortal(Scene scene)
    {
        var room = Room<EliteRoomEvent>(scene, RoomType.Elite);
        room.transform.position = new Vector3(7f, 3f, 0f);
        var fight = room.GetComponent<EliteRoomEvent>();
        var portal = Spawn(scene, "Elite clear portal");
        portal.SetActive(false);
        var template = Spawn(scene, "Elite box template").AddComponent<RoomRewardBox>();
        typeof(EliteRoomEvent).GetField("portalObject", Private).SetValue(fight, portal);
        typeof(EliteRoomEvent).GetField("rewardBoxPrefab", Private).SetValue(fight, template.gameObject);
        int before = Boxes().Count;
        room.MarkCleared();
        KeepInPreview(scene);
        var boxes = Boxes();
        var box = boxes.Find(b => b.name.StartsWith("RoomRewardBox_Elite_", StringComparison.Ordinal));
        Check(boxes.Count == before + 1 && box != null && (box.transform.position - new Vector3(7f, 3f, 0f)).sqrMagnitude < 1e-6f,
            "엘리트 클리어 상자가 방 중앙에 하나 놓인다");
        Check(portal.activeSelf, "엘리트 클리어가 방 안의 포탈을 켠다");
    }

    // 방 밖에서 생긴 적(분열체)을 room.RegisterEnemy로 묶으면 그 적이 살아 있는 동안 방이 클리어되지 않는다.
    private static void VerifyRegisteredEnemyHoldsRoom<T>(Scene scene, RoomType type) where T : Component, IRoomEvent
    {
        var room = Room<T>(scene, type);
        var fight = room.GetComponent<T>();
        typeof(T).GetField("_isBattleActive", Private).SetValue(fight, true);
        typeof(T).GetField("_cachedRoom", Private).SetValue(fight, room);
        // 엘리트 클리어는 포탈을 연다. 비어 있으면 활성 씬에 새로 만드므로 미리보기 씬의 포탈을 쥐여 준다.
        typeof(T).GetField("portalObject", Private)?.SetValue(fight, Spawn(scene, type + " split portal"));
        var update = typeof(T).GetMethod("Update", Private);
        var split = Spawn(scene, type + " split");
        room.RegisterEnemy(split);
        update.Invoke(fight, null);
        Check(!room.isCleared, type + " 방: 등록된 분열체가 살아 있으면 클리어하지 않는다");
        UnityEngine.Object.DestroyImmediate(split);
        update.Invoke(fight, null);
        Check(room.isCleared, type + " 방: 등록된 분열체가 죽으면 클리어한다");
    }

    private static List<RoomRewardBox> Boxes()
    {
        var boxes = new List<RoomRewardBox>();
        foreach (var box in Resources.FindObjectsOfTypeAll<RoomRewardBox>())
            if (!EditorUtility.IsPersistent(box) && box.name.StartsWith("RoomRewardBox_", StringComparison.Ordinal)) boxes.Add(box);
        return boxes;
    }

    // Instantiate는 복제본을 활성 씬에 둘 수 있다. 사용자 씬에 남지 않도록 미리보기 씬으로 옮긴다(닫을 때 함께 사라진다).
    private static void KeepInPreview(Scene scene)
    {
        foreach (var box in Boxes())
            if (box.gameObject.scene != scene && box.transform.parent == null) SceneManager.MoveGameObjectToScene(box.gameObject, scene);
    }

    private static GameObject Spawn(Scene scene, string name)
    {
        var host = new GameObject(name);
        SceneManager.MoveGameObjectToScene(host, scene);
        return host;
    }

    private static RoomInstance Room<T>(Scene scene, RoomType type) where T : Component
    {
        var host = Spawn(scene, type + " room");
        host.AddComponent<T>();
        var room = host.AddComponent<RoomInstance>();
        room.Initialize(type);
        return room;
    }

    // 편집 모드에서는 코루틴이 돌지 않으므로 끝까지 직접 돌린다. 중첩 IEnumerator는 안으로 들어가고 대기 시간 같은 값은 건너뛴다.
    private static void Drain(IEnumerator routine)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(routine);
        for (int step = 0; stack.Count > 0; step++)
        {
            Check(step < 10000, "코루틴이 끝나지 않는다");
            if (!stack.Peek().MoveNext()) stack.Pop();
            else if (stack.Peek().Current is IEnumerator inner) stack.Push(inner);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[RoomEventRuleCheck] FAIL: " + message);
    }
}
