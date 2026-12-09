using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

/// <summary>원본을 저장하지 않고 배경 배선/대비/큰 지도와 전투 HUD 배경 크기를 검사한다.</summary>
public static class MiniMapCheck
{
    // Room_Normal 7 지형이 만드는 UI 오브젝트 수의 상한. 기계와 무관한 결정적 값이다(작업_검증.md 성능 기준선, 2026-11-25 Room_Normal 7: 1,608개 → 1개 메시).
    // 미니맵 그리기를 의도적으로 바꾸면 -Suite Performance 로그의 '{objects} UI objects'로 같은 커밋에서 고친다.
    private const int MaxTerrainObjects = 1;

    [MenuItem("Tools/Map/Measure MiniMap Terrain")]
    public static void MeasureTerrain()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");
        const string RoomPath = "Assets/Prefabs/Map/Room Map Prefabs/Normal/Variants/Room_Normal 7.prefab";
        var uiRoot = PrefabUtility.LoadPrefabContents("Assets/Prefabs/UI/MiniMap.prefab");
        try
        {
            var map = uiRoot.GetComponent<UIBasedMiniMap>();
            var room = ((GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(RoomPath), uiRoot.scene)).GetComponent<RoomInstance>();
            const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
            var draw = typeof(UIBasedMiniMap).GetMethod("DrawRoomTerrainShape", Private);
            var markers = typeof(UIBasedMiniMap).GetMethod("UpdateRealTimeMarkers", Private);
            var drawTimes = new double[5];
            int objects = 0;
            for (int sample = -1; sample < drawTimes.Length; sample++)
            {
                var parent = new GameObject("Terrain measurement", typeof(RectTransform));
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(parent, uiRoot.scene);
                var watch = Stopwatch.StartNew();
                draw.Invoke(map, new object[] { parent, room, new Vector2(106f, 86f) });
                watch.Stop();
                if (sample >= 0) drawTimes[sample] = watch.Elapsed.TotalMilliseconds;
                objects = parent.GetComponentsInChildren<RectTransform>(true).Length - 1;
                UnityEngine.Object.DestroyImmediate(parent);
            }
            var args = new object[] { room };
            markers.Invoke(map, args);
            var markerTime = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++) markers.Invoke(map, args);
            markerTime.Stop();
            Array.Sort(drawTimes);
            Check(objects > 0, "Terrain benchmark must draw the room");
            Check(objects <= MaxTerrainObjects, $"{room.name} terrain must stay within {MaxTerrainObjects} UI objects (now {objects})");
            CheckTerrainPixels(uiRoot.scene);
            Debug.Log(FormattableString.Invariant(
                $"[MiniMapCheck] {room.name}: {objects} UI objects, construction median {drawTimes[2]:F3} ms, 2000 marker updates {markerTime.Elapsed.TotalMilliseconds:F3} ms"));
        }
        finally { PrefabUtility.UnloadPrefabContents(uiRoot); }
    }

    private static void CheckTerrainPixels(UnityEngine.SceneManagement.Scene scene)
    {
        var root = new GameObject("Minimap mesh check", typeof(RectTransform), typeof(Canvas));
        try
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            var floor = new MiniMapFloor(new List<Vector2> { Vector2.zero, Vector2.up, Vector2.right });
            var size = new Vector2(17, 17);
            var offset = new Vector2(1, -1);
            var draw = typeof(MiniMapTerrainGraphic).GetMethod("Draw", BindingFlags.NonPublic | BindingFlags.Static);
            draw.Invoke(null, new object[] { root.transform, floor, size, null, 1f, Color.white, Color.black, offset });
            var terrain = root.GetComponentInChildren<MiniMapTerrainGraphic>();
            foreach (float rotation in new[] { 0f, 0f, 17f, 0f })
            {
                terrain.rectTransform.localEulerAngles = new Vector3(0, 0, rotation);
                terrain.rectTransform.anchoredPosition += new Vector2(.35f, .7f);
                terrain.color = terrain.color == Color.white ? Color.red : Color.white;
                terrain.SetVerticesDirty();
                Canvas.ForceUpdateCanvases();
                terrain.SetVerticesDirty();
                Canvas.ForceUpdateCanvases();
                var mesh = terrain.canvasRenderer.GetMesh();
                var vertices = mesh.vertices;
                var colors = mesh.colors32;
                Check(vertices.Length == 8 * floor.Tiles.Count, "미니맵 바닥과 그림자 쿼드 수");
                float cell = size.x / floor.Span.x;
                for (int i = 0; i < floor.Tiles.Count; i++)
                {
                    Vector2 center = (floor.Tiles[i] - floor.Center) * cell;
                    Vector2 min = terrain.PixelAdjustPoint(center - Vector2.one * (cell * .5f));
                    Vector2 max = terrain.PixelAdjustPoint(center + Vector2.one * (cell * .5f));
                    int first = 8 * i;
                    Check((Vector2)vertices[first] == min + offset && (Vector2)vertices[first + 4] == min &&
                          (Vector2)vertices[first + 6] == max && colors[first + 4].Equals((Color32)terrain.color),
                          "위치·회전·색상 변경 후 타일 꼭짓점과 그림자");
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    [MenuItem("Tools/Map/Verify MiniMap Appearance")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");

        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/UI/MiniMap.prefab");
        try
        {
            var settings = new SerializedObject(root.GetComponent<UIBasedMiniMap>());
            Color visited = settings.FindProperty("visitedRoomColor").colorValue;
            Color unvisited = settings.FindProperty("unvisitedRoomColor").colorValue;
            Color current = settings.FindProperty("currentRoomColor").colorValue;
            Check(visited.a == 1f && unvisited.a == 1f && current.a == 1f, "방 색 불투명");
            Check(visited.grayscale > unvisited.grayscale && current != visited, "방문/미방문/현재 구분");

            // 전체 지도 색은 직렬화 칸이다(X24-5). 판은 불투명하고 현재/방문/미방문이 구분된다.
            Color Field(string name) => settings.FindProperty(name).colorValue;
            Check(Field("fullCurrentRoomFill").a == 1f && Field("fullVisitedRoomFill").a == 1f && Field("fullUnvisitedRoomFill").a == 1f &&
                  Field("fullCurrentRoomFill") != Field("fullVisitedRoomFill") && Field("fullVisitedRoomFill") != Field("fullUnvisitedRoomFill"),
                "전체 지도 방 색 직렬화/구분");

            // X24-1 전제: 전체 지도 컨테이너는 MapUIManager가 여닫는 창 자체이고 프리팹에서 꺼져 있다. RefreshMap은 이 창이 보일 때만
            // 전체 지도를 그리고, ToggleFullMap이 열자마자 RefreshMap을 부른다.
            var full = settings.FindProperty("fullMapContainer").objectReferenceValue as RectTransform;
            var mapUI = root.GetComponentInChildren<MapUIManager>(true);
            Check(full != null && mapUI != null && !full.gameObject.activeSelf &&
                  new SerializedObject(mapUI).FindProperty("fullMapUIWindow").objectReferenceValue == full.gameObject,
                "전체 지도 컨테이너 = 닫힌 지도 창");
            CheckRoomIcon(root.scene);

            var fit = typeof(UIBasedMiniMap).GetMethod("FitBackground", BindingFlags.NonPublic | BindingFlags.Instance);
            var miniMap = root.GetComponent<UIBasedMiniMap>();
            foreach (string field in new[] { "fullMapBackground", "hudMapBackground" })
            {
                var background = settings.FindProperty(field).objectReferenceValue as RectTransform;
                Check(background != null && background.gameObject.activeSelf, field + " 배선/활성");
                var image = background.GetComponent<Image>();
                var container = (RectTransform)background.parent;
                if (field == "hudMapBackground")
                {
                    // UI 키트(68334e74) 뒤 HUD 바탕은 불투명 9분할 판(UIKit_MiniMap)이라 방과의 대비는 그림이 정한다.
                    // 프레임은 80×67 아트 픽셀(1.5 단위, MiniMap.prefab Image_MiniMap 120×100.5)이다.
                    Check(image != null && image.sprite != null && image.type == Image.Type.Sliced && !image.raycastTarget,
                        field + " UI 키트 판/클릭 통과");
                    Check(container.sizeDelta == new Vector2(80, 67) * 1.5f && background.sizeDelta == Vector2.zero, "HUD 고정 프레임");
                    Check(container.GetComponent<RectMask2D>() != null, "HUD 프레임 밖 클리핑");
                    var map = root.GetComponent<UIBasedMiniMap>();
                    var cache = (Dictionary<int, MiniMapFloor>)typeof(UIBasedMiniMap).GetField("_roomFloorCache", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(map);
                    var testRoom = new GameObject("Room dimensions test"); testRoom.SetActive(false);
                    var roomComponent = testRoom.AddComponent<RoomInstance>();
                    try
                    {
                        foreach (var span in new[] { new Vector2(10, 10), new Vector2(200, 70), new Vector2(35, 180) })
                        {
                            cache[roomComponent.GetInstanceID()] = new MiniMapFloor(new List<Vector2> { Vector2.zero, span - Vector2.one });
                            var size = (Vector2)typeof(UIBasedMiniMap).GetMethod("GetFocusRoomUiSize", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(map, new object[] { roomComponent });
                            var inner = container.sizeDelta - Vector2.one * settings.FindProperty("battleHudPadding").floatValue;
                            Check(size.x <= inner.x + .01f && size.y <= inner.y + .01f && Mathf.Abs(size.x / size.y - span.x / span.y) < .001f, "작은/큰/세로 방 비율 유지 및 프레임 안쪽 맞춤");
                        }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(testRoom); }
                    continue;
                }
                Check(image != null && image.color.a > 0f && image.color.a < 1f && !image.raycastTarget,
                    field + " 반투명/클릭 통과");
                Check(image.color.grayscale < unvisited.grayscale, field + " 방과 대비");
                var room = new GameObject("Large room check", typeof(RectTransform));
                room.transform.SetParent(container, false);
                var rect = (RectTransform)room.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-360f, 0f);
                rect.sizeDelta = new Vector2(300f, 240f);
                var drawn = new List<GameObject> { room };
                room.transform.SetAsFirstSibling(); // 복도가 맨 뒤로 들어가는 순서도 재현.
                fit.Invoke(miniMap, new object[] { container, background, drawn });
                Check(background.GetSiblingIndex() == 0, field + " 복도보다 뒤");
                var corners = new Vector3[4];
                rect.GetWorldCorners(corners);
                foreach (var corner in corners)
                    Check(background.rect.Contains(background.InverseTransformPoint(corner)), field + " 큰 방 포함");
                drawn.Clear();
                fit.Invoke(miniMap, new object[] { container, background, drawn });
                Check(Vector2.Distance(background.sizeDelta, container.rect.size + Vector2.one * 24f) < 0.01f,
                    field + " 이전 큰 방 배경 크기 초기화");
                UnityEngine.Object.DestroyImmediate(room);
            }
            Debug.Log("[MiniMapCheck] PASS: 색상, 전체 지도 창·방 아이콘, 배경 배선/순서/크기");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // X24-2: 방 아이콘의 원본은 RoomInstance.SyncMinimapIcon이 켠 자식 하나(MinimapIcon)다. 미니맵은 이름으로 찾지 않고 이것을 읽는다.
    private static void CheckRoomIcon(UnityEngine.SceneManagement.Scene scene)
    {
        const string RoomPath = "Assets/Prefabs/Map/Room Map Prefabs/Normal/Variants/Room_Normal 7.prefab";
        var room = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RoomPath), scene)).GetComponent<RoomInstance>();
        var sync = typeof(RoomInstance).GetMethod("SyncMinimapIcon", BindingFlags.NonPublic | BindingFlags.Instance);
        try
        {
            room.roomType = RoomType.Shop;
            sync.Invoke(room, null);
            var icon = room.MinimapIcon;
            Check(icon != null && icon.gameObject.activeSelf && icon.sprite != null && icon.name == "ShopMiniMapIcon", "상점 방 아이콘 = 켜진 ShopMiniMapIcon");
            room.roomType = RoomType.Normal;
            sync.Invoke(room, null);
            Check(room.MinimapIcon == null && !icon.gameObject.activeSelf, "일반 방은 아이콘 없음");
        }
        finally { UnityEngine.Object.DestroyImmediate(room.gameObject); }
    }

    // X27-U8: 방 UI는 층마다 한 번 만들고 문 이동은 켜고 끄기·색·위치만 바꾼다. 두 지도 컨테이너 아래 오브젝트(꺼진 것 포함)를 모은다.
    // 적 마커는 방 배치가 아니라 범위 안 적 수를 따르므로 뺀다.
    internal static HashSet<GameObject> MapObjects(UIBasedMiniMap minimap)
    {
        var settings = new SerializedObject(minimap);
        var objects = new HashSet<GameObject>();
        foreach (string field in new[] { "hudMapContainer", "fullMapContainer" })
            if (settings.FindProperty(field).objectReferenceValue is RectTransform container)
                foreach (var child in container.GetComponentsInChildren<Transform>(true))
                    if (child != container && child.name != "EnemyMarker") objects.Add(child.gameObject);
        return objects;
    }

    // 문 이동 직후 minimap을 주면 새로 생긴 것과 지워진 것을, Destroy가 끝난 몇 프레임 뒤 null을 주면 지워진 것만 센다. 둘 다 0이어야 한다.
    internal static void RequireNoChurn(HashSet<GameObject> before, UIBasedMiniMap minimap, string what)
    {
        int created = minimap != null ? MapObjects(minimap).Count(obj => !before.Contains(obj)) : 0;
        int destroyed = before.Count(obj => obj == null);
        Check(created == 0 && destroyed == 0, $"{what}: 미니맵 오브젝트 생성 {created}개·제거 {destroyed}개(0이어야 한다)");
        Debug.Log($"[MiniMapCheck] {what}: 미니맵 오브젝트 {before.Count}개 재사용, 생성 0·제거 0");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[MiniMapCheck] " + message);
    }
}
