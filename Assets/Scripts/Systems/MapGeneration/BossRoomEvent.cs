using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// 보스 전투 방의 이벤트를 담당합니다.
/// 방 진입 시 문을 닫고, 설정된 보스를 소환하며 클리어 시 포탈을 엽니다.
/// </summary>
public class BossRoomEvent : MonoBehaviour, IRoomEvent
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0f), Tooltip("방에 들어간 뒤 카메라가 자리 잡도록 기다리는 시간입니다. 0이면 바로 소환 절차를 시작합니다.")]
    private float spawnStartDelay = 0.5f;

    [Header("보스 설정")]
    [Tooltip("이 방에서만 강제로 소환할 보스. 보스 테스트 씬처럼 층수와 무관하게 특정 보스를 " +
             "띄우고 싶을 때만 채운다. 비워두면 층수에 배정된 보스가 나온다 " +
             "(MapGenerationDataSO.floorBosses).")]
    [SerializeField] private EnemyMinionDataSO specificBossData;
    [SerializeField] private GameObject portalObject;

    [Header("보상 상자 설정")]
    [Tooltip("방 클리어 시 생성할 보상 상자 프리팹. 비워두면 상자 없이 보상이 즉시 지급됩니다.")]
    [SerializeField] private GameObject rewardBoxPrefab;
    [Tooltip("상자가 나올 자리. 방 프리팹 안에 빈 오브젝트를 놓고 연결하세요. 비워두면 방 정중앙.")]
    [SerializeField] private Transform rewardSpawnPoint;

    [Header("이벤트 연결")]
    public UnityEvent OnBossCombatStart;
    public UnityEvent OnBossCombatClear;

    private GameObject _activeBoss;
    private List<GameObject> _activeEnemies = new List<GameObject>(); // 분열 등으로 추가된 적(보스 외)
    private bool _isBattleActive = false;
    private bool _isSpawnPending = false; // 2.5초 지연 소환 대기 플래그
    private bool _spawnFailed = false;    // 보스 소환 실패 — 재진입해도 다시 시도하지 않는다
    private RoomInstance _cachedRoom;

    private void Start()
    {
        // 씬에 미리 배치해 둔 포탈 오브젝트가 있다면 시작 시 비활성화
        if (portalObject != null && portalObject.scene.IsValid())
        {
            portalObject.SetActive(false);
        }
    }

    private readonly RoomFinalBlow finalBlow = new();

    private void Update()
    {
        // 지연 스폰 중에는 보스가 소환 안 된 상태이므로 즉시 클리어되는 현상 방지
        if (!_isBattleActive || _isSpawnPending) return;

        finalBlow.Resolve(true);
        _activeEnemies.RemoveAll(e => e == null);
        if (_activeBoss == null && _activeEnemies.Count == 0)
        {
            _isBattleActive = false;
            _cachedRoom?.MarkCleared(); // 전투가 코드로 강제 시작된 경로에선 _cachedRoom 이 비어 있을 수 있다
        }
    }

    // 분열 적 등을 방 클리어 판정에 귀속시킨다. (DualSplitAIPatternSO 에서 호출)
    public void RegisterActiveEnemy(GameObject enemy)
    {
        if (enemy != null && !_activeEnemies.Contains(enemy))
        {
            _activeEnemies.Add(enemy);
            finalBlow.Track(enemy);
        }
    }

    public void OnPlayerEnter(RoomInstance room)
    {
        if (_isBattleActive) return;

        // 스폰이 한 번 실패한 방은 다시 시도하지 않는다. 실패 시 방을 클리어 처리하지 않으므로
        // (보상/포탈이 그냥 나가면 안 되니까) 트리거가 계속 살아 있어, 안 막으면 플레이어가 밟을 때마다
        // "문 닫힘 → 0.5초 → 소환 실패 → 문 열림" 이 반복된다.
        if (_spawnFailed) return;

        _cachedRoom = room;
        _isBattleActive = true;
        _isSpawnPending = true; // 스폰 진행 예정 상태 설정

        room.SetDoorsOpen(false); // 문 폐쇄

        if (MainMinionSelectionUI.Instance != null && MainMinionSelectionUI.Instance.IsOpen) MainMinionSelectionUI.Instance.Hide();
        // 전투 시작 시 들고 있던 투척물을 떨군다.

        // 1초 후 보스가 소환되도록 텀(Term) 연출 구현
        StartCoroutine(DelayedSpawnBoss(room));

        // 플레이어 상태 업데이트 (전투 중)
        if (GameManager.Instance?.PLAYERCONTROLLER != null) GameManager.Instance.PLAYERCONTROLLER.ChangeState(PlayerStates.Battle);

        OnBossCombatStart?.Invoke();
        Debug.Log($"<color=red>[BossRoom]</color> Warning! Boss Encounter in {room.gameObject.name}");
    }

    private IEnumerator DelayedSpawnBoss(RoomInstance room)
    {
        Vector3 entrance = room.transform.position + (Vector3)room.centerOffset;
        if (NavMesh.SamplePosition(entrance, out var entranceHit, 5f, NavMesh.AllAreas)) entrance = entranceHit.position;
        PolishFeedback.Play(FeedbackCue.BossEntrance, entrance);
        yield return new WaitForSeconds(Mathf.Max(0f, spawnStartDelay)); // 카메라 워프가 안착하는 약 0.5초 동안만 대기 후 스폰

        // [버그 수정 — "보스 없는 보스방"이 즉시 클리어되던 문제] 예전엔 _isSpawnPending 을 먼저
        // 풀고 스폰했다. 스폰이 실패하면(층에 배정된 보스가 없음 등) _activeBoss 가 null 인 채로
        // 감지가 열려서, 바로 다음 Update 가 "보스도 잡몹도 없음 = 클리어"로 판정하고 보상 상자와
        // 다음 층 포탈을 그냥 내줬다. 스폰 결과를 확인한 뒤에 감지를 연다.
        try { SpawnBoss(room); }
        catch (System.Exception e) { Debug.LogException(e, this); }

        if (_activeBoss == null)
        {
            Debug.LogError("[BossRoom] 보스 소환에 실패해 전투를 시작하지 않습니다. " +
                           "MapGenerationData 의 Floor Bosses 또는 이 방의 Specific Boss Data 를 확인하세요.");

            // 전투 상태만 되돌리고 MarkCleared() 는 부르지 않는다 — 클리어로 처리하면 보스를 잡지도
            // 않았는데 보상 상자와 다음 층 포탈이 그냥 나간다. 대신 문은 다시 열어서 플레이어가
            // 방에 갇히지 않게 한다(문이 닫힌 채로 두면 나갈 방법이 아예 없어 런이 끝난다).
            _isBattleActive = false;
            _isSpawnPending = false;
            _spawnFailed = true;
            room.SetDoorsOpen(true);
            if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            {
                GameManager.Instance.PLAYERCONTROLLER.ChangeState(PlayerStates.Idle);
            }
            yield break;
        }

        _isSpawnPending = false; // 지연 해제, 이제부터 Update 감지 가능
    }

    public void OnRoomCleared(RoomInstance room)
    {
        // 최종 보스는 런을 끝낸다. 상자·다음 층 포탈 없이 클리어 창 하나만 연다.
        bool finalBoss = IsFinalBoss();
        if (!finalBoss)
        {
            // 인스펙터에 할당된 상자를 rewardSpawnPoint(없으면 방 중앙 아래)에 생성
            SpawnRoomRewardBox(room);

            // 보스 방 클리어 시 포탈 활성화 또는 생성
            if (portalObject != null)
            {
                if (portalObject.scene.IsValid())
                {
                    portalObject.SetActive(true);
                }
                else
                {
                    Vector3 portalPos = room.transform.position + (Vector3)room.centerOffset;
                    Instantiate(portalObject, portalPos, Quaternion.identity);
                }
            }
            else
            {
                Vector3 portalPos = room.transform.position + (Vector3)room.centerOffset;
                GameObject portalObj = new GameObject("FloorProceedPortal");
                portalObj.transform.position = portalPos;
                portalObj.AddComponent<FloorProceedPortal>();
            }
        }

        // 플레이어 상태 업데이트 (대기)
        if (GameManager.Instance?.PLAYERCONTROLLER != null) GameManager.Instance.PLAYERCONTROLLER.ChangeState(PlayerStates.Idle);

        OnBossCombatClear?.Invoke();
        Debug.Log($"<color=red>[BossRoom]</color> Boss Defeated! (final: {finalBoss})");

        if (finalBoss) GameOverManager.Instance?.TriggerGameClear();
    }

    /// <summary>floorBosses에서 보스가 있는 가장 높은 층 이상이면 최종 보스다. 층 정보가 없으면 예전처럼 클리어로 본다.</summary>
    private static bool IsFinalBoss()
    {
        var gm = GameManager.Instance;
        var bosses = gm != null && gm.CurrentStageMapData != null ? gm.CurrentStageMapData.floorBosses : null;
        if (bosses == null) return true;
        int lastBossFloor = 0;
        foreach (var entry in bosses)
            if (entry != null && entry.boss != null) lastBossFloor = Mathf.Max(lastBossFloor, entry.floor);
        return gm.currentFloor >= lastBossFloor;
    }

    /// <summary>
    /// 이 방에 소환할 보스를 결정한다. 우선순위는 방 지정 → 층수 배정 두 단계뿐이고,
    /// 무작위 폴백은 없다 — 몇 층에서 누구를 만나는지는 항상 고정이어야 한다.
    /// (예전엔 보스 레지스트리에서 랜덤으로 뽑았고, 그 풀에 페이즈2 데이터까지 들어 있어서
    ///  4층 보스가 절반의 확률로 페이즈2 개체로 시작하곤 했다.)
    /// </summary>
    public EnemyMinionDataSO PrewarmBossData => ResolveBossData();

    private EnemyMinionDataSO ResolveBossData()
    {
        if (specificBossData != null) return specificBossData;

        var gm = GameManager.Instance;
        if (gm == null || gm.CurrentStageMapData == null) return null;
        return gm.CurrentStageMapData.GetBossForFloor(gm.currentFloor);
    }

    private void SpawnBoss(RoomInstance room)
    {
        var dataToSpawn = ResolveBossData();

        if (dataToSpawn == null)
        {
            int floor = GameManager.Instance != null ? GameManager.Instance.currentFloor : -1;
            Debug.LogError($"[BossRoom] Spawn failed: {floor}층에 배정된 보스가 없습니다. " +
                           "MapGenerationData 의 Floor Bosses 에 이 층을 추가하거나, " +
                           "이 방의 Specific Boss Data 를 채워주세요.");
            return;
        }

        Vector3 spawnPos = room.transform.position + (Vector3)room.centerOffset;

        if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 5.0f, NavMesh.AllAreas))
        {
            _activeBoss = GameManager.Instance.dataManager.CreateUnit(dataToSpawn, hit.position);
        }
        else
        {
            // 네비메쉬 위가 아니더라도 강제 소환 (중앙)
            _activeBoss = GameManager.Instance.dataManager.CreateUnit(dataToSpawn, spawnPos);
        }

        finalBlow.Track(_activeBoss);
        BindBossHPBar(dataToSpawn);   // ← 추가
    }

    private void BindBossHPBar(EnemyMinionDataSO data)
    {
        if (_activeBoss == null || BossHPBarUI.Instance == null) return;

        // WorldHPBar 와 동일한 경로. CharacterHealth 는 자식 CharacterStatStuff 에 붙어 있다.
        var stat = _activeBoss.TryGetComponent(out CharacterStat own) ? own
                : _activeBoss.GetComponentInChildren<CharacterStat>(true);
        if (stat == null) return;

        if (stat.Health == null) stat.Setup();   // 스폰 직후 아직 Init 전일 수 있음
        if (stat.Health == null) return;

        string bossName = (data != null && !string.IsNullOrEmpty(data.minionName))
            ? data.minionName : _activeBoss.name;

        BossHPBarUI.Instance.Show(stat.Health, bossName);
    }

    private void SpawnRoomRewardBox(RoomInstance room)
    {
        if (rewardBoxPrefab == null)
        {
            // 상자가 없으면 예외 복구 조치로 즉시 UI 개방
            if (RewardManager.Instance != null)
                RewardManager.Instance.RequestClearReward(room.roomType);
            return;
        }

        // 자리를 안 잡아뒀으면 방 중앙에서 2 유닛 아래. 다음 층 포탈이 방 중앙에 선다.
        Vector3 spawnPos = rewardSpawnPoint != null
            ? rewardSpawnPoint.position
            : room.transform.position + (Vector3)room.centerOffset + Vector3.down * 2f;
        GameObject boxObj = Instantiate(rewardBoxPrefab, spawnPos, Quaternion.identity);
        boxObj.name = $"RoomRewardBox_{room.roomType}_{room.name}";

        RoomRewardBox rewardBox = boxObj.GetComponent<RoomRewardBox>();
        if (rewardBox != null)
        {
            rewardBox.Initialize(room.roomType);
            Debug.Log($"<color=magenta>[BossRoomEvent]</color> Spawned RoomRewardBox at {spawnPos}");
        }
        else
        {
            Debug.LogWarning("[BossRoomEvent] Spawned object lacks RoomRewardBox script. Triggering reward instantly.");
            if (RewardManager.Instance != null)
                RewardManager.Instance.RequestClearReward(room.roomType);
        }
    }
}
