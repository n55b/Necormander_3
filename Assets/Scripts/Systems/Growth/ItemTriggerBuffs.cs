using System;
using System.Collections.Generic;

/// <summary>
/// 계기: 능력치 버프(ItemTriggerBuffEffect)의 타이머 규칙. 장면 없이 돌아가서 자체 검사가 그대로 부른다.
///   · 계기가 일어나면 그 계기를 가진 효과마다 버프를 켠다: 수치 = 1개당 x 보유 개수, 시간 = duration(개수와 무관).
///   · 버프 중 같은 계기가 다시 일어나면 시간만 새로 잡는다(중첩 없음 — 장비 이벤트 버프와 같다).
///   · 시간이 다 되면 끈다.
///   · 주머니가 바뀌면 빠진 효과의 버프는 끄고, 개수가 바뀐 버프는 수치만 다시 건다(남은 시간은 그대로).
/// 능력치 적용은 apply/remove 로 넘긴다. ItemPouch 가 버프 객체를 출처로 CharacterStat.Mods 에 건다.
/// </summary>
public sealed class ItemTriggerBuffs
{
    public sealed class Buff
    {
        public ItemTriggerBuffEffect effect;
        public int count;
        public float remaining;
    }

    private readonly List<Buff> active = new List<Buff>();
    public IReadOnlyList<Buff> Active => active;

    public Buff Find(ItemTriggerBuffEffect effect)
    {
        foreach (var buff in active) if (buff.effect == effect) return buff;
        return null;
    }

    private static bool Usable(ItemTriggerBuffEffect effect, int count)
        => effect != null && count > 0 && (effect.duration > 0f || effect.untilRoomExit) && !ItemTriggerBuffEffect.BlocksStat(effect.statType);

    /// <summary>계기 하나. owned = 주머니의 능력치 버프와 그 아이템의 보유 개수.</summary>
    public void Fire(ItemBuffTrigger trigger, IReadOnlyList<(ItemTriggerBuffEffect effect, int count)> owned, Action<Buff> apply)
    {
        foreach (var (effect, count) in owned)
        {
            if (!Usable(effect, count) || effect.trigger != trigger) continue;
            var buff = Find(effect);
            if (buff == null) { buff = new Buff { effect = effect }; active.Add(buff); }
            buff.count = count;
            buff.remaining = effect.untilRoomExit ? float.PositiveInfinity : effect.duration;   // 방 동안 버프는 EndRoomBuffs 가 끈다
            apply(buff);
        }
    }

    public void Tick(float delta, Action<Buff> remove)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var buff = active[i];
            buff.remaining -= delta;
            if (buff.remaining > 0f) continue;
            active.RemoveAt(i);
            remove(buff);
        }
    }

    /// <summary>주머니가 바뀐 뒤. 빠졌거나 쓸 수 없게 된 효과는 끄고, 개수가 바뀐 것은 수치만 다시 건다.</summary>
    public void Retain(IReadOnlyList<(ItemTriggerBuffEffect effect, int count)> owned, Action<Buff> apply, Action<Buff> remove)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var buff = active[i];
            int count = 0;
            foreach (var (effect, n) in owned) if (effect == buff.effect) { count = n; break; }
            if (!Usable(buff.effect, count)) { active.RemoveAt(i); remove(buff); continue; }
            if (count == buff.count) continue;
            buff.count = count;
            apply(buff);
        }
    }

    /// <summary>다른 방에 들어갈 때. '그 방에 있는 동안' 버프(untilRoomExit)를 끈다(26/12/09).</summary>
    public void EndRoomBuffs(Action<Buff> remove)
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var buff = active[i];
            if (buff.effect == null || !buff.effect.untilRoomExit) continue;
            active.RemoveAt(i);
            remove(buff);
        }
    }

    public void Clear(Action<Buff> remove)
    {
        foreach (var buff in active) remove(buff);
        active.Clear();
    }
}

/// <summary>
/// 계기 효과의 시간 규칙(26/12/06). 게임 시간(일시정지 중 멈춤, 방 이동 중에도 흐름)으로 센다. 장면 없이 돌아가서 자체 검사가 그대로 부른다.
///   · 재사용 대기: 발동한 뒤 그 시간 동안은 계기가 다시 일어나도 무시한다(TryUse).
///   · N초마다: 처음 본 효과는 간격 뒤에 첫 발동, 그 뒤 간격마다(Due). 밀린 만큼 몰아서 발동하지 않는다.
///   · 막고 나서 N초 뒤 다시 채움: 횟수가 모자란 동안 시간을 쌓고, N초가 차면 채운다(Refill). 차 있으면 쌓인 시간을 지운다.
/// 키는 효과마다 다르다(ItemPouch: 아이템 인스턴스 + 효과 id). 값을 고쳐 효과 객체가 다시 만들어져도 시간이 이어진다.
/// </summary>
public sealed class ItemTriggerClock
{
    public float Now { get; private set; }
    private readonly Dictionary<string, float> readyAt = new Dictionary<string, float>();
    private readonly Dictionary<string, float> refill = new Dictionary<string, float>();

    public void Tick(float delta) { if (delta > 0f) Now += delta; }

    public bool Ready(string key) => !readyAt.TryGetValue(key, out var t) || Now >= t;

    /// <summary>계기가 일어났을 때. 대기 중이면 false, 아니면 true 를 돌려주고 cooldown 만큼 대기를 건다.</summary>
    public bool TryUse(string key, float cooldown)
    {
        if (!Ready(key)) return false;
        if (cooldown > 0f) readyAt[key] = Now + cooldown; else readyAt.Remove(key);
        return true;
    }

    /// <summary>N초마다. 때가 되면 true 를 돌려주고 다음 때를 잡는다. interval 이 0 이하면 발동하지 않는다.</summary>
    public bool Due(string key, float interval)
    {
        if (interval <= 0f) { readyAt.Remove(key); return false; }
        if (!readyAt.TryGetValue(key, out var t)) { readyAt[key] = Now + interval; return false; }
        if (Now < t) return false;
        readyAt[key] = Now + interval;
        return true;
    }

    /// <summary>막고 나서 N초 뒤 다시 채움. missing = 지금 횟수가 모자란가. 채울 때가 되면 true.</summary>
    public bool Refill(string key, float delay, bool missing, float delta)
    {
        if (delay <= 0f || !missing) { refill.Remove(key); return false; }
        refill.TryGetValue(key, out var elapsed);
        elapsed += Math.Max(0f, delta);
        if (elapsed >= delay) { refill.Remove(key); return true; }
        refill[key] = elapsed;
        return false;
    }

    /// <summary>주머니가 바뀐 뒤. 빠진 효과의 시간은 지운다.</summary>
    public void Retain(ICollection<string> keys)
    {
        foreach (var k in new List<string>(readyAt.Keys)) if (!keys.Contains(k)) readyAt.Remove(k);
        foreach (var k in new List<string>(refill.Keys)) if (!keys.Contains(k)) refill.Remove(k);
    }
}

/// <summary>
/// 계기 효과의 발동 조건(26/12/09 묶음 3). 장면 없이 돌아가서 자체 검사가 그대로 부른다. 키는 ItemTriggerClock 과 같다(아이템 인스턴스 + 효과 id).
/// 순서: 택일(Pick) → 연속 조건 → N번째 → 재사용 대기 → 확률. 확률이 실패하면 재사용 대기를 쓰지 않는다.
///   · 연속 조건: streakWindow 초 안에 계기가 streakCount 번 모이면 통과하고 기록을 비운다.
///   · N번째: 계기를 세어 N 번째에 통과하고 0으로 돌린다. N = NthFor(보유 개수).
///   · 세기는 재사용 대기·확률보다 앞이라, 다 모인 순간 대기 중이거나 확률이 실패하면 그 묶음은 넘어간다.
/// </summary>
public sealed class ItemProcGates
{
    private readonly ItemTriggerClock clock;
    private readonly Dictionary<string, int> nth = new Dictionary<string, int>();
    private readonly Dictionary<string, List<float>> streaks = new Dictionary<string, List<float>>();
    private readonly Dictionary<string, List<ItemProcEffect>> groups = new Dictionary<string, List<ItemProcEffect>>();
    /// <summary>0 이상 1 미만의 난수. 점검이 바꿔 끼운다.</summary>
    public Func<float> Roll = () => UnityEngine.Random.value;

    public ItemProcGates(ItemTriggerClock clock) { this.clock = clock; }

    public int NthCount(string key) => nth.TryGetValue(key, out var c) ? c : 0;

    /// <summary>발동 조건을 따진다. useCooldown 이 false 면(N초마다는 Due 가 이미 간격을 봤다) 재사용 대기를 보지 않는다.</summary>
    public bool Pass(ItemProcEffect e, string key, int count, bool useCooldown)
    {
        if (e == null || count <= 0) return false;
        if (e.UsesStreak)
        {
            if (!streaks.TryGetValue(key, out var times)) streaks[key] = times = new List<float>();
            float now = clock.Now, window = Math.Max(0f, e.streakWindow);
            times.RemoveAll(x => now - x > window);
            times.Add(now);
            if (times.Count < e.streakCount) return false;
            times.Clear();
        }
        int n = e.NthFor(count);
        if (n > 1)
        {
            nth.TryGetValue(key, out int c);
            if (++c < n) { nth[key] = c; return false; }
            nth[key] = 0;
        }
        if (useCooldown && !clock.Ready(key)) return false;
        float chance = e.ChanceFor(count);
        if (chance < 1f && Roll() >= chance) return false;
        if (useCooldown) clock.TryUse(key, e.cooldown);
        return true;
    }

    /// <summary>택일: 같은 아이템(itemKey)에서 묶음 번호가 같고 이 계기를 가진 효과 중 하나만 남긴다. 떨어진 효과를 losers 에 담는다.</summary>
    public void Pick(ItemBuffTrigger trigger, IEnumerable<(ItemProcEffect effect, string itemKey)> candidates, HashSet<ItemProcEffect> losers)
    {
        losers.Clear();
        foreach (var list in groups.Values) list.Clear();
        foreach (var (effect, itemKey) in candidates)
        {
            if (effect == null || effect.choiceGroup <= 0 || effect.trigger != trigger) continue;
            string k = itemKey + "#" + effect.choiceGroup;
            if (!groups.TryGetValue(k, out var list)) groups[k] = list = new List<ItemProcEffect>();
            list.Add(effect);
        }
        foreach (var list in groups.Values)
        {
            if (list.Count < 2) continue;
            int win = Math.Min(list.Count - 1, (int)(Roll() * list.Count));
            for (int i = 0; i < list.Count; i++) if (i != win) losers.Add(list[i]);
        }
    }

    /// <summary>주머니가 바뀐 뒤. 빠진 효과의 기록은 지운다.</summary>
    public void Retain(ICollection<string> keys)
    {
        foreach (var k in new List<string>(nth.Keys)) if (!keys.Contains(k)) nth.Remove(k);
        foreach (var k in new List<string>(streaks.Keys)) if (!keys.Contains(k)) streaks.Remove(k);
    }
}
