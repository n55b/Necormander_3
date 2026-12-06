using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 상점 창(ShopPopupUI)을 여는 판매자. 던전 상점(ShopNPC), 야전식당 요리사(RestaurantNPC), 마을 요리사(VillageKitchenNPC)가 같은 창을 쓴다.
/// 구매가 성공하면 창이 Stock을 다시 읽으므로, 사고 나서 카드가 바뀌는 판매자(식사·쪽 넘김)는 Stock에서 새 카드를 돌려주면 된다.
/// </summary>
public interface IShopVendor
{
    IReadOnlyList<ShopOffer> Stock { get; }
    bool TryPurchase(ShopOffer offer);
    /// <summary>창 제목. null이면 프리팹 제목(상점).</summary>
    string Title { get; }
    /// <summary>카드의 '살 수 있나'를 가르는 잔액(골드, 마을은 페소).</summary>
    int Balance { get; }
    /// <summary>위쪽 잔액 줄. null이면 '보유 골드'.</summary>
    string BalanceText(int balance);
    /// <summary>판매자 오브젝트(창을 닫을 때 그 방의 상점 방문을 끝낸다).</summary>
    Component Owner { get; }
}
