using System.Collections.Generic;

/// <summary>소환수 선호 음식 판정(6단계에서 채운다).</summary>
public static class RestaurantPreference
{
    /// <summary>메뉴 카드의 '좋아함' 줄: 발견한 소환수만 이름을 보이고 나머지는 '?'.</summary>
    public static bool IsDiscovered(MainMinionDataSO minion) => RestaurantMeta.IsPreferenceDiscovered(minion);

    /// <summary>이 요리를 먹을 때 선호 강화가 걸리는 소환수 형태(에셋 이름).</summary>
    public static List<string> OnEat(FoodSO food) => new List<string>();
}
