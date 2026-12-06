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
/// 문 이동 암전 콜백이 예외를 던져도 페이드인과 완료 콜백(입력 복구)이 이어진다.</summary>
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

            Debug.Log("[RoomEventRuleCheck] PASS: shop/reward entry without clear notice, failed elite spawn stays uncleared, blackout exception still completes the fade.");
        }
        finally
        {
            RoomInstance.OnAnyRoomCleared -= Count;
            GameManager.Instance = oldManager;
            MapGenerator.Instance = oldMap;
            EditorSceneManager.ClosePreviewScene(scene);
        }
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
