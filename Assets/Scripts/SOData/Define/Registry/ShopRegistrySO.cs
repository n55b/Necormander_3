using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 게임 내 상점에서 등장할 수 있는 모든 아이템 풀을 관리하는 레지스트리입니다.
/// 상점은 주머니 아이템만 판다. 장비는 강화 상점에서 강화로만 얻는다.
/// 경제 수치(방 클리어 골드, 아이템 등급별 가격 · 방 보상 등장 비중)도 여기 둔다 — 코드를 고치지 않고 데이터에서 밸런싱한다.
/// 런타임은 DataManager.SHOP_REGISTRY 로 읽고, 제작실에서는 게임 콘텐츠 > 모든 수치 > Shop Registry 에서 고친다.
/// (젬 시스템 은퇴와 함께 gemPool 을 내렸다 — Legacy/History/Docs/GEM_LEGACY.md 참조.)
/// </summary>
[CreateAssetMenu(fileName = "ShopRegistry", menuName = "Necromancer/Registry/ShopRegistry")]
public class ShopRegistrySO : ScriptableObject
{
    [Header("상점에 등장할 아이템 목록(주머니)")]
    [Tooltip("가격은 아래 '아이템 등급별 가격'에서 등급으로 정해지므로 아이템마다 적을 게 없다.\n" +
             "구매하면 바로 주머니에 들어간다. 중첩 한도면 골드를 내기 전에 구매가 막히고, 주머니가 없을 때만 바닥에 떨어진다.")]
    public List<ItemSO> itemPool = new List<ItemSO>();

    // 칸 순서 = 등급 순서. [0] = 1등급 … [3] = 4등급.
    [Header("주머니 아이템 등급별 (칸 0 = 1등급 … 칸 3 = 4등급)")]
    [Tooltip("상점 구매가(골드). 칸 0 = 1등급 … 칸 3 = 4등급. 아이템마다 적지 않고 등급으로 정한다.")]
    public int[] itemTierPrice = { 600, 400, 200, 100 };
    [Tooltip("방 보상(일반 방 · 엘리트 · 증강 아이템 보상)으로 아이템이 떨어질 때, 이 등급 아이템 '한 개'가 뽑힐 상대 비중. 칸 0 = 1등급 … 칸 3 = 4등급.\n" +
             "모두 같으면 후보 아이템마다 같은 확률(기본 1,1,1,1). 예: 4등급만 3 으로 올리면 4등급 아이템 하나가 다른 아이템보다 3배 잘 나온다.\n" +
             "0 이면 그 등급은 방 보상으로 안 나온다. 상점 진열에는 영향이 없다.")]
    public int[] itemTierRewardWeight = { 1, 1, 1, 1 };

    // 강화는 전용 상점(Room_ShopEnhance)의 EnhanceShopNPC 에게 F 로만 한다.
    // 일반 상점에 소모성 강화 카드를 같이 진열하던 건 걷어냈다(역할 중복 + 그쪽이 고정가라 더 쌌음).
    // 그래서 남은 두 값은 전부 강화 상점 전용이다.
    [Header("장비 강화 (강화 상점 전용)")]
    [Tooltip("0강에서 1강으로 올릴 때의 가격(골드).")]
    public int enhanceCost = 250;
    [Tooltip("현재 강화레벨 1당 이만큼 비싸진다. 예: 250 + 25/레벨 → 250 / 275 / 300 / 325 / 350.\n" +
             "강화 상점은 재고가 없어서 골드가 유일한 제동장치라 여기서 곡선을 잡는다.")]
    public int enhanceCostPerLevel = 25;

    [Header("방 클리어 보상")]
    [Tooltip("일반 방 · 증강 방을 깼을 때 기본으로 주는 골드. 증강 '골드' 보상은 이 값에 추가분을 더해 주고, " +
             "증강 카드 문구('N 골드 획득', '일반 방과 동일: N골드 + 아이템 1개')도 이 값으로 계산된다.")]
    public int normalClearGold = 200;

    /// <summary>강화 레벨 level에서 다음 강화로 올리는 가격(골드). 강화 상점(EnhanceShopNPC)과 제작실 장비 요약이 이 식 하나를 쓴다.</summary>
    public int EnhanceCost(int level) => enhanceCost + level * enhanceCostPerLevel;

    /// <summary>아이템 등급의 상점 구매가(골드).</summary>
    public int ItemPrice(ItemTier tier) => ByTier(itemTierPrice, tier);

    /// <summary>방 보상으로 뽑힐 상대 비중(아이템 한 개당). 0 이면 방 보상에서 빠진다.</summary>
    public int ItemRewardWeight(ItemTier tier) => ByTier(itemTierRewardWeight, tier);

    private static int ByTier(int[] values, ItemTier tier)
    {
        int i = Mathf.Clamp((int)tier, 1, 4) - 1;
        return values != null && i < values.Length ? Mathf.Max(0, values[i]) : 0;
    }

    // 인스펙터에서 칸 수를 바꿔도 등급 4칸을 유지한다(남는 칸은 버리고 모자란 칸은 0).
    private void OnValidate()
    {
        if (itemTierPrice == null || itemTierPrice.Length != 4) System.Array.Resize(ref itemTierPrice, 4);
        if (itemTierRewardWeight == null || itemTierRewardWeight.Length != 4) System.Array.Resize(ref itemTierRewardWeight, 4);
    }
}
