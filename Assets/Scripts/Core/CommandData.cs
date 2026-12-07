using UnityEngine;

public enum CommandData
{
    [UnityEngine.InspectorName("해골 전사")] SkeletonWarrior = 0,
    [UnityEngine.InspectorName("해골 방패병")] SkeletonShieldbearer = 1,
    [UnityEngine.InspectorName("해골 궁수")] SkeletonArcher = 2,
    [UnityEngine.InspectorName("해골 사제")] SkeletonPriest = 3,
    [UnityEngine.InspectorName("해골 폭탄병")] SkeletonBomber = 4,
    [UnityEngine.InspectorName("해골 창병")] SkeletonSpearman = 5,
    [UnityEngine.InspectorName("해골 마법사")] SkeletonMagician = 6,
    [UnityEngine.InspectorName("해골 도적")] SkeletonThief = 7,
    [UnityEngine.InspectorName("없음")] None = 100
}


/// <summary>
/// 상태이상. 26/07/17 재설계 — 구 취약/스택 트리거 구조(SkillKeyword, DebuffType,
/// DebuffStackType, DebuffCategory)는 전부 폐기했다. 그 구조는 소환수 여러 마리가 각자
/// 다른 트리거에 응답하는 전제였는데 메인 소환수가 1개로 고정되면서 안 맞게 됐다.
///
/// 5종은 전부 '독립적으로 동시 존재'한다. 구 구조는 슬롯이 하나라 다른 걸 걸면 기존 게
/// 터지고 새 건 증발했는데, 그 규칙이 통째로 사라졌다.
///
/// 소환수 공격도 상태이상을 걸 수 있다(대쉬/피니셔/R 의 onHitStatus 필드).
/// DamageInfo.applyStatus 에 실려 CharacterHealth 명중 시 한 곳에서 부여된다. 유물/아이템도 같은 길.
/// </summary>
public enum StatusType
{
    [UnityEngine.InspectorName("기절")] Stun,      // 기절 — 행동 완전 불가. 피해 없음
    [UnityEngine.InspectorName("빙결")] Freeze,    // 빙결 — 행동 불가. 직접 피해를 맞으면 고정 피해 + 즉시 해제
    [UnityEngine.InspectorName("출혈")] Bleed,     // 출혈 — 건 공격자의 공격력 비례 틱 피해(물리 취급, 취약 적용). [26/11] 피격당 +고정 → 틱형으로 교체
    [UnityEngine.InspectorName("중독")] Poison,    // 중독 — 초당 고정 피해
    [UnityEngine.InspectorName("혈액 튀어오름")] BloodPop,  // 비폭 — 스택형. 임계치에 닿으면 자신과 주변에 폭발
    [UnityEngine.InspectorName("경직")] Hitstun,   // 경직 — 평타에 묻는 짧은 행동 불가. 기절과 '별개'로 둔 이유는
               // '기절 시간 증가' 같은 증감 요소가 여기에 묻지 않게 하기 위함이다.
    [UnityEngine.InspectorName("없음")] None = 6,  // 기존 직렬화 값 보존. 새 상태는 뒤에 추가한다.
    [UnityEngine.InspectorName("취약")] Vulnerable = 7, // 취약: 받는 물리 피해(출혈 틱 포함) +20%, 행동 제한 없음. 기사·용사 계열.
    [UnityEngine.InspectorName("약점 노출")] Exposed = 8, // 취약이 터진 뒤 남는 효과: 받는 모든 피해 +스택 x 비율. 반응형이 아니라 다시 터지지 않는다(26/12/04).
}

/// <summary>
/// 상태이상 규칙. 수치는 Resources/Settings/StatusBalance.asset 에서 공통 조절한다.
/// 에셋이 없는 테스트 환경에서는 기존 기본값을 사용한다.
/// </summary>
public static class StatusRules
{
    public static float BLOODPOP_HIT_DURATION => Mathf.Max(0.01f, Balance != null ? Balance.bloodPopHitDuration : 0.2f);
    public static float VULNERABLE_DAMAGE_BONUS => Mathf.Max(0f, Balance != null ? Balance.vulnerableDamageBonus : 0.2f);
    public const string BalanceResourcePath = "Settings/StatusBalance";
    private static StatusBalanceSO _balance;
    private static bool _balanceLoaded;
    private static StatusBalanceSO Balance
    {
        get
        {
            if (!_balanceLoaded)
            {
                _balance = Resources.Load<StatusBalanceSO>(BalanceResourcePath);
                _balanceLoaded = true;
                if (_balance == null) Debug.LogWarning("[StatusRules] 상태이상 공통 설정이 없어 기본값을 사용합니다: " + BalanceResourcePath);
            }
            return _balance;
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBalanceCache() { _balance = null; _balanceLoaded = false; }

    /// <summary>출혈·중독·비폭 기본 지속시간(초). 소스가 더 길게 명시할 수 있다. 재적중하면 갱신된다.</summary>
    public static float DURATION => Mathf.Max(0.01f, Balance != null ? Balance.defaultDuration : 5f);

    /// <summary>기절 기본 1초. 소스가 명시하면 0.5~2초로 clamp 된다.</summary>
    public static float STUN_DURATION => Mathf.Max(0.01f, Balance != null ? Balance.stunDuration : 1f);
    public static float STUN_MIN => Mathf.Max(0.01f, Balance != null ? Balance.stunMinDuration : 0.5f);
    public static float STUN_MAX => Mathf.Max(STUN_MIN, Balance != null ? Balance.stunMaxDuration : 2f);

    /// <summary>빙결 기본 2.5초. 재적중하면 갱신된다.</summary>
    public static float FREEZE_DURATION => Mathf.Max(0.01f, Balance != null ? Balance.freezeDuration : 2.5f);

    /// <summary>기절이 '자연 종료'된 뒤 다시 안 걸리는 내성 시간(초).</summary>
    public static float STUN_IMMUNITY => Mathf.Max(0f, Balance != null ? Balance.stunImmunityDuration : 3f);
    /// <summary>빙결이 '피해로 깨진' 뒤 다시 안 걸리는 내성 시간(초). 자연 만료엔 안 생긴다.</summary>
    public static float FREEZE_IMMUNITY => Mathf.Max(0f, Balance != null ? Balance.freezeImmunityDuration : 1f);

    /// <summary>타입별 기본 지속시간. duration 을 안 넘겼을(0 이하) 때 쓴다.</summary>
    public static float DefaultDuration(StatusType t)
        => t == StatusType.Stun ? STUN_DURATION
         : t == StatusType.Freeze ? FREEZE_DURATION
         : t == StatusType.Exposed ? EXPOSE_DURATION
         : DURATION;

    /// <summary>출혈 터짐 피해 = 스택 x 공격력 x 이 값.</summary>
    public static float BLEED_BURST_ATK_RATIO => Mathf.Max(0f, (Balance != null ? Balance.bleedBurstAtkRatio : 0.3f) + RunFoodModifiers.BleedBurstRatioBonus);   // + 야전식당 선호 음식(런 동안)
    /// <summary>약점 노출 지속시간(초).</summary>
    public static float EXPOSE_DURATION => Mathf.Max(0.01f, Balance != null ? Balance.exposeDuration : 3f);
    /// <summary>약점 노출 스택 1개당 받는 모든 피해 증가 비율.</summary>
    public static float EXPOSE_BONUS_PER_STACK => Mathf.Max(0f, (Balance != null ? Balance.exposeBonusPerStack : 0.04f) + RunFoodModifiers.ExposeBonusPerStackBonus);   // + 야전식당 선호 음식(런 동안)

    /// <summary>빙결이 깨질 때 터지는 고정 피해.</summary>
    public static float FREEZE_BREAK_DAMAGE => Mathf.Max(0f, Balance != null ? Balance.freezeBreakDamage : 20f);

    /// <summary>출혈 틱 피해 = 건 공격자의 공격력(물리 증폭 포함) x 이 비율. 걸리는 순간 값을 기억한다.</summary>
    public static float BLEED_ATK_RATIO => Mathf.Max(0f, Balance != null ? Balance.bleedAtkRatio : 0.1f);
    /// <summary>출혈 틱 주기(초).</summary>
    public static float BLEED_TICK_INTERVAL => Mathf.Max(0.01f, Balance != null ? Balance.bleedTickInterval : 0.5f);
    /// <summary>공격력을 모르는 출처가 건 출혈의 틱 피해.</summary>
    public static float BLEED_FALLBACK_TICK_DAMAGE => Mathf.Max(0f, Balance != null ? Balance.bleedFallbackTickDamage : 2f);

    /// <summary>틱 피해를 주는 상태이상의 틱 주기. 틱이 없으면 0.</summary>
    public static float TickInterval(StatusType t)
        => t == StatusType.Poison ? POISON_TICK_INTERVAL
         : t == StatusType.Bleed ? BLEED_TICK_INTERVAL
         : 0f;

    /// <summary>중독 틱 피해와 주기(초).</summary>
    public static float POISON_TICK_DAMAGE => Mathf.Max(0f, Balance != null ? Balance.poisonTickDamage : 5f);
    public static float POISON_TICK_INTERVAL => Mathf.Max(0.01f, Balance != null ? Balance.poisonTickInterval : 1f);

    /// <summary>비폭: 이 스택에 닿으면 터지고 스택이 0 으로 돌아간다.</summary>
    public static int BLOODPOP_THRESHOLD => Mathf.Max(1, Balance != null ? Balance.bloodPopThreshold : 10);
    public static float BLOODPOP_DAMAGE => Mathf.Max(0f, Balance != null ? Balance.bloodPopDamage : 20f);
    public static float BLOODPOP_RADIUS => Mathf.Max(0.01f, Balance != null ? Balance.bloodPopRadius : 2.5f);
    /// <summary>폭발 예고 시간(초). 보이긴 하되 못 피할 정도.</summary>
    public static float BLOODPOP_FUSE => Mathf.Max(0f, Balance != null ? Balance.bloodPopFuse : 0.5f);

    /// <summary>
    /// 슈퍼아머가 막는 상태이상인가. 슈퍼아머 = 강인함이라, 있는 동안은 이동 방해 계열이
    /// 통째로 씹힌다(밀치기 포함). 씹힌 CC 는 저장되지 않는다 — 깨진 뒤 다시 걸어야 한다.
    /// 출혈/중독/비폭은 이동을 방해하지 않으므로 그대로 통과한다.
    /// </summary>
    public static bool BlockedBySuperArmor(StatusType t)
        => t == StatusType.Stun || t == StatusType.Freeze;

    /// <summary>행동을 막는 상태이상인가.</summary>
    public static bool PreventsAction(StatusType t)
        => t == StatusType.Stun || t == StatusType.Freeze || t == StatusType.Hitstun;

    /// <summary>스택을 쌓는 상태이상인가(비폭: 임계치에서 자동 폭발). 반응형 스택은 IsReactive 가 따로 다룬다.</summary>
    public static bool IsStacking(StatusType t) => t == StatusType.BloodPop;

    /// <summary>
    /// 반응형 상태이상인가(26/12/04 회의). 교대 진입 일격으로만 터지고, 깔기 경로(평타 현현·대시·우클릭)에서는 공존하며 스택만 쌓는다.
    /// 지금은 출혈·취약 두 가지다. 기절·경직·빙결·비폭·중독은 반응에 참여하지 않는다.
    /// </summary>
    public static bool IsReactive(StatusType t)
    {
        // 목록 하나에서 판정한다. 배열 foreach 라 타격·HUD 프레임마다 할당이 없다(IReadOnlyList 로 바꾸면 할당이 생긴다).
        foreach (var r in ReactiveTypes) if (r == t) return true;
        return false;
    }
    /// <summary>
    /// 반응형 상태이상 목록이자 터짐 처리 순서(CharacterStatus.TriggerReaction). 출혈이 먼저 터지므로
    /// 출혈 터짐은 같은 일격으로 생기는 약점 노출(취약 터짐)을 받지 않는다. 순서를 바꾸면 출혈 터짐 피해가 오르는 밸런스 변경이다.
    /// </summary>
    public static readonly StatusType[] ReactiveTypes = { StatusType.Bleed, StatusType.Vulnerable };

    /// <summary>반응형 스택 상한. 지속시간이 끝나면 스택은 전부 사라진다.</summary>
    public static int REACTIVE_STACK_CAP => Mathf.Max(1, Balance != null ? Balance.reactiveStackCap : 10);
    /// <summary>반응형 상태이상을 거는 동작 1회의 스택(평타 1타·대시 1회·진입 일격).</summary>
    public static int REACTIVE_STACKS_PER_ACTION => Mathf.Max(0, Balance != null ? Balance.reactiveStacksPerAction : 1);
    /// <summary>우클릭 스킬 1회의 스택.</summary>
    public static int REACTIVE_STACKS_PER_SKILL => Mathf.Max(0, Balance != null ? Balance.reactiveStacksPerSkill : 2);
    /// <summary>
    /// 걸리는 '순간' 팝업 텍스트를 띄우는 상태이상인가.
    ///
    /// 경직(Hitstun)은 절대 넣지 말 것 — 평타 한 대마다 묻으므로 화면이 텍스트로 덮인다.
    /// 비폭(BloodPop)도 없다. 걸릴 때가 아니라 10스택에서 '터질 때' DetonateBloodPop 이 따로 띄운다.
    /// 지금은 빙결만 띄운다. 다른 상태이상도 알리고 싶으면 여기에 || 로 한 줄 붙이면 되고,
    /// 라벨과 색은 StatusEffectPalette 항목이 들고 있으므로 이 파일은 더 안 건드려도 된다.
    /// </summary>
    public static bool AnnouncesOnApply(StatusType t)
        => t == StatusType.Freeze || t == StatusType.Bleed || t == StatusType.Vulnerable;

}

