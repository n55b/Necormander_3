using UnityEngine;

/// <summary>플레이어 프리팹의 연출 관찰자. 입력/위치/공격 판정을 변경하지 않는다.</summary>
public sealed class PlayerFeedback : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private MeleeDodgeController dodge;
    [SerializeField] private MeleeCombatController combat;
    [SerializeField] private PlayerSkillController skills;
    private Vector3 previous;
    private Vector2 velocity;
    private float nextTrail, nextWater, nextHeartbeat;
    private int charges;
    private bool dashing, ready;
    private CharacterHealth health;
    // 적 피격·처치 연출은 PolishFeedback이 정적으로 구독한다. 이 관찰자는 플레이어 자신의 연출만 낸다.
    private void OnEnable()
    {
        previous=transform.position;
        // 켜지는 순간의 값을 잡아 둔다. 생성·씬 로드 직후 첫 프레임에 가짜 DashReady·SkillReady가 나지 않는다.
        charges=dodge!=null?dodge.CurrentCharges:0;
        ready=SkillReady();
        dashing=dodge!=null&&dodge.IsDashing;
        DamageEventBus.OnDamageReceived+=Damage;
        RoomInstance.OnAnyRoomCleared+=Cleared;
        if(combat!=null) combat.OnAttackExecuted+=Attack;
    }
    private void OnDisable()
    {
        DamageEventBus.OnDamageReceived-=Damage;
        RoomInstance.OnAnyRoomCleared-=Cleared;
        if(combat!=null) combat.OnAttackExecuted-=Attack;
    }
    private bool SkillReady()=>skills!=null&&skills.MainSummon!=null&&skills.GetMainSummonCooldownRemaining()<=0;
    private void Attack(int step)
    { PolishFeedback.Play(FeedbackCue.WeaponTrail,transform.position,combat.CurrentAttackDir,PolishFeedback.WeaponTier)?.FollowOrigin(transform); }
    private void Damage(CharacterHealth target,DamageInfo info)
    {
        if(target!=health) return;
        // 투사체·유도탄은 공격자가 아니라 맞은 방향(hitFrom)에서 온다. CharacterHealth 피격 반응과 같은 규칙이다.
        Vector2? from=info.hitFrom??(info.attacker!=null?(Vector2?)info.attacker.transform.position:null);
        if(from.HasValue) FeedbackOverlay.Instance?.Hurt(from.Value-(Vector2)transform.position);
    }
    private void Cleared(RoomInstance room)
    {
        PolishFeedback.Play(FeedbackCue.RoomClear,transform.position,Vector2.up);
    }
    private void LateUpdate()
    {
        if(player==null||PolishFeedback.Catalog==null) return;
        health=player.Stat!=null?player.Stat.Health:null;
        if(health!=null)
        {
            float fraction = health.MaxHP > 0 ? health.CurHP / health.MaxHP : 1;
            FeedbackOverlay.Instance?.SetHealth(fraction);
            if (!health.IsDead && !player.IsInputBlocked && !PlayerController.IsGameplayPaused
                && fraction < PolishFeedback.Catalog.lowHealthRatio && Time.time >= nextHeartbeat)
            {
                nextHeartbeat = Time.time + PolishFeedback.Catalog.lowHealthInterval;
                PolishFeedback.PlaySound(FeedbackCue.LowHealth, transform.position);
            }
        }
        Vector3 position=transform.position;
        Vector2 delta=position-previous;
        previous=position;
        bool dash=dodge!=null&&dodge.IsDashing;
        int currentCharges=dodge!=null?dodge.CurrentCharges:charges;
        bool skillReady=SkillReady();
        // 상태는 입력이 막힌 동안에도 따라간다. 건너뛰는 것은 연출 호출뿐이라 풀린 뒤 늦은 DashEnd나 모아 둔 준비 신호가 나지 않는다.
        if(Time.deltaTime<=0||player.IsInputBlocked||delta.sqrMagnitude>4)
        { velocity=Vector2.zero; dashing=dash; charges=currentCharges; ready=skillReady; return; }
        Vector2 current=delta/Time.deltaTime;
        if(dash&&!dashing) PolishFeedback.Play(FeedbackCue.DashStart,position,current.normalized,playSound:false);
        if(!dash&&dashing) PolishFeedback.Play(FeedbackCue.DashEnd,position,velocity.normalized);
        if(!dash&&!dashing)
        {
            if(current.magnitude>.4f&&velocity.magnitude<.1f) PolishFeedback.Play(FeedbackCue.MoveStart,position,-current.normalized);
            if(current.magnitude<.1f&&velocity.magnitude>.4f) PolishFeedback.Play(FeedbackCue.MoveBrake,position,velocity.normalized);
            if(current.sqrMagnitude>1&&velocity.sqrMagnitude>1&&Vector2.Dot(current.normalized,velocity.normalized)<.4f) PolishFeedback.Play(FeedbackCue.MoveTurn,position,-velocity.normalized);
        }
        if(dash&&Time.time>nextTrail) { nextTrail=Time.time+PolishFeedback.Catalog.trailInterval; PolishFeedback.Play(FeedbackCue.DashTrail,position,-current.normalized); }
        if(currentCharges>charges) PolishFeedback.Play(FeedbackCue.DashReady,position,Vector2.up);
        charges=currentCharges;
        if(skillReady&&!ready) { PolishFeedback.Play(FeedbackCue.SkillReady,position,Vector2.up)?.FollowOrigin(transform); FeedbackOverlay.Instance?.Pulse(FeedbackCue.SkillReady,position); }
        ready=skillReady;
        if(Time.time>nextWater&&MapGenerator.Instance!=null)
        {
            nextWater=Time.time+PolishFeedback.Catalog.waterInterval;
            if(MapGenerator.Instance.TryGetNearbyWater(position,out var water)) PolishFeedback.Play(FeedbackCue.WaterRipple,water,Vector2.up);
        }
        velocity=current; dashing=dash;
    }
}
