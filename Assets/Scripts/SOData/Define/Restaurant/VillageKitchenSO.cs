using UnityEngine;

/// <summary>마을 요리사: 금화로 메뉴 늘리기·연구(★)와 금화 정산 규칙. 시작 레시피는 요리마다 '처음부터 해금' 칸이다.</summary>
[CreateAssetMenu(fileName = "VillageKitchen", menuName = "Necromancer/식당/마을 성장")]
public sealed class VillageKitchenSO : ScriptableObject
{
    [Header("메뉴 늘리기")]
    [Min(1), Tooltip("요리사가 보여 주는 후보 수(그중 하나를 고른다). 남은 레시피가 적으면 그만큼만 나온다.")]
    public int expandCandidates = 3;
    [Min(0), Tooltip("첫 메뉴 늘리기 비용(금화).")]
    public int expandBaseCost = 100;
    [Min(1f), Tooltip("메뉴를 하나 늘릴 때마다 비용에 곱하는 값. 비용 = 기본 × 이 값^(늘린 횟수).")]
    public float expandCostGrowth = 1.5f;

    [Header("연구")]
    [Min(0), Tooltip("★1 → ★2 연구 비용(금화).")]
    public int researchBaseCost = 80;
    [Min(1f), Tooltip("★가 하나 오를 때마다 비용에 곱하는 값. 비용 = 기본 × 이 값^(지금 ★ − 1).")]
    public float researchCostGrowth = 1.6f;
    [Min(1), Tooltip("최대 ★. 해금하면 ★1이다.")]
    public int maxStars = 3;
    [Min(0f), Tooltip("★가 하나 오를 때마다 버프 수치에 더하는 비율. 0.2 = ★2는 +20%, ★3은 +40%. 연결된 특산 요리에도 적용된다.")]
    public float buffBonusPerStar = 0.2f;

    [Header("금화 정산")]
    [Range(0f, 1f), Tooltip("런이 끝날 때 남은 골드를 금화로 바꾸는 비율. 0.1 = 골드 10당 금화 1.")]
    public float goldToCoinRatio = 0.1f;
    [Min(0), Tooltip("엘리트 1마리 처치당 금화.")]
    public int eliteCoins = 5;
    [Min(0), Tooltip("스테이지 보스 처치당 금화.")]
    public int bossCoins = 30;
    [Tooltip("죽어서 끝난 런도 정산한다. 끄면 보스를 잡고 끝난 런만 정산한다.")]
    public bool settleOnDeath = true;

    public int ExpandCost(int expandedCount) => Mathf.RoundToInt(expandBaseCost * Mathf.Pow(expandCostGrowth, Mathf.Max(0, expandedCount)));
    public int ResearchCost(int currentStars) => Mathf.RoundToInt(researchBaseCost * Mathf.Pow(researchCostGrowth, Mathf.Max(0, currentStars - 1)));
    public float BuffScale(int stars) => 1f + buffBonusPerStar * Mathf.Max(0, stars - 1);
}
