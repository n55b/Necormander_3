using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 아이템 등급. 4티어가 제일 흔하고 1티어가 제일 좋다(숫자가 작을수록 강함).
/// 값을 명시적으로 박아둔다 — 에셋이 이 숫자를 직렬화하므로 순서를 바꾸면 조용히 등급이 밀린다.
///
/// [주의] 기존 ItemRarity(Common~Legendary)와 섞지 말 것. 그쪽은 Common 이 0 이라 여기와 순서가
/// 정반대다. 아이템 시스템은 장비(EquipmentSO)와 완전히 별개라 등급 체계도 따로 둔다.
/// </summary>
public enum ItemTier
{
    [UnityEngine.InspectorName("등급 1")] Tier1 = 1,
    [UnityEngine.InspectorName("등급 2")] Tier2 = 2,
    [UnityEngine.InspectorName("등급 3")] Tier3 = 3,
    [UnityEngine.InspectorName("등급 4")] Tier4 = 4,
}

/// <summary>
/// 티어에서 자동으로 유도되는 값들(가격/색/표기). 아이템 에셋마다 적지 않는 이유는
/// 아이템이 늘어나면 개별 값이 전부 어긋나기 때문이다.
/// 가격 · 방 보상 등장 비중은 밸런싱 값이라 상점 데이터(ShopRegistrySO.itemTierPrice / itemTierRewardWeight)에 있다.
/// </summary>
public static class ItemTierRules
{
    // 인덱스 = 티어 번호. [0] 은 안 쓰는 자리. 상점 데이터를 못 찾을 때(실행 중인 GameManager 가 없을 때)만 쓰는 기본표.
    // ponytail: Shop Registry 기본값과 같은 사본. 값은 Shop Registry 에서 고치고 이 표는 대체용으로만 둔다.
    private static readonly int[] PRICE  = { 0, 600, 400, 200, 100 };

    private static readonly Color[] COLOR =
    {
        Color.white,
        new Color(1.00f, 0.62f, 0.20f), // 1티어 — 주황
        new Color(0.72f, 0.45f, 0.95f), // 2티어 — 보라
        new Color(0.35f, 0.66f, 1.00f), // 3티어 — 파랑
        new Color(0.75f, 0.75f, 0.75f), // 4티어 — 회색
    };

    private static int Index(ItemTier t) => Mathf.Clamp((int)t, 1, 4);

    /// <summary>상점 구매가(골드). 상점 데이터(ShopRegistrySO.ItemPrice)를 읽는다.</summary>
    public static int Price(ItemTier t)
    {
        var data = GameManager.Instance != null ? GameManager.Instance.dataManager : null;
        var shop = data != null ? data.SHOP_REGISTRY : null;
        return shop != null ? shop.ItemPrice(t) : PRICE[Index(t)];
    }

    /// <summary>UI 테두리/텍스트 색. (메서드 이름을 Color 로 두면 UnityEngine.Color 타입을 가려서 컴파일이 깨진다.)</summary>
    public static Color TierColor(ItemTier t) => COLOR[Index(t)];

    /// <summary>"3티어" 같은 표기.</summary>
    public static string Label(ItemTier t) => $"{Index(t)}티어";
}

/// <summary>주머니에 소지하는 아이템 한 종류. 장비와 별개이며 효과/최대 중첩은 에셋에서 조절한다.</summary>
[CreateAssetMenu(fileName = "Item", menuName = "Necromancer/Item/Item")]
public class ItemSO : ScriptableObject
{
    [Header("표시")]
    public string itemName;
    [TextArea] public string description;
    [Tooltip("상점 카드에만 표시할 짧은 설명. 비우면 description 을 그대로 쓴다.\n" +
             "카드 폭이 좁아 긴 설명이 가격과 겹칠 때만 채운다(보상 카드, 주머니, 능력창은 description 사용).")]
    [TextArea] public string shopDescription;
    [Tooltip("비어 있으면 바닥 픽업 프리팹의 기존 기본 아이콘을 사용한다.")]
    public Sprite icon;

    [Header("등급")]
    [Tooltip("가격(상점 데이터의 등급별 가격)과 등급 색이 여기서 자동으로 나온다.")]
    public ItemTier tier = ItemTier.Tier4;
    [Min(-1), Tooltip("상점 가격을 직접 정한다. -1이면 등급 가격(상점 데이터의 등급별 가격)을 쓴다.")]
    public int priceOverride = -1;

    [Header("중첩")]
    [Min(1), Tooltip("같은 아이템의 최대 보유 수. 주머니 종류/칸 수에는 제한이 없다.")]
    public int maxStack = 1;
    public int MaxStack => Mathf.Max(1, maxStack);

    [Tooltip("상점·방 보상에서 무작위로 등장할 수 있는 아이템. 기본 지급 전용 아이템은 끈다.")]
    public bool availableAsReward = true;

    [Tooltip("다른 시스템이 써서 없애는 소모품(식권). 능력치 효과·태그 집계에 들지 않는다.")]
    public bool consumable;

    [Tooltip("함께 가질 수 없는 묶음 이름(26/12/09). 이름이 같은 다른 아이템을 가지고 있으면 이 아이템을 얻을 수 없고, 보상·상점에도 나오지 않는다. 비우면 제한 없음.")]
    public string exclusiveGroup = "";

    [Header("효과")]
    [Tooltip("주머니에 들어 있는 동안 적용되는 효과들. 인스펙터에서 + 로 종류를 골라 추가한다.")]
    [SerializeReference] public List<ItemEffect> effects = new List<ItemEffect>();

    [Header("세이브 호환")]
    [Tooltip("세이브는 아이템을 에셋 이름으로 저장한다. DATA 굽기가 새 콘텐츠의 옛 키(content_<id>)를 여기 남긴다.")]
    [WorkshopReadOnly] public string[] formerAssetNames = new string[0];

    /// <summary>표기용 이름. itemName 이 비면 에셋 이름으로 폴백.</summary>
    public string DisplayName => string.IsNullOrEmpty(itemName) ? name : itemName;

    private void OnValidate() => ProjectParameters.IssueKeys(this, effects);

    public int Price => priceOverride >= 0 ? priceOverride : ItemTierRules.Price(tier);
    public Color TierColor => ItemTierRules.TierColor(tier);

    /// <summary>툴팁 본문. 등급 표기를 설명 앞에 붙인다.</summary>
    public string TooltipBody => $"[{ItemTierRules.Label(tier)}]\n{description}";

    /// <summary>상점 카드 본문. shopDescription 이 있으면 그것을, 없으면 description 을 쓴다.</summary>
    public string ShopBody => $"[{ItemTierRules.Label(tier)}]\n{(string.IsNullOrEmpty(shopDescription) ? description : shopDescription)}";

    /// <summary>
    /// 주머니 UI 의 효과 문구(개당 / 현재 총 / 1개 더 획득 시). 효과 한 줄씩.
    /// 문구는 각 효과의 '표시 문구'(displayText)에서 오고, 비어 있으면 효과 종류별 자동 문구를 쓴다.
    /// 기획자는 제작실 > 게임 콘텐츠 > 아이템에서 고친다.
    /// </summary>
    public string EffectSummary(int count)
    {
        var lines = new List<string>();
        if (effects != null) foreach (var effect in effects)
        {
            if (effect == null) continue;
            string line = effect.Describe(count);
            lines.Add(string.IsNullOrEmpty(line) ? description : line);
        }
        return string.Join("\n", lines);
    }
}
