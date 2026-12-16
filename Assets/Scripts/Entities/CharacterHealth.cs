using UnityEngine;
using System;
using AstroNuts.Monsters;


/// <summary>
/// 유닛의 체력 관리와 데미지 계산, 사망 처리를 담당하는 컴포넌트입니다.
/// </summary>
public class CharacterHealth : MonoBehaviour, IDamageable
{
    private CharacterStat _stat;
    private CharacterStatus _status;
    // Init 에서 한 번 찾는다(매 피격 계층 탐색을 피함). CharacterStat.Setup 은 프리팹 생성 뒤 Awake·InitializeStats 에서 부르므로 부모가 이미 정해져 있다.
    private BaseEntity _entity;
    private PlayerController _player;
    private MonsterDeathHandler _deathHandler;
    private bool IsPlayer => _stat != null && _stat.IsPlayer;
    private SpriteRenderer hitBody;

    internal SpriteRenderer HitBody
    {
        get
        {
            if (hitBody != null) return hitBody;
            var depth = WorldDepthOrder.FindParticipant(transform);
            if (depth != null) hitBody = depth.Renderer != null ? depth.Renderer : depth.GetComponent<SpriteRenderer>();
            if (hitBody == null && GetComponentInParent<BaseEntity>() is { } actor)
                hitBody = actor.SpriteRenderer != null ? actor.SpriteRenderer : actor.GetComponentInChildren<SpriteRenderer>(true);
            if (hitBody == null && GetComponentInParent<PlayerController>() is { } player)
                hitBody = player.transform.Find("Body")?.GetComponent<SpriteRenderer>();
            return hitBody;
        }
    }

    [SerializeField] private float curHP;
    [SerializeField] private bool isDead = false;
    [SerializeField] private bool invincible = false;

    public event Action<float> OnDamageTaken;
    /// <summary>피격 '시도'. 사망·무적·회피 관문보다 먼저 울린다(보스 카운터 게이지). 실제로 깎인 피해는 DamageEventBus.OnDamageReceived 다.</summary>
    public event Action<DamageInfo> OnIncomingDamage;
    public event Action OnHeal;
    /// <summary>최대 체력 제한까지 적용한 실제 회복량. 체력 변경 후 HUD 갱신 전에 알린다.</summary>
    public event Action<float> OnHealthRestored;
    public event Action UpdateHPBar;
    public event Action OnDeath;
    public event Func<CharacterHealth, bool> OnBeforeDeath; // 부활/페이즈 전환 시 사망 취소용

    public float CurHP => curHP;
    public float MaxHP => (_stat != null) ? _stat.MAXHP : 0f; // 최대 체력 정보 노출
    /// <summary>이 유닛의 스탯. 데미지 훅에서 "이 대상이 적인가"를 물어보려고 노출한다(ItemPouch 등).
    /// GetComponent 를 매 피해마다 돌리는 걸 피하려는 목적이니, 쓰기는 Init 을 통해서만 한다.</summary>
    public CharacterStat Stat => _stat;
    public bool IsDead => isDead;
    internal RoomFinalBlow Encounter { get; set; }

    private void OnDestroy()
    {
        Encounter?.Leave();
        Encounter = null;
    }
    /// <summary>무적 여부. 대입은 기본 칸(invincible)만 바꾸고, AddInvulnerable 로 건 소유자 잠금은 풀지 않는다.</summary>
    public bool Invincible
    {
        get => invincible || (_invulnerableOwners != null && _invulnerableOwners.Count > 0);
        set => invincible = value;
    }

    // 피격 깜빡임과 대쉬처럼 구간이 겹치는 무적은 소유자별로 건다. 같은 소유자를 다시 걸어도 한 번만 센다.
    private System.Collections.Generic.HashSet<object> _invulnerableOwners;
    public void AddInvulnerable(object owner) => (_invulnerableOwners ??= new System.Collections.Generic.HashSet<object>()).Add(owner);
    public void RemoveInvulnerable(object owner) => _invulnerableOwners?.Remove(owner);

    /// <summary>피해 숫자 팝업(양, 속성, 종류, 치명타). 회피는 0·Miss, 보호막 흡수는 흡수량·Shield, 피격 무효는 0·Block 으로 따로 울린다.</summary>
    public event Action<int, DamageType, DamagePopupKind, bool> TakeDamageEvent;
    public event Action<float> TakeHealEvent;

    public void Init(CharacterStat stat, CharacterStatus status)
    {
        _stat = stat;
        _status = status;
        _entity = GetComponentInParent<BaseEntity>();
        _player = GetComponentInParent<PlayerController>();
        var body = _entity != null ? _entity.gameObject : gameObject;
        _deathHandler = body.TryGetComponent(out MonsterDeathHandler handler) ? handler : null;
        curHP = _stat.MAXHP;
        isDead = false;
    }

    /// <summary>
    /// 갈래가 안 붙은(None) 피해를 공격자를 보고 자동 분류한다.
    ///  · 적 공격 → 등급(EnemyMinionDataSO.tier)   · 플레이어 공격 → 스킬
    /// 평타/대쉬/디버프/함정은 소스에서 명시 태그되므로 여기로 안 온다.
    /// </summary>
    public static DamageCategory ResolveCategoryFromAttacker(GameObject attacker)
    {
        if (attacker == null) return DamageCategory.None;

        // 플레이어 진영을 먼저 걸러낸다 — 플레이어에게도 CharacterStatus 가 붙어 있어서,
        // 등급부터 보면 플레이어 피해가 적 갈래로 새어 들어간다.
        if (attacker.layer == Layers.Player || attacker.layer == Layers.PlayerDash) return DamageCategory.Skill;

        // 적의 피해 갈래는 CharacterStatus의 등급(EnemyTier)에서 결정한다.
        var status = ResolveStatus(attacker);
        if (status != null)
        {
            if (status.Tier == EnemyTier.Boss) return DamageCategory.EnemyBoss;
            if (status.Tier == EnemyTier.Elite) return DamageCategory.EnemyElite;
        }

        if (attacker.layer == Layers.Enemy) return DamageCategory.EnemyMinion;

        return DamageCategory.None;
    }

    /// <summary>
    /// 공격자 오브젝트에서 CharacterStatus 를 찾는다. 적 프리팹은 스탯 3종을 루트가 아니라 자식
    /// 'CharacterStatStuff' 에 달고 있는데 공격자로 넘어오는 건 루트라서, GetComponentInParent
    /// 하나만으로는 <b>항상 null</b> 이었다 — 등급 판정이 죽어 있던 진짜 이유가 이것이다.
    /// 자기 → 부모 → 자식 순서의 공용 조회(SkillCombatUtil.Find)로 찾는다. 비활성 자식까지 본다.
    /// </summary>
    private static CharacterStatus ResolveStatus(GameObject attacker)
        => SkillCombatUtil.Find<CharacterStatus>(attacker.transform, includeInactive: true);

    /// <summary>공격자 오브젝트의 CharacterStat. 위 ResolveStatus 와 같은 이유로 자식까지 본다
    /// (루트만 보면 플레이어·적 모두 null 이라 명중/회피 판정과 공격 스탯이 통째로 빠졌다).</summary>
    private static CharacterStat ResolveStat(GameObject attacker)
        => SkillCombatUtil.Find<CharacterStat>(attacker.transform, includeInactive: true);

    /// <summary>
    /// 이 피해의 '공격 스탯' 주인을 찾는다 — 크리 확률/피해량, 물리·마법 증폭이 여기서 나온다.
    /// 보통은 공격자(또는 그 부모)의 CharacterStat 이지만, 미니언 스킬은 시전자(caster)가
    /// 필드에 스탯 없는 임시 오브젝트라 못 찾는다. 그럴 땐 플레이어 진영 피해에 한해
    /// 플레이어 스탯을 빌린다 — ATK 를 플레이어에서 빌리는 소환수 설계와 같은 이유다.
    /// </summary>
    // resolved: 회피 판정 앞에서 info.attacker 로 찾은 스탯. 피해 계산 전 훅(OnBeforeDamageCalculated)은 공격자를 바꾸지 않는다.
    private CharacterStat ResolveAttackerStat(DamageInfo info, CharacterStat resolved)
    {
        if (resolved != null) return resolved;
        if (DamageRules.IsPlayerSourced(info.category)
            && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            return GameManager.Instance.PLAYERCONTROLLER.Stat;
        return null;
    }

    /// <summary>피해의 유일한 입구(IDamageable). 사망·무적·회피로 끝나면 false — 히트박스는 이때 적중 콜백과 타격 이펙트를 생략한다.
    /// 사망 취소(페이즈 전환)는 관문을 지난 타격이라 true 다.</summary>
    public bool TakeDamage(DamageInfo info)
    {
        bool reached = false, deathCancelled = false;
        try
        {
            if (!ApplyHit(ref info, ref reached)) return false;
        }
        finally
        {
            // 구독자(피해 이벤트·UI·아이템 효과)가 예외를 내도 체력 0 대상은 반드시 죽는다. 안 그러면
            // isDead=false 인 0 HP 적이 남아 방이 영영 클리어되지 않는다. 예외 자체는 그대로 위로 올라가 로그에 남는다.
            // reached: 무적·회피·이미 죽음으로 돌아간 피해는 예전처럼 사망 판정을 다시 돌리지 않는다.
            if (reached && curHP <= 0f && !isDead) deathCancelled = !ResolveDeath(info);
        }
        if (deathCancelled) return true; // 페이즈 전환 등으로 죽음을 회피함(예전처럼 HP바 갱신 없이 돌아간다)
        UpdateHPBar?.Invoke(); // HPBar 업데이트
        return true;
    }

    // ── 피격 무효(아이템 '발동: 피격 무효', 26/12/05) ──────────────────────────────
    // 남은 횟수만큼, 실제로 맞는 피해 1번을 통째로 무효로 한다(피해·경직·넉백·상태이상 모두). '막음'을 띄우고 1 줄어든다.
    // 회피(MISS)·무적으로 끝난 접촉에는 쓰지 않고(그 전에 끝난다), 상태이상 피해(갈래 디버프: 중독·출혈 틱, 빙결 해제, 터짐, 비폭)에도 쓰지 않는다.
    private int hitBlocks;
    public int HitBlocks => hitBlocks;
    public void SetHitBlocks(int count) => hitBlocks = Mathf.Clamp(count, 0, HitBlockCap);
    /// <summary>남아 있을 수 있는 피격 무효의 최대 횟수(26/12/09). 아이템 목숨 모드에서 1로 묶는다(ItemPouch). 바꾸면 남은 횟수도 그 안으로 자른다.</summary>
    public int HitBlockCap { get => hitBlockCap; set { hitBlockCap = Mathf.Max(0, value); if (hitBlocks > hitBlockCap) hitBlocks = hitBlockCap; } }
    private int hitBlockCap = int.MaxValue;
    /// <summary>실제로 맞는 피해를 통째로 막을지 정한다(true = 막음). 아이템 목숨(ItemPouch)이 플레이어에 건다. 피격 무효 다음에 묻는다.</summary>
    public Func<DamageInfo, bool> HitGuard;
    public static bool ConsumesHitBlock(DamageInfo info)
        => info.amount > 0f && info.category != DamageCategory.Debuff && info.category != DamageCategory.EnemyDebuff;

    /// <summary>사망 판정 전까지의 피격 처리. 무적·회피·이미 죽음이면 false. 관문을 지나면 reached 를 켠다
    /// (뒤에서 구독자가 예외를 내도 TakeDamage 의 finally 가 사망을 마무리하도록).</summary>
    private bool ApplyHit(ref DamageInfo info, ref bool reached)
    {
        // 갈래가 안 붙은 피해는 공격자를 보고 자동 분류(적 티어 / 플레이어=스킬).
        if (info.category == DamageCategory.None)
            info.category = ResolveCategoryFromAttacker(info.attacker);

        OnIncomingDamage?.Invoke(info);

        if (isDead || Invincible) return false;

        // 회피 / 명중 판정 (평타인 경우에만 적용)
        // 기본값(적중률 1, 회피 0)이면 명중률 1.0 이라 Random.value(<1.0)가 절대 못 넘는다 = 무조건 명중.
        // 예전엔 '빗나갈 확률 <= Random.value' 라 회피 0% 여도 0.0 이 뜨면 빗나갔다. 뒤집으면서 같이 해결됨.
        // 공격자 스탯은 한 타격에 한 번 찾아 회피와 피해 계산이 같이 쓴다.
        var attackerStat = info.attacker != null ? ResolveStat(info.attacker) : null;
        if ((info.category == DamageCategory.BasicAttack || DamageRules.IsEnemyTier(info.category)) && info.attacker != null)
        {
            if (attackerStat != null && _stat != null)
            {
                float hitChance = attackerStat.ACCURACY - _stat.EVASION;
                if (UnityEngine.Random.value >= hitChance)
                {
                    // 회피 성공
                    TakeDamageEvent?.Invoke(0, info.type, DamagePopupKind.Miss, false);
                    DamageEventBus.TriggerEvasionOccurred(this, attackerStat);
                    return false;
                }
                // else (명중 성공) 시 아래의 데미지 파이프라인으로 계속 진행됨
            }
        }

        // [피격 무효] 회피·무적을 지나 실제로 맞는 순간, 상태이상 피해가 아니면 1회를 쓰고 이 피격을 통째로 무효로 한다.
        // 무효된 피격은 맞지 않은 것이라 false(적중 콜백 없음)이고 reached 도 켜지 않는다.
        if (hitBlocks > 0 && ConsumesHitBlock(info))
        {
            hitBlocks--;
            TakeDamageEvent?.Invoke(0, info.type, DamagePopupKind.Block, false); // 막음: 보호막 색·스타일의 '막음'
            return false;
        }

        // [아이템 목숨·죽음 유예 등, 26/12/09] 실제로 맞는 순간 피해를 통째로 막을지 묻는다. 막으면 피격 무효와 같다(맞지 않은 것).
        if (HitGuard != null && info.amount > 0f && HitGuard(info))
        {
            // 상태이상 틱은 '막음' 글자를 띄우지 않는다(틱마다 뜨면 시끄럽다).
            if (info.category != DamageCategory.Debuff && info.category != DamageCategory.EnemyDebuff)
                TakeDamageEvent?.Invoke(0, info.type, DamagePopupKind.Block, false);   // 피격 무효와 같은 '막음'(26/12/10 병합 뒤 맞춤)
            return false;
        }

        reached = true;

        // 슈퍼아머 여부는 '깎기 전'에 읽는다. 이 순서가 중요하다 —
        // 예전엔 깎은 뒤에 읽어서, 슈퍼아머를 부순 바로 그 일격이 넉백/경직까지 같이 넣었다.
        // (게이지가 0이 되는 순간 _hasSuperArmor 가 false 로 바뀌므로)
        // 슈퍼아머는 '부서지기 전까지' 막아주는 것이니, 부순 타격 자체는 아직 막혀야 한다.
        bool hasSuperArmor = (_status != null && _status.HasSuperArmor);

        // 슈퍼아머 게이지 차감 처리
        if (hasSuperArmor && info.superArmorDamage > 0f)
        {
            _status.DamageSuperArmor(info.superArmorDamage);
        }

        // 경직(Hitstun) 및 넉백(Knockback) 처리
        if ((info.causesHitstun || info.knockbackForce > 0f) && !hasSuperArmor)
        {
            var rootEntity = _entity;
            if (rootEntity != null)
            {
                if (info.causesHitstun)
                {
                    rootEntity.CancelAttack();
                    // Status(디버프)에 Hitstunned 등을 0.2초 정도 추가해 경직을 줄 수도 있습니다.
                    if (_status != null)
                    {
                        _status.ApplyStatus(StatusType.Hitstun, 0.2f); // 0.2초 경직
                    }
                }

                if (info.knockbackForce > 0f && info.attacker != null)
                    rootEntity.ApplyKnockback(KnockbackFrom(info, rootEntity));
            }
        }

        // [적중 감속] 회피·슈퍼아머 판정 뒤, 피해 계산 앞. 값은 공격자가 싣는다(적 평타 = EnemyMinionDataSO.onHitSlow, X16-5a).
        // 예전엔 여기서 공격자 브레인이 사자탈 패턴인지 매 타격 검사해, 다른 패턴으로 복제한 적은 감속을 잃었다.
        if (info.slowDuration > 0f && _status != null)
            _status.ApplySlow("EnemyHitSlow", info.slowReduction, info.slowDuration);

        float incomingDamage = CalculateIncomingDamage(ref info, attackerStat, out bool isCritical, out var attackStat);
        if (incomingDamage > 0f)
            DamageEventBus.TriggerAttackHitResolved(this, attackStat, info, isCritical);

        // [방어] 먼저 적용하고 남은 피해를 쉴드가 흡수한다(26/12 X16-1e). 쉴드는 '임시 체력'이라 방어구 안쪽에 있다 —
        // 예전엔 쉴드가 방어 전 원피해를 먹어서 DEF 가 쉴드를 전혀 지켜 주지 못했다.
        // Fixed(고정 피해)·상태이상 피해는 방어만 무시하고(IgnoresDefense) 쉴드는 그대로 막힌다.
        float finalDamage = DamageRules.ApplyDefense(incomingDamage, info, _stat != null ? _stat.DEF : 0f);
        float dealtShield = 0f, hpBeforeHit = Mathf.Max(0f, curHP);   // 실제로 준 피해(OnDamageDealt, 26/12/09)

        // [쉴드] 적용. 팝업은 방어 뒤 실제 흡수량이다.
        if (_status != null && _status.TotalShield > 0)
        {
            float absorbed = _status.ConsumeShield(finalDamage);
            finalDamage -= absorbed;
            dealtShield = absorbed;
            if (absorbed > 0) OnDamageTaken?.Invoke(0f);
            // 쉴드 데미지 별개로 표시
            TakeDamageEvent?.Invoke((int)absorbed, info.type, DamagePopupKind.Shield, false);
        }

        // [최종 데미지 및 체력 차감]
        if (finalDamage > 0)
        {
            if (finalDamage > 0f && !hasSuperArmor && DamageRules.IsEnemyTier(info.category) &&
                info.category != DamageCategory.EnemyDebuff && _player != null)
            {
                var player = _player;
                Vector2? from = info.hitFrom ?? (info.attacker != null ? (Vector2?)info.attacker.transform.position : null);
                if (from.HasValue && player.ReactToHit((Vector2)player.transform.position - from.Value))
                    _status?.ApplyStatus(StatusType.Hitstun, .245f);
            }
            curHP -= finalDamage;
            OnDamageTaken?.Invoke(finalDamage);
            DamageEventBus.TriggerDamageDealt(this, info, dealtShield + Mathf.Min(finalDamage, hpBeforeHit), dealtShield);
            dealtShield = -1f;   // 이미 발행함

            // popupText 는 출처 이름(DPS 측정·로그)이라 팝업 종류를 바꾸지 않는다(X26-3).
            TakeDamageEvent?.Invoke((int)finalDamage, info.type, info.feedbackComboFinish ? DamagePopupKind.Combo : DamagePopupKind.Hit, isCritical);

            // 상태이상 반응: 직접 피해가 빙결을 깬다(+빙결 파쇄 고정 피해). 판정은 DamageRules.BreaksFreeze 하나가 쥔다.
            // 상태이상 피해는 여기 못 들어온다 — 파쇄 자해 피해가 다시 파쇄를 부르는 재귀를 막는다.
            // curHP>0: 이 타격에 죽은 대상은 깨지 않는다. 깨면 파쇄 자해(공격자 없음)가 먼저 죽여 막타의 공격자·방향을 잃는다.
            if (_status != null && curHP > 0f && DamageRules.BreaksFreeze(info))
            {
                _status.OnDirectDamageTaken();
            }

            // 실제 데미지 피격 후 이벤트 트리거
            DamageEventBus.TriggerDamageReceived(this, info);

            // 연출 신호. '지금 맞았다'를 아는 건 여기뿐이라 여기서 쏜다. 듣는 쪽(카메라/체력바)이 알아서 반응한다.
            // 플레이어 판정은 CharacterStat.IsPlayer 하나다(PlayerController 부모 = 플레이어). 이 오브젝트의 태그·레이어는 보지 않는다 —
            // CharacterHealth 는 자식 CharacterStatStuff 에 붙어 있다.
            if (IsPlayer)
                Signal.Fire(ShakeSignal.플레이어피격);
            else if (info.attacker != null && info.attacker.CompareTag("Player"))
                Signal.Fire(ShakeSignal.적피격);
        }

        // 체력은 그대로고 보호막만 깎인 타격도 준 피해다.
        if (dealtShield > 0f) DamageEventBus.TriggerDamageDealt(this, info, dealtShield, dealtShield);

        // [상태이상 부여] 소환수 대쉬/피니셔/R 이 onHitStatus 를 DamageInfo.applyStatus 로 실어 보내면 여기서 건다.
        // ⚠ 반드시 위 데미지 반응(OnDirectDamageTaken) '뒤'다 — 앞에 두면 방금 건 빙결을 같은 타격이 곧바로
        // 깨버린다(적용 히트가 자기 빙결을 산산조각). 여기 오면: 이전 타격의 빙결은 위에서 정상 shatter 되고,
        // 이번에 새로 거는 빙결만 남는다. 슈퍼아머는 이동방해 CC(기절/빙결) 차단, 출혈/중독은 통과.
        // curHP>0: 이 타격에 죽은 대상은 안 건다. 내성 중이면 ApplyStatus 내부에서 씹힌다.
        // [반응] 교대 진입 일격: 피해 → 다른 반응형 전부 터짐 → 아래에서 진입 소환수의 상태이상 부여(26/12/04). 전사(상태이상 없음)는 아무것도 안 터뜨린다.
        if (info.triggersReaction && _status != null && curHP > 0f)
        {
            float reactionPower = attackStat != null ? attackStat.ATK * (1f + attackStat.PHYS_AMP) : 0f;
            _status.TriggerReaction(info.applyStatus ?? StatusType.None, reactionPower, info.attacker);
        }

        if (info.applyStatus.HasValue && _status != null && curHP > 0f)
        {
            StatusType st = info.applyStatus.Value;
            if (st != StatusType.None && !(hasSuperArmor && StatusRules.BlockedBySuperArmor(st)))
            {
                // 출혈은 공격자의 공격력(물리 증폭 포함)을 기억한다. 미니언 스킬은 플레이어 스탯을 빌린다(ResolveAttackerStat).
                float power = attackStat != null ? attackStat.ATK * (1f + attackStat.PHYS_AMP) : 0f;
                // 반응형(출혈·취약)은 동작 번호로 묶어 스택을 쌓는다. 비폭 등 다른 상태이상은 예전처럼 1씩.
                int stacks = StatusRules.IsReactive(st) ? info.ReactiveStacks : 1;
                _status.ApplyStatus(st, info.statusDuration, stacks, power: power, actionId: info.statusActionId);
            }
        }

        return true;
    }

    /// <summary>[사망] 체크 뒤의 처리. OnBeforeDeath 가 취소하면 false.
    /// 순서: OnEntityDied(역병 전이·장비가 아직 등록된 대상을 본다) → Die → OnDeath.</summary>
    private bool ResolveDeath(DamageInfo info)
    {
        // 멀티캐스트 Func<bool>은 마지막 구독자 값만 돌려준다. 모든 구독자에게 묻고 하나라도 취소하면 살린다.
        if (OnBeforeDeath != null)
        {
            bool cancelled = false;
            foreach (Func<CharacterHealth, bool> handler in OnBeforeDeath.GetInvocationList())
                cancelled |= handler(this);
            if (cancelled) return false;
        }
        try
        {
            // 사망 직전 이벤트
            DamageEventBus.TriggerEntityDied(this, info);
        }
        finally { Die(info); }
        return true;
    }

    /// <summary>넉백 벡터. 플레이어 평타는 밀착할수록 세게 민다(카메라 설정의 접촉 반경·보너스).</summary>
    private Vector2 KnockbackFrom(DamageInfo info, BaseEntity rootEntity)
    {
        // 실린 방향(소환수 대쉬)이 있으면 그쪽, 없으면 공격자 → 대상 방사형.
        Vector2 dir = info.knockbackDir ?? (Vector2)(transform.position - info.attacker.transform.position).normalized;
        float force = info.knockbackForce;
        if (info.playerBasicAttack != null && info.attacker.TryGetComponent<MeleeCombatController>(out var melee))
        {
            var settings = CameraSettingsSO.Instance;
            var shape = rootEntity.GetComponent<Collider2D>();
            Vector2 origin = info.attacker.transform.position;
            float gap = Vector2.Distance(origin, shape != null ? shape.ClosestPoint(origin) : (Vector2)transform.position);
            float radius = settings != null ? settings.singleEnemyContactRadius : .42f;
            if (radius > 0f) force *= 1f + (settings != null ? settings.contactKnockbackBonus : .15f) * Mathf.Clamp01(1f - gap / radius);
            if (dir.sqrMagnitude < .0001f) dir = melee.CurrentAttackDir;
        }
        return dir * force;
    }

    private float CalculateIncomingDamage(ref DamageInfo info, CharacterStat attackerStat, out bool isCritical, out CharacterStat attacker)
    {
        DamageEventBus.TriggerBeforeDamageCalculated(this, ref info);
        attacker = ResolveAttackerStat(info, attackerStat);
        return DamageRules.CalculateBeforeDefense(info, attacker,
            _status != null && _status.HasStatus(StatusType.Vulnerable), out isCritical,
            _status != null ? _status.ExposedDamageBonus : 0f);
    }

    public void Heal(float amount)
    {
        if (isDead) return;

        float oldHP = curHP;

        curHP = Mathf.Min(curHP + amount, _stat.MAXHP);
        // 글자·섬광·소리는 실제로 오른 만큼만, 오르지 않았으면(만피) 아무것도 내지 않는다.
        if (curHP > oldHP)
        {
            float restored = curHP - oldHP;
            PolishFeedback.Play(FeedbackCue.Heal,transform.position,Vector2.up)?.FollowOrigin(transform);
            OnHealthRestored?.Invoke(restored);
            TakeHealEvent?.Invoke(restored); // 힐 텍스트 띄우기
            OnHeal?.Invoke();
        }
        UpdateHPBar?.Invoke(); // HPBar 업데이트
    }

    private void Die(DamageInfo hit)
    {
        if (isDead) return; // 중복 실행 방지
        isDead = true;

        // [비폭] 사망 시 최우선 발동. 분열체는 여기서 자식을 등록한다.
        // finally: 구독자가 예외를 내도 아래 정리(방 처치 집계·사체 처리·게임오버)는 반드시 돈다.
        try { OnDeath?.Invoke(); }
        finally { FinishDeath(hit); }
    }

    private void FinishDeath(DamageInfo hit)
    {
        // 죽은 순간 활성 목록에서 뺀다. Destroy(사체 연출 ~1초)를 기다리면 '전투 중' 장비·교대 게이지 빛·
        // 소환수 회피가 시체를 산 적으로 본다. OnEntityDied(역병 전이)는 이보다 먼저라 아직 등록된 대상을 본다.
        if (_status != null) _status.Unregister();
        BaseEntity rootEntity = _entity;
        if (Encounter != null)
        {
            Vector2 point = HitBody != null ? (Vector2)HitBody.bounds.center : (Vector2)transform.position;
            Vector2 from = hit.hitFrom ?? (hit.attacker != null ? (Vector2)hit.attacker.transform.position : point - Vector2.up);
            Encounter.Killed(point, point - from, rootEntity != null && rootEntity.MinionData != null && rootEntity.MinionData.tier == EnemyTier.Boss);
            Encounter = null;
        }
        bool isPlayer = IsPlayer;

        if (!isPlayer)
        {
            GameObject targetObj = rootEntity != null ? rootEntity.gameObject : gameObject;
            if (_deathHandler != null)
            {
                _deathHandler.Die(); // 죽음 애니메이션 재생 후 알아서 제거됨
            }
            else
            {
                Destroy(targetObj); // MonsterDeathHandler가 없는 오브젝트는 기존처럼 즉시 제거
            }
        }

        if(isPlayer)
        {
            GameManager.Instance.Gameover(); // 플레이어 사망 처리 (리스폰 등)
        }
    }

    public void ResetHP()
    {
        curHP = _stat.MAXHP;
        isDead = false;
    }

    public void SetHP(float hp)
    {
        curHP = Mathf.Clamp(hp, 0f, _stat != null ? _stat.MAXHP : hp);
        isDead = curHP <= 0f;
        UpdateHPBar?.Invoke();
    }

}
