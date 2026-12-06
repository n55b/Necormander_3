using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 소환수 선호 음식 판정(노션 7번). 요리 스타일(특산은 연결 레시피 스타일)과 데리고 있는 소환수 형태(두 칸)의 선호 스타일이 같으면
/// 그 소환수에 고유 강화가 다음 식사 전까지 붙는다. 처음 발견하면 메타 저장에 기록하고 반응 문구를 띄운다(도감 대신 레시피북·메뉴 카드의 '좋아함' 줄).
/// 고정 요리(주먹밥)에는 선호가 없다.
/// </summary>
public static class RestaurantPreference
{
    private static readonly Color ReactionColor = new Color(1f, 0.62f, 0.75f, 1f);

    /// <summary>메뉴 카드의 '좋아함' 줄: 발견한 소환수만 이름을 보이고 나머지는 '?'.</summary>
    public static bool IsDiscovered(MainMinionDataSO minion) => RestaurantMeta.IsPreferenceDiscovered(minion);

    /// <summary>이 요리를 먹을 때 강화가 걸리는 소환수 형태(에셋 이름). 반응 문구·발견 기록도 여기서.</summary>
    public static List<string> OnEat(FoodSO food)
    {
        var result = new List<string>();
        var prefs = RestaurantData.Preferences;
        var inventory = InventoryManager.Instance;
        if (food == null || food.kind == FoodKind.Fixed || prefs == null || inventory == null) return result;
        var style = food.EffectiveStyle;
        if (style == FoodStyle.None) return result;
        for (int slot = 0; slot < InventoryManager.SLOT_COUNT; slot++)
        {
            var minion = inventory.GetSummonAt(slot);
            var preference = prefs.Find(minion);
            if (preference == null || preference.style != style || result.Contains(minion.name)) continue;
            result.Add(minion.name);
            bool first = RestaurantMeta.DiscoverPreference(minion);
            string reaction = string.IsNullOrWhiteSpace(preference.reactionText) ? "♥" : preference.reactionText;
            FloatingTextManager.ShowOnPlayer(minion.minionName + ": " + reaction + (first ? " (선호 발견)" : ""), ReactionColor);
        }
        return result;
    }
}
