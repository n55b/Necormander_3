using UnityEngine;

/// <summary>
/// 상점 창 카드 하나. 던전 상점은 보상 후보(RewardCandidate)로 만들고,
/// 식당 메뉴·마을 요리사처럼 후보가 없는 판매자는 제목·설명·아이콘·가격·payload를 직접 준다.
/// </summary>
public class ShopOffer
{
    public readonly RewardCandidate candidate;
    public bool Purchased { get; internal set; }

    // 후보 없는 카드(IShopVendor가 해석하는 값). payload는 판매자가 구매를 처리할 때 읽는다(요리·쪽 넘김 등).
    public readonly object payload;
    private readonly string customTitle, customDescription;
    private readonly Sprite customIcon;
    private readonly int customPrice;
    private readonly bool custom;   // 후보 없이 만든 카드(RewardCandidate는 구조체라 null로 가를 수 없다)
    /// <summary>가격 칸 문구. null이면 "N G".</summary>
    public string priceText;
    /// <summary>살 수 있을 때 버튼 문구. null이면 "구매".</summary>
    public string buyText;
    /// <summary>잔액이 모자랄 때 버튼 문구. null이면 '골드 부족'(마을 요리사는 페소).</summary>
    public string poorText;
    /// <summary>잠긴 카드(누를 수 없음)와 그 버튼 문구.</summary>
    public bool locked;
    public string lockedText;

    public ShopOffer(RewardCandidate candidate) { this.candidate = candidate; }

    public ShopOffer(string title, string description, Sprite icon, int price, object payload)
    {
        custom = true; customTitle = title; customDescription = description; customIcon = icon; customPrice = price; this.payload = payload;
    }

    public int Price => custom ? customPrice : candidate.goldAmount;
    public Sprite Icon => custom ? customIcon : candidate.displayData != null ? candidate.displayData.icon : null;
    public bool IsValid => custom ? customPrice >= 0 : candidate.rawData != null && candidate.goldAmount >= 0;

    public string GetTitle() => custom ? customTitle : TitleOf(candidate);
    public string GetDescription() => custom ? customDescription : DescriptionOf(candidate);

    public static string TitleOf(RewardCandidate c)
    {
        if (c.rawData is ItemSO so) return so.DisplayName;
        var d = c.displayData;
        if (d == null) return "";
        if (d.localizedItemName != null && !d.localizedItemName.IsEmpty) return d.localizedItemName.GetLocalizedString();
        return d.itemName;
    }

    public static string DescriptionOf(RewardCandidate c)
    {
        if (c.rawData is ItemSO so) return so.ShopBody;
        if (c.rawData is MinionDataSO minion) return MainMinionSelectionUI.Describe(minion);
        var d = c.displayData;
        if (d == null) return "";
        if (d.localizedDescription != null && !d.localizedDescription.IsEmpty) return d.localizedDescription.GetLocalizedString();
        return d.description;
    }
}
