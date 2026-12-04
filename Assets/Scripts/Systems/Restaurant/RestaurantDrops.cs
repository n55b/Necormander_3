using UnityEngine;

/// <summary>야전식당 드랍: 식권(방 클리어 낮은 확률)과 특산 재료(엘리트·스테이지 보스, 그 층 스테이지의 재료).</summary>
public static class RestaurantDrops
{
    private static readonly Color IngredientColor = new Color(1f, 0.78f, 0.45f, 1f);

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

    /// <summary>엘리트·스테이지 보스 처치: 그 층 스테이지의 특산 재료를 곧바로 가방(런 상태)에 넣고 문구를 띄운다. 보류 재료·드랍 끈 재료는 주지 않는다.</summary>
    public static void Drop(RoomType from, int floor)
    {
        var ingredient = RestaurantData.IngredientForStage(RestaurantData.StageOf(floor));
        if (ingredient == null) return;
        bool drops = from == RoomType.Elite ? ingredient.dropFromElite : from == RoomType.Boss && ingredient.dropFromBoss;
        if (!drops) return;
        int count = Mathf.Max(1, ingredient.dropCount);
        RestaurantRun.AddIngredient(ingredient, count);
        FloatingTextManager.ShowOnPlayer(ingredient.DisplayName + " +" + count, IngredientColor);
    }
}
