using UnityEngine;

/// <summary>
/// 섬광이 떠 있는 동안 플레이어가 스왑(청록)이나 소환수 스킬(주황)로 받아쳤는지 본다.
/// 제때, 거리 안에서 누르기만 하면 성공이다(Pressed). 스왑은 진입 일격이 맞는 순간에 연출을 맞추도록 명중도 알려 준다(Landed).
///
/// 섬광을 띄우고 기절을 주는 것은 부르는 쪽이 한다. 이벤트를 구독하므로 패턴이 끝나거나 끊기거나 몬스터가 사라질 때 반드시 Close 를 부른다.
/// </summary>
public sealed class ParryWindow
{
    private BaseEntity _target;
    private float _openUntil;
    private bool _bySkill; // true = 소환수 스킬, false = 스왑
    private CharacterHealth _health;

    public bool IsOpen => !ReferenceEquals(_target, null);
    /// <summary>시간과 거리 안에서 눌렀다. 닫으면 지워진다.</summary>
    public bool Pressed { get; private set; }
    /// <summary>스왑: 진입 일격이 대상에게 맞았다. 성공 여부가 아니라 연출 시점에만 쓴다(스킬은 쓰지 않는다).</summary>
    public bool Landed { get; private set; }
    /// <summary>스왑: 진입 일격이 나갈 시각(스킬은 쓰지 않는다).</summary>
    public float HitBy { get; private set; }

    public void Open(BaseEntity target, float duration, bool bySkill = false)
    {
        Close();
        _target = target;
        _openUntil = Time.time + duration;
        _bySkill = bySkill;
        if (bySkill) PlayerSkillController.SkillCast += OnPlayerSkill;
        else PlayerSkillController.Swapped += OnPlayerSwapped;
    }

    public void Close()
    {
        PlayerSkillController.Swapped -= OnPlayerSwapped;
        PlayerSkillController.SkillCast -= OnPlayerSkill;
        if (_health != null) _health.OnIncomingDamage -= OnDamage;
        _health = null;
        _target = null;
        Pressed = false;
    }

    private void OnDamage(DamageInfo info)
    {
        if (info.triggersReaction) Landed = true; // 교대 진입 일격
    }

    // 교대는 대기가 끝나 있을 때만 일어나므로 여기서는 시간과 거리만 본다. 진입 일격(0.25초 뒤)이 아니라 누른 순간을 센다.
    // 거리는 스왑 공격이 나가는 거리와 같다: 그 밖에서는 소환수가 대상을 때리지도 않는다.
    private void OnPlayerSwapped(PlayerSkillController player)
    {
        if (player != null) Accept(player, player.EntryStrikeWait);
    }

    // 스킬은 소환수마다 첫 타까지 0.2~1.2초로 크게 다르고 조준이 필요한 것도 있어서 누른 순간만 센다.
    private void OnPlayerSkill(PlayerSkillController player)
    {
        if (player != null) Accept(player, 0f);
    }

    private void Accept(PlayerSkillController player, float hitWait)
    {
        if (_target == null || Pressed || Time.time > _openUntil) return;
        if (Vector2.Distance(player.transform.position, _target.transform.position) > player.SwapAttackRange) return;
        Pressed = true;
        HitBy = Time.time + hitWait;
        Landed = false;
        _health = !_bySkill && _target.Stats != null ? _target.Stats.Health : null;
        if (_health != null) _health.OnIncomingDamage += OnDamage;
        if (_bySkill) CounterFlash.Confirm(_target);
        else CounterFlash.Freeze(_target);
    }
}
