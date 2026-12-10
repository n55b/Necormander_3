using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어의 아이템 주머니. "주머니에 들어 있으면 곧 장착 상태"다 — 보관칸/착용칸 구분은 없다.
///
/// 장비(EquipmentInventoryManager.EquippedEquipment)와는 완전히 별개다. 서로 참조하지 않는다.
/// InventoryManager 와 같은 GameObject 에 붙여 두고 GameManager 가 Initialize() 를 불러 준다
/// (Awake 에 의존하면 스크립트 실행 순서가 미정이라 다른 매니저가 Instance 를 못 잡는다 —
///  EquipmentInventoryManager 와 같은 이유, 같은 패턴).
///
/// </summary>
public class ItemPouch : MonoBehaviour
{
    public static ItemPouch Instance;


    [Header("디버그 (배포 시 반드시 끈다)")]
    [Tooltip("끄면 기본 지급 아이템만 소지하고 아래 목록을 무시한다. InventoryManager 의 " +
             "useDebugStartingInventory 와 같은 역할.")]
    [SerializeField] private bool useDebugStartingItems = true;

    [Tooltip("게임 시작 시 넣을 아이템. 동일 아이템을 반복 등록하면 최대 중첩까지 지급한다.")]
    [SerializeField] private List<ItemSO> debugStartingItems = new List<ItemSO>();

    // 개별 사본의 저장 순서를 보존하고, UI에서 종류별로 묶는다.
    private readonly List<ItemSO> _slots = new List<ItemSO>();
    // 해석하지 못한 세이브 이름(에셋 이름 변경·누락). 실물은 없지만 다음 저장에 그대로 돌려 써서 원본 키를 잃지 않는다.
    private readonly List<string> _unresolved = new List<string>();
    private int slotCount => _slots.Count;

    private RoomInstance _shieldRoom;
    public int Revision { get; private set; }
    private CharacterStat _boundStat;
    // 계기: 능력치 버프(ItemTriggerBuffEffect): 계기 이벤트 → 정해진 시간 동안 능력치. 규칙은 ItemTriggerBuffs, 버프마다 출처가 달라 Refresh 의 상시 보정과 섞이지 않는다.
    private readonly ItemTriggerBuffs _triggerBuffs = new ItemTriggerBuffs();
    private readonly List<(ItemTriggerBuffEffect effect, int count)> _ownedTriggerBuffs = new List<(ItemTriggerBuffEffect effect, int count)>();
    private MeleeDodgeController _boundDodge;
    // 그 밖의 계기 효과(ItemProcEffect): 계기가 일어나면 바로 끝나는 행동 하나(피격 무효·투사체 등). 능력치 버프도 ItemProcEffect 지만 시간이 있어 위 목록이 따로 맡는다.
    private readonly List<(ItemProcEffect effect, int count)> _ownedProcs = new List<(ItemProcEffect effect, int count)>();
    private bool HasTriggerEffects => _ownedTriggerBuffs.Count > 0 || _ownedProcs.Count > 0;
    // 계기 효과의 시간(재사용 대기·N초마다·막고 나서 다시 채움). 키 = 아이템 인스턴스 + 효과 id(값을 고쳐 효과 객체가 다시 만들어져도 이어진다). 26/12/06
    private readonly ItemTriggerClock _clock = new ItemTriggerClock();
    private readonly Dictionary<ItemProcEffect, string> _keys = new Dictionary<ItemProcEffect, string>();
    private readonly List<(ItemTriggerBuffEffect effect, int count)> _readyBuffs = new List<(ItemTriggerBuffEffect effect, int count)>();
    internal ItemTriggerClock TriggerClock => _clock;   // 자체 검사·디버그용
    // 발동 조건(확률·N번째·연속 조건·택일, 26/12/09). 시간은 위 시계를 같이 쓴다.
    private ItemProcGates _gates;
    internal ItemProcGates Gates => _gates ??= new ItemProcGates(_clock);
    private readonly HashSet<ItemProcEffect> _choiceLosers = new HashSet<ItemProcEffect>();
    private readonly List<(ItemProcEffect effect, string itemKey)> _choiceCandidates = new List<(ItemProcEffect effect, string itemKey)>();
    // 계기: 보호막의 출처(효과마다 하나). 효과가 빠지면 그 보호막을 걷는다.
    private readonly Dictionary<string, object> _shieldSources = new Dictionary<string, object>();
    internal ItemTriggerBuffs TriggerBuffs => _triggerBuffs;   // 자체 검사·디버그용
    // 조건·비례 능력치(26/12/09 묶음 2): 조건(체력·교대 대기·전투)이나 비례(진화 단계·보스 처치·잃은 목숨)가 있는 능력치 효과.
    // 상시 보정(this)과 출처를 나눠 매 프레임 배수를 다시 따지고, 바뀐 때만 걷고 다시 건다.
    private readonly object _dynamicSource = new object();
    private readonly List<(ItemEffect effect, int count)> _dynamicStats = new List<(ItemEffect effect, int count)>();
    private readonly List<float> _dynamicFactors = new List<float>();
    private readonly List<float> _dynamicScratch = new List<float>();
    private PlayerSkillController _boundSkill;
    /// <summary>이번 판에 잃은 목숨 수. 목숨 효과(묶음 5)가 채운다. 그 전에는 0.</summary>
    public int LivesLost { get; internal set; }
    // 성장 목표(26/12/09 묶음 4): 아이템마다 진행도 하나. 아이템을 모두 잃으면 지우고, 새 판(Initialize, 로드 아님)에서 비운다. 저장한다.
    private readonly Dictionary<ItemSO, float> _goalProgress = new Dictionary<ItemSO, float>();
    private readonly List<(ItemSO item, ItemGrowthGoalEffect goal)> _goals = new List<(ItemSO item, ItemGrowthGoalEffect goal)>();
    private Vector2? _lastGoalPosition;
    /// <summary>1칸 = 0.5유닛(방 격자 1칸, 0.5 배율).</summary>
    internal const float GoalTileUnits = 0.5f;
    // 특수 효과(26/12/09 묶음 5): 목숨·죽음 유예·대시 규칙·교대 충전. Refresh 가 모은다(켜진 효과만, 아이템마다 첫 사본에서 개수와 함께).
    private readonly List<(ItemLivesEffect effect, int count)> _lives = new List<(ItemLivesEffect effect, int count)>();
    private readonly List<(ItemReprieveEffect effect, int count)> _reprieves = new List<(ItemReprieveEffect effect, int count)>();
    private readonly List<(ItemDashRuleEffect effect, int count)> _dashRules = new List<(ItemDashRuleEffect effect, int count)>();
    private readonly List<(ItemSwapChargeEffect effect, int count)> _swapCharges = new List<(ItemSwapChargeEffect effect, int count)>();
    private CharacterHealth _boundHealth;
    private float _lifeGraceUntil = -1f;
    private readonly object _reprieveSource = new object();
    private bool _reprieveActive, _reprieveFailed;
    private float _reprieveEnds, _reprieveDrain;
    private RoomInstance _reprieveRoom;
    private bool _reprieveUsedOutsideRoom;
    private float? _swapReadySince;

    // 초기화 순서와 무관하게 UI가 Revision 변경 때만 목록을 다시 그린다.

    public int SlotCount => slotCount;

    // ── 초기화 ────────────────────────────────────────────────────────
    /// <summary>GameManager 의 초기화 시퀀스에서 직접 호출된다.</summary>
    public void Initialize(bool isLoadedGame)
        => Initialize(isLoadedGame, CurrentRegistry());

    internal void Initialize(bool isLoadedGame, GrowthRegistrySO registry)
    {
        Instance = this;

        // 세이브에서 이어 하는 경우엔 LoadFromData 가 채우므로 디버그 아이템을 넣지 않는다.
        if (useDebugStartingItems && !isLoadedGame)
        {
            foreach (var so in debugStartingItems)
                if (so != null && !TryAdd(so))
                    Debug.LogWarning($"<color=orange>[ItemPouch]</color> 디버그 아이템 '{so.DisplayName}' — 최대 중첩에 도달했다.");
        }

        if (!isLoadedGame) { _goalProgress.Clear(); LivesLost = 0; EnsureStartingItem(registry); }
        Refresh();
    }

    private static GrowthRegistrySO CurrentRegistry()
        => GameManager.Instance != null && GameManager.Instance.dataManager != null
            ? GameManager.Instance.dataManager.GET_GROWTH_REGISTRY() : null;

    private void EnsureStartingItem(GrowthRegistrySO registry)
    {
        var item = registry != null ? registry.startingItem : null;
        if (item != null && !Contains(item)) TryAdd(item);
    }

    private void OnEnable()
    {
        RoomInstance.OnAnyRoomCleared += HandleRoomCleared;
        RoomInstance.OnPlayerEnteredRoom += HandleRoomEntered;
        DamageEventBus.OnEvasionOccurred += OnEvasion;
        DamageEventBus.OnDamageReceived += OnHurt;
        DamageEventBus.OnAttackHitResolved += OnHitResolved;
        DamageEventBus.OnEntityDied += OnEnemyDied;
        PlayerSkillController.Swapped += OnSwapped;
        DamageEventBus.OnDamageDealt += OnDealtForGoals;
        ItemGrowthGoalEffect.ProgressOf = e => Instance != null ? Instance.GoalProgress(e) : null;
        ItemLivesEffect.RemainingLives = () => Instance != null && Instance._lives.Count > 0 ? Instance.RemainingLives : (int?)null;
        Refresh();
    }

    private void OnDisable()
    {
        RoomInstance.OnAnyRoomCleared -= HandleRoomCleared;
        RoomInstance.OnPlayerEnteredRoom -= HandleRoomEntered;
        DamageEventBus.OnEvasionOccurred -= OnEvasion;
        DamageEventBus.OnDamageReceived -= OnHurt;
        DamageEventBus.OnAttackHitResolved -= OnHitResolved;
        DamageEventBus.OnEntityDied -= OnEnemyDied;
        PlayerSkillController.Swapped -= OnSwapped;
        DamageEventBus.OnDamageDealt -= OnDealtForGoals;
        UnbindPlayer();
    }

    // 씬 전환으로 파괴된 주머니를 정적 참조가 붙잡지 않게 한다(가짜 null 비교 회피).
    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void Update()
    {
        if (_boundStat != PlayerStat()) Refresh();
        if (_dynamicStats.Count > 0 && _boundStat != null) RefreshDynamicStats(false, true);
        TrackGoalMovement();
        TickReprieve();
        TrackSwapReady();
        SyncLivesHealth();
        if (_triggerBuffs.Active.Count > 0) _triggerBuffs.Tick(Time.deltaTime, RemoveTriggerBuff);
        _clock.Tick(Time.deltaTime);   // 게임 시간: 일시정지(timeScale 0) 중 멈추고, 방 이동 중에도 흐른다
        if (HasTriggerEffects && _boundStat != null) TickTimed(Time.deltaTime);
    }

    private void UnbindPlayer()
    {
        _triggerBuffs.Clear(RemoveTriggerBuff);   // _boundStat 을 비우기 전에 걷는다
        if (_boundDodge != null) { _boundDodge.DashInterval = null; _boundDodge.DashWithoutInvulnerability = false; }
        BindDodge(null);
        if (_boundStat != null)
        {
            _boundStat.Mods.RemoveSource(this);
            _boundStat.Mods.RemoveSource(_dynamicSource);
            _boundStat.Status?.SetShield(this, 0f);
            foreach (var source in _shieldSources.Values) _boundStat.Status?.SetShield(source, 0f);
        }
        BindHealth(null);
        _shieldRoom = null;
        _dynamicFactors.Clear();
        _boundSkill = null;
        _boundStat = null;
    }

    // ── 조건부 능력치 ─────────────────────────────────────────────────
    private void CollectTriggerBuffs()
    {
        _ownedTriggerBuffs.Clear();
        _ownedProcs.Clear();
        _keys.Clear();
        var seen = new HashSet<ItemSO>();
        foreach (var so in _slots)
            if (so != null && so.effects != null && seen.Add(so))
                foreach (var e in so.effects)
                {
                    if (!IsActive(so, e)) continue;   // 성장 목표를 아직 못 채운 효과(26/12/09)
                    if (e is ItemProcEffect any) _keys[any] = so.GetInstanceID() + "/" + any.id;
                    if (e is ItemTriggerBuffEffect buff) _ownedTriggerBuffs.Add((buff, CountOf(so)));
                    else if (e is ItemProcEffect proc) _ownedProcs.Add((proc, CountOf(so)));
                }
        _clock.Retain(_keys.Values);
        Gates.Retain(_keys.Values);
        foreach (var key in new List<string>(_shieldSources.Keys))
            if (!_keys.ContainsValue(key)) { _boundStat?.Status?.SetShield(_shieldSources[key], 0f); _shieldSources.Remove(key); }
    }

    private object SourceFor(ItemProcEffect effect)
    {
        string key = Key(effect);
        if (!_shieldSources.TryGetValue(key, out var source)) _shieldSources[key] = source = new object();
        return source;
    }

    private string Key(ItemProcEffect effect) => effect != null && _keys.TryGetValue(effect, out var key) ? key : effect?.id ?? "";

    private void ApplyTriggerBuff(ItemTriggerBuffs.Buff buff)
    {
        if (_boundStat == null) return;
        _boundStat.Mods.RemoveSource(buff);
        buff.effect.Apply(_boundStat, buff, buff.count);
    }

    private void RemoveTriggerBuff(ItemTriggerBuffs.Buff buff) => _boundStat?.Mods.RemoveSource(buff);

    /// <summary>계기 하나를 알린다. 자체 검사도 이것으로 계기를 흉내 낸다.</summary>
    internal void FireTriggerBuffs(ItemBuffTrigger trigger)
    {
        if (_boundStat == null) return;
        if (trigger == ItemBuffTrigger.Periodic) return;   // N초마다는 TickTimed 가 효과마다 따로 센다
        PickChoices(trigger);
        if (_ownedTriggerBuffs.Count > 0)
        {
            // 재사용 대기 중인 버프는 빼고 넘긴다(계기가 맞는 것만 대기를 건다)
            _readyBuffs.Clear();
            foreach (var (buff, count) in _ownedTriggerBuffs)
                if (buff != null && buff.trigger == trigger && count > 0 && !_choiceLosers.Contains(buff) && Gates.Pass(buff, Key(buff), count, true)) _readyBuffs.Add((buff, buff.ActionCount(count)));
            if (_readyBuffs.Count > 0) _triggerBuffs.Fire(trigger, _readyBuffs, ApplyTriggerBuff);
        }
        if (_ownedProcs.Count > 0) RunProcs(trigger);
    }

    // N초마다(재사용 대기 칸이 간격)와 피격 무효의 '막고 나서 N초 뒤 다시 채움'. 게임 시간으로 센다. 26/12/06
    private void TickTimed(float delta)
    {
        foreach (var (buff, count) in _ownedTriggerBuffs)
            if (buff != null && buff.trigger == ItemBuffTrigger.Periodic && count > 0 && _clock.Due(Key(buff), buff.cooldown) && Gates.Pass(buff, Key(buff), count, false))
            {
                _readyBuffs.Clear();
                _readyBuffs.Add((buff, buff.ActionCount(count)));
                _triggerBuffs.Fire(ItemBuffTrigger.Periodic, _readyBuffs, ApplyTriggerBuff);
            }
        ItemProcContext? context = null;
        foreach (var (effect, count) in _ownedProcs)
        {
            if (effect == null || count <= 0) continue;
            var health = _boundStat.Health;
            if (effect is ItemHitBlockEffect block && health != null &&
                _clock.Refill(Key(block), block.rechargeAfterBlock, health.HitBlocks < block.charges, delta))
                health.SetHitBlocks(Mathf.Max(health.HitBlocks, block.charges));
            if (effect.trigger != ItemBuffTrigger.Periodic || !_clock.Due(Key(effect), effect.cooldown) || !Gates.Pass(effect, Key(effect), count, false)) continue;
            context ??= ProcContext(ItemBuffTrigger.Periodic);
            try { effect.Execute(context.Value, effect.ActionCount(count)); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }
    }

    // 발동 효과: 계기가 맞는 것마다 행동 하나. 한 효과가 실패해도 나머지는 돈다.
    private void RunProcs(ItemBuffTrigger trigger)
    {
        ItemProcContext? context = null;
        foreach (var (effect, count) in _ownedProcs)
        {
            if (effect == null || effect.trigger != trigger || count <= 0 || _choiceLosers.Contains(effect) || !Gates.Pass(effect, Key(effect), count, true)) continue;
            context ??= ProcContext(trigger);
            try { effect.Execute(context.Value, effect.ActionCount(count)); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }
    }

    // 택일 묶음: 이번 계기에서 떨어진 효과를 _choiceLosers 에 담는다(능력치 버프와 다른 행동이 한 묶음일 수 있다).
    private void PickChoices(ItemBuffTrigger trigger)
    {
        _choiceCandidates.Clear();
        foreach (var (buff, _) in _ownedTriggerBuffs) if (buff != null && buff.choiceGroup > 0) _choiceCandidates.Add((buff, ItemKey(buff)));
        foreach (var (proc, _) in _ownedProcs) if (proc != null && proc.choiceGroup > 0) _choiceCandidates.Add((proc, ItemKey(proc)));
        if (_choiceCandidates.Count == 0) { _choiceLosers.Clear(); return; }
        Gates.Pick(trigger, _choiceCandidates, _choiceLosers);
    }
    private string ItemKey(ItemProcEffect effect) { string key = Key(effect); int cut = key.IndexOf('/'); return cut > 0 ? key.Substring(0, cut) : key; }

    // 몸 가운데(대시 몸 콜라이더, 없으면 위치)와 방향(대시 계기면 대시 방향, 아니면 바라보는 방향 — x 스케일 -1 이 오른쪽).
    private ItemProcContext ProcContext(ItemBuffTrigger trigger)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        Vector2 origin = player != null ? (Vector2)player.transform.position : (Vector2)_boundStat.transform.position;
        var body = player != null ? player.BodyCollider : null;
        if (body != null) origin = body.bounds.center;
        Vector2 facing = player != null ? new Vector2(-Mathf.Sign(player.transform.localScale.x), 0f) : Vector2.right;
        Vector2 direction = trigger == ItemBuffTrigger.Dash && _boundDodge != null && _boundDodge.DashDirection.sqrMagnitude > 0f ? _boundDodge.DashDirection : facing;
        return new ItemProcContext(_boundStat, origin, direction, SourceFor);
    }

    private void BindDodge(MeleeDodgeController dodge)
    {
        if (dodge == _boundDodge) return;
        if (_boundDodge != null) _boundDodge.OnDodgeStarted -= OnDash;
        _boundDodge = dodge;
        if (_boundDodge != null) _boundDodge.OnDodgeStarted += OnDash;
    }

    private bool IsPlayerHealth(CharacterHealth health) => health != null && _boundStat != null && health == _boundStat.Health;
    private static bool IsPlayerObject(GameObject go)
        => go != null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null && go == GameManager.Instance.PLAYERCONTROLLER.gameObject;
    private static bool IsEnemy(CharacterHealth health)
    {
        if (health == null) return false;
        var status = health.GetComponent<CharacterStatus>();
        if (status == null) status = health.GetComponentInParent<CharacterStatus>();
        return status != null && CharacterStatus.ActiveEnemies.Contains(status);
    }

    private void OnDash()
    {
        if (InCombat) AddGoalProgress(ItemGoalKind.CombatDashes, 1f);
        FireTriggerBuffs(ItemBuffTrigger.Dash);
    }
    // 회피율로 빗나감(대시 무적으로 피한 것은 이 이벤트가 아니다)
    private void OnEvasion(CharacterHealth target, CharacterStat attacker) { if (IsPlayerHealth(target)) FireTriggerBuffs(ItemBuffTrigger.Evade); }
    // 실제 피해를 입은 뒤(회피·무적으로 끝난 접촉은 오지 않는다)
    private void OnHurt(CharacterHealth target, DamageInfo info) { if (IsPlayerHealth(target)) FireTriggerBuffs(ItemBuffTrigger.Hurt); }
    private void OnHitResolved(CharacterHealth target, CharacterStat attacker, DamageInfo info, bool critical)
    {
        if (!HasTriggerEffects || !IsEnemy(target)) return;
        // 기본 공격 적중: 플레이어 평타가 맞았을 때만(휘두르기만 한 것·소환수 자동 공격은 아니다)
        if (info.category == DamageCategory.BasicAttack && info.minionSource == null && IsPlayerObject(info.attacker))
            FireTriggerBuffs(ItemBuffTrigger.BasicAttackHit);
        if (critical) FireTriggerBuffs(ItemBuffTrigger.Crit);
    }
    private void OnEnemyDied(CharacterHealth dead, DamageInfo info)
    {
        if (!HasTriggerEffects || !IsEnemy(dead)) return;
        FireTriggerBuffs(ItemBuffTrigger.Kill);
        if (info.triggersReaction) FireTriggerBuffs(ItemBuffTrigger.SwapStrikeKill);   // 교대 진입 일격의 막타(26/12/09)
    }
    private void OnSwapped(PlayerSkillController controller)
    {
        if (_swapCharges.Count > 0) ItemCombatStats.SetSwapCharge(_swapReadySince.HasValue ? SwapChargeBonus(Time.time - _swapReadySince.Value) : 0f);
        _swapReadySince = null;
        FireTriggerBuffs(ItemBuffTrigger.Swap);
    }

    // ── 조회 ──────────────────────────────────────────────────────────
    /// <summary>저장 순서의 개별 사본. 빈 칸이면 null.</summary>
    public ItemSO Get(int slot)
        => (slot < 0 || slot >= slotCount) ? null : _slots[slot];

    public bool Contains(ItemSO item)
    {
        if (item == null) return false;
        for (int i = 0; i < slotCount; i++)
            if (_slots[i] == item) return true;
        return false;
    }

    public int CountOf(ItemSO item)
    {
        if (item == null) return 0;
        int count = 0;
        foreach (var owned in _slots) if (owned == item) count++;
        return count;
    }

    public bool CanAdd(ItemSO item) => item != null && CountOf(item) < item.MaxStack && ExclusiveBlocker(item) == null;

    /// <summary>함께 가질 수 없는 아이템(26/12/09): 묶음 이름이 같은 다른 아이템을 가지고 있으면 그 아이템. 없으면 null.</summary>
    public ItemSO ExclusiveBlocker(ItemSO item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.exclusiveGroup)) return null;
        string group = item.exclusiveGroup.Trim();
        foreach (var owned in _slots)
            if (owned != null && owned != item && !string.IsNullOrWhiteSpace(owned.exclusiveGroup) && owned.exclusiveGroup.Trim() == group) return owned;
        return null;
    }

    /// <summary>주머니 칸마다(같은 아이템 여러 개면 여러 번) 효과 T 를 into 에 모은다. 개수 비례 효과가 Count 로 센다.</summary>
    public void CollectEffects<T>(List<T> into) where T : ItemEffect
    {
        into.Clear();
        foreach (var so in _slots)
            if (so != null && so.effects != null)
                foreach (var e in so.effects)
                    if (e is T t && IsActive(so, e)) into.Add(t);
    }

    /// <summary>
    /// '상태이상 지속 시간 증가' 효과의 합(0.2 = +20%). 사본마다 한 칸이라 보유 개수만큼 더해진다.
    /// CharacterStatus.ApplyStatus 가 적에게 걸 때마다 읽는다 — 칸이 적어 매번 세도 싸고, 제작실에서 값을 고치면 바로 반영된다.
    /// </summary>
    public float StatusDurationBonus()
    {
        float sum = 0f;
        foreach (var so in _slots)
            if (so != null && so.effects != null)
                foreach (var e in so.effects)
                    if (e is ItemStatusDurationEffect d && IsActive(so, d)) sum += Mathf.Max(0f, d.bonus);
        return sum;
    }

    public void GetUniqueItems(List<ItemSO> result)
    {
        result.Clear();
        var seen = new HashSet<ItemSO>();
        foreach (var item in _slots) if (item != null && seen.Add(item)) result.Add(item);
    }

    /// <summary>첫 빈 칸 번호. 없으면 -1.</summary>
    public int FirstEmptySlot()
    {
        for (int i = 0; i < slotCount; i++) if (_slots[i] == null) return i;
        return -1;
    }

    // ── 변경 ──────────────────────────────────────────────────────────
    /// <summary>아이템별 최대 중첩 안에서 추가한다. 보유 종류/전체 개수에는 상한이 없다.</summary>
    public bool TryAdd(ItemSO so)
    {
        if (!CanAdd(so)) return false;
        int slot = FirstEmptySlot();
        if (slot < 0)
        {
            slot = _slots.Count;
            _slots.Add(null);
        }

        _slots[slot] = so;
        if (PolishFeedback.Player != null)
        {
            int count = CountOf(so);
            var cue = count >= so.MaxStack ? FeedbackCue.StackMax : FeedbackCue.StackUp;
            if (count > 1) FeedbackOverlay.Instance?.Pulse(cue, PolishFeedback.Player.transform.position, GroundItem.ItemIcon(so));
        }
        Revision++;
        Refresh();
        Debug.Log($"<color=cyan>[ItemPouch]</color> '{so.DisplayName}' 습득 → {slot}번 칸");
        return true;
    }

    /// <summary>개별 사본을 제거한다(데이터 조작/검증용). 게임 UI에서는 호출하지 않는다.</summary>
    public ItemSO RemoveAt(int slot)
    {
        if (slot < 0 || slot >= slotCount) return null;
        var so = _slots[slot];
        if (so == null) return null;

        _slots[slot] = null;
        Revision++;
        Refresh();
        return so;
    }

    /// <summary>개별 사본의 저장 순서를 옮긴다. UI 정렬은 데이터 순서를 바꾸지 않는다.</summary>
    public void Swap(int a, int b)
    {
        if (a == b) return;
        if (a < 0 || a >= slotCount || b < 0 || b >= slotCount) return;

        (_slots[a], _slots[b]) = (_slots[b], _slots[a]);
        Revision++;
        Refresh();
    }

    // ── 스탯 효과 ─────────────────────────────────────────────────────
    private static CharacterStat PlayerStat()
        => GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
            ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;

    /// <summary>
    /// 주머니 내용이 바뀌었으니 스탯 보정을 전부 다시 계산한다.
    /// 층 이동/로드로 플레이어가 새로 생겼을 때도 이걸 부르면 된다(멱등).
    /// </summary>
    public void Refresh()
    {
        var stat = PlayerStat();
        if (_boundStat != stat)
        {
            UnbindPlayer();
            _boundStat = stat;
        }
        if (stat == null) return;

        // 보정을 다시 걸기 '전'의 최대 체력. 아래에서 늘어난 만큼 현재 체력도 같이 올린다.
        float maxBefore = stat.MAXHP;

        stat.Mods.RemoveSource(this); // 아이템 전체를 한 키로 걷어내고
        _dynamicStats.Clear();
        _lives.Clear(); _reprieves.Clear(); _dashRules.Clear(); _swapCharges.Clear();
        var counted = new HashSet<ItemSO>();
        for (int i = 0; i < slotCount; i++)
        {
            var so = _slots[i];
            if (so == null || so.effects == null) continue;
            bool firstCopy = counted.Add(so);
            foreach (var e in so.effects)
            {
                if (!IsActive(so, e)) continue;   // 성장 목표를 아직 못 채운 효과(26/12/09)
                if (e is ItemStatEffect se)
                {
                    if (!se.IsDynamic) se.Apply(stat, this);
                    else if (firstCopy) _dynamicStats.Add((se, CountOf(so)));
                }
                else if (e is ItemAllStatsEffect all)
                {
                    if (!all.IsDynamic) all.Apply(stat, this, 1f);
                    else if (firstCopy) _dynamicStats.Add((all, CountOf(so)));
                }
                else if (firstCopy && e is ItemDashChargeEffect charge)
                    stat.Mods.AddFlat(this, StatType.DashCharges, CountOf(so) / Mathf.Max(1, charge.copiesPerCharge));
                else if (firstCopy && e is ItemLivesEffect lives) _lives.Add((lives, CountOf(so)));
                else if (firstCopy && e is ItemReprieveEffect reprieve) _reprieves.Add((reprieve, CountOf(so)));
                else if (firstCopy && e is ItemDashRuleEffect rule) _dashRules.Add((rule, CountOf(so)));
                else if (firstCopy && e is ItemSwapChargeEffect charge2) _swapCharges.Add((charge2, CountOf(so)));
                else if (firstCopy && e is ItemCritOverflowEffect)
                    stat.Mods.AddFlat(this, StatType.CritOverflowConversion, 1f);
            }
        }

        RefreshDynamicStats(true, false);   // 최대 체력 변화는 아래에서 상시 보정과 한 번에 옮긴다
        CollectGoals();

        // 조건부 능력치: 가진 효과를 다시 세고, 빠진 것은 끄고 개수가 바뀐 것은 수치만 다시 건다. 대시는 플레이어 인스턴스 이벤트라 여기서 붙인다.
        CollectTriggerBuffs();
        _triggerBuffs.Retain(_ownedTriggerBuffs, ApplyTriggerBuff, RemoveTriggerBuff);
        BindDodge(GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
            ? GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<MeleeDodgeController>() : null);
        if (_boundDodge != null)
        {
            _boundDodge.DashInterval = DashIntervalOverride();
            bool noInvuln = false;
            foreach (var (rule, _) in _dashRules) noInvuln |= rule.noInvulnerability;
            _boundDodge.DashWithoutInvulnerability = noInvuln;
        }
        BindHealth(stat.Health);

        // [최대 체력 변화를 현재 체력에 그대로 반영]
        // 최대치가 +10 되면 현재 체력도 +10, 빠지면 -10. '증감분'을 따라가므로 버렸다 집었다를
        // 반복해도 이득이 없다(+10 뒤 -10 = 0). 풀피로 채우는 ResetHP() 를 쓰면 그게 곧 무한 회복이 된다.
        //
        // CurHP>0 가드: Health.Init 이 아직 안 돌았으면 CurHP 가 0 이고, SetHP(0) 은 isDead 를 켜버린다.
        // 지금 호출 순서(플레이어 Awake 에서 Setup)로는 안 걸리지만, 순서가 한 번 바뀌면
        // '스폰하자마자 사망'이 되는 종류의 사고라 조건 하나로 막아둔다.
        if (stat.Health == null || stat.Health.CurHP <= 0f) return;

        float delta = stat.MAXHP - maxBefore;
        // 최대치가 줄어드는 쪽일 때 현재 체력이 0 이하로 내려가 죽는 건 막는다.
        // (체력 아이템을 빼는 것만으로 죽으면 안 된다.)
        float target = Mathf.Max(1f, stat.Health.CurHP + delta);
        stat.Health.SetHP(target); // SetHP 가 새 최대치로 clamp 하고 체력바까지 갱신한다
    }

    // ── 조건·비례 능력치(26/12/09 묶음 2) ──────────────────────────────
    /// <summary>효과 하나의 배수: 조건을 못 채웠으면 0, 채웠으면 비례 배수 x 보유 개수. 체력 조건 + 최대 체력(능력치 보정)은 0.</summary>
    internal static float DynamicFactor(ItemEffect effect, int count, float hpRatio, bool swapCooling, bool inCombat, System.Func<ItemStatScaling, int> units)
    {
        ItemStatCondition condition; float threshold; ItemStatScaling scaling; string table;
        if (effect is ItemStatEffect s) { if (s.IgnoredByGame) return 0f; condition = s.condition; threshold = s.threshold; scaling = s.scaling; table = s.stepTable; }
        else if (effect is ItemAllStatsEffect a) { condition = a.condition; threshold = a.threshold; scaling = a.scaling; table = a.stepTable; }
        else return 0f;
        if (count <= 0 || !ItemStatGate.Met(condition, threshold, hpRatio, swapCooling, inCombat)) return 0f;
        return ItemStatGate.Factor(scaling, table, scaling == ItemStatScaling.None ? 0 : units(scaling)) * count;
    }

    /// <summary>비례 단위 수. 진화 단계 = 장착한 소환수 진화 단계의 합(진화 전 0), 보스 = 이번 판 보스 처치 수, 목숨 = 잃은 목숨 수.</summary>
    internal int ScalingUnits(ItemStatScaling scaling)
    {
        switch (scaling)
        {
            case ItemStatScaling.EvolutionStages:
                var inv = InventoryManager.Instance;
                if (inv == null) return 0;
                int sum = 0;
                for (int i = 0; i < InventoryManager.SLOT_COUNT; i++) sum += EvolutionStage(inv.GetSummonAt(i) as MainMinionDataSO);
                return sum;
            case ItemStatScaling.BossKills: return RestaurantRun.BossesKilled;
            case ItemStatScaling.LivesLost: return LivesLost;
            default: return 0;
        }
    }

    private static GrowthRegistrySO _stageRegistry;
    private static readonly Dictionary<MainMinionDataSO, MainMinionDataSO> _evolvesFrom = new Dictionary<MainMinionDataSO, MainMinionDataSO>();
    /// <summary>진화 단계: 진화 전 형태 0, 한 번 진화 1, 두 번 진화 2. 등록부의 진화 연결(evolutions)을 거꾸로 따라간다.</summary>
    internal static int EvolutionStage(MainMinionDataSO minion)
    {
        if (minion == null) return 0;
        var registry = CurrentRegistry();
        if (registry != _stageRegistry)
        {
            _stageRegistry = registry;
            _evolvesFrom.Clear();
            if (registry != null) BuildEvolvesFrom(registry.minionDatas, _evolvesFrom);
        }
        return EvolutionStage(minion, _evolvesFrom);
    }
    internal static void BuildEvolvesFrom(IEnumerable<MinionDataSO> minions, Dictionary<MainMinionDataSO, MainMinionDataSO> into)
    {
        if (minions == null) return;
        foreach (var m in minions)
            if (m is MainMinionDataSO main && main.evolutions != null)
                foreach (var next in main.evolutions)
                    if (next != null && next != main && !into.ContainsKey(next)) into[next] = main;
    }
    internal static int EvolutionStage(MainMinionDataSO minion, Dictionary<MainMinionDataSO, MainMinionDataSO> evolvesFrom)
    {
        int stage = 0;
        while (minion != null && stage < 8 && evolvesFrom.TryGetValue(minion, out var from)) { stage++; minion = from; }
        return stage;
    }

    /// <summary>조건·비례 능력치의 배수를 다시 따져, 바뀌었으면(또는 force) 걷고 다시 건다. adjustHp 면 최대 체력 변화를 현재 체력에 옮긴다(Refresh 와 같은 규칙).</summary>
    private void RefreshDynamicStats(bool force, bool adjustHp)
    {
        var stat = _boundStat;
        if (stat == null) return;
        if (_dynamicStats.Count == 0)
        {
            if (_dynamicFactors.Count > 0 || force) { stat.Mods.RemoveSource(_dynamicSource); _dynamicFactors.Clear(); }
            return;
        }
        float max = stat.MAXHP;
        float hpRatio = stat.Health != null && max > 0f ? stat.Health.CurHP / max : 1f;
        if (_boundSkill == null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            _boundSkill = GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<PlayerSkillController>();
        bool swapCooling = _boundSkill != null && _boundSkill.SwapCooldownRemaining > 0f;
        bool inCombat = CharacterStatus.ActiveEnemies.Count > 0;
        _dynamicScratch.Clear();
        foreach (var (effect, count) in _dynamicStats) _dynamicScratch.Add(DynamicFactor(effect, count, hpRatio, swapCooling, inCombat, ScalingUnits));
        if (!force && _dynamicScratch.Count == _dynamicFactors.Count)
        {
            bool same = true;
            for (int i = 0; i < _dynamicScratch.Count && same; i++) same = _dynamicScratch[i] == _dynamicFactors[i];
            if (same) return;
        }
        _dynamicFactors.Clear(); _dynamicFactors.AddRange(_dynamicScratch);
        float maxBefore = max;
        stat.Mods.RemoveSource(_dynamicSource);
        for (int i = 0; i < _dynamicStats.Count; i++)
        {
            float factor = _dynamicFactors[i];
            if (factor == 0f) continue;
            if (_dynamicStats[i].effect is ItemStatEffect s) s.Apply(stat, _dynamicSource, factor);
            else if (_dynamicStats[i].effect is ItemAllStatsEffect a) a.Apply(stat, _dynamicSource, factor);
        }
        if (!adjustHp || stat.Health == null || stat.Health.CurHP <= 0f) return;
        float delta = stat.MAXHP - maxBefore;
        if (delta != 0f) stat.Health.SetHP(Mathf.Max(1f, stat.Health.CurHP + delta));
    }

    // ── 성장 목표(26/12/09 묶음 4) ─────────────────────────────────────
    private static bool InCombat => CharacterStatus.ActiveEnemies.Count > 0;

    /// <summary>효과가 지금 켜져 있는가. '성장 목표 달성 후'면 같은 아이템의 성장 목표를 채웠을 때만(목표가 없으면 켜지지 않는다).</summary>
    internal bool IsActive(ItemSO item, ItemEffect effect)
    {
        if (effect == null || effect.activation != ItemActivation.AfterGoal || effect is ItemGrowthGoalEffect) return true;
        return GoalReached(item);
    }

    internal bool GoalReached(ItemSO item)
    {
        var goal = GoalOf(item);
        return goal != null && _goalProgress.TryGetValue(item, out var p) && p >= goal.target;
    }

    private static ItemGrowthGoalEffect GoalOf(ItemSO item)
    {
        if (item == null || item.effects == null) return null;
        foreach (var e in item.effects) if (e is ItemGrowthGoalEffect g) return g;
        return null;
    }

    /// <summary>이 성장 목표를 가진 아이템의 진행도. 주머니에 없으면 null.</summary>
    internal float? GoalProgress(ItemGrowthGoalEffect goal)
    {
        foreach (var so in _slots)
            if (so != null && so.effects != null && so.effects.Contains(goal))
                return _goalProgress.TryGetValue(so, out var p) ? p : 0f;
        return null;
    }

    private void CollectGoals()
    {
        _goals.Clear();
        var seen = new HashSet<ItemSO>();
        foreach (var so in _slots)
            if (so != null && seen.Add(so) && GoalOf(so) is ItemGrowthGoalEffect g) _goals.Add((so, g));
        foreach (var item in new List<ItemSO>(_goalProgress.Keys))
            if (!seen.Contains(item)) _goalProgress.Remove(item);   // 아이템을 모두 잃으면 진행도도 사라진다
    }

    /// <summary>그 종류의 목표를 가진 아이템마다 진행도를 더한다. 처음 채운 순간 능력치·계기 효과를 다시 건다.</summary>
    internal void AddGoalProgress(ItemGoalKind kind, float amount)
    {
        if (amount <= 0f || _goals.Count == 0) return;
        bool reached = false;
        foreach (var (item, goal) in _goals)
        {
            if (goal.goal != kind) continue;
            _goalProgress.TryGetValue(item, out float before);
            if (before >= goal.target) continue;
            float after = Mathf.Min(goal.target, before + amount);
            _goalProgress[item] = after;
            if (after >= goal.target) reached = true;
        }
        if (!reached) return;
        Revision++;
        Refresh();
    }

    private void OnDealtForGoals(CharacterHealth target, DamageInfo info, float dealt, float shield)
    {
        if (_goals.Count == 0 || !IsPlayerHealth(target)) return;
        AddGoalProgress(ItemGoalKind.ShieldAbsorbed, shield);
        AddGoalProgress(ItemGoalKind.DamageTaken, dealt - shield);
    }

    // 전투 중 이동: 프레임마다 플레이어가 움직인 거리. 순간이동(한 프레임 2유닛 넘게)은 세지 않는다.
    private void TrackGoalMovement()
    {
        bool wanted = false;
        foreach (var (_, goal) in _goals) if (goal.goal == ItemGoalKind.CombatTiles) { wanted = true; break; }
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (!wanted || player == null) { _lastGoalPosition = null; return; }
        Vector2 now = player.transform.position;
        if (_lastGoalPosition.HasValue && InCombat)
        {
            float moved = (now - _lastGoalPosition.Value).magnitude;
            if (moved > 0f && moved <= 2f) AddGoalProgress(ItemGoalKind.CombatTiles, moved / GoalTileUnits);
        }
        _lastGoalPosition = now;
    }

    // ── 특수 효과(26/12/09 묶음 5) ─────────────────────────────────────
    /// <summary>목숨 수(켜진 목숨 효과의 합)와 남은 목숨.</summary>
    internal int TotalLives { get { int sum = 0; foreach (var (e, n) in _lives) sum += e.Total(n); return sum; } }
    internal int RemainingLives => Mathf.Max(0, TotalLives - LivesLost);
    /// <summary>목숨 모드(목숨 효과가 켜져 있음): 체력 대신 목숨으로 산다. 체력 바 칸 나누기(PlayerStateUI)가 읽는다.</summary>
    public bool LivesMode => _lives.Count > 0;
    public int LivesTotal => TotalLives;
    public int LivesLeft => RemainingLives;

    // 목숨 모드에서는 체력 = 최대 체력 x 남은 목숨 / 목숨 수로 맞춘다(체력 바가 1칸씩 닳고, 회복이 의미 없다). 목숨이 0이면 건드리지 않는다(다음 피격이 죽인다).
    private void SyncLivesHealth()
    {
        if (!LivesMode || _boundHealth == null || _boundStat == null || _boundHealth.IsDead) return;
        int total = TotalLives, left = RemainingLives;
        if (total <= 0 || left <= 0) return;
        float target = _boundStat.MAXHP * left / total;
        if (Mathf.Abs(_boundHealth.CurHP - target) > 0.01f) _boundHealth.SetHP(target);
    }

    /// <summary>대시 규칙 바꾸기: 켜진 효과 중 가장 짧은 간격. 없으면 null.</summary>
    private float? DashIntervalOverride()
    {
        float? best = null;
        foreach (var (e, n) in _dashRules) { float v = e.IntervalFor(n); if (best == null || v < best) best = v; }
        return best;
    }

    private void BindHealth(CharacterHealth health)
    {
        if (_boundHealth != health)
        {
            if (_boundHealth != null)
            {
                _boundHealth.OnBeforeDeath -= OnBeforePlayerDeath;
                if (_boundHealth.HitGuard == (System.Func<DamageInfo, bool>)GuardHit) _boundHealth.HitGuard = null;
                var oldStatus = _boundHealth.Stat != null ? _boundHealth.Stat.Status : null;
                if (oldStatus != null) { oldStatus.SetShield(_reprieveSource, 0f, false); oldStatus.ShieldsBlocked = false; }
                _boundHealth.HitBlockCap = int.MaxValue;
            }
            _boundHealth = health;
            _reprieveActive = _reprieveFailed = false;
            if (_boundHealth != null) _boundHealth.OnBeforeDeath += OnBeforePlayerDeath;
        }
        if (_boundHealth != null) _boundHealth.HitGuard = _lives.Count > 0 ? GuardHit : (System.Func<DamageInfo, bool>)null;
        // 목숨 모드: 피격 무효는 1회까지만 남는다(12/09 결정 — 다시 채우는 규칙은 그대로, 쌓이지만 않는다).
        if (_boundHealth != null) _boundHealth.HitBlockCap = LivesMode ? 1 : int.MaxValue;
        // 목숨 모드: 보호막을 막고 남은 보호막도 걷는다. 끄면 다시 생길 수 있다.
        var shieldStatus = _boundStat != null ? _boundStat.Status : null;
        if (_boundHealth != null && shieldStatus != null && shieldStatus.ShieldsBlocked != LivesMode)   // 떼는 중(null)에는 다시 막지 않는다
        {
            shieldStatus.ShieldsBlocked = LivesMode;
            if (LivesMode) shieldStatus.ClearShields();
        }
        SyncLivesHealth();
    }

    /// <summary>상태이상 틱(출혈·중독 등)인가. 목숨은 틱을 기준 이상일 때만 막는다.</summary>
    internal static bool IsTick(DamageInfo info) => info.category == DamageCategory.Debuff || info.category == DamageCategory.EnemyDebuff;

    /// <summary>목숨 판정(점검이 시간을 넣어 부른다). 막으면 true. 유예 중이면 목숨 없이 막고, 아니면 목숨 1개를 쓴다.</summary>
    internal bool GuardHit(DamageInfo info) => GuardHit(info, Time.time);
    internal bool GuardHit(DamageInfo info, float now)
    {
        if (_lives.Count == 0 || info.amount <= 0f || _reprieveActive) return false;
        var rule = _lives[0].effect;
        bool tick = IsTick(info);
        float amount = info.category == DamageCategory.Debuff ? info.amount * info.debuffMultiplier : info.amount;
        if (tick && amount < rule.tickThreshold) return true;           // 작은 틱은 피해 없이 넘어간다(울타리)
        if (now < _lifeGraceUntil) return true;                          // 목숨을 잃은 직후: 목숨 없이 막는다
        if (RemainingLives > 0)
        {
            LivesLost++;
            _lifeGraceUntil = now + Mathf.Max(0f, rule.grace);
            Revision++;
            if (RemainingLives > 0) { SyncLivesHealth(); return true; }
        }
        // 마지막 목숨을 잃었다(또는 이미 없다): 체력으로 돌아가지 않고 이 피격으로 죽는다.
        if (_boundHealth != null) _boundHealth.SetHP(0.01f);
        return false;
    }

    // 죽음 유예: 치명상에 사망을 취소하고 유예를 시작한다. 유예 중이거나 실패했거나 이 방에서 이미 썼으면 죽게 둔다.
    private bool OnBeforePlayerDeath(CharacterHealth health)
    {
        if (_reprieves.Count == 0 || _reprieveActive || _reprieveFailed || health != _boundHealth) return false;
        if (_shieldRoom != null ? _reprieveRoom == _shieldRoom : _reprieveUsedOutsideRoom) return false;
        var rule = _reprieves[0].effect;
        _reprieveActive = true;
        _reprieveRoom = _shieldRoom; _reprieveUsedOutsideRoom = _shieldRoom == null;
        _reprieveEnds = Time.time + rule.duration;
        _reprieveDrain = rule.tempHealth / Mathf.Max(0.1f, rule.duration);
        health.SetHP(1f);
        _boundStat?.Status?.SetShield(_reprieveSource, rule.tempHealth, false);
        Revision++;
        return true;
    }

    internal bool ReprieveActive => _reprieveActive;

    private void TickReprieve()
    {
        if (_boundHealth == null) return;
        if (_reprieveFailed)
        {
            // 실패: 죽을 때까지(무적 중이면 다음 프레임에 다시) 큰 고정 피해를 준다. 상태이상 갈래라 피격 무효·받는 피해 배율이 끼지 않는다.
            if (_boundHealth.IsDead) { _reprieveFailed = false; return; }
            _boundHealth.TakeDamage(new DamageInfo(1000000f, DamageType.Fixed, null, 1f, "", category: DamageCategory.EnemyDebuff));
            return;
        }
        if (!_reprieveActive) return;
        var status = _boundStat != null ? _boundStat.Status : null;
        if (_boundHealth.IsDead) { _reprieveActive = false; status?.SetShield(_reprieveSource, 0f, false); return; }
        if (CharacterStatus.ActiveEnemies.Count == 0)
        {
            // 방 클리어: 최대 체력의 비율로 살아난다
            var rule = _reprieves.Count > 0 ? _reprieves[0].effect : null;
            float ratio = rule != null ? rule.reviveRatio : 0.04f;
            _reprieveActive = false;
            status?.SetShield(_reprieveSource, 0f, false);
            _boundHealth.SetHP(Mathf.Max(_boundHealth.CurHP, Mathf.Max(1f, _boundStat.MAXHP * ratio)));
            Revision++;
            return;
        }
        float left = status != null ? status.ShieldOf(_reprieveSource) - _reprieveDrain * Time.deltaTime : 0f;
        if (Time.time >= _reprieveEnds || left <= 0f)
        {
            _reprieveActive = false; _reprieveFailed = true;
            status?.SetShield(_reprieveSource, 0f, false);
            return;
        }
        status?.SetShield(_reprieveSource, left, false);
    }

    // 교대 충전: 교대가 준비된 시각을 잰다. 대기가 돌고 있으면 지운다.
    private void TrackSwapReady()
    {
        if (_swapCharges.Count == 0) { _swapReadySince = null; return; }
        if (_boundSkill == null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            _boundSkill = GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<PlayerSkillController>();
        if (_boundSkill == null) return;
        if (_boundSkill.SwapCooldownRemaining > 0f) _swapReadySince = null;
        else if (_swapReadySince == null) _swapReadySince = Time.time;
    }

    /// <summary>교대 충전 보너스: 준비된 뒤 기다린 시간으로 효과마다 계산해 합친다.</summary>
    internal float SwapChargeBonus(float waited)
    {
        float sum = 0f;
        foreach (var (e, n) in _swapCharges) sum += e.Bonus(waited, n);
        return sum;
    }

    // ── 방 클리어·방 입장 ─────────────────────────────────────────────
    // 회복·보호막은 계기 효과(계기: 회복 + 방 클리어, 계기: 보호막 + 방 입장)가 맡는다(26/12/06). 예전엔 RoomInstance.MarkCleared 가
    // 아이템과 무관하게 10 회복했지만, 지금은 그 리소스가 전부 아이템을 거친다 — 주머니가 비어 있으면 한 톨도 차지 않는다.
    private void HandleRoomCleared(RoomInstance room)
    {
        var health = GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
            ? GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<CharacterHealth>()
            : null;
        if (health == null || health.IsDead) return;
        FireTriggerBuffs(ItemBuffTrigger.RoomClear);
    }

    private void HandleRoomEntered(RoomInstance room)
    {
        if (room == null || room == _shieldRoom) return;
        if (_boundStat != PlayerStat()) Refresh();
        if (_boundStat == null || _boundStat.Status == null) return;
        _shieldRoom = room;
        _triggerBuffs.EndRoomBuffs(RemoveTriggerBuff);   // '그 방에 있는 동안' 버프는 새 방에서 끝난다(26/12/09)
        FireTriggerBuffs(ItemBuffTrigger.RoomEnter);   // 방마다 1번(위의 _shieldRoom 확인을 같이 쓴다)
    }

    // ── 저장 ──────────────────────────────────────────────────────────
    public void SaveToData(SaveData data)
    {
        data.pouchSlotCount = slotCount;
        data.pouchItemNames ??= new List<string>();
        data.pouchItemNames.Clear();
        for (int i = 0; i < slotCount; i++)
            data.pouchItemNames.Add(_slots[i] != null ? _slots[i].name : "");
        // 에셋이 돌아오면 끝에 붙은 채로 다시 해석된다(순서만 바뀐다).
        data.pouchItemNames.AddRange(_unresolved);
        data.pouchLivesLost = LivesLost;
        data.pouchGoalItems ??= new List<string>();
        data.pouchGoalProgress ??= new List<float>();
        data.pouchGoalItems.Clear(); data.pouchGoalProgress.Clear();
        foreach (var pair in _goalProgress)
            if (pair.Key != null && pair.Value > 0f) { data.pouchGoalItems.Add(pair.Key.name); data.pouchGoalProgress.Add(pair.Value); }
    }

    public void LoadFromData(SaveData data)
        => LoadFromData(data, CurrentRegistry());

    internal void LoadFromData(SaveData data, GrowthRegistrySO registry)
    {
        if (data == null) return;

        _slots.Clear();
        _unresolved.Clear();

        if (data.pouchItemNames != null)
        {
            for (int i = 0; i < data.pouchItemNames.Count; i++)
            {
                string n = data.pouchItemNames[i];
                if (string.IsNullOrEmpty(n)) continue;
                var item = registry != null ? registry.ResolveSavedItem(n) : null;
                if (item == null)
                {
                    Debug.LogWarning($"[ItemPouch] 저장된 아이템을 찾지 못함: {n} (이름을 보존해 다음 저장에 그대로 씁니다)");
                    _unresolved.Add(n);
                    continue;
                }
                // 구 세이브의 중복 사본도 보존한다. 새 습득에만 현재 최대 중첩을 적용한다.
                _slots.Add(item);
            }
        }

        // 성장 목표 진행도(26/12/09). 옛 세이브는 목록이 비어 0부터 센다. 찾지 못한 아이템의 진행도는 버린다.
        LivesLost = Mathf.Max(0, data.pouchLivesLost);
        _goalProgress.Clear();
        if (data.pouchGoalItems != null && data.pouchGoalProgress != null)
            for (int i = 0; i < data.pouchGoalItems.Count && i < data.pouchGoalProgress.Count; i++)
            {
                var item = registry != null ? registry.ResolveSavedItem(data.pouchGoalItems[i]) : null;
                if (item != null && _slots.Contains(item)) _goalProgress[item] = Mathf.Max(0f, data.pouchGoalProgress[i]);
            }

        EnsureStartingItem(registry);
        Revision++;
        Refresh();
    }
}
