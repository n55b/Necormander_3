using System;
using System.Collections.Generic;

/// <summary>
/// 조건부 능력치(ItemTriggerBuffEffect)의 타이머 규칙. 장면 없이 돌아가서 자체 검사가 그대로 부른다.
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
        => effect != null && count > 0 && effect.duration > 0f && !ItemTriggerBuffEffect.BlocksStat(effect.statType);

    /// <summary>계기 하나. owned = 주머니의 조건부 능력치와 그 아이템의 보유 개수.</summary>
    public void Fire(ItemBuffTrigger trigger, IReadOnlyList<(ItemTriggerBuffEffect effect, int count)> owned, Action<Buff> apply)
    {
        foreach (var (effect, count) in owned)
        {
            if (!Usable(effect, count) || effect.trigger != trigger) continue;
            var buff = Find(effect);
            if (buff == null) { buff = new Buff { effect = effect }; active.Add(buff); }
            buff.count = count;
            buff.remaining = effect.duration;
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

    public void Clear(Action<Buff> remove)
    {
        foreach (var buff in active) remove(buff);
        active.Clear();
    }
}
