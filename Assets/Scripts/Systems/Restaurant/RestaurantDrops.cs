using UnityEngine;

/// <summary>야전식당 드랍: 식권(방 클리어 낮은 확률)과 특산 재료(엘리트·스테이지 보스, 5단계).</summary>
public static class RestaurantDrops
{
    /// <summary>일반·증강 방 클리어 때 식권을 확률로 바닥에 떨어뜨린다. 주머니가 가득 찼으면(최대 보유) 굴리지 않는다.</summary>
    public static bool TryDropTicket(Vector3 position)
    {
        var rules = RestaurantData.Rules;
        var ticket = rules != null ? rules.mealTicket : null;
        if (ticket == null || rules.ticketRewardChance <= 0f) return false;
        if (ItemPouch.Instance != null && !ItemPouch.Instance.CanAdd(ticket)) return false;
        if (Random.value >= rules.ticketRewardChance) return false;
        return GroundItem.Drop(ticket, position) != null;
    }

    public static void Drop(RoomType from, int floor) { }
}
