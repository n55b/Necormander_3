using System.Collections.Generic;
using NavMeshPlus.Components;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Tilemaps;

// 맵 생성 개발용 메뉴(Tools/Map). 생성 시간 측정기는 MapGenerator.GenerationTiming(internal)을 직접 쓴다.
public static class MapGenerationMenu
{
    [UnityEditor.MenuItem("Tools/Map/Verify Generation Timing")]
    private static void VerifyGenerationTiming()
    {
        var messages = new List<string>();
        void Capture(string message, string stack, LogType type)
        {
            if (message.Contains("TimingSelfCheck")) messages.Add(message);
        }

        Application.logMessageReceived += Capture;
        try
        {
            try
            {
                using (new MapGenerator.GenerationTiming("TimingSelfCheck"))
                    throw new System.InvalidOperationException("TimingSelfCheck");
            }
            catch (System.InvalidOperationException ex) when (ex.Message == "TimingSelfCheck") { }

            if (messages.Count != 2 || !messages[0].Contains(" | BEGIN |") ||
                !messages[1].Contains(" | END ms=") || !messages[1].Contains("frames=0"))
                throw new System.InvalidOperationException("Map timing BEGIN/END pairing failed.");

            messages.Clear();
            using (new MapGenerator.GenerationTiming("TimingSelfCheck summary", summary: true)) { }
            if (messages.Count != 1 || !messages[0].StartsWith("[Map] ") || messages[0].Contains("BEGIN"))
                throw new System.InvalidOperationException("Map summary must emit exactly one line per stage.");
        }
        finally { Application.logMessageReceived -= Capture; }
        Debug.Log("[MapCheck] PASS: 단계 요약 1줄, 상세 측정 BEGIN/END 짝 및 예외 정리 검증.");
    }

    [UnityEditor.MenuItem("Tools/Map/Inspect Empty Navigation Sources")]
    private static void InspectEmptyNavigationSources()
    {
        if (!Application.isPlaying || MapGenerator.Instance == null || !MapGenerator.Instance.IsMapGenerationCompleted)
        {
            Debug.LogWarning("[MapCheck] 맵 생성이 끝난 플레이 모드에서 실행하세요.");
            return;
        }
        var surface = Object.FindFirstObjectByType<NavMeshSurface>();
        if (surface == null) return;
        // 패키지의 PhysicsColliders 수집 조건 그대로 검사한다. 생성/충돌 설정은 변경하지 않는다.
        foreach (var modifier in Object.FindObjectsByType<NavMeshModifier>(FindObjectsSortMode.None))
        {
            if (modifier.ignoreFromBuild || !modifier.AffectsAgentType(surface.agentTypeID) ||
                ((1 << modifier.gameObject.layer) & surface.layerMask.value) == 0) continue;
            var collider = modifier.GetComponent<Collider2D>();
            if (collider == null) continue;
            if (collider.compositeOperation != Collider2D.CompositeOperation.None)
                collider = collider.GetComponent<CompositeCollider2D>();
            if (collider == null) continue;
            Mesh mesh = collider.CreateMesh(false, false);
            if (mesh != null) { Object.DestroyImmediate(mesh); continue; }
            string path = collider.name;
            for (var parent = collider.transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            var tiles = collider.GetComponent<Tilemap>();
            Debug.Log($"[MapCheck] mesh 없음: {path}; collider={collider.GetType().Name}, shapes={collider.shapeCount}, tileKinds={(tiles != null ? tiles.GetUsedTilesCount() : -1)}", collider);
        }
        var nav = NavMesh.CalculateTriangulation();
        Debug.Log($"[MapCheck] 생성 완료={MapGenerator.Instance.IsMapGenerationCompleted}, NavMesh 정점={nav.vertices.Length}, 삼각형={nav.indices.Length / 3}");
    }
}
