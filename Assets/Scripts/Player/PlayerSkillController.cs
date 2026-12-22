using UnityEngine;
using System.Collections.Generic;

public class PlayerSkillController : MonoBehaviour
{
    /// <summary>현재 스킬은 취소하지 않고 활성 슬롯의 남은 재사용 대기시간만 없앤다.</summary>
    public void ResetMainSummonCooldown() => _summonCooldownEnd[ActiveSlot] = 0f;

    // 스왑 쿨타임은 이 필드 하나가 기준이다. 기본값은 Player Melee 프리팹이고 제작실 > 게임 콘텐츠 > 플레이어가 DATA(summons.json)로 덮어쓴다(UI·테스트도 SwapCooldownDuration 으로 읽는다).
    [Header("소환수 스왑")]
    [SerializeField, Min(0f), Tooltip("Space 스왑의 재사용 대기시간(초). 기본값은 Player Melee 프리팹이고, 제작실 > 게임 콘텐츠 > 플레이어가 DATA로 덮어쓴다.")]
    private float swapCooldown = 15f;
    [SerializeField, Tooltip("스왑할 때 스왑 전 소환수의 대쉬 공격을 발동한다. 대쉬 공격이 없는 소환수는 스킬로 대체하며, 스킬 쿨타임을 확인하지도 돌리지도 않는다.")]
    private bool swapTriggersSkill = true;
    [SerializeField, Min(0f), Tooltip("스왑 공격을 낼지 정하는 적 탐지 범위(플레이어 기준, 유닛). 이 안에 적이 없으면 공격 없이, 스왑 전 소환수가 있던 자리에서 새 소환수가 나타난다.")]
    private float swapAttackRange = 6f;
    public float SwapAttackRange => swapAttackRange;
    [SerializeField, Min(0f), Tooltip("스왑 재사용 대기의 하한(초). 어떤 효과로도 이보다 짧아지지 않는다(26/12/04 회의: 5초).")]
    private float swapCooldownMin = 5f;
    [SerializeField, Tooltip("아이템 능력치 '교대 가속'을 교대 대기에 적용하는 방식(26/12/09 임시 공식, 제작실 > 플레이어 > 소환수 규칙).\n" +
             "감쇠: 대기 x (1 + 늘리는 합) / (1 + 줄이는 합). 단순 합: 대기 x (1 - 합). 끄기: 교대 가속을 무시한다. 셋 다 하한을 지킨다.")]
    private SwapHasteMode swapHasteMode = SwapHasteMode.Diminishing;

    /// <summary>교대 가속 적용 방식(26/12/09 임시). 다른 팀원이 검증하기 전의 공식이라 바꾸거나 뺄 수 있게 한 곳(SwapCooldownWith)에만 둔다.</summary>
    public enum SwapHasteMode
    {
        [InspectorName("감쇠")] Diminishing = 0,
        [InspectorName("단순 합")] Linear = 1,
        [InspectorName("끄기")] Off = 2,
    }
    [SerializeField, Min(0f), Tooltip("스왑 때 들어오는 소환수의 진입 일격이 나가기까지의 지연(초). 나가는 소환수의 대쉬 공격(마지막 장전)이 먼저 맞도록 둔다.\n" +
             "실제 지연은 이 값과 (연계 이동 시간 + 0.05초) 중 큰 쪽이다: 들어오는 소환수가 자리에 도착하기 전에는 치지 않는다.")]
    private float entryStrikeDelay = 0.25f;

    [Header("필드 소환수 AI (임시값)")]
    [SerializeField, Min(0.05f), Tooltip("소환수 기본 공격 주기(초). 필드에는 활성(장착) 소환수만 나와 공격하고, 비활성 소환수는 숨어 있는다.")]
    private float autoAttackInterval = 2f;
    [SerializeField, Min(0f), Tooltip("소환수 위치 기준 적 발견 범위(유닛). 이 안의 적에게 다가가 공격한다.")]
    private float autoAttackRange = 6f;
    [SerializeField, Min(0f), Tooltip("소환수 기본 공격 피해 = 플레이어 공격력 × 소환수 고유 배율 × 강화 × 이 값.")]
    private float autoAttackDamageMultiplier = 1f;
    [SerializeField, Min(0f), Tooltip("적과 겹치지 않게 유지하는 최소 거리(유닛). 적 콜라이더 크기만큼 더 띄우며, 이보다 붙으면 물러난 뒤 공격한다.")]
    private float minEnemyGap = 1.2f;
    [SerializeField, Min(0.01f), Tooltip("적에게 다가가거나 플레이어를 쫓아갈 때의 이동 속도(유닛/초).")]
    private float chaseSpeed = 7f;
    [SerializeField, Range(0.1f, 1.5f), Tooltip("플레이어를 따라갈 때의 이동 속도 = 플레이어 현재 이동속도 × 이 값. 1 보다 작으면 플레이어보다 약간 느리게 따라붙는다.")]
    private float followSpeedRatio = 0.9f;
    [SerializeField, Min(0.1f), Tooltip("전투가 아닐 때 플레이어와 이 거리보다 멀어지면 쫓아가기 시작한다(유닛). 그 안에서는 멈춰 있는다.")]
    private float followDistance = 2f;
    [SerializeField, Min(1)] private float catchUpDistance = 4.5f;
    [SerializeField, Range(1.1f,4)] private float catchUpMultiplier = 2.15f;
    public float CatchUpDistance => Mathf.Max(followDistance + .5f, catchUpDistance);
    public float CatchUpSpeed => FollowSpeed * catchUpMultiplier;
    [SerializeField, Min(0f), Tooltip("쫓아가다 플레이어와 이 거리까지 가까워지면 멈춘다(유닛). 동행 거리보다 작아야 한다.")]
    private float followStopDistance = 1.4f;
    [SerializeField, Min(0.1f), Tooltip("이동 가속도(유닛/초²). 클수록 출발·정지·방향 전환이 빠르다.")]
    private float moveAcceleration = 60f;
    [SerializeField, Min(0f), Tooltip("소환수 두 마리가 서로 벌리는 거리(유닛). 0 이면 끈다.")]
    private float separationDistance = 1f;
    [SerializeField, Min(0f), Tooltip("타겟이 플레이어에게서 이 거리보다 멀어지면 전투를 풀고 플레이어에게 돌아온다(유닛).")]
    private float combatLeashDistance = 12f;
    [SerializeField, Min(0f), Tooltip("플레이어와 이 거리보다 멀어지면 곁으로 순간이동한다(문 이동 등).")]
    private float followTeleportDistance = 14f;

    [Header("플레이어 행동 연계 (임시값)")]
    [SerializeField, Min(0f), Tooltip("우클릭 스킬/스왑 대쉬 공격 때 소환수 소환수가 플레이어 위치로 이동하는 시간(초). 행동은 도착 후 나간다.")]
    private float linkMoveDuration = 0.08f;
    [SerializeField, Min(0f), Tooltip("행동이 끝난 뒤 일반 AI 로 돌아가기까지의 지연(초).")]
    private float linkReturnDelay = 0.3f;

    public float AutoAttackInterval => autoAttackInterval;
    public float AutoAttackRange => autoAttackRange;
    public float AutoAttackDamageMultiplier => autoAttackDamageMultiplier;
    public float ChaseSpeed => chaseSpeed;
    /// <summary>플레이어 동행 이동 속도. 플레이어 현재 이동속도(버프·슬로우 반영) × followSpeedRatio.</summary>
    public float FollowSpeed
    {
        get
        {
            var player = Player;
            var stat = player != null ? player.Stat : null;
            if (stat == null) return chaseSpeed * followSpeedRatio;
            // 플레이어가 CC 로 멈춰도 소환수가 굳지 않게 최소 속도를 둔다.
            return Mathf.Max(1f, stat.MOVESPEED * player.SpeedMultiplier * followSpeedRatio);
        }
    }
    private PlayerController _playerController;
    // 같은 오브젝트의 PlayerController. 처음 쓸 때 찾아 둔다.
    private PlayerController Player
    {
        get
        {
            if (_playerController == null) _playerController = GetComponent<PlayerController>();
            return _playerController;
        }
    }
    public float MinEnemyGap => minEnemyGap;
    public float FollowStopDistance => Mathf.Min(followStopDistance, followDistance);
    public float FollowDistance => followDistance;
    public float MoveAcceleration => moveAcceleration;
    public float SeparationDistance => separationDistance;
    public float CombatLeashDistance => combatLeashDistance;
    public float FollowTeleportDistance => followTeleportDistance;
    public float LinkMoveDuration => linkMoveDuration;
    public float LinkReturnDelay => linkReturnDelay;

    [Header("Equipped Summon (Auto-Synced) — 활성 소환수")]
    [SerializeField] private MainMinionDataSO mainSummon;

    // 슬롯별 쿨타임. 종료 시각으로 들고 있으므로 비활성 상태에서도 그대로 줄어든다.
    private readonly float[] _summonCooldownEnd = new float[InventoryManager.SLOT_COUNT];
    private readonly float[] _summonCooldownDuration = new float[InventoryManager.SLOT_COUNT];
    private readonly MainMinionDataSO[] _slotData = new MainMinionDataSO[InventoryManager.SLOT_COUNT];
    private readonly SummonFieldAgent[] _fieldAgents = new SummonFieldAgent[InventoryManager.SLOT_COUNT];
    private float _swapReadyTime;
    // 검사가 교대 쿨타임을 읽고(되돌리기 단언) 0으로 비운다. 런타임은 TrySwapSummon만 쓴다.
    internal float SwapReadyTime { get => _swapReadyTime; set => _swapReadyTime = value; }

    private static int InventoryActiveSlot => InventoryManager.Instance != null ? InventoryManager.Instance.ActiveSummonSlot : 0;
    public int ActiveSlot => InventoryActiveSlot;

    /// <summary>활성 소환수가 행동 중인가. DPS 미터 표시용.</summary>
    public bool IsMainSummonBusy => GetFieldAgent(ActiveSlot) != null && GetFieldAgent(ActiveSlot).IsLinking;

    /// <summary>우클릭 액티브를 담당하는 활성 소환수. 없으면 null.</summary>
    public MainMinionDataSO MainSummon => mainSummon;

    /// <summary>필드에 없는 대기 소환수. 소환수 2마리를 장착했을 때만 있고, 아니면 null.</summary>
    public MainMinionDataSO StandbySummon
    {
        get
        {
            var inv = InventoryManager.Instance;
            if (inv == null || inv.EquippedSummonCount < InventoryManager.SLOT_COUNT) return null;
            var standby = inv.GetSummonAt(1 - inv.ActiveSummonSlot) as MainMinionDataSO;
            return standby != null && standby != inv.MainSummon ? standby : null;
        }
    }

    /// <summary>실제 스왑 재사용 대기 = 기본값(swapCooldown)에 아이템 '교대 가속'을 방식(swapHasteMode)대로 먹이고 하한(swapCooldownMin)으로 막은 값.
    /// 교대할 때 한 번 읽어 다음 교대 시각을 정한다(대기 중에 교대 가속이 바뀌어도 이번 대기는 그대로다).</summary>
    public float SwapCooldownDuration
    {
        get
        {
            var stat = Player != null ? Player.Stat : null;
            return SwapCooldownWith(swapCooldown, swapCooldownMin, swapHasteMode, stat != null ? stat.SWAP_HASTE_UP : 0f, stat != null ? stat.SWAP_HASTE_DOWN : 0f);
        }
    }
    public SwapHasteMode HasteMode => swapHasteMode;

    /// <summary>아이템 '계기: 교대 대기 줄이기'(26/12/09). 남은 대기를 % 또는 초만큼 줄이거나 바로 끝낸다. 대기가 없으면 아무 일도 없다.</summary>
    public void CutSwapCooldown(ItemSwapCutMode mode, float amount)
    {
        float remaining = SwapCooldownRemaining;
        if (remaining <= 0f) return;
        float left = mode switch
        {
            ItemSwapCutMode.Seconds => remaining - Mathf.Max(0f, amount),
            ItemSwapCutMode.Reset => 0f,
            _ => remaining * (1f - Mathf.Clamp01(amount)),
        };
        _swapReadyTime = Time.time + Mathf.Max(0f, left);
    }

    /// <summary>교대 가속 공식(26/12/09 임시). up = 줄이는 쪽 합(+0.5 = 50%), down = 늘리는 쪽 합의 크기. 결과는 하한 floor 밑으로 내려가지 않는다.</summary>
    public static float SwapCooldownWith(float baseCooldown, float floor, SwapHasteMode mode, float up, float down)
    {
        up = Mathf.Max(0f, up); down = Mathf.Max(0f, down);
        float value = mode switch
        {
            SwapHasteMode.Linear => baseCooldown * (1f - (up - down)),
            SwapHasteMode.Off => baseCooldown,
            _ => baseCooldown * (1f + down) / (1f + up),
        };
        return Mathf.Max(floor, value);
    }
    public float SwapCooldownFloor => swapCooldownMin;
    public float SwapCooldownRemaining => Mathf.Max(0f, _swapReadyTime - Time.time);
    public SummonFieldAgent GetFieldAgent(int slot) => IsValidSlot(slot) ? _fieldAgents[slot] : null;

    private static bool IsValidSlot(int slot) => slot >= 0 && slot < InventoryManager.SLOT_COUNT;

    /// <summary>슬롯 인덱스로 소환수를 읽는다. UI 가 슬롯을 순회할 때 사용.</summary>
    public MinionDataSO GetEquippedMinion(int slotIndex)
        => InventoryManager.Instance != null ? InventoryManager.Instance.GetSummonAt(slotIndex) : null;

    private void Awake() => SyncWithInventory();
    private void Start()
    {
        if (InventoryManager.Instance != null)
            InventoryManager.Instance.OnMinionUpdated += SyncWithInventory;
        SyncWithInventory();
    }
    private void OnDestroy()
    {
        if (InventoryManager.Instance != null)
            InventoryManager.Instance.OnMinionUpdated -= SyncWithInventory;
        for (int i = 0; i < _fieldAgents.Length; i++)
            if (_fieldAgents[i] != null) Destroy(_fieldAgents[i].gameObject);
    }

    private bool hasBoundInventory;

    public void SyncWithInventory()
    {
        var inventory = InventoryManager.Instance;
        if (inventory == null) return;

        mainSummon = inventory.MainSummon;
        for (int i = 0; i < InventoryManager.SLOT_COUNT; i++)
        {
            var data = inventory.GetSummonAt(i);
            if (data == _slotData[i]) continue;
            // 진화는 같은 소환수라 쿨타임을 이어가고, 다른 소환수로 교체되면 새 칸처럼 시작한다.
            if (!InventoryManager.IsSameFamily(data, _slotData[i]))
            {
                _summonCooldownEnd[i] = 0f;
                _summonCooldownDuration[i] = 0f;
            }
            _slotData[i] = data;
            if (_fieldAgents[i] != null) Destroy(_fieldAgents[i].gameObject);
            _fieldAgents[i] = null;
        }
        if (!Application.isPlaying) return;
        for (int i = 0; i < InventoryManager.SLOT_COUNT; i++)
            if (_slotData[i] != null && _fieldAgents[i] == null)
                _fieldAgents[i] = SummonFieldAgent.Spawn(this, _slotData[i], i, hasBoundInventory && !UnityNote.SceneLoader.IsLoading);
        hasBoundInventory = true;
    }

    /// <summary>Space: 스왑 전 소환수의 대쉬 공격을 발동하고 활성 소환수를 바꾼다. 소환수 2개를 장착했고 스왑 쿨타임이 끝났을 때만 동작한다.</summary>
    public bool TrySwapSummon()
    {
        var inventory = InventoryManager.Instance;
        if (inventory == null || inventory.EquippedSummonCount < InventoryManager.SLOT_COUNT) return false;
        if (Time.time < _swapReadyTime) return false;

        // 플레이어 모션만 끊는다. 이미 나간 소환수 시전자/판정은 건드리지 않는다.
        if (Player != null) Player.InterruptAttack();

        _swapReadyTime = Time.time + SwapCooldownDuration;
        int fromSlot = inventory.ActiveSummonSlot;
        // 활성 소환수를 바꾸기 전에 시전해야 스왑 전 소환수의 공격이 나간다.
        bool attacked = swapTriggersSkill && CastSwapAttack();
        var outgoing = GetFieldAgent(fromSlot);
        var incoming = GetFieldAgent(1 - fromSlot);
        // 들어오는 소환수의 진입 일격(26/12/04): FindEntryStrikeTarget 이 고른 적(HUD 예고와 같은 대상) 옆에 나타나, 나가는 대쉬가 맞은 뒤 친다.
        var incomingData = inventory.GetSummonAt(1 - fromSlot) as MainMinionDataSO;
        var strikeTarget = FindEntryStrikeTarget(incomingData);
        if (strikeTarget != null && incoming != null) incoming.AppearAtOnNextUnbench(EntryStandPoint(strikeTarget.transform.position));
        // 공격이 없으면(범위 안에 적이 없음 등) 스왑 전 소환수가 있던 자리에서 그대로 교대한다.
        else if (!attacked && outgoing != null && incoming != null) incoming.AppearAtOnNextUnbench(outgoing.transform.position);
        inventory.SetActiveSummonSlot(1 - fromSlot);
        if (strikeTarget != null) StartCoroutine(EntryStrikeAfterDelay(Dodge, incomingData, strikeTarget));
        Swapped?.Invoke(this);
        return true;
    }

    /// <summary>Space 교대가 일어났다(장비 '교대 템포' 등이 듣는다).</summary>
    public static event System.Action<PlayerSkillController> Swapped;

    /// <summary>우클릭 소환수 스킬을 눌러 시전이 시작됐다(스왑으로 나가는 스킬은 아니다). 적 패턴의 미니언 스킬 파훼가 듣는다.</summary>
    public static event System.Action<PlayerSkillController> SkillCast;

    /// <summary>교대를 누른 뒤 진입 일격이 나가기까지의 시간(초).</summary>
    public float EntryStrikeWait => Mathf.Max(entryStrikeDelay, linkMoveDuration + 0.05f);

    private System.Collections.IEnumerator EntryStrikeAfterDelay(MeleeDodgeController dodge, MainMinionDataSO data, CharacterStatus target)
    {
        Vector2 fallback = target.transform.position;
        // 들어오는 소환수가 연계 이동(linkMoveDuration)으로 자리에 도착한 뒤에 친다. 지연을 0 으로 내려도 도착 전 같은 프레임에 나가지 않는다.
        // ponytail: 시간 하한으로 순서를 맞춘다. 대쉬 없는 소환수의 스킬 대체처럼 늦게 맞는 경로까지 맞추려면 도착 이벤트로 바꾼다.
        yield return new WaitForSeconds(EntryStrikeWait);
        // 그 사이 대상이 죽거나 사라졌으면 처음 고른 자리를 친다.
        Vector2 at = target != null && target.isActiveAndEnabled ? (Vector2)target.transform.position : fallback;
        if (dodge != null) dodge.CastSummonEntryStrike(data, at);
    }

    /// <summary>
    /// 진입 일격을 맞으면 무엇인가 터지는가: 들어오는 소환수에게 상태이상이 있고, 대상에 그와 다른 반응형 상태이상이 1스택 이상 걸려 있다.
    /// 0스택은 TriggerReaction 이 터뜨리지 않고 지우므로 여기서도 세지 않는다. 진입 일격 대상 고르기(FindEntryStrikeTarget)가 쓴다.
    /// </summary>
    public static bool CanBurst(CharacterStatus target, MainMinionDataSO incoming)
    {
        if (target == null || incoming == null) return false;
        var status = incoming.ReactionStatus;
        if (status == StatusType.None) return false;
        foreach (var type in StatusRules.ReactiveTypes)
            if (type != status && target.GetStacks(type) > 0) return true;
        return false;
    }

    /// <summary>
    /// 지금 교대하면 이 적의 가득 찬(스택 상한) 반응형 상태이상(출혈·취약)을 터뜨리는가.
    /// 진입 일격 대상의 첫 우선순위이고, 스왑 게이지 색·테두리 빛남(PlayerStateUI)은 FindEntryStrikeTarget 이 고른 대상에 이 판정을 건다.
    /// </summary>
    public static bool CanBurstFull(CharacterStatus target, MainMinionDataSO incoming)
    {
        if (target == null || incoming == null) return false;
        var status = incoming.ReactionStatus;
        if (status == StatusType.None) return false;
        foreach (var type in StatusRules.ReactiveTypes)
            if (type != status && target.GetStacks(type) >= StatusRules.REACTIVE_STACK_CAP) return true;
        return false;
    }

    /// <summary>
    /// 교대 진입 일격의 대상. 교대(TrySwapSummon)와 HUD '터뜨리기' 예고(PlayerStateUI)가 이 함수 하나로 같은 적을 본다.
    /// 들어오는 소환수가 진입 일격을 낼 수 없으면 null. 스왑 탐지 범위 안의 살아 있고 무적이 아닌 적 중
    /// 가득 찬 적(CanBurstFull) → 터뜨릴 적(CanBurst) → 가장 가까운 적 순으로 각각 가장 가까운 적. 없으면 null.
    /// </summary>
    public CharacterStatus FindEntryStrikeTarget(MainMinionDataSO incoming)
    {
        if (Dodge == null || !Dodge.CanCastSummonEntryStrike(incoming)) return null;
        Vector2 me = transform.position;
        float sqr = swapAttackRange * swapAttackRange;
        CharacterStatus best = null, bestBurst = null, bestFull = null;
        float bestD = float.MaxValue, bestBurstD = float.MaxValue, bestFullD = float.MaxValue;
        foreach (var enemy in CharacterStatus.ActiveEnemies)
        {
            if (enemy == null) continue;
            var health = enemy.Health;
            // 무적(등장 연출 등)인 적은 일격이 빗나가므로 고르지 않는다.
            if (health != null && (health.IsDead || health.Invincible)) continue;
            float d = ((Vector2)enemy.transform.position - me).sqrMagnitude;
            if (d > sqr) continue;
            if (d < bestD) { bestD = d; best = enemy; }
            if (d < bestBurstD && CanBurst(enemy, incoming)) { bestBurstD = d; bestBurst = enemy; }
            if (d < bestFullD && CanBurstFull(enemy, incoming)) { bestFullD = d; bestFull = enemy; }
        }
        if (bestFull != null) return bestFull;
        return bestBurst != null ? bestBurst : best;
    }

    private MeleeDodgeController _dodge;
    // 같은 오브젝트의 대시 컨트롤러. HUD 가 매 프레임 FindEntryStrikeTarget 을 부르므로 한 번만 찾아 둔다.
    private MeleeDodgeController Dodge
    {
        get
        {
            if (_dodge == null) _dodge = GetComponent<MeleeDodgeController>();
            return _dodge;
        }
    }

    /// <summary>들어오는 소환수가 설 자리: 대상에서 플레이어 쪽으로 1유닛(겹치지 않게).</summary>
    private Vector2 EntryStandPoint(Vector2 target)
    {
        Vector2 toPlayer = (Vector2)transform.position - target;
        return toPlayer.sqrMagnitude > 0.0001f ? target + toPlayer.normalized * Mathf.Min(1f, toPlayer.magnitude) : target;
    }

    /// <summary>
    /// 활성 소환수의 필드 개체를 플레이어 위치로 불러 행동을 수행한다.
    /// 필드 개체가 없으면 이동 없이 바로 수행한다.
    /// </summary>
    public void RunSummonLink(int slot, System.Func<MinionSkillCaster> perform)
    {
        var agent = GetFieldAgent(slot);
        if (agent != null) agent.PlayLink(perform);
        else perform?.Invoke();
    }

    private void CancelForMinionSkill(int slot)
    {
        if (Player != null) Player.InterruptAttack();
        GetFieldAgent(slot)?.CancelBasicAttack();
    }

    /// <summary>
    /// 스왑 전 소환수의 대쉬 공격. 대쉬 공격이 없는 소환수는 우선 스킬로 대체한다. 쿨타임과 무관하다.
    /// 플레이어 기준 swapAttackRange 안에 적이 없으면 아무것도 하지 않는다.
    /// </summary>
    /// <returns>공격(또는 대체 스킬)을 내보냈으면 true.</returns>
    private bool CastSwapAttack()
    {
        int slot = ActiveSlot;
        var data = mainSummon;
        var dodge = GetComponent<MeleeDodgeController>();
        if (data == null || !HasEnemyInSwapRange()) return false;
        if (dodge == null || !dodge.CanCastSummonDashAttack(data))
        {
            if (data.minionSkill == null) return false;
            CastActiveSkill(transform, true);
            return true;
        }
        GetFieldAgent(slot)?.CancelBasicAttack();
        RunSummonLink(slot, () => dodge.CastSummonDashAttack(data));
        return true;
    }

    /// <summary>플레이어 기준 스왑 공격 범위 안에 살아 있는 적이 있는가.</summary>
    public bool HasEnemyInSwapRange()
    {
        Vector2 me = transform.position;
        float sqr = swapAttackRange * swapAttackRange;
        foreach (var t in CollectTargets())
            if (t != null && ((Vector2)t.position - me).sqrMagnitude <= sqr) return true;
        return false;
    }

    private static List<Transform> CollectTargets()
    {
        // 스킬이 조준할 후보. 살아있는 적 전체를 넘기고, 실제 선별은 스킬 쪽에서 한다.
        var targets = new List<Transform>();
        foreach (var enemy in CharacterStatus.ActiveEnemies)
        {
            if (enemy == null) continue;
            var health = enemy.Health;
            if (health != null && health.IsDead) continue;
            targets.Add(enemy.transform);
        }
        return targets;
    }

    /// <summary>
    /// 우클릭: 활성 소환수의 스킬을 조건 없이 발동한다. 쿨타임만 본다.
    /// 시전은 필드 소환수가 플레이어 위치에 도착한 뒤 나가고, 그 사이 스왑해도 이 소환수의 스킬로 끝까지 나간다.
    /// </summary>
    public void ExecuteMinionSkill(Transform playerTransform) => CastActiveSkill(playerTransform, false);

    /// <param name="fromSwap">true 면 스왑 발동. 쿨타임 중이어도 나가고, 슬롯 쿨타임을 바꾸지 않는다.</param>
    private void CastActiveSkill(Transform playerTransform, bool fromSwap)
    {
        int slot = ActiveSlot;
        var minionData = mainSummon;
        if (minionData == null || minionData.minionSkill == null) return;
        if (!fromSwap && Time.time < _summonCooldownEnd[slot]) return;
        // 칠 대상이 없으면 허공에 눌러 쿨타임을 날리지 않는다.
        if (CollectTargets().Count == 0) return;

        if (!fromSwap)
        {
            // 플레이어 스탯은 루트가 아니라 자식(CharacterStatStuff)에 있다 — 루트 GetComponent 는 늘 null 이라 쿨감이 안 먹었다.
            var casterStat = Player != null ? Player.Stat : null;
            float minionCd = casterStat != null
                ? casterStat.ApplySkillCooldown(minionData.minionSkill.cooldownTime)
                : minionData.minionSkill.cooldownTime;
            // [증강 페널티] 일반 SKILL_CDR 적용 후, 소환수 전용 페널티를 추가한다.
            minionCd *= ActiveAugment.MinionCooldownMult;
            _summonCooldownEnd[slot] = Time.time + minionCd;
            _summonCooldownDuration[slot] = minionCd;
        }
        CancelForMinionSkill(slot);
        if (!fromSwap) SkillCast?.Invoke(this);

        RunSummonLink(slot, () =>
        {
            var caster = CastMinionSkill(minionData, playerTransform, CollectTargets());
            if (caster == null && !fromSwap) _summonCooldownEnd[slot] = 0f; // 이동 중 대상이 사라져 시전 실패 → 쿨타임 환불
            return caster;
        });
        Debug.Log($"<color=green>[PSC]</color> Summon Skill Executed: {minionData.minionName} (slot {slot})");
    }

    /// <summary>
    /// 소환수를 시전 시점에만 실체화시켜 스킬을 쓰게 하고 알아서 소멸시킨다.
    /// 실체는 MinionSkillCaster(빈 오브젝트 + 코루틴 러너)이고, 외형은 소환수의 skillAnim.visual 이
    /// 그 자식으로 붙어서 담당한다.
    /// </summary>
    /// <returns>실제로 시전했으면 시전자, 실패하면 null.</returns>
    private MinionSkillCaster CastMinionSkill(MainMinionDataSO minionData, Transform playerTransform, List<Transform> targets)
    {
        if (playerTransform == null) return null;
        var caster = MinionSkillCaster.Spawn(minionData, playerTransform.position);
        bool cast = minionData.minionSkill.Execute(caster.transform, minionData, targets);
        if (!cast) { if (caster != null) Destroy(caster.gameObject); return null; } // 시전 실패 시 빈 시전자를 3초씩 남기지 않는다

        PolishFeedback.Play(FeedbackCue.MinionCommand, playerTransform.position, Vector2.up, PolishFeedback.MinionTier(minionData), caster.FeedbackAnchor!=null?caster.FeedbackAnchor:caster.transform);
        return caster;
    }

    /// <summary>활성 소환수 액티브의 남은 쿨타임.</summary>
    public float GetMainSummonCooldownRemaining() => GetSummonCooldownRemaining(ActiveSlot);

    public float GetSummonCooldownRemaining(int slot)
        => IsValidSlot(slot) ? Mathf.Max(0f, _summonCooldownEnd[slot] - Time.time) : 0f;

    /// <summary>슬롯의 마지막 시전에 적용된 쿨타임 길이(쿨감 반영). UI 비율 계산용.</summary>
    public float GetSummonCooldownDuration(int slot)
        => IsValidSlot(slot) ? _summonCooldownDuration[slot] : 0f;
}
