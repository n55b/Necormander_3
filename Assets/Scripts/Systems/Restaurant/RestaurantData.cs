using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 야전식당 데이터 입구. Resources/Restaurant/RestaurantCatalog가 규칙·선호 음식·마을 성장 SO를 가리킨다.
/// 수치는 제작실 DATA가 같은 SO 인스턴스에 덮어쓰므로 여기서는 참조만 돌려준다.
/// </summary>
public static class RestaurantData
{
    private static RestaurantCatalogSO _catalog;
    private static bool _loaded;

    public static RestaurantCatalogSO Catalog
    {
        get
        {
            if (!_loaded)
            {
                _catalog = Resources.Load<RestaurantCatalogSO>(RestaurantCatalogSO.ResourcePath);
                _loaded = true;
                if (_catalog == null) Debug.LogWarning("[Restaurant] 식당 카탈로그가 없습니다: Resources/" + RestaurantCatalogSO.ResourcePath);
            }
            return _catalog;
        }
    }
    public static RestaurantRulesSO Rules => Catalog != null ? Catalog.rules : null;
    public static MinionFoodPreferenceSO Preferences => Catalog != null ? Catalog.preferences : null;
    public static VillageKitchenSO Kitchen => Catalog != null ? Catalog.kitchen : null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { _catalog = null; _loaded = false; }

    public static IEnumerable<FoodSO> Foods()
    {
        var rules = Rules;
        if (rules == null || rules.foods == null) yield break;
        foreach (var f in rules.foods) if (f != null) yield return f;
    }
    public static IEnumerable<SpecialIngredientSO> Ingredients()
    {
        var rules = Rules;
        if (rules == null || rules.ingredients == null) yield break;
        foreach (var i in rules.ingredients) if (i != null) yield return i;
    }
    /// <summary>세이브·메타 저장의 키(에셋 이름, 다음은 formerAssetNames)로 요리를 찾는다. 없으면 null.</summary>
    public static FoodSO FindFood(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        foreach (var f in Foods()) if (f.name == key) return f;
        foreach (var f in Foods()) if (f.MatchesSaveKey(key)) return f;   // 이름을 바꾼 요리의 옛 키
        return null;
    }
    public static SpecialIngredientSO FindIngredient(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        foreach (var i in Ingredients()) if (i.name == key) return i;
        foreach (var i in Ingredients()) if (i.MatchesSaveKey(key)) return i;
        return null;
    }
    /// <summary>층 번호의 스테이지(1부터). 3층 = 1스테이지.</summary>
    public static int StageOf(int floor)
    {
        int per = Rules != null ? Mathf.Max(1, Rules.floorsPerStage) : 3;
        return Mathf.Max(1, (Mathf.Max(1, floor) + per - 1) / per);
    }
    /// <summary>이 스테이지의 특산 재료(보류 제외). 없으면 null.</summary>
    public static SpecialIngredientSO IngredientForStage(int stage)
    {
        foreach (var i in Ingredients()) if (!i.onHold && i.stage == stage) return i;
        return null;
    }
    /// <summary>특산 재료를 요리사에게 팔 때 받는 골드.</summary>
    public static int SellPrice(SpecialIngredientSO ingredient)
    {
        var rules = Rules;
        if (ingredient == null || rules == null) return 0;
        float ratio = ingredient.sellRatio >= 0f ? ingredient.sellRatio : rules.ingredientSellRatio;
        return Mathf.Max(0, Mathf.RoundToInt(rules.specialPrice * ratio));
    }
    /// <summary>이 요리를 좋아하는 소환수 형태들(선호 표의 스타일 기준). 고정 요리는 선호가 없다.</summary>
    public static IEnumerable<MinionFoodPreference> PreferencesFor(FoodSO food)
    {
        var prefs = Preferences;
        if (food == null || prefs == null || prefs.preferences == null || food.kind == FoodKind.Fixed) yield break;
        var style = food.EffectiveStyle;
        if (style == FoodStyle.None) yield break;
        foreach (var p in prefs.preferences) if (p != null && p.minion != null && p.style == style) yield return p;
    }
}
