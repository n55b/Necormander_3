using System.Collections.Generic;

/// <summary>소환수 선호 음식 판정(6단계). 2단계에서는 아무 소환수도 강화하지 않는다.</summary>
public static class RestaurantPreference
{
    /// <summary>이 요리를 먹을 때 선호 강화가 걸리는 소환수 형태(에셋 이름).</summary>
    public static List<string> OnEat(FoodSO food) => new List<string>();
}
