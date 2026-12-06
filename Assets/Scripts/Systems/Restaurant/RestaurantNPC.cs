using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// 던전 식당의 요리사. F로 말을 걸면 메뉴 창(상점 창 ShopPopupUI를 IShopVendor로 재사용)이 열린다.
/// 쪽 두 개: 일반 메뉴(주먹밥 + 일반 메뉴 칸 + 특산 메뉴로) · 특산 메뉴(특산 칸 또는 'OO 필요' 실루엣 + 재료 팔기 + 일반 메뉴로).
/// 카드 5장이 한 화면이라 넘김 카드로 쪽을 바꾼다. 해금할 특산 레시피가 있으면 머리 위에 '!'가 뜨고, 말을 걸면 해금 대사가 먼저 나온다
/// (메뉴는 말을 걸어야만 열리므로 '주문 UI를 열어도 해금 대사가 먼저'도 이 길 하나로 지킨다).
/// </summary>
public class RestaurantNPC : NPCBase, IShopVendor
{
    private enum Page { Normal, Special }
    private sealed class SellIngredient { public SpecialIngredientSO ingredient; }

    private static readonly Color MarkColor = new Color(1f, 0.85f, 0.25f, 1f);
    private static readonly Color UnlockColor = new Color(1f, 0.78f, 0.45f, 1f);
    private Page _page = Page.Normal;
    private readonly List<ShopOffer> _stock = new List<ShopOffer>();
    private TextMeshPro _mark;

    public override string InteractionPrompt => RestaurantRun.PendingUnlocks().Any() ? "F : 요리사에게 말 걸기" : "F : 메뉴 보기";
    public IReadOnlyList<ShopOffer> Stock { get { Rebuild(); return _stock; } }
    public string Title => (RestaurantData.Rules != null && !string.IsNullOrWhiteSpace(RestaurantData.Rules.cookName) ? RestaurantData.Rules.cookName + " · " : "")
        + (_page == Page.Special ? "특산 메뉴" : "야전식당");
    public int Balance => InventoryManager.Instance != null ? InventoryManager.Instance.GOLD : 0;
    public string BalanceText(int balance)
    {
        string text = $"보유 골드  <color=#{ColorUtility.ToHtmlStringRGB(ShopPopupUI.GoldColor)}>{balance:N0} G</color>";
        int tickets = RestaurantRun.HeldTickets();
        return tickets > 0 ? text + $"  식권 {tickets}" : text;
    }
    public Component Owner => this;
    /// <summary>해금 대기 표시('!')가 켜져 있나(검사·HUD).</summary>
    public bool MarkShown => _mark != null && _mark.gameObject.activeSelf;

    private void Start()
    {
        BuildMark();
        RestaurantRun.Changed += RefreshMark;
        RestaurantMeta.Changed += RefreshMark;
        RefreshMark();
    }
    private void OnDestroy()
    {
        RestaurantRun.Changed -= RefreshMark;
        RestaurantMeta.Changed -= RefreshMark;
    }

    /// <summary>식당 방에 들어왔다(RestaurantRoomEvent). 해금 대기 표시를 다시 본다.</summary>
    public void OnRoomEntered() => RefreshMark();

    // 머리 위 '!'(월드 TMP, PixelText). 몸 그림과 같은 정렬 층에서 앞에 그린다.
    private void BuildMark()
    {
        if (_mark != null) return;
        var go = new GameObject("해금 표시");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 1.9f, 0f);
        _mark = go.AddComponent<TextMeshPro>();
        _mark.text = "!";
        _mark.color = MarkColor;
        _mark.alignment = TextAlignmentOptions.Center;
        _mark.rectTransform.sizeDelta = new Vector2(1f, 1f);
        PixelText.Configure(_mark, 16);
        var body = GetComponent<SpriteRenderer>();
        var renderer = _mark.GetComponent<MeshRenderer>();
        if (body != null && renderer != null) { renderer.sortingLayerID = body.sortingLayerID; renderer.sortingOrder = body.sortingOrder + 50; }
        go.SetActive(false);
    }
    private void RefreshMark()
    {
        if (_mark != null) _mark.gameObject.SetActive(RestaurantRun.PendingUnlocks().Any());
    }

    public override bool Interact(GameObject interactor)
    {
        var pending = RestaurantRun.PendingUnlocks().ToList();
        if (pending.Count > 0) return UnlockAndOpen(pending);
        _page = Page.Normal;
        return ShopPopupUI.Open(this);
    }

    // 해금(재료는 쓰지 않는다) → 이번 방문 메뉴에 올림 → 해금 대사 → 특산 메뉴 쪽으로 연다.
    private bool UnlockAndOpen(List<FoodSO> pending)
    {
        foreach (var special in pending)
        {
            RestaurantMeta.UnlockSpecial(special);
            RestaurantRun.AddToSpecialMenu(special);
        }
        RefreshMark();
        FloatingTextManager.ShowOnPlayer("특산 레시피 해금: " + string.Join(", ", pending.Select(f => f.DisplayName)), UnlockColor);
        string dialogue = pending.Select(f => f.unlockDialogue).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
        void Open() { if (this == null) return; _page = Page.Special; ShopPopupUI.Open(this); }
        if (dialogue != null && DialogueUI.Instance != null && !DialogueUI.Instance.IsPlaying) DialogueUI.Instance.Play(dialogue, Open);
        else Open();
        return true;
    }

    public bool TryPurchase(ShopOffer offer)
    {
        if (offer == null || !_stock.Contains(offer) || offer.locked) return false;
        switch (offer.payload)
        {
            case FoodSO food:
                if (RestaurantRun.Eat(food) != null) return false;
                PolishFeedback.Play(FeedbackCue.Purchase, transform.position, Vector2.up);
                return true;
            case Page page:
                _page = page;
                return true;
            case SellIngredient sell:
                int price = RestaurantData.SellPrice(sell.ingredient);
                if (!RestaurantRun.TakeIngredient(sell.ingredient)) return false;
                InventoryManager.Instance?.GainGold(price);
                return true;
        }
        return false;
    }

    // 지금 쪽의 카드를 다시 만든다(먹을 때마다 가격·식권·잠금이 바뀐다).
    private void Rebuild()
    {
        _stock.Clear();
        var rules = RestaurantData.Rules;
        if (rules == null) return;
        if (_page == Page.Normal)
        {
            if (rules.fixedFood != null && !rules.fixedFood.onHold) _stock.Add(FoodOffer(rules.fixedFood));
            foreach (var food in RestaurantRun.NormalMenu()) _stock.Add(FoodOffer(food));
            _stock.Add(SpecialPageOffer());
            return;
        }
        var specials = RestaurantRun.SpecialMenu();
        if (specials.Count > 0) foreach (var food in specials) _stock.Add(FoodOffer(food));
        else foreach (var food in RestaurantRun.SpecialSilhouettes()) _stock.Add(Silhouette(food));
        var held = RestaurantRun.Ingredients().FirstOrDefault();
        if (held.ingredient != null) _stock.Add(SellOffer(held.ingredient, held.count));
        var back = new ShopOffer("◀ 일반 메뉴", "주먹밥과 일반 메뉴로 돌아갑니다.", null, 0, Page.Normal) { priceText = "", buyText = "보기" };
        _stock.Add(back);
    }

    private ShopOffer FoodOffer(FoodSO food)
    {
        var rules = RestaurantData.Rules;
        var how = RestaurantRun.HowToOrder(food, out string reason);
        string body = RestaurantText.Describe(food, RestaurantMeta.StarsOf(food.ResearchRecipe), RestaurantPreference.IsDiscovered);
        if (food.kind == FoodKind.Special && food.ingredient != null) body += "\n재료: " + food.ingredient.DisplayName + " 1개 (보유 " + RestaurantRun.IngredientCount(food.ingredient) + ")";
        var offer = new ShopOffer(food.DisplayName, body, food.icon, how == RestaurantRun.OrderKind.Ticket ? 0 : rules.PriceOf(food), food);
        if (how == RestaurantRun.OrderKind.Ticket) { offer.priceText = "식권 1장"; offer.buyText = "식권 주문"; }
        else if (how == RestaurantRun.OrderKind.Gold) offer.buyText = "주문";
        else { offer.locked = true; offer.lockedText = reason ?? "주문 불가"; }
        return offer;
    }

    private ShopOffer SpecialPageOffer()
    {
        var held = RestaurantRun.Ingredients().ToList();
        string body = held.Count > 0
            ? "보유 재료: " + string.Join(", ", held.Select(h => h.ingredient.DisplayName + " " + h.count + "개")) + "\n특산 요리는 골드로만 주문합니다."
            : "특산 재료가 없습니다. 엘리트를 처치하면 그 스테이지의 재료를 얻습니다.";
        return new ShopOffer("특산 메뉴 ▶", body, null, 0, Page.Special) { priceText = held.Count > 0 ? "재료 " + held.Sum(h => h.count) : "", buyText = "보기" };
    }

    // 재료가 없을 때: 해금한 요리는 이름, 힌트만 있는 요리는 연결 레시피로 짐작하게 한다.
    private static ShopOffer Silhouette(FoodSO food)
    {
        bool unlocked = RestaurantMeta.IsRecipeUnlocked(food);
        string need = (food.ingredient != null ? food.ingredient.DisplayName : "특산 재료") + " 필요";
        string title = unlocked ? food.DisplayName : "??? " + (food.linkedRecipe != null ? "(" + food.linkedRecipe.DisplayName + " 계열)" : "");
        string body = unlocked ? RestaurantText.Describe(food, RestaurantMeta.StarsOf(food.ResearchRecipe), RestaurantPreference.IsDiscovered)
            : "아직 모르는 특산 레시피입니다.\n" + need.Replace(" 필요", "") + "를 들고 요리사에게 말을 걸면 배울 수 있습니다.";
        return new ShopOffer(title, body, unlocked ? food.icon : null, 0, null) { priceText = "", locked = true, lockedText = need };
    }

    private static ShopOffer SellOffer(SpecialIngredientSO ingredient, int count)
    {
        int price = RestaurantData.SellPrice(ingredient);
        string body = (string.IsNullOrWhiteSpace(ingredient.description) ? "" : ingredient.description + "\n") +
            $"요리사가 1개를 {price} G에 삽니다(보유 {count}개). 특산 요리로 먹는 쪽이 늘 이득입니다.";
        return new ShopOffer(ingredient.DisplayName + " 팔기", body, ingredient.icon, 0, new SellIngredient { ingredient = ingredient }) { priceText = "+" + price + " G", buyText = "팔기" };
    }
}
