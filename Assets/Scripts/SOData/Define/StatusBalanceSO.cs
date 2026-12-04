using UnityEngine;

/// <summary>전 유닛이 공유하는 상태이상 기본 수치. 개별 공격에 명시한 지속시간은 우선한다.</summary>
[CreateAssetMenu(fileName = "StatusBalance", menuName = "Necromancer/기획/상태이상 공통 설정")]
public sealed class StatusBalanceSO : ScriptableObject
{
    [Header("공통 지속시간")]
    [Min(0.01f), Tooltip("별도 시간이 없는 출혈·중독·비폭·취약의 지속시간(초)입니다. 공격이나 스킬에 명시한 시간은 그 설정을 따릅니다.")]
    public float defaultDuration = 5f;

    [Header("기절")]
    [Min(0.01f), Tooltip("공격에서 시간을 지정하지 않은 기절의 기본 지속시간(초)입니다.")]
    public float stunDuration = 1f;
    [Min(0.01f), Tooltip("일반 공격으로 부여하는 기절의 최소 시간(초)입니다. 보스 그로기처럼 제한을 우회하는 기절에는 적용하지 않습니다.")]
    public float stunMinDuration = 0.5f;
    [Min(0.01f), Tooltip("일반 공격으로 부여하는 기절의 최대 시간(초)입니다. 최소 시간보다 작게 입력하면 최소 시간으로 보정합니다.")]
    public float stunMaxDuration = 2f;
    [Min(0f), Tooltip("기절이 자연 종료된 뒤 다시 기절하지 않는 시간(초)입니다. 0이면 내성이 없습니다.")]
    public float stunImmunityDuration = 3f;

    [Header("빙결")]
    [Min(0.01f), Tooltip("공격에서 시간을 지정하지 않은 빙결의 기본 지속시간(초)입니다.")]
    public float freezeDuration = 2.5f;
    [Min(0f), Tooltip("피해로 빙결이 깨진 뒤 다시 얼지 않는 시간(초)입니다. 자연 종료에는 적용하지 않습니다.")]
    public float freezeImmunityDuration = 1f;
    [Min(0f), Tooltip("일반 빙결을 타격으로 해제할 때 추가되는 고정 피해입니다. 무기 전용 빙결 효과와는 별개입니다.")]
    public float freezeBreakDamage = 20f;

    [Header("출혈")]
    [Min(0f), Tooltip("출혈 틱 1회 피해 = 출혈을 건 공격자의 공격력(물리 증폭 포함) x 이 비율입니다. 0.1은 공격력의 10%입니다.\n" +
                      "걸리는 순간의 공격력을 기억하므로, 이후 공격력이 바뀌어도 이번 출혈의 틱 피해는 그대로입니다.")]
    public float bleedAtkRatio = 0.1f;
    [Min(0.01f), Tooltip("출혈 피해 사이의 간격(초)입니다. 초당 피해 = 틱 피해 / 이 값입니다.")]
    public float bleedTickInterval = 0.5f;
    [Min(0f), Tooltip("공격력을 알 수 없는 출처(디버그 키 등)가 출혈을 걸었을 때 쓰는 틱 피해입니다.")]
    public float bleedFallbackTickDamage = 2f;
    [Min(0f), Tooltip("출혈이 교대 진입 일격으로 터질 때의 즉시 피해 = 스택 x 공격력 x 이 값입니다. 0.3이면 10스택에 공격력의 3배입니다.\n" +
                      "방어력 무시, 치명타 없음, 취약 보너스를 받지 않습니다(약점 노출은 받습니다).")]
    public float bleedBurstAtkRatio = 0.3f;

    [Header("중독")]
    [Min(0f), Tooltip("중독이 한 번 발동할 때의 고정 피해입니다. 초당 피해는 이 값 / 중독 피해 간격입니다.")]
    public float poisonTickDamage = 5f;
    [Min(0.01f), Tooltip("중독 피해 사이의 간격(초)입니다. 작을수록 자주 피해를 주므로 초당 피해도 늘어납니다.")]
    public float poisonTickInterval = 1f;

    [Header("비폭")]
    [Min(1), Tooltip("이 스택에 도달하면 폭발하고 스택을 소모합니다.")]
    public int bloodPopThreshold = 10;
    [Min(0f), Tooltip("비폭이 자신과 주변 대상에게 주는 고정 피해입니다.")]
    public float bloodPopDamage = 20f;
    [Min(0.01f), Tooltip("비폭의 폭발 반지름(Unity 유닛)입니다. 표시 크기와 타격 범위를 함께 바꿉니다.")]
    public float bloodPopRadius = 2.5f;
    [Min(0f), Tooltip("비폭 폭발 전에 표시하는 예고 시간(초)입니다. 0이면 즉시 타격합니다.")]
    public float bloodPopFuse = 0.5f;
    [Min(0.01f), Tooltip("비폭 폭발의 타격 판정이 남는 시간(초)입니다.")]
    public float bloodPopHitDuration = 0.2f;

    [Header("취약")]
    [Min(0f), Tooltip("취약 상태에서 받는 물리 피해의 추가 비율입니다. 0.2는 +20%입니다. 다른 피해 유형에는 적용하지 않습니다.")]
    public float vulnerableDamageBonus = 0.2f;

    [Header("약점 노출 (취약이 터질 때)")]
    [Min(0.01f), Tooltip("취약이 교대 진입 일격으로 터진 뒤 '약점 노출'이 유지되는 시간(초)입니다. 약점 노출은 반응형이 아니라 다시 터지지 않습니다.")]
    public float exposeDuration = 3f;
    [Min(0f), Tooltip("약점 노출 중 받는 모든 피해의 증가 비율 = 터진 취약 스택 x 이 값입니다. 0.04면 10스택에 +40%입니다.")]
    public float exposeBonusPerStack = 0.04f;
    [Min(0), Tooltip("취약이 이 스택 이상일 때 터져야 약점 노출이 걸립니다. 0이면 '반응형 스택 상한'(가득 찼을 때만)입니다.\n" +
                    "모자라면 취약은 터져서 사라지기만 하고 약점 노출은 없습니다(26/12/04 피드백: 가득 찼을 때만).")]
    public int exposeMinStacks = 0;

    [Header("반응형 공통 (출혈·취약)")]
    [Min(1), Tooltip("반응형 상태이상(출혈·취약)이 쌓을 수 있는 최대 스택입니다. 지속시간이 끝나면 스택은 전부 사라집니다.")]
    public int reactiveStackCap = 10;
    [Min(0), Tooltip("반응형 상태이상을 거는 동작 1회(평타 1타·LShift 대시 1회·교대 때 나가는 대시 1회·진입 일격)가 쌓는 스택입니다. 한 동작이 여러 번 맞아도 대상마다 한 번만 쌓입니다.")]
    public int reactiveStacksPerAction = 1;
    [Min(0), Tooltip("우클릭 스킬 1회가 쌓는 스택입니다. 여러 번 때리는 스킬도 대상마다 한 번만 쌓입니다.")]
    public int reactiveStacksPerSkill = 2;
}
