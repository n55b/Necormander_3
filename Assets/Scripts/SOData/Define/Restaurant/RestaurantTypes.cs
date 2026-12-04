using UnityEngine;

/// <summary>야전식당(26/12/04 노션 「야전식당」) 공통 열거형. 이름은 세이브·DATA 값이라 바꾸지 않는다.</summary>
public enum FoodKind
{
    [InspectorName("고정")] Fixed = 0,     // 야전 주먹밥: 회복만, 버프 없음, 항상 메뉴에 있다
    [InspectorName("일반")] Normal = 1,    // 마을에서 해금하는 레시피. 일반 메뉴 칸에 무작위로 나온다
    [InspectorName("특산")] Special = 2,   // 특산 재료가 있어야 열리는 요리. 골드로만 산다
}

/// <summary>요리 스타일. 소환수 선호 판정에 쓴다(서양 = 기사·용사, 동양 = 무사·장수, 구이 = 전사).</summary>
public enum FoodStyle
{
    [InspectorName("없음")] None = 0,
    [InspectorName("서양")] Western = 1,
    [InspectorName("동양")] Eastern = 2,
    [InspectorName("구이")] Grill = 3,
}

/// <summary>빌드 태그. 특산 요리는 먹는 동안 이 태그를 +N개 가진 것으로 친다(아이템의 '태그 1개당' 효과용, 상한 있음).</summary>
public enum BuildTag
{
    [InspectorName("없음")] None = 0,
    [InspectorName("치명")] Crit = 1,
    [InspectorName("방어")] Defense = 2,
    [InspectorName("회피")] Evasion = 3,
    [InspectorName("기동")] Mobility = 4,
    [InspectorName("상태이상")] Status = 5,
    [InspectorName("소환수")] Minion = 6,
    [InspectorName("탐험")] Explore = 7,
}

/// <summary>
/// 소환수 형태 하나의 선호 음식과 고유 강화(회의록 결정 8). 진화 형태마다 한 줄이다.
/// 보정은 원본 SO를 고치지 않고 런 동안만 더한다(RunFoodModifiers).
/// </summary>
[System.Serializable]
public class MinionFoodPreference
{
    [HideInInspector, WorkshopKey] public string id;
    [Tooltip("이 선호를 가진 소환수 형태(진화 형태 기준).")]
    public MainMinionDataSO minion;
    [Tooltip("좋아하는 요리 스타일. 이 스타일의 요리를 이 소환수를 데리고 먹으면 고유 강화가 다음 식사 전까지 붙는다.")]
    public FoodStyle style = FoodStyle.None;
    [Min(0f), Tooltip("소환수 피해(자동 공격·대시·우클릭 스킬) 증가 비율. 0.3 = +30%.")]
    public float damageBonus = 0.2f;
    [Range(0f, 1f), Tooltip("현현 효과(평타 상태이상) 확률 증가. 0.2 = +20%p. 대시 부여는 확률이 없어(항상) 영향이 없다.")]
    public float infusionChanceBonus = 0f;
    [Min(0f), Tooltip("출혈 지속시간 증가(초). 먹는 동안 모든 출혈에 적용된다.")]
    public float bleedDurationBonus = 0f;
    [Min(0f), Tooltip("출혈 터짐 계수 증가. 0.06이면 0.3 → 0.36.")]
    public float bleedBurstRatioBonus = 0f;
    [Min(0f), Tooltip("약점 노출 스택당 피해 증가 비율의 증가. 0.01이면 4% → 5%. 약점 노출은 취약이 가득 찼을 때만 걸린다.")]
    public float exposeBonusPerStackBonus = 0f;
    [TextArea(1, 2), Tooltip("처음 먹었을 때 소환수 머리 위에 뜨는 반응 문구.")]
    public string reactionText = "♥";
}
