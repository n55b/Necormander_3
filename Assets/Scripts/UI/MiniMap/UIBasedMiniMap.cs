using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using TMPro;

public class UIBasedMiniMap : Singleton<UIBasedMiniMap>
{

    [Header("UI 컨테이너 설정")]
    [SerializeField] private RectTransform fullMapContainer; // MiniMapUI 오브젝트 연결
    [SerializeField] private RectTransform hudMapContainer;  // Image_MiniMap 오브젝트 연결
    [SerializeField] private RectTransform fullMapBackground;
    [SerializeField] private RectTransform hudMapBackground;

    [Header("방 방문 상태 색상")]
    [SerializeField] private Color visitedRoomColor = new Color(0.95f, 0.95f, 0.95f, 1f);
    [SerializeField] private Color unvisitedRoomColor = new Color(0.5f, 0.55f, 0.6f, 1f);
    [SerializeField] private Color currentRoomColor = new Color(0.55f, 0.85f, 1f, 1f);

    [Header("전체 지도 (Full Map) 설정")]
    [SerializeField] private float fullRoomSize = 50f;
    [SerializeField] private float fullRoomSpacing = 15f;

    // 전체 지도는 방 스프라이트 대신 둥근 단색 판(RoundedPlate)으로 그린다. 위 '방 방문 상태 색상'과 커스텀 방 스프라이트는 HUD 전용이다.
    [Header("전체 지도 색")]
    [SerializeField, KoLabel("현재 방 면")] private Color fullCurrentRoomFill = new Color32(24, 121, 116, 255);
    [SerializeField, KoLabel("가 본 방 면")] private Color fullVisitedRoomFill = new Color32(105, 87, 91, 255);
    [SerializeField, KoLabel("안 가 본 방 면")] private Color fullUnvisitedRoomFill = new Color32(42, 51, 49, 255);
    [SerializeField, KoLabel("현재 방 테두리")] private Color fullCurrentRoomRim = new Color32(126, 230, 187, 255);
    [SerializeField, KoLabel("다른 방 테두리")] private Color fullOtherRoomRim = new Color32(146, 134, 118, 255);
    [SerializeField, KoLabel("통로 색")] private Color fullCorridorColor = new Color32(176, 182, 186, 205);
    [SerializeField, KoLabel("배경 면")] private Color fullBackgroundFace = new Color32(42, 51, 49, 212);
    [SerializeField, KoLabel("배경 테두리")] private Color fullBackgroundRim = new Color32(89, 102, 97, 230);

    [Header("HUD 미니맵 (HUD Map) 설정")]
    [SerializeField] private float hudRoomSize = 20f;
    [SerializeField] private float hudRoomSpacing = 6f;
    [SerializeField, Min(1f), Tooltip("바닥 지형이 없는 방을 전투 HUD에 표시할 때의 크기입니다.")]
    private float battleHudFallbackSize = 90f;
    [SerializeField, Min(0f), Tooltip("전투 HUD 지형을 프레임 안쪽에 놓는 양쪽 여백의 합입니다.")]
    private float battleHudPadding = 14f;

    [Header("기본 폴백 스프라이트 설정")]
    [SerializeField] private Sprite fallbackRoomSprite;       // 방 기본 흰색 사각형 스프라이트

    [Header("🌟 1. 방 테두리 / 배경 커스텀 에셋 (HUD 전용, 비워두면 기본 틴팅 폴백 작동)")]
    [Tooltip("일반·스폰 방 스킨. HUD 미니맵에만 쓰인다(전체 지도는 '전체 지도 색'의 둥근 판).")]
    [SerializeField] private Sprite customNormalRoomSprite;
    [Tooltip("보스 방 스킨. HUD 미니맵에만 쓰인다.")]
    [SerializeField] private Sprite customBossRoomSprite;
    [Tooltip("상점·강화 상점 방 스킨. HUD 미니맵에만 쓰인다.")]
    [SerializeField] private Sprite customShopRoomSprite;
    [Tooltip("보상 방 스킨. HUD 미니맵에만 쓰인다.")]
    [SerializeField] private Sprite customRewardRoomSprite;
    [Tooltip("엘리트 방 스킨. HUD 미니맵에만 쓰인다.")]
    [SerializeField] private Sprite customEliteRoomSprite;
    [Tooltip("증강 선택 방 스킨. HUD 미니맵에만 쓰인다. 비워두면 일반 방과 같은 네모 위에 빨간 아이콘만 얹힌다.")]
    [SerializeField] private Sprite customAugmentRoomSprite;
    [SerializeField] private Sprite customRestaurantRoomSprite;  // 야전식당 방 스킨(비우면 상점 스킨)

    [Header("🌟 2. 지형 도트 커스텀 연출")]
    [SerializeField] private Sprite customTerrainDotSprite;   // 지형 도트용 스프라이트 (비워두면 사각형)
    [Tooltip("지형 도트에 곱해지는 색(틴트). 커스텀 스프라이트를 원본 색 그대로 보고 싶으면 흰색(1,1,1,1)으로 두면 됨.")]
    [SerializeField] private Color terrainDotColor = new Color(0.95f, 0.95f, 0.95f, 1f);
    [Tooltip("각 지형 도트를 셀 크기의 이 '배수'로 그려 인접 도트가 겹치게 한다. 1.0=딱 맞닿음(틈 보임), 1.35=35% 겹침(빈틈 없이 꽉 참). 절대 px가 아니라 배수라 큰 방/작은 방 모두 같은 비율로 겹쳐 균일하다. 네모를 더 또렷하게 보고 싶으면 1.2 근처로, 더 꽉 채우려면 키우면 됨.")]
    [SerializeField] private float terrainDotOverlap = 1.35f;

    [Tooltip("전투 HUD 타일 1칸의 최대 UI 크기. 큰 방은 고정된 미니맵 프레임 안에 들어오도록 같은 비율로 축소한다.")]
    [SerializeField] private float hudPixelsPerTile = 6f;

    [Tooltip("전투 미니맵의 플레이어/적 마커 크기(타일 칸 수 기준). 축소 후에도 알아볼 수 있도록 3~7 UI 유닛으로 제한한다.")]
    [SerializeField] private float hudMarkerTiles = 3f;
    [SerializeField] private bool useTerrainShadow = true;     // 2D 입체 그림자 효과 사용 여부
    [SerializeField] private Color terrainShadowColor = new Color(0f, 0f, 0f, 0.6f);
    [SerializeField] private Vector2 terrainShadowOffset = new Vector2(1.5f, -1.5f);

    [Header("🌟 3. 플레이어 / 적군 마커 커스텀 오버라이드")]
    [SerializeField] private Sprite customPlayerIcon;         // 플레이어 마커 이미지 (비워두면 기본 얼굴)
    [SerializeField] private bool syncPlayerZRotation = true; // 플레이어 회전 각도(방향) 동기화 여부
    [SerializeField] private Sprite customEnemyIcon;          // 적 마커 이미지 (비워두면 빨간 도트)
    [SerializeField, Min(0.02f), Tooltip("새 적과 제거된 적을 레이더에 반영하는 주기(초)입니다.")]
    private float enemyScanInterval = 0.15f;
    [SerializeField, Min(0f), Tooltip("방 경계 바깥에서 레이더가 허용할 거리입니다.")]
    private float enemyScanPadding = 1.5f;
    [SerializeField, Min(1f), Tooltip("방 크기가 지정되지 않은 경우 사용할 월드 단위입니다.")]
    private float fallbackRoomWorldSize = 25f;

    // 스프라이트 시트 로드 캐시
    private Sprite _playerIcon;
    private Sprite _shopIcon;
    private Sprite _rewardIcon;
    private Sprite _stairIcon;

    // 방 UI는 층마다 한 번 만들고(ClearMap이 지운다) 문 이동·전투 전환은 보이기·색·위치와 플레이어 마커 부모만 바꾼다(X27-U8).
    private sealed class RoomUi
    {
        public RoomInstance room;
        public RectTransform rt;
        public Image img;
        public Button btn;
        public RoundedPlate plate;
        public Image icon;
        public TextMeshProUGUI bossText;
        public readonly List<GameObject> terrain = new();
        public Vector2 terrainSize = new(-1f, -1f);
    }

    private sealed class MapUi
    {
        public readonly List<RoomUi> rooms = new();
        public readonly Dictionary<RoomInstance, RoomUi> byRoom = new();
        public readonly List<(RoomUi a, RoomUi b, RectTransform rt)> lines = new();
        public readonly HashSet<(int, int)> linked = new();
        public readonly List<GameObject> shown = new(); // 이번 갱신에 보이는 방·복도(전체 지도 배경 맞춤)
        public RectTransform player, radar;
    }

    private readonly MapUi _fullUi = new();
    private readonly MapUi _hudUi = new();
    private (bool battle, bool full, RoomInstance focus) _markerKey;

    private readonly Dictionary<int, MiniMapFloor> _roomFloorCache = new();
    private MapGenerator floorCacheOwner;

    // 전투 미니맵에서 쓸 마커 지름(px). 0이면 비전투 = 기존 방 크기 비율 방식.
    private float _hudMarkerPx = 0f;

    private readonly List<Collider2D> _radarHits = new();
    private readonly HashSet<GameObject> _cachedEnemies = new();
    private readonly List<GameObject> _removedEnemies = new();
    private float _enemyScanTimer;

    // 실시간 적 마커 딕셔너리
    private Dictionary<GameObject, List<RectTransform>> _enemyMarkers = new Dictionary<GameObject, List<RectTransform>>();

    // 실시간 플레이어 마커 RectTransform 캐시
    private List<RectTransform> _playerMarkers = new List<RectTransform>();

    // 실시간 적 마커들을 꽂아줄 UI 부모 컨테이너
    private Dictionary<string, Transform> _roomRadarContainers = new Dictionary<string, Transform>();

    // 전투 및 방 줌 상태 캐시
    private bool _lastWasBattle = false;

    protected override void OnAwake()
    {
        
        if (fullMapContainer == null)
        {
            Transform t = transform.Find("MiniMapUI");
            if (t != null) fullMapContainer = t.GetComponent<RectTransform>();
        }
        if (hudMapContainer == null)
        {
            Transform t = transform.Find("Image_MiniMap");
            if (t != null) hudMapContainer = t.GetComponent<RectTransform>();
        }

        HudMotionElement.Attach(hudMapContainer, 0, HudMotionElement.Motion.Pinned);

        // Sprites/Icon_map_32px 스프라이트 시트 동적 로드
        Sprite[] icons = Resources.LoadAll<Sprite>("Sprites/Icon_map_32px");
        if (icons != null)
        {
            foreach (var s in icons)
            {
                if (s.name == "Icon_map_Player") _playerIcon = s;
                else if (s.name == "Icon_map_Shop") _shopIcon = s;
                else if (s.name == "Icon_map_Reward") _rewardIcon = s;
                else if (s.name == "Icon_map_Stair") _stairIcon = s;
            }
        }
    }

    private void Update()
    {
        if (MapGenerator.Instance == null) return;
        RoomInstance currentRoom = MapGenerator.Instance.CurrentRoom;
        if (currentRoom == null) return;

        // 1. 전투 여부에 따른 실시간 HUD 미니맵 다이내믹 줌 연출
        bool isBattle = false;
        if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
        {
            isBattle = GameManager.Instance.PLAYERCONTROLLER.GetPlayerState() == PlayerStates.Battle;
        }

        if (isBattle != _lastWasBattle)
        {
            RefreshMap();
            return;
        }

        // 2. 경량화 적군 위치 물리 스캔
        _enemyScanTimer += Time.deltaTime;
        if (_enemyScanTimer >= Mathf.Max(0.02f, enemyScanInterval))
        {
            _enemyScanTimer = 0f;
            ScanRoomEnemies(currentRoom);
        }

        // 3. 플레이어 및 적군 마커 위치 매 프레임 실시간 레이더 좌표 연산 동기화
        UpdateRealTimeMarkers(currentRoom);
    }

    public void RefreshMap()
    {
        if (MapGenerator.Instance == null) return;

        RoomInstance currentRoom = MapGenerator.Instance.CurrentRoom;
        if (currentRoom == null) return;

        _playerMarkers.Clear();
        _roomRadarContainers.Clear();

        bool isBattle = false;
        if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
        {
            isBattle = GameManager.Instance.PLAYERCONTROLLER.GetPlayerState() == PlayerStates.Battle;
        }

        _lastWasBattle = isBattle;

        // 전체 지도는 열려 있을 때만 그린다. 닫힌 지도까지 문 이동·전투 전환마다 다시 그릴 필요가 없고,
        // 열 때는 MapUIManager.ToggleFullMap이 열자마자 RefreshMap을 부른다(X24-1). 닫혀 있으면 방 UI를 숨기기만 한다.
        bool fullDrawn = false;
        if (fullMapContainer != null)
        {
            fullDrawn = fullMapContainer.gameObject.activeInHierarchy && UIOpenMotion.IsShown(fullMapContainer.gameObject);
            if (fullDrawn) DrawRoomsOnContainer(fullMapContainer, _fullUi, currentRoom, fullRoomSize, fullRoomSpacing, true, false);
            else HideAll(_fullUi);
        }

        // HUD 미니맵 그리기 (전투 시 단일 방 포커싱 적용)
        if (hudMapContainer != null)
        {
            // 전투 HUD는 현재 방 전체를 고정 프레임 안에 맞춘다.
            // 지형이 없는 폴백에도 마커 크기를 제한. 개요(비전투)는 기존 방 크기 비율.
            _hudMarkerPx = isBattle ? Mathf.Clamp(hudPixelsPerTile * hudMarkerTiles, 3f, 7f) : 0f;

            // 1006: 전투 중에도 고정 프레임 밖으로 지도가 넘치지 않는다.
            var hudMask = hudMapContainer.GetComponent<RectMask2D>();
            if (hudMask != null) hudMask.enabled = true;
            var hudMaskLegacy = hudMapContainer.GetComponent<Mask>();
            if (hudMaskLegacy != null) hudMaskLegacy.enabled = true;

            // 전투에는 현재 방 하나만 보여 간격은 쓰이지 않는다. 복도 길이는 개요 간격으로 한 번 정한다.
            DrawRoomsOnContainer(hudMapContainer, _hudUi, currentRoom, hudRoomSize, hudRoomSpacing, false, isBattle);
        }

        // 적 마커 크기가 바뀔 때(전투 전환·전체 지도 열고 닫기·전투 중 방 바뀜)만 다시 만든다.
        // 문 이동은 레이더가 새 방으로 옮겨 가고 ScanRoomEnemies가 범위를 벗어난 적의 마커만 지운다.
        var markerKey = (isBattle, fullDrawn, isBattle ? currentRoom : null);
        if (!markerKey.Equals(_markerKey))
        {
            DestroyEnemyMarkers();
            _markerKey = markerKey;
        }

        ScanRoomEnemies(currentRoom);
        UpdateRealTimeMarkers(currentRoom);
    }

    public void SetHudVisible(bool visible)
    {
        if (hudMapContainer != null) UIOpenMotion.SetVisible(hudMapContainer.gameObject, visible);
    }

    internal void ClearMap()
    {
        ClearUi(_fullUi);
        ClearUi(_hudUi);
        DestroyEnemyMarkers();
        _markerKey = default;
        _cachedEnemies.Clear();
        _radarHits.Clear();
        _playerMarkers.Clear();
        _roomRadarContainers.Clear();
        _roomFloorCache.Clear();
        _enemyScanTimer = 0f;
        _lastWasBattle = false;
    }

    private static void ClearUi(MapUi ui)
    {
        foreach (var room in ui.rooms) Discard(room.rt);
        foreach (var line in ui.lines) Discard(line.rt);
        Discard(ui.player);
        Discard(ui.radar);
        ui.rooms.Clear();
        ui.byRoom.Clear();
        ui.lines.Clear();
        ui.linked.Clear();
        ui.shown.Clear();
        ui.player = ui.radar = null;
    }

    private static void HideAll(MapUi ui)
    {
        foreach (var room in ui.rooms) SetShown(room.rt, false);
        foreach (var line in ui.lines) SetShown(line.rt, false);
    }

    private void DestroyEnemyMarkers()
    {
        foreach (var markers in _enemyMarkers.Values)
            foreach (var marker in markers) Discard(marker);
        _enemyMarkers.Clear();
    }

    private static void Discard(Component part)
    {
        if (part == null) return;
        part.gameObject.SetActive(false);
        Destroy(part.gameObject);
    }

    private static void SetShown(Component part, bool shown)
    {
        if (part != null && part.gameObject.activeSelf != shown) part.gameObject.SetActive(shown);
    }

    private void DrawRoomsOnContainer(
        RectTransform container,
        MapUi ui,
        RoomInstance currentRoom,
        float roomUiSize,
        float roomUiSpacing,
        bool isFullMap,
        bool focusOnlyCurrentRoom)
    {
        var map = MapGenerator.Instance;

        // 방 UI와 복도는 층마다 한 번 만든다(ClearMap이 지운다). 이후에는 공개 규칙대로 켜고 끄며 색·위치만 바꾼다.
        foreach (var room in map.AllRooms)
            if (room != null && !ui.byRoom.ContainsKey(room)) CreateRoomUi(container, ui, room, roomUiSize, isFullMap);
        foreach (var room in map.AllRooms)
        {
            if (room == null) continue;
            foreach (var conn in map.GetConnectedRooms(room))
            {
                if (conn == null || !ui.byRoom.TryGetValue(conn, out var connUi)) continue;
                // 양방향 중복 방지: 두 방의 인스턴스 ID를 작은 것부터 묶은 키(문자열을 만들지 않는다).
                int a = room.GetInstanceID(), b = conn.GetInstanceID();
                if (!ui.linked.Add((Mathf.Min(a, b), Mathf.Max(a, b)))) continue;
                CreateLine(container, ui, ui.byRoom[room], connUi, roomUiSize, roomUiSpacing, isFullMap);
            }
        }

        ui.shown.Clear();
        RoomUi current = null;
        foreach (var roomUi in ui.rooms)
        {
            var room = roomUi.room;
            // Spawn 타입이 여러 개여도 현재 방만 시작부터 보인다.
            // 실제 시작 방은 ForceEnter 전 첫 Refresh가 올 수 있어 currentRoom도 방문으로 취급한다.
            bool isVisited = room != null && (room.hasBeenVisited || room == currentRoom);
            bool shown = room != null && (focusOnlyCurrentRoom ? room == currentRoom : isVisited || IsRevealedByNeighbor(room, currentRoom));
            SetShown(roomUi.rt, shown);
            if (!shown) continue;
            ui.shown.Add(roomUi.rt.gameObject);
            UpdateRoomUi(roomUi, currentRoom, isVisited, roomUiSize, roomUiSpacing, isFullMap, focusOnlyCurrentRoom);
            if (room == currentRoom) current = roomUi;
        }

        // 복도는 양끝 방이 모두 보일 때만 켠다. 전투 HUD는 현재 방만 그린다.
        foreach (var line in ui.lines)
        {
            bool shown = !focusOnlyCurrentRoom && line.a.rt.gameObject.activeSelf && line.b.rt.gameObject.activeSelf;
            SetShown(line.rt, shown);
            if (!shown) continue;
            Vector2 posA = line.a.rt.anchoredPosition;
            line.rt.anchoredPosition = posA + (line.b.rt.anchoredPosition - posA) * 0.5f; // 중간 좌표 안착
            ui.shown.Add(line.rt.gameObject);
        }

        // 🌟 플레이어 머리 아이콘과 적군 레이더 컨테이너는 컨테이너마다 하나를 현재 방으로 옮긴다(방 자식의 맨 뒤 = 맨 위).
        if (current != null)
        {
            if (ui.player == null) ui.player = CreatePlayerMarker();
            ui.player.SetParent(current.rt, false);
            ui.player.SetAsLastSibling();
            // 전투 미니맵은 지도가 커져도 마커는 칸 수 기준 고정 크기. 개요는 기존대로 방 칸 비율.
            float pSize = (focusOnlyCurrentRoom && _hudMarkerPx > 0f) ? _hudMarkerPx : roomUiSize * 0.35f;
            ui.player.sizeDelta = new Vector2(pSize, pSize);
            ui.player.anchoredPosition = Vector2.zero;
            if (syncPlayerZRotation && GameManager.Instance?.PLAYERCONTROLLER != null)
                ui.player.localRotation = Quaternion.Euler(0f, 0f, GameManager.Instance.PLAYERCONTROLLER.transform.eulerAngles.z);
            _playerMarkers.Add(ui.player);

            if (ui.radar == null)
            {
                ui.radar = (RectTransform)new GameObject("RadarContainer", typeof(RectTransform)).transform;
                CenterOnParent(ui.radar);
            }
            ui.radar.SetParent(current.rt, false);
            ui.radar.SetAsLastSibling();
            ui.radar.sizeDelta = current.rt.sizeDelta;
            ui.radar.anchoredPosition = Vector2.zero;
            _roomRadarContainers[isFullMap ? "full" : "hud"] = ui.radar;
        }
        SetShown(ui.player, current != null);
        SetShown(ui.radar, current != null);

        if (isFullMap) FitBackground(container, fullMapBackground, ui.shown);
        else if (hudMapBackground != null) hudMapBackground.SetAsFirstSibling();
    }

    // 미방문 방은 방문한 방(또는 현재 방)과 문으로 이어져 있을 때 보인다.
    private static bool IsRevealedByNeighbor(RoomInstance room, RoomInstance currentRoom)
    {
        foreach (var conn in MapGenerator.Instance.GetConnectedRooms(room))
            if (conn != null && (conn.hasBeenVisited || conn == currentRoom)) return true;
        return false;
    }

    // 방 아이콘은 RoomInstance.SyncMinimapIcon이 방 종류에 맞춰 켠 자식 하나(MinimapIcon)에서 온다(X24-2).
    // 자식 이름을 다시 찾지 않으므로 방 안에 스폰된 적의 SpriteRenderer도 훑지 않는다.
    private Sprite RoomIconSprite(RoomInstance room, out Color iconColor)
    {
        Sprite roomIconSprite = null;
        iconColor = Color.white;
        var roomIcon = room.MinimapIcon;
        if (roomIcon != null && roomIcon.gameObject.activeSelf)
        {
            roomIconSprite = roomIcon.sprite;
            iconColor = roomIcon.color;
        }

        // 일반 방은 미니맵 아이콘을 그리지 않는다(RoomInstance 도 일반 방 아이콘을 켜지 않는다).
        // 여기서 비우면 아래 폴백도 Normal 케이스가 없어 그대로 null 로 남고, 아이콘 그리기 자체가 스킵된다.
        if (room.roomType == RoomType.Normal) roomIconSprite = null;

        if (roomIconSprite == null)
        {
            // 강화 상점도 기존 상점 아이콘을 그대로 쓴다.
            if (room.roomType == RoomType.Shop || room.roomType == RoomType.EnhanceShop) roomIconSprite = _shopIcon;
            else if (room.roomType == RoomType.Reward) roomIconSprite = _rewardIcon;
            else if (room.roomType == RoomType.Spawn) roomIconSprite = _stairIcon;
        }
        return roomIconSprite;
    }

    private void CreateRoomUi(RectTransform container, MapUi ui, RoomInstance room, float roomUiSize, bool isFullMap)
    {
        GameObject roomObj = new GameObject($"RoomUI_{room.name}", typeof(RectTransform), typeof(CanvasRenderer), typeof(VectorUiImage), typeof(Button));
        roomObj.SetActive(false);
        roomObj.transform.SetParent(container, false);
        var roomUi = new RoomUi
        {
            room = room,
            rt = (RectTransform)roomObj.transform,
            img = roomObj.GetComponent<Image>(),
            btn = roomObj.GetComponent<Button>(),
        };
        CenterOnParent(roomUi.rt);
        // HUD/미방문 방의 비활성 버튼 틴트가 방문 상태 색을 흐리지 않게 한다.
        roomUi.btn.transition = Selectable.Transition.None;
        if (isFullMap)
        {
            roomUi.plate = roomObj.AddComponent<RoundedPlate>();
            // 미방문 방은 interactable이 꺼져 있어 눌리지 않는다.
            roomUi.btn.onClick.AddListener(() => { TeleportToRoom(room); });
        }
        // 기호도 미리 만든다: 문 이동으로 처음 드러나는 방도 새 오브젝트 없이 켜기만 한다(보이기·색은 UpdateRoomUi).
        Sprite iconSprite = RoomIconSprite(room, out Color iconColor);
        if (iconSprite != null) roomUi.icon = AddMarkerImage(roomObj, iconSprite, roomUiSize * 0.6f, iconColor);
        else if (room.roomType == RoomType.Boss) roomUi.bossText = AddBossMarker(roomObj, roomUiSize);
        ui.rooms.Add(roomUi);
        ui.byRoom[room] = roomUi;
    }

    // 서로 문(복도)으로 연결된 두 방 사이의 실선. 길이·각도는 격자 차이로 정해지므로 만들 때 한 번 잰다.
    private void CreateLine(RectTransform container, MapUi ui, RoomUi a, RoomUi b, float roomUiSize, float roomUiSpacing, bool isFullMap)
    {
        Vector2 dir = new Vector2(b.room.gridPosition.x - a.room.gridPosition.x, b.room.gridPosition.y - a.room.gridPosition.y)
            * (roomUiSize + roomUiSpacing);
        // 방 정중앙을 침범하지 않도록, 양끝 방의 테두리(반지름 2개 합산 = roomUiSize) 크기만큼 선 길이를 축소
        float length = dir.magnitude - roomUiSize;
        if (length <= 0.1f) return; // 방들이 겹쳐 있거나 너무 붙어 있으면 그리지 않음

        GameObject lineObj = new GameObject($"Line_{a.room.name}_{b.room.name}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        lineObj.SetActive(false);
        lineObj.transform.SetParent(container, false);
        lineObj.transform.SetAsFirstSibling(); // 선이 방 마커 뒤로 숨도록 최하단 정렬

        RectTransform lineRt = (RectTransform)lineObj.transform;
        lineRt.sizeDelta = new Vector2(length, 3.5f);
        lineRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

        Image lineImg = lineObj.GetComponent<Image>();
        lineImg.sprite = fallbackRoomSprite;
        lineImg.color = isFullMap ? fullCorridorColor : new Color(1f, 1f, 1f, 0.7f); // HUD는 70% 투명도 흰색선
        lineImg.raycastTarget = false;
        ui.lines.Add((a, b, lineRt));
    }

    private RectTransform CreatePlayerMarker()
    {
        GameObject playerMarker = new GameObject("PlayerMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(VectorUiImage));
        RectTransform pRt = (RectTransform)playerMarker.transform;
        CenterOnParent(pRt);
        Image pImg = playerMarker.GetComponent<Image>();
        pImg.sprite = customPlayerIcon != null ? customPlayerIcon : _playerIcon;
        pImg.color = Color.white;
        return pRt;
    }

    private void UpdateRoomUi(RoomUi roomUi, RoomInstance currentRoom, bool isVisited, float roomUiSize, float roomUiSpacing,
        bool isFullMap, bool focusOnlyCurrentRoom)
    {
        RoomInstance room = roomUi.room;
        RectTransform rt = roomUi.rt;
        Image img = roomUi.img;
        bool isCurrent = room == currentRoom;

        rt.sizeDelta = new Vector2(roomUiSize, roomUiSize);
        Vector2 gridDiff = new Vector2(
            room.gridPosition.x - currentRoom.gridPosition.x,
            room.gridPosition.y - currentRoom.gridPosition.y
        );
        rt.anchoredPosition = gridDiff * (roomUiSize + roomUiSpacing);
        img.sprite = fallbackRoomSprite;

        // 🌟 1. 방 모양 지형 그리기 (전투 줌인 시 현재 방 내부에만 지형 투과)
        bool focusRoom = focusOnlyCurrentRoom && isCurrent;
        if (focusRoom)
        {
            img.color = new Color(0f, 0f, 0f, 0f); // 배경 사각형 투명화
            roomUi.btn.interactable = true; // 새 버튼의 기본값(전투 HUD 방은 예전에도 건드리지 않았다)

            // [액션 미니맵] 현재 방 바닥을 프레임 안쪽 크기에 맞춰 가운데 배치한다.
            Vector2 drawSize = GetFocusRoomUiSize(room);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = drawSize;
            // 지형은 방마다 처음 전투에 들어갈 때 한 번 그린다. 프레임 크기가 바뀌었을 때만 다시 그린다.
            if (roomUi.terrainSize != drawSize)
            {
                foreach (var terrain in roomUi.terrain) Discard(terrain.transform);
                roomUi.terrain.Clear();
                int first = rt.childCount;
                DrawRoomTerrainShape(rt.gameObject, room, drawSize);
                for (int i = first; i < rt.childCount; i++) roomUi.terrain.Add(rt.GetChild(i).gameObject);
                roomUi.terrainSize = drawSize;
            }
        }
        foreach (var terrain in roomUi.terrain) SetShown(terrain.transform, focusRoom);

        Sprite roomIconSprite = null;
        Color iconColor = Color.white;
        if (!focusOnlyCurrentRoom)
        {
            roomIconSprite = RoomIconSprite(room, out iconColor);

            // 🌟 2. 인스펙터 커스텀 방 스프라이트 교체 분기 (비워져 있으면 fallback 기본 틴팅 폴백 작동)
            Sprite customRoomSprite = GetCustomRoomSprite(room.roomType);
            if (customRoomSprite != null)
            {
                img.sprite = customRoomSprite;
            }
            img.color = isCurrent ? currentRoomColor
                : isVisited ? visitedRoomColor : unvisitedRoomColor;

            if (isFullMap)
            {
                img.sprite = null;
                img.color = isCurrent ? fullCurrentRoomFill
                    : isVisited ? fullVisitedRoomFill : fullUnvisitedRoomFill;
                roomUi.plate.rim = isCurrent ? fullCurrentRoomRim : fullOtherRoomRim;
                img.SetVerticesDirty(); // 테두리는 메시 효과라 색이 같아도 다시 굽는다.
            }

            // 미방문 방의 기호는 흐리게, 클릭 이동은 전체 지도의 방문한 방만.
            roomUi.btn.interactable = isFullMap && isVisited;
        }

        // 기호 및 룸 아이콘: 만들 때 얹은 것을 켜고 끈다(아이콘이 나중에 생기면 그때 만든다)
        bool showIcon = !focusOnlyCurrentRoom && roomIconSprite != null;
        if (showIcon)
        {
            if (roomUi.icon == null) roomUi.icon = AddMarkerImage(rt.gameObject, roomIconSprite, roomUiSize * 0.6f, iconColor);
            roomUi.icon.sprite = roomIconSprite;
            roomUi.icon.color = isVisited ? iconColor : new Color(iconColor.r, iconColor.g, iconColor.b, 0.4f);
        }
        SetShown(roomUi.icon, showIcon);

        bool showBoss = !focusOnlyCurrentRoom && roomIconSprite == null && room.roomType == RoomType.Boss;
        if (showBoss)
        {
            if (roomUi.bossText == null) roomUi.bossText = AddBossMarker(rt.gameObject, roomUiSize);
            roomUi.bossText.color = new Color(1f, 1f, 1f, isVisited ? 1f : 0.4f);
        }
        SetShown(roomUi.bossText, showBoss);
    }

    // 프리팹의 배경만 늘린다. 방 위치/배율은 그대로 두고 큰 방과 긴 지도도 덮는다.
    private void FitBackground(RectTransform container, RectTransform background, List<GameObject> drawnObjects)
    {
        if (background == null) return;

        Bounds bounds = new Bounds(container.rect.center, container.rect.size);
        var corners = new Vector3[4];
        foreach (var obj in drawnObjects)
        {
            if (obj == null) continue;
            var rect = obj.transform as RectTransform;
            if (rect == null) continue;
            rect.GetWorldCorners(corners);
            foreach (var corner in corners)
                bounds.Encapsulate(container.InverseTransformPoint(corner));
        }

        background.anchorMin = background.anchorMax = container.pivot;
        background.pivot = new Vector2(0.5f, 0.5f);
        background.anchoredPosition = bounds.center;
        background.sizeDelta = (Vector2)bounds.size + Vector2.one * 24f;
        // 복도가 SetAsFirstSibling으로 추가되므로 배경은 마지막에 다시 맨 뒤로 보낸다.
        if (background.TryGetComponent<Image>(out var face) && !face.TryGetComponent<RoundedPlate>(out _))
        {
            face.sprite = null;
            face.color = fullBackgroundFace;
            background.gameObject.AddComponent<RoundedPlate>().rim = fullBackgroundRim;
        }
        background.SetAsFirstSibling();
    }

    private Sprite GetCustomRoomSprite(RoomType type)
    {
        switch (type)
        {
            case RoomType.Spawn: return customNormalRoomSprite; // 스폰 방도 기본 일반 형태 활용
            case RoomType.Shop: return customShopRoomSprite;
            // 강화 상점은 지형도 상점과 같아서 스킨을 공유한다. 따로 뜯고 싶으면 필드를 하나 더 만들면 됨.
            case RoomType.EnhanceShop: return customShopRoomSprite;
            // 야전식당: 전용 스킨이 없으면 상점 스킨을 빌린다.
            case RoomType.Restaurant: return customRestaurantRoomSprite != null ? customRestaurantRoomSprite : customShopRoomSprite;
            case RoomType.Reward: return customRewardRoomSprite;
            case RoomType.Boss: return customBossRoomSprite;
            case RoomType.Elite: return customEliteRoomSprite;
            case RoomType.Augment: return customAugmentRoomSprite;
            default: return customNormalRoomSprite;
        }
    }

    private void DrawRoomTerrainShape(GameObject roomObj, RoomInstance room, Vector2 uiSize)
    {
        MiniMapTerrainGraphic.Draw((RectTransform)roomObj.transform, GetRoomFloor(room), uiSize,
            customTerrainDotSprite != null ? customTerrainDotSprite : fallbackRoomSprite,
            terrainDotOverlap, terrainDotColor, useTerrainShadow ? terrainShadowColor : Color.clear, terrainShadowOffset);
    }

    private MiniMapFloor GetRoomFloor(RoomInstance room)
    {
        if (floorCacheOwner != MapGenerator.Instance)
        {
            _roomFloorCache.Clear();
            floorCacheOwner = MapGenerator.Instance;
        }

        int roomId = room.GetInstanceID();
        if (_roomFloorCache.TryGetValue(roomId, out var floor)) return floor;

        var tiles = new List<Vector2>();
        Tilemap ground = room.groundTilemap;
        if (ground != null)
        {
            ground.CompressBounds();
            Vector3 roomCenter = room.transform.position + (Vector3)room.centerOffset;
            foreach (var cell in ground.cellBounds.allPositionsWithin)
            {
                if (!ground.HasTile(cell)) continue;
                Vector3 center = ground.GetCellCenterWorld(cell);
                // Ground under wall tiles fills transparent artwork and is not walkable terrain.
                if (room.wallTilemap != null && room.wallTilemap.HasTile(room.wallTilemap.WorldToCell(center))) continue;
                tiles.Add(center - roomCenter);
            }
        }

        floor = new MiniMapFloor(tiles);
        _roomFloorCache[roomId] = floor;
        return floor;
    }

    private Vector2 GetFocusRoomUiSize(RoomInstance room)
    {
        var floor = GetRoomFloor(room);
        if (floor.Tiles.Count == 0) return Vector2.one * battleHudFallbackSize;
        Vector2 available = hudMapContainer != null
            ? hudMapContainer.rect.size - Vector2.one * battleHudPadding
            : Vector2.one * battleHudFallbackSize;
        float cell = Mathf.Max(0.01f, Mathf.Min(hudPixelsPerTile, available.x / floor.Span.x, available.y / floor.Span.y));
        _hudMarkerPx = Mathf.Clamp(cell * hudMarkerTiles, 3f, 7f);
        return floor.Span * cell;
    }

    /// <summary>런타임 생성 RectTransform이 부모 정중앙 기준으로 배치되도록 앵커/피벗을 명시한다.
    /// (이 그리기 코드는 전부 '부모 중심 기준 오프셋'으로 좌표를 계산하므로 기본값에 의존하면 안 된다.)</summary>
    private static void CenterOnParent(RectTransform rt)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
    }

    private Image AddMarkerImage(GameObject parent, Sprite sprite, float size, Color color)
    {
        GameObject imgObj = new GameObject("MarkerImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(VectorUiImage));
        imgObj.transform.SetParent(parent.transform, false);

        RectTransform rt = imgObj.GetComponent<RectTransform>();
        CenterOnParent(rt);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = Vector2.zero;

        Image img = imgObj.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        return img;
    }

    private TextMeshProUGUI AddBossMarker(GameObject parent, float roomUiSize, float opacity = 1f)
    {
        GameObject textObj = new GameObject("SymbolText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(parent.transform, false);

        RectTransform rt = textObj.GetComponent<RectTransform>();
        CenterOnParent(rt);
        rt.sizeDelta = new Vector2(roomUiSize, roomUiSize);
        rt.anchoredPosition = Vector2.zero;

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        tmp.text = "B";
        PixelText.Configure(tmp, 8);
        tmp.raycastTarget = false;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 1f, 1f, opacity);
        return tmp;
    }

    private void ScanRoomEnemies(RoomInstance currentRoom)
    {
        _cachedEnemies.Clear();

        Vector2 roomCenter = currentRoom.transform.position + (Vector3)currentRoom.centerOffset;
        Vector2 boxSize = GetRoomWorldSize(currentRoom) + Vector2.one * (2f * enemyScanPadding);
        Vector2 halfSize = boxSize * 0.5f;
        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(Layers.EnemyMask);
        Physics2D.OverlapBox(roomCenter, boxSize, 0f, filter, _radarHits);
        foreach (var hit in _radarHits)
        {
            var enemy = SkillCombatUtil.ResolveEntityTransform(hit);
            // The Enemy layer also includes destructible traps.
            if (enemy == null || !enemy.TryGetComponent<BaseEntity>(out _)) continue;
            Vector2 offset = (Vector2)enemy.position - roomCenter;
            if (Mathf.Abs(offset.x) <= halfSize.x && Mathf.Abs(offset.y) <= halfSize.y)
                _cachedEnemies.Add(enemy.gameObject);
        }

        foreach (var enemy in _enemyMarkers.Keys)
            if (enemy == null || !_cachedEnemies.Contains(enemy)) _removedEnemies.Add(enemy);

        foreach (var enemy in _removedEnemies)
        {
            foreach (var marker in _enemyMarkers[enemy])
                if (marker != null) Destroy(marker.gameObject);
            _enemyMarkers.Remove(enemy);
        }
        _removedEnemies.Clear();

        // 실시간 플레이 중 새로 생성(스폰)된 적의 UI 마커 즉시 동적 소환
        foreach (var enemy in _cachedEnemies)
        {
            if (enemy == null) continue;
            if (!_enemyMarkers.ContainsKey(enemy))
            {
                List<RectTransform> newMarkers = new List<RectTransform>();
                
                foreach (var pair in _roomRadarContainers)
                {
                    Transform parentContainer = pair.Value;
                    if (parentContainer == null) continue;

                    GameObject enemyMarker = new GameObject("EnemyMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(VectorUiImage));
                    enemyMarker.transform.SetParent(parentContainer, false);

                    RectTransform eRt = enemyMarker.GetComponent<RectTransform>();
                    CenterOnParent(eRt);

                    // 🌟 [적 마커 스케일 분기] 일반 몹이 아닌 적(엘리트/보스)은 마커를 크게 그린다.
                    // 예전엔 태그/이름으로 봐서 'Summoner Boss Minions'(일반 몹)까지 커졌다.
                    var enemyStatus = enemy.GetComponentInChildren<CharacterStatus>(true);
                    bool isBoss = enemyStatus != null && enemyStatus.Tier != EnemyTier.Normal;

                    // 전투 HUD는 지도가 고정 스케일로 커지므로 마커도 칸 수 기준 고정. 개요(full)는 기존 방 크기 비율.
                    float eSize;
                    if (pair.Key == "hud" && _hudMarkerPx > 0f)
                    {
                        eSize = _hudMarkerPx * (isBoss ? 1.0f : 0.5f);
                    }
                    else
                    {
                        float parentSize = ((RectTransform)parentContainer.parent).sizeDelta.x;
                        eSize = parentSize * (isBoss ? 0.22f : 0.12f);
                    }
                    eRt.sizeDelta = new Vector2(eSize, eSize);

                    Image eImg = enemyMarker.GetComponent<Image>();
                    eImg.sprite = (customEnemyIcon != null) ? customEnemyIcon : null; // 커스텀 적 아이콘 오버라이드 지원
                    eImg.color = isBoss ? new Color(1f, 0.1f, 0.1f, 1f) : Color.red; // 보스는 진한 빨간색 강조

                    newMarkers.Add(eRt);
                }
                _enemyMarkers[enemy] = newMarkers;
            }
        }
    }

    private Vector2 GetRoomWorldSize(RoomInstance room) => new(
        room.roomSize.x > 0 ? room.roomSize.x : fallbackRoomWorldSize,
        room.roomSize.y > 0 ? room.roomSize.y : fallbackRoomWorldSize);

    private void UpdateRealTimeMarkers(RoomInstance currentRoom)
    {
        if (currentRoom == null) return;
        Vector3 roomCenter = currentRoom.transform.position + (Vector3)currentRoom.centerOffset;

        var floor = GetRoomFloor(currentRoom);
        Vector2 floorCenter = floor.Center;
        Vector2 span = floor.Tiles.Count > 0 ? floor.Span : GetRoomWorldSize(currentRoom);

        // 1. 플레이어 위치 및 회전 각도 실시간 동기화
        if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
        {
            Vector3 playerPos = GameManager.Instance.PLAYERCONTROLLER.transform.position;
            Vector3 pDiff = playerPos - roomCenter;

            // 문틈·복도에 선 플레이어도 적 마커처럼 방 경계(-0.5~0.5)에서 멈춘다(X24-3).
            float pNormX = Mathf.Clamp((pDiff.x - floorCenter.x) / span.x, -0.5f, 0.5f);
            float pNormY = Mathf.Clamp((pDiff.y - floorCenter.y) / span.y, -0.5f, 0.5f);

            foreach (var pRt in _playerMarkers)
            {
                if (pRt != null && pRt.parent != null)
                {
                    // 프레임 크기에 맞춰 축소된 지형 도트와 동일한 좌표계다.
                    Vector2 parentSize = ((RectTransform)pRt.parent).sizeDelta;
                    pRt.anchoredPosition = new Vector2(pNormX * parentSize.x, pNormY * parentSize.y);

                    // 🌟 [플레이어 360도 회전 실시간 매핑] syncPlayerZRotation이 켜져 있을 때 각도 복사
                    if (syncPlayerZRotation)
                    {
                        float playerZRot = GameManager.Instance.PLAYERCONTROLLER.transform.rotation.eulerAngles.z;
                        pRt.localRotation = Quaternion.Euler(0f, 0f, playerZRot);
                    }
                }
            }
        }

        // 2. 적군 위치 실시간 스크롤 동기화
        foreach (var pair in _enemyMarkers)
        {
            GameObject enemy = pair.Key;
            List<RectTransform> markerList = pair.Value;

            if (enemy == null || markerList == null) continue;

            Vector3 eDiff = enemy.transform.position - roomCenter;
            float eNormX = (eDiff.x - floorCenter.x) / span.x;
            float eNormY = (eDiff.y - floorCenter.y) / span.y;

            // 방 전환 직후에 이전 방의 적이 잠시 계속 남아있거나 등 계산이 틀어졌을 때, 마커가 방 타일 밖으로 멀리 튀어나가지 않도록
            // 정규화된 좌표를 방 경계값(-0.5~0.5)로 강제 클램프합니다.
            eNormX = Mathf.Clamp(eNormX, -0.5f, 0.5f);
            eNormY = Mathf.Clamp(eNormY, -0.5f, 0.5f);

            foreach (var markerRt in markerList)
            {
                if (markerRt != null && markerRt.parent != null && markerRt.parent.parent != null)
                {
                    Vector2 parentSize = ((RectTransform)markerRt.parent.parent).sizeDelta;
                    markerRt.anchoredPosition = new Vector2(eNormX * parentSize.x, eNormY * parentSize.y);
                }
            }
        }
    }

    // 지도 클릭 이동. 문 이동(DoorController)과 같은 규칙이다: 로딩 중이거나 다른 쪽(문 암전·대화·제작실)이 입력을 막고 있으면 받지 않고,
    // 암전 동안 MapTeleport로 입력을 막아 끝나거나 끊기면 푼다. 내릴 자리는 MapGenerator.SafeArrival(중앙이 막혔으면 문 도착 지점),
    // 현재 방과 미니맵 갱신은 문과 같은 UpdateMiniMapCameraFocus 한 길이다(X19-9·X24-4).
    private void TeleportToRoom(RoomInstance room)
    {
        var map = MapGenerator.Instance;
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (room == null || map == null || player == null) return;
        if (UnityNote.SceneLoader.IsLoading || player.IsInputBlocked) return;
        if (player.GetPlayerState() == PlayerStates.Battle) return;

        player.SetInputBlocked(true, PlayerController.InputBlockOwner.MapTeleport);
        void DoTeleport()
        {
            // 암전 동안 층이 다시 만들어지면 방·생성기가 사라질 수 있다.
            if (player == null || room == null || map == null) return;
            Vector3 before = player.transform.position;
            player.TeleportTo(map.SafeArrival(room, player));

            // 카메라가 부드러운 추적 지연 없이 새 자리로 즉시 스냅되도록 실제로 옮긴 양만큼 워프한다.
            if (CameraManager.Instance != null)
            {
                Transform camTarget = player.transform.Find("CameraTarget");
                if (camTarget != null) CameraManager.Instance.WarpCamera(camTarget, player.transform.position - before);
            }

            // 지도를 먼저 닫는다. 닫힘(MapUIManager.OnMapClosed)이 HUD를 다시 켜고, 그 뒤 초점 갱신이 새 방 기준으로 다시 그린다.
            var mapUI = Object.FindFirstObjectByType<MapUIManager>();
            if (mapUI != null) mapUI.CloseMapUI();
            map.UpdateMiniMapCameraFocus(room);
        }
        void Release()
        {
            if (player != null) player.SetInputBlocked(false, PlayerController.InputBlockOwner.MapTeleport);
        }

        // 화면 페이드(암전) 연출. 양은 여기 박지 않는다 — 문 통과와 똑같은 '방이동'이라
        // ScreenFadeCanvas의 Fader에서 그 줄 하나로 같이 조절된다. 페이더가 없으면 즉시 이동으로 폴백.
        Fader fader = Fader.FullScreenFader;
        if (fader == null)
        {
            DoTeleport();
            Release();
            return;
        }
        fader.FadeOutIn(FadeSignal.방이동, DoTeleport, Release, onInterrupted: Release);
    }
}
