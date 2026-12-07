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
    // 계기: 보호막의 출처(효과마다 하나). 효과가 빠지면 그 보호막을 걷는다.
    private readonly Dictionary<string, object> _shieldSources = new Dictionary<string, object>();
    internal ItemTriggerBuffs TriggerBuffs => _triggerBuffs;   // 자체 검사·디버그용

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

        if (!isLoadedGame) EnsureStartingItem(registry);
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
        UnbindPlayer();
    }

    // 씬 전환으로 파괴된 주머니를 정적 참조가 붙잡지 않게 한다(가짜 null 비교 회피).
    private void OnDestroy() { if (Instance == this) Instance = null; }

    private void Update()
    {
        if (_boundStat != PlayerStat()) Refresh();
        if (_triggerBuffs.Active.Count > 0) _triggerBuffs.Tick(Time.deltaTime, RemoveTriggerBuff);
        _clock.Tick(Time.deltaTime);   // 게임 시간: 일시정지(timeScale 0) 중 멈추고, 방 이동 중에도 흐른다
        if (HasTriggerEffects && _boundStat != null) TickTimed(Time.deltaTime);
    }

    private void UnbindPlayer()
    {
        _triggerBuffs.Clear(RemoveTriggerBuff);   // _boundStat 을 비우기 전에 걷는다
        BindDodge(null);
        if (_boundStat != null)
        {
            _boundStat.Mods.RemoveSource(this);
            _boundStat.Status?.SetShield(this, 0f);
            foreach (var source in _shieldSources.Values) _boundStat.Status?.SetShield(source, 0f);
        }
        _shieldRoom = null;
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
                    if (e is ItemProcEffect any) _keys[any] = so.GetInstanceID() + "/" + any.id;
                    if (e is ItemTriggerBuffEffect buff) _ownedTriggerBuffs.Add((buff, CountOf(so)));
                    else if (e is ItemProcEffect proc) _ownedProcs.Add((proc, CountOf(so)));
                }
        _clock.Retain(_keys.Values);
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
        if (_ownedTriggerBuffs.Count > 0)
        {
            // 재사용 대기 중인 버프는 빼고 넘긴다(계기가 맞는 것만 대기를 건다)
            _readyBuffs.Clear();
            foreach (var (buff, count) in _ownedTriggerBuffs)
                if (buff != null && buff.trigger == trigger && count > 0 && _clock.TryUse(Key(buff), buff.cooldown)) _readyBuffs.Add((buff, count));
            if (_readyBuffs.Count > 0) _triggerBuffs.Fire(trigger, _readyBuffs, ApplyTriggerBuff);
        }
        if (_ownedProcs.Count > 0) RunProcs(trigger);
    }

    // N초마다(재사용 대기 칸이 간격)와 피격 무효의 '막고 나서 N초 뒤 다시 채움'. 게임 시간으로 센다. 26/12/06
    private void TickTimed(float delta)
    {
        foreach (var (buff, count) in _ownedTriggerBuffs)
            if (buff != null && buff.trigger == ItemBuffTrigger.Periodic && count > 0 && _clock.Due(Key(buff), buff.cooldown))
            {
                _readyBuffs.Clear();
                _readyBuffs.Add((buff, count));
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
            if (effect.trigger != ItemBuffTrigger.Periodic || !_clock.Due(Key(effect), effect.cooldown)) continue;
            context ??= ProcContext(ItemBuffTrigger.Periodic);
            try { effect.Execute(context.Value, count); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }
    }

    // 발동 효과: 계기가 맞는 것마다 행동 하나. 한 효과가 실패해도 나머지는 돈다.
    private void RunProcs(ItemBuffTrigger trigger)
    {
        ItemProcContext? context = null;
        foreach (var (effect, count) in _ownedProcs)
        {
            if (effect == null || effect.trigger != trigger || count <= 0 || !_clock.TryUse(Key(effect), effect.cooldown)) continue;
            context ??= ProcContext(trigger);
            try { effect.Execute(context.Value, count); }
            catch (System.Exception ex) { Debug.LogException(ex); }
        }
    }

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

    private void OnDash() => FireTriggerBuffs(ItemBuffTrigger.Dash);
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
    private void OnEnemyDied(CharacterHealth dead, DamageInfo info) { if (HasTriggerEffects && IsEnemy(dead)) FireTriggerBuffs(ItemBuffTrigger.Kill); }
    private void OnSwapped(PlayerSkillController controller) => FireTriggerBuffs(ItemBuffTrigger.Swap);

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

    public bool CanAdd(ItemSO item) => item != null && CountOf(item) < item.MaxStack;

    /// <summary>주머니 칸마다(같은 아이템 여러 개면 여러 번) 효과 T 를 into 에 모은다. 개수 비례 효과가 Count 로 센다.</summary>
    public void CollectEffects<T>(List<T> into) where T : ItemEffect
    {
        into.Clear();
        foreach (var so in _slots)
            if (so != null && so.effects != null)
                foreach (var e in so.effects)
                    if (e is T t) into.Add(t);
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
                    if (e is ItemStatusDurationEffect d) sum += Mathf.Max(0f, d.bonus);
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
        var counted = new HashSet<ItemSO>();
        for (int i = 0; i < slotCount; i++)
        {
            var so = _slots[i];
            if (so == null || so.effects == null) continue;
            bool firstCopy = counted.Add(so);
            foreach (var e in so.effects)
            {
                if (e is ItemStatEffect se) se.Apply(stat, this);
                else if (firstCopy && e is ItemDashChargeEffect charge)
                    stat.Mods.AddFlat(this, StatType.DashCharges, CountOf(so) / Mathf.Max(1, charge.copiesPerCharge));
                else if (firstCopy && e is ItemCritOverflowEffect)
                    stat.Mods.AddFlat(this, StatType.CritOverflowConversion, 1f);
            }
        }

        // 조건부 능력치: 가진 효과를 다시 세고, 빠진 것은 끄고 개수가 바뀐 것은 수치만 다시 건다. 대시는 플레이어 인스턴스 이벤트라 여기서 붙인다.
        CollectTriggerBuffs();
        _triggerBuffs.Retain(_ownedTriggerBuffs, ApplyTriggerBuff, RemoveTriggerBuff);
        BindDodge(GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null
            ? GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<MeleeDodgeController>() : null);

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

        EnsureStartingItem(registry);
        Revision++;
        Refresh();
    }
}
