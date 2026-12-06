using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public class RoomInstance : MonoBehaviour
{
    public RoomType roomType;
    public Vector2Int roomSize;
    public Vector2 centerOffset;

    // 방별 카메라 범위(CameraRoomBounds). 끄면 카메라 설정의 기본 기준선 + 기본 여백을 쓴다.
    // 박스는 방 루트 기준 좌표(월드 단위)다. 제작실 방 편집기가 쓴다.
    [Header("카메라 범위")]
    [Tooltip("켜면 아래 박스(방 기준 좌표)를 이 방의 카메라 범위로 쓴다. 끄면 카메라 설정의 기본 여백을 쓴다.")]
    public bool useCameraBox;
    public Rect cameraBox;


    [Header("기준점")]
    public List<RoomAnchor> anchors = new List<RoomAnchor>();

    [Header("타일맵: 비우면 자동 연결")]
    public Tilemap wallTilemap;
    public Tilemap groundTilemap;
    public Tilemap shadowTilemap;
    public Tilemap unsteppableTilemap;

    [HideInInspector] public int debugDepth = -1; // 맵 생성 시 계산된 깊이 저장용
    [HideInInspector] public Vector2Int gridPosition = Vector2Int.zero; // 아이작 스타일 가상 그리드 좌표
    [HideInInspector] public bool isRevealedOnMinimap = false; // 미니맵에 밝혀져 전사된 상태인지 여부

    /// <summary>
    /// 이 월드 좌표가 방의 실제 바닥 칸 위인지.
    ///
    /// roomSize 는 Wall 타일맵 bounds 라서 장식용 바깥 벽 띠까지 들어간다(Room_Normal 7 은 98x91).
    /// 그래서 '방 중앙 ± roomSize/2' 사각형은 방보다 한참 크고, 몹 예고 장판이 벽 한복판에 떴다.
    /// Ground 도 자기 bounds 의 48% 만 채우고 있어서(대각선 벽 + 위아래 진입 복도) 사각형으로는
    /// 절대 못 걸러낸다 — 칸 단위로 물어보는 수밖에 없다.
    ///
    /// 방 타일맵은 MergeTilesToGlobal 에서 글로벌로 스탬프된 뒤 오브젝트만 꺼진다.
    /// 타일 데이터는 지우지 않으므로 맵 생성이 끝난 뒤에도 그대로 조회된다.
    /// </summary>
    public bool IsFloorAt(Vector3 worldPos)
    {
        if (groundTilemap == null) return true; // 타일맵을 못 찾은 방은 예전처럼 통과시킨다

        if (!groundTilemap.HasTile(groundTilemap.WorldToCell(worldPos))) return false;

        // 바닥 위에 벽/장애물 타일이 겹쳐 그려진 칸이 있다(Room_Normal 7 기준 319 칸).
        if (wallTilemap != null && wallTilemap.HasTile(wallTilemap.WorldToCell(worldPos))) return false;
        if (unsteppableTilemap != null && unsteppableTilemap.HasTile(unsteppableTilemap.WorldToCell(worldPos))) return false;

        return true;
    }

    /// <summary>문 앞 스폰 금지 구역 안인가. 여기서 적이 뜨면 문틈에 껴서, 전투가 끝나 문이 닫히면
    /// 통로 뒤에 갇혀 못 잡는다. 문은 방향이 있어서 원이 아니라 앵커 방향에 맞춰 눕힌 상자로 잰다.
    ///
    /// 깊이는 부호로 안/밖을 가른다 — RoomAnchor.direction 이 '통로가 뻗어나가는 방향'(= 방 바깥)이라
    /// 그쪽으로 양수. 통로는 길고 방 안쪽 광장은 그만큼 비울 필요가 없어서 따로 준다.
    /// 앵커 목록은 연결 안 된 문까지 다 들고 있는데, 그쪽은 어차피 벽이라 막아도 손해가 없다.</summary>
    public bool IsInDoorKeepOut(Vector3 worldPos, float width, float inward, float outward)
    {
        if (width <= 0f || (inward <= 0f && outward <= 0f)) return false;

        foreach (var anchor in anchors)
        {
            if (anchor == null) continue;

            // 방향이 안 잡힌 앵커는 안/밖을 가를 수가 없다. 막지 않는 쪽으로 넘어간다.
            bool vertical = anchor.direction.y != 0;
            float sign = vertical ? anchor.direction.y : anchor.direction.x;
            if (sign == 0f) continue;

            Vector2 d = (Vector2)worldPos - (Vector2)anchor.transform.position;

            float across = vertical ? Mathf.Abs(d.x) : Mathf.Abs(d.y);
            if (across > width * 0.5f) continue;

            float depth = (vertical ? d.y : d.x) * sign; // + 면 방 바깥(통로), - 면 방 안쪽
            if (depth >= 0f ? depth <= outward : -depth <= inward) return true;
        }
        return false;
    }

    [Header("전투와 이벤트")]
    public bool isCleared = false;
    private bool shopVisitFinished;
    public bool AllowsSprint => roomType == RoomType.Shop || roomType == RoomType.EnhanceShop
        ? shopVisitFinished : isCleared;
    public bool CanSprintAt(Vector2 feet) => AllowsSprint && groundTilemap != null && IsFloorAt(feet);
    public void FinishShopVisit() => shopVisitFinished = true;
    public bool hasBeenVisited = false;
    public List<DoorUpController> doorObjects = new List<DoorUpController>(); // MapGenerator에서 할당
    [SerializeField] private AudioClip roomBGM; // 이 방에서 나올 음악

    [Header("미니맵 아이콘 설정")]
    [Tooltip("방 프리팹 하위의 MiniMapIcons 최상위 부모 오브젝트입니다. 미지정 시 transform.Find(\"MiniMapIcons\")로 자동 검색합니다.")]
    [SerializeField] private Transform miniMapIconsParent;

    /// <summary>이 방 종류의 미니맵 아이콘(SyncMinimapIcon이 켠 MiniMapIcons 자식 하나). 일반·스폰·보스처럼 자식이 없으면 null이다.
    /// UIBasedMiniMap은 자식 이름을 다시 찾지 않고 이 그림·색을 그린다(X24-2).</summary>
    internal SpriteRenderer MinimapIcon { get; private set; }

    /// <summary>방의 월드 크기(벽 띠 포함 타일맵 bounds × 배율). Initialize 전에는 0이다.</summary>
    public Vector2 WorldSize { get; private set; }
    /// <summary>방 중앙의 월드 좌표. 방 루트 위치가 아니라 타일맵 bounds 중앙이다.</summary>
    public Vector2 WorldCenter => (Vector2)transform.position + centerOffset;
    public Bounds WorldBounds => new(WorldCenter, WorldSize);

    /// <summary>이 방의 웨이브·스폰 위치·엘리트 폴백이 쓰는 난수. 맵 생성이 층 시드와 격자 칸으로 정하므로
    /// 같은 시드면 같은 웨이브가 나온다. 생성기를 거치지 않은 방(미리보기·직접 배치)은 처음 읽을 때 전역 난수로 만든다.</summary>
    internal System.Random SpawnRandom
    {
        get => _spawnRandom ??= new System.Random(Random.Range(int.MinValue, int.MaxValue));
        set => _spawnRandom = value;
    }
    private System.Random _spawnRandom;

    /// <summary>분열체처럼 방 이벤트 밖에서 생긴 적을 이 방의 클리어 판정에 묶는다.</summary>
    public void RegisterEnemy(GameObject enemy)
    {
        if (_roomEvent == null) _roomEvent = GetComponent<IRoomEvent>();
        if (_roomEvent != null) _roomEvent.RegisterActiveEnemy(enemy);
    }

    // 방에 처음 들어갈 때마다 호출되는 전역 이벤트 (매니저들에서 방 리셋용으로 사용)
    public static event System.Action<RoomInstance> OnPlayerEnteredRoom;

    private IRoomEvent _roomEvent;
    private BoxCollider2D _triggerCollider;

    // ❌ 기존 사각형 스프라이트 안개용 필드들 완전 삭제

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (debugDepth >= 0)
        {
            GUIStyle style = new GUIStyle();
            style.normal.textColor = Color.yellow;
            style.fontSize = 20;
            style.fontStyle = FontStyle.Bold;
            style.alignment = TextAnchor.MiddleCenter;
            UnityEditor.Handles.Label(transform.position, $"[{roomType}]\nDepth: {debugDepth}\nGrid: {gridPosition}", style);
        }
    }
#endif

    public void Initialize(RoomType type)
    {
        doorObjects.Clear();
        roomType = type;
        _roomEvent = GetComponent<IRoomEvent>();

        anchors.Clear();
        anchors.AddRange(GetComponentsInChildren<RoomAnchor>());

        if (wallTilemap == null)
        {
            Transform wallTransform = FindTransformRecursive(transform, "Wall");
            if (wallTransform != null) wallTilemap = wallTransform.GetComponent<Tilemap>();
        }

        if (wallTilemap != null)
        {
            Transform wallTransform = wallTilemap.transform;
            var childCols = wallTransform.GetComponentsInChildren<Collider2D>();
            foreach (var ccol in childCols) { ccol.enabled = false; MapGenerator.SafeDestroy(ccol); }
            var childRbs = wallTransform.GetComponentsInChildren<Rigidbody2D>();
            foreach (var crb in childRbs) { crb.simulated = false; MapGenerator.SafeDestroy(crb); }
        }

        if (groundTilemap == null)
        {
            Transform groundTransform = FindTransformRecursive(transform, "Ground");
            if (groundTransform != null) groundTilemap = groundTransform.GetComponent<Tilemap>();
        }

        if (shadowTilemap == null)
        {
            Transform shadowTransform = FindTransformRecursive(transform, "Shadow");
            if (shadowTransform != null) shadowTilemap = shadowTransform.GetComponent<Tilemap>();
        }

        if (unsteppableTilemap == null)
        {
            Transform unsteppableTransform = FindTransformRecursive(transform, "Unsteppable");
            if (unsteppableTransform != null) unsteppableTilemap = unsteppableTransform.GetComponent<Tilemap>();
        }

        if (unsteppableTilemap != null)
        {
            Transform unsteppableTransform = unsteppableTilemap.transform;
            var childCols = unsteppableTransform.GetComponentsInChildren<Collider2D>();
            foreach (var ccol in childCols) { ccol.enabled = false; MapGenerator.SafeDestroy(ccol); }
            var childRbs = unsteppableTransform.GetComponentsInChildren<Rigidbody2D>();
            foreach (var crb in childRbs) { crb.simulated = false; MapGenerator.SafeDestroy(crb); }
        }

        Tilemap mainTM = wallTilemap != null ? wallTilemap : groundTilemap;
        if (mainTM != null)
        {
            mainTM.CompressBounds();

            // 타일맵 로컬 → 방 루트 로컬 변환을 통째로 먹인다.
            //
            // 예전엔 부모들의 localPosition 만 더하고 스케일을 무시했다. 그런데 방 프리팹의 Grid 는
            // localScale 0.5 다 — 셀 1칸이 월드 0.5 다. 그래서 centerOffset 이 정확히 2배로 나왔고,
            // '방 중앙'을 쓰는 곳이 전부(미니맵 텔레포트, 보스/포탈 스폰, 몹 스폰 기준점, 함정 조준)
            // 오른쪽 위로 밀려 있었다.
            //
            // 스폰 방에서 특히 티가 났다. 스폰 방은 월드 폭이 11칸뿐인데 어긋남이 (4.5, 0.75) 라,
            // 미니맵으로 스폰 방에 텔포하면 방 중앙이 아니라 동쪽 문 바로 앞(거리 1.5)에 떨어졌다.
            // 착지 프레임에 문 트리거를 밟아서 그대로 옆방으로 넘어가 버렸다.
            Matrix4x4 tmToRoom = transform.worldToLocalMatrix * mainTM.transform.localToWorldMatrix;
            centerOffset = tmToRoom.MultiplyPoint3x4(mainTM.localBounds.center);

            // 좌표 계약: roomSize 는 타일맵 로컬 칸 수(직렬화 값)다. 미니맵·본마스터·방 트리거 콜라이더가 이 단위로 읽는다.
            // 월드 단위가 필요한 곳은 WorldSize / WorldCenter / WorldBounds 를 쓴다(Grid 배율 0.5 라 roomSize 의 절반).
            roomSize = new Vector2Int(Mathf.CeilToInt(mainTM.localBounds.size.x), Mathf.CeilToInt(mainTM.localBounds.size.y));
            WorldSize = Vector2.Scale(mainTM.localBounds.size, mainTM.transform.lossyScale);
        }

        _triggerCollider = gameObject.AddComponent<BoxCollider2D>();
        _triggerCollider.isTrigger = true;
        _triggerCollider.size = new Vector2(Mathf.Max(1, roomSize.x - 4f), Mathf.Max(1, roomSize.y - 4f));
        _triggerCollider.offset = centerOffset;

        SyncMinimapIcon();

        // 방 한가운데 감지용 콜라이더(CombatCenterTrigger) 프리팹 바인딩 및 누락 시 Fallback 안전 자동 셋업
        // Augment(증강 선택) 방도 전투 방이다 — 한가운데 도달하면 카드가 뜨고 그 뒤에 전투가 시작된다.
        if (RoomConnectivity.IsCombat(roomType))
        {
            Transform centerTriggerTrans = transform.Find("CombatCenterTrigger");
            GameObject centerTriggerObj = null;

            if (centerTriggerTrans != null)
            {
                centerTriggerObj = centerTriggerTrans.gameObject;
            }
            else
            {
                // Fallback: 프리팹 누락 시 씬 붕괴 방지를 위해 코드로 동적 백업 생성
                centerTriggerObj = new GameObject("CombatCenterTrigger");
                centerTriggerObj.transform.SetParent(this.transform, false);
                centerTriggerObj.transform.localPosition = (Vector3)centerOffset;

                var circleCol = centerTriggerObj.AddComponent<CircleCollider2D>();
                circleCol.isTrigger = true;
                circleCol.radius = 3.5f;
                Debug.Log($"<color=yellow>[RoomInstance]</color> Built fallback center trigger for {gameObject.name}");
            }

            if (centerTriggerObj != null)
            {
                if (!centerTriggerObj.TryGetComponent(out RoomCombatTrigger triggerComp)) triggerComp = centerTriggerObj.AddComponent<RoomCombatTrigger>();
                triggerComp.Init(this);
            }
        }
    }

    /// <summary>방 종류에 맞는 MiniMapIcons 자식 하나만 켠다. 일반 방은 아이콘을 켜지 않는다.</summary>
    private void SyncMinimapIcon()
    {
        MinimapIcon = null;
        // 인스펙터에 직접 연결된 부모 트랜스폼을 우선 사용하고, 없을 때만 동적 탐색(Find)으로 보완
        Transform iconsParent = miniMapIconsParent != null ? miniMapIconsParent : transform.Find("MiniMapIcons");
        if (iconsParent != null)
        {
            // 모든 자식 아이콘 오브젝트 비활성화
            for (int i = 0; i < iconsParent.childCount; i++)
            {
                iconsParent.GetChild(i).gameObject.SetActive(false);
            }

            Transform targetIcon = null;

            if (roomType == RoomType.Boss)
            {
                targetIcon = iconsParent.Find("boss") ?? iconsParent.Find("BossMinimapIcon");
            }
            else if (roomType == RoomType.Shop)
            {
                targetIcon = iconsParent.Find("ShopMiniMapIcon") ?? iconsParent.Find("shop") ?? iconsParent.Find("ShopMinimapIcon");
            }
            else if (roomType == RoomType.EnhanceShop)
            {
                // 전용 아트가 생기기 전까지는 유니티 기본 스프라이트를 주황색으로 물들인 네모다.
                // (일반 상점의 노랑과 안 겹치면서 보스 빨강/엘리트 보라와도 구분되는 색.)
                // 진짜 아이콘이 생기면 MiniMapIcons 프리팹의 이 오브젝트 스프라이트만 갈아 끼우면 된다.
                targetIcon = iconsParent.Find("EnhanceShopMiniMapIcon") ?? iconsParent.Find("enhanceshop");
            }
            else if (roomType == RoomType.Spawn)
            {
                targetIcon = iconsParent.Find("spawn") ?? iconsParent.Find("SpawnMinimapIcon");
            }
            else if (roomType == RoomType.Reward)
            {
                targetIcon = iconsParent.Find("RewardMiniMapIcon") ?? iconsParent.Find("reward") ?? iconsParent.Find("RewardMinimapIcon");
            }
            else if (roomType == RoomType.Elite)
            {
                targetIcon = iconsParent.Find("EliteMiniMapIcon") ?? iconsParent.Find("elite");
            }
            else if (roomType == RoomType.Augment)
            {
                // 아직 전용 아트가 없어서 유니티 기본 스프라이트를 빨갛게 물들인 네모다.
                // 진짜 아이콘이 생기면 MiniMapIcons 프리팹의 이 오브젝트 스프라이트만 갈아 끼우면 된다.
                targetIcon = iconsParent.Find("AugmentMiniMapIcon") ?? iconsParent.Find("augment");
            }

            if (targetIcon != null)
            {
                targetIcon.gameObject.SetActive(true);
                MinimapIcon = targetIcon.TryGetComponent(out SpriteRenderer icon) ? icon : null;
            }
        }
    }

    public void ForceEnter()
    {
        hasBeenVisited = true;

        // 강제 진입 시 진입한 방을 촘촘한 미니맵에 실시간으로 그려서 개방
        if (MapGenerator.Instance != null)
        {
            MapGenerator.Instance.DrawRoomOnMinimap(this);
        }

        if (roomBGM != null && SoundManager.Instance != null)
        {
            SoundManager.Instance.ChangeBGM(roomBGM);
        }
        _roomEvent?.OnPlayerEnter(this);
        PlayEntryDialogue();
    }

    private void PlayEntryDialogue()
    {
        GetComponentInChildren<DialogueTrigger>(true)?.Play();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            hasBeenVisited = true;
            
            // 플레이어가 방 진입 시 촘촘한 미니맵에 그려서 실시간으로 미니맵 안개를 걷음
            if (MapGenerator.Instance != null)
            {
                MapGenerator.Instance.DrawRoomOnMinimap(this);
            }

            // 방 입장 전역 이벤트 발생
            OnPlayerEnteredRoom?.Invoke(this);
            PlayEntryDialogue();

            // 전투 없는 엘리트 방도 경계에 들어온 즉시 클리어한다. 중앙 전투 트리거까지 걸어갈 필요가 없다.
            bool skipElite = roomType == RoomType.Elite
                && _roomEvent is EliteRoomEvent eliteEvent
                && eliteEvent.SkipEncounterForCurrentFloor;

            // 전투를 시작하지 않는 방(스폰, 상점, 강화 상점, 보상방)에만 입장 즉시 BGM 및 이벤트 격발
            if (!RoomConnectivity.IsCombat(roomType) || skipElite)
            {
                if (roomBGM != null && SoundManager.Instance != null)
                {
                    SoundManager.Instance.ChangeBGM(roomBGM);
                }
                _roomEvent?.OnPlayerEnter(this);
            }
        }
    }

    /// <summary>
    /// 플레이어가 방 한가운데 CombatCenterTrigger에 도달하는 순간 호출되어 실제 전투를 시작합니다.
    /// </summary>
    public void StartCombatEvent()
    {
        if (isCleared || !RoomConnectivity.IsCombat(roomType)) return;

        // 문 닫음
        SetDoorsOpen(false);

        // BGM 전투 음악 전환
        if (roomBGM != null && SoundManager.Instance != null)
        {
            SoundManager.Instance.ChangeBGM(roomBGM);
        }

        // 룸 이벤트 전투 시퀀스 시작
        _roomEvent?.OnPlayerEnter(this);
        Debug.Log($"<color=yellow>[Room]</color> Player reached center, combat sequence triggered: {gameObject.name}");
    }

    public void SetDoorsOpen(bool open)
    {
        // 1. 방을 가로막는 문 오브젝트 비활성화 (기존 방식 유지)
        foreach (var door in doorObjects)
        {
            if (door != null)
            {
                if(open)
                    door.OpenDoor();
                else
                    door.CloseDoor();
            }
        }

        // 2. 방 앵커에 달린 텔레포트 트리거들을 활성화 (아이작 방식 순간이동 연동)
        foreach (var anchor in anchors)
        {
            if (anchor != null)
            {
                DoorController doorCtrl = anchor.GetComponent<DoorController>();
                if (doorCtrl != null)
                {
                    doorCtrl.SetTriggerEnabled(open); // 열려 있을 때만 순간이동 텔레포트 활성화
                }
            }
        }
    }

    /// <summary>
    /// 방이 클리어될 때마다 발화한다. 서브 소환수 패시브처럼 '방 클리어 시' 발동하는 것들이 구독한다.
    /// IRoomEvent.OnRoomCleared 는 방 타입별 구현이라 방 밖에서는 구독할 수 없어서 별도로 둔다.
    /// </summary>
    public static event System.Action<RoomInstance> OnAnyRoomCleared;

    /// <param name="notify">false = 문만 열고 방 이벤트의 클리어 처리까지 한다. OnAnyRoomCleared(클리어 회복 아이템·클리어 연출)는
    /// 내지 않는다. 상점·보상방·전투 없는 엘리트 방처럼 전투 없이 들어가자마자 여는 방이 쓴다.</param>
    public void MarkCleared(bool notify = true)
    {
        if (isCleared) return;
        isCleared = true;
        SetDoorsOpen(true);
        _roomEvent?.OnRoomCleared(this);

        // 방 클리어 회복은 ItemRoomClearHealEffect 를 가진 아이템을 주머니에 넣고 있을 때만 발동한다 — ItemPouch.HandleRoomCleared 참조.
        if (notify) OnAnyRoomCleared?.Invoke(this);
    }

    public void MergeTilesToGlobal(Tilemap globalGround, Tilemap globalWall, Tilemap globalShadow, Tilemap globalUnsteppable = null)
    {
        var transfer = MergeTilesForFloor(globalGround, globalWall, globalShadow, globalUnsteppable, 0);
        while (transfer.MoveNext()) { }
    }

    internal IEnumerator MergeTilesForFloor(Tilemap globalGround, Tilemap globalWall, Tilemap globalShadow,
        Tilemap globalUnsteppable, double budget)
    {
        _myTiles = new HashSet<Vector2Int>();
        _animCandidates = new List<AnimCell>();
        _animatedCells.Clear();
        _animationsActive = true;

        var transfers = new[] {
            RoomTileTransfer.Stamp(groundTilemap, globalGround, budget, RegisterCells),
            RoomTileTransfer.Stamp(wallTilemap, globalWall, budget, RegisterCells),
            RoomTileTransfer.Stamp(shadowTilemap, globalShadow, budget, RegisterCells),
            RoomTileTransfer.Stamp(unsteppableTilemap, globalUnsteppable, budget, RegisterCells)
        };
        foreach (var transfer in transfers)
        {
            while (transfer.MoveNext()) yield return transfer.Current;
            if (budget > 0) yield return null;
        }
        if (groundTilemap != null) groundTilemap.gameObject.SetActive(false);
        if (wallTilemap != null) wallTilemap.gameObject.SetActive(false);
        if (shadowTilemap != null) shadowTilemap.gameObject.SetActive(false);
        if (unsteppableTilemap != null) unsteppableTilemap.gameObject.SetActive(false);
    }

    
    // ─────────────────────────────────────────────────────────────
    // 타일 애니메이션 스코프 제어
    // 방 타일은 MergeTilesToGlobal 로 글로벌 타일맵에 스탬프된 뒤 원본 타일맵이 꺼지므로,
    // 방이 자기 애니메이션 셀을 되찾으려면 스탬프 시점의 (글로벌 타일맵, 셀) 쌍을 들고 있어야 한다.
    // 정지는 TileAnimationFlags.PauseAnimation 으로만 한다 — SetTile 로 정적/애니메이션 타일을
    // 스왑하면 방을 옮길 때마다 청크 메시와 컴포짓 콜라이더를 다시 굽기 때문에 오히려 더 비싸다.
    private struct AnimCell
    {
        public Tilemap map;
        public Vector3Int cell;
        public AnimCell(Tilemap map, Vector3Int cell) { this.map = map; this.cell = cell; }
    }

    private List<AnimCell> _animCandidates = null;
    private readonly List<AnimCell> _animatedCells = new List<AnimCell>();
    private bool _animationsActive = true;

    public int AnimatedCellCount => _animatedCells.Count;

    /// <summary>
    /// 맵 생성 완료 후 1회 호출. 스탬프된 셀 중 실제 애니메이션 프레임을 가진 것만 추려낸다.
    /// GetAnimationFrameCount 로 판별하므로 AnimatedTile / RuleTile / 커스텀 TileBase 를 가리지 않는다.
    /// 추려낸 뒤 기본값은 '정지' — MapGenerator 가 현재 방 + 인접 방만 다시 켜준다.
    /// </summary>
    internal IEnumerator FinalizeAnimatedCells(bool staged)
    {
        _animatedCells.Clear();
        if (_animCandidates != null)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + .002;
            int scanned = 0;
            foreach (var c in _animCandidates)
            {
                if (staged && (++scanned & 127) == 0 && Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    yield return null;
                    deadline = Time.realtimeSinceStartupAsDouble + .002;
                }
                if (c.map == null) continue;
                if (c.map.GetAnimationFrameCount(c.cell) > 1)
                    _animatedCells.Add(c);
            }
            _animCandidates = null; // 후보 목록은 여기서 버린다 (생성 중에만 필요)
        }

        _animationsActive = true;
        SetTileAnimationsActive(false);
    }

    /// <summary>
    /// 이 방이 스탬프한 애니메이션 타일을 일괄 재생/정지한다.
    /// ⚠️ 해당 셀에 나중에 SetTile 을 하면 이 플래그가 날아간다 — 그런 경우 다시 걸어줘야 한다.
    /// </summary>
    public void SetTileAnimationsActive(bool active)
    {
        if (_animationsActive == active) return;
        _animationsActive = active;

        for (int i = 0; i < _animatedCells.Count; i++)
        {
            var c = _animatedCells[i];
            if (c.map == null) continue;

            if (active) c.map.RemoveTileAnimationFlags(c.cell, TileAnimationFlags.PauseAnimation);
            else        c.map.AddTileAnimationFlags(c.cell, TileAnimationFlags.PauseAnimation);
        }
    }
private HashSet<Vector2Int> _myTiles = null;

    public bool ContainsCell(Vector2Int cellPos)
    {
        if (_myTiles == null)
        {
            _myTiles = new HashSet<Vector2Int>();
            if (groundTilemap != null && MapGenerator.Instance != null && MapGenerator.Instance.GlobalMiniMapTilemap != null)
            {
                groundTilemap.CompressBounds();
                foreach (var pos in groundTilemap.cellBounds.allPositionsWithin)
                {
                    if (groundTilemap.HasTile(pos))
                    {
                        Vector3 worldPos = groundTilemap.CellToWorld(pos);
                        Vector3Int globalCellPos = MapGenerator.Instance.GlobalMiniMapTilemap.WorldToCell(worldPos);
                        _myTiles.Add(new Vector2Int(globalCellPos.x, globalCellPos.y));
                    }
                }
            }
            if (wallTilemap != null && MapGenerator.Instance != null && MapGenerator.Instance.GlobalMiniMapTilemap != null)
            {
                wallTilemap.CompressBounds();
                foreach (var pos in wallTilemap.cellBounds.allPositionsWithin)
                {
                    if (wallTilemap.HasTile(pos))
                    {
                        Vector3 worldPos = wallTilemap.CellToWorld(pos);
                        Vector3Int globalCellPos = MapGenerator.Instance.GlobalMiniMapTilemap.WorldToCell(worldPos);
                        _myTiles.Add(new Vector2Int(globalCellPos.x, globalCellPos.y));
                    }
                }
            }
            if (unsteppableTilemap != null && MapGenerator.Instance != null && MapGenerator.Instance.GlobalMiniMapTilemap != null)
            {
                unsteppableTilemap.CompressBounds();
                foreach (var pos in unsteppableTilemap.cellBounds.allPositionsWithin)
                {
                    if (unsteppableTilemap.HasTile(pos))
                    {
                        Vector3 worldPos = unsteppableTilemap.CellToWorld(pos);
                        Vector3Int globalCellPos = MapGenerator.Instance.GlobalMiniMapTilemap.WorldToCell(worldPos);
                        _myTiles.Add(new Vector2Int(globalCellPos.x, globalCellPos.y));
                    }
                }
            }
        }
        return _myTiles.Contains(cellPos);
    }

    private void RegisterCells(Tilemap target, Vector3Int[] cells)
    {
        foreach (var cell in cells)
        {
            _myTiles.Add(new Vector2Int(cell.x, cell.y));
            _animCandidates.Add(new AnimCell(target, cell));
        }
    }

    public void EraseTilesFromGlobal(Tilemap globalGround, Tilemap globalWall, Tilemap globalShadow, Tilemap globalUnsteppable = null)
    {
        RoomTileTransfer.Erase(groundTilemap, globalGround);
        RoomTileTransfer.Erase(wallTilemap, globalWall);
        RoomTileTransfer.Erase(shadowTilemap, globalShadow);
        if (unsteppableTilemap != null && globalUnsteppable != null)
        {
            RoomTileTransfer.Erase(unsteppableTilemap, globalUnsteppable);
        }
    }

    public void SnapToGrid(float unit)
    {
        Vector3 pos = transform.position;
        Tilemap mainTM = wallTilemap != null ? wallTilemap : groundTilemap;
        if (mainTM == null)
        {
            pos.x = Mathf.Round(pos.x / unit) * unit;
            pos.y = Mathf.Round(pos.y / unit) * unit;
            transform.position = pos;
            return;
        }

        Vector3 cellWorldPos = mainTM.CellToWorld(Vector3Int.zero);
        Vector3 targetWorldPos;
        if (MapGenerator.Instance != null && MapGenerator.Instance.GlobalMiniMapTilemap != null)
        {
            Tilemap globalTM = MapGenerator.Instance.GlobalMiniMapTilemap;
            Vector3Int globalCellPos = globalTM.WorldToCell(cellWorldPos);
            targetWorldPos = globalTM.CellToWorld(globalCellPos);
        }
        else
        {
            float targetX = Mathf.Round(cellWorldPos.x / unit) * unit;
            float targetY = Mathf.Round(cellWorldPos.y / unit) * unit;
            targetWorldPos = new Vector3(targetX, targetY, cellWorldPos.z);
        }

        Vector3 offset = targetWorldPos - cellWorldPos;
        pos.x += offset.x;
        pos.y += offset.y;
        transform.position = pos;
    }

    private Transform FindTransformRecursive(Transform current, string targetName)
    {
        foreach (Transform child in current)
        {
            if (child.name == targetName)
                return child;

            if (child.name.StartsWith("Decorate") ||
                child.name.StartsWith("Light") ||
                child.name.StartsWith("Global") ||
                child.name.StartsWith("DoorAnchor"))
            {
                continue;
            }

            Transform found = FindTransformRecursive(child, targetName);
            if (found != null)
                return found;
        }
        return null;
    }
}
