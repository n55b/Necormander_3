using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 던전 식당의 요리사. F로 말을 걸면 메뉴 창(상점 창 ShopPopupUI를 IShopVendor로 재사용)이 열린다.
/// 쪽 두 개: 일반 메뉴(주먹밥 + 일반 메뉴 칸) · 특산 메뉴(특산 칸 + 재료 팔기). 카드 5장이 한 화면이라 넘김 카드로 쪽을 바꾼다.
/// </summary>
public class RestaurantNPC : NPCBase, IShopVendor
{
    private enum Page { Normal, Special }
    private Page _page = Page.Normal;
    private readonly List<ShopOffer> _stock = new List<ShopOffer>();

    public override string InteractionPrompt => "F : 메뉴 보기";
    public IReadOnlyList<ShopOffer> Stock { get { Rebuild(); return _stock; } }
    public string Title => RestaurantData.Rules != null && !string.IsNullOrWhiteSpace(RestaurantData.Rules.cookName) ? RestaurantData.Rules.cookName + " · 야전식당" : "야전식당";
    public int Balance => InventoryManager.Instance != null ? InventoryManager.Instance.GOLD : 0;
    public string BalanceText(int balance)
    {
        string text = $"보유 골드  <color=#{ColorUtility.ToHtmlStringRGB(ShopPopupUI.GoldColor)}>{balance:N0} G</color>";
        int tickets = RestaurantRun.HeldTickets();
        return tickets > 0 ? text + $"  식권 {tickets}" : text;
    }
    public Component Owner => this;

    /// <summary>식당 방에 들어왔다(RestaurantRoomEvent). 해금 대기 표시 등을 갱신한다.</summary>
    public void OnRoomEntered() { }

    public override bool Interact(GameObject interactor)
    {
        _page = Page.Normal;
        return ShopPopupUI.Open(this);
    }

    public bool TryPurchase(ShopOffer offer)
    {
        if (offer == null || !_stock.Contains(offer) || offer.locked) return false;
        switch (offer.payload)
        {
            case FoodSO food:
                string failure = RestaurantRun.Eat(food);
                if (failure != null) return false;
                PolishFeedback.Play(FeedbackCue.Purchase, transform.position, Vector2.up);
                return true;
            case Page page:
                _page = page;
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
        }
    }

    private ShopOffer FoodOffer(FoodSO food)
    {
        var rules = RestaurantData.Rules;
        var how = RestaurantRun.HowToOrder(food, out string reason);
        var offer = new ShopOffer(food.DisplayName, RestaurantText.Describe(food, RestaurantMeta.StarsOf(food.ResearchRecipe)), food.icon,
            how == RestaurantRun.OrderKind.Ticket ? 0 : rules.PriceOf(food), food);
        if (how == RestaurantRun.OrderKind.Ticket) { offer.priceText = "식권 1장"; offer.buyText = "식권 주문"; }
        else if (how == RestaurantRun.OrderKind.Gold) offer.buyText = "주문";
        else { offer.locked = true; offer.lockedText = reason ?? "주문 불가"; }
        return offer;
    }
}
