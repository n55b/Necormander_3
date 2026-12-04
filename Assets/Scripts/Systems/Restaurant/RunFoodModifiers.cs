using System.Collections.Generic;

/// <summary>
/// 음식이 런 동안만 더하는 보정(선호 음식 고유 강화). 원본 SO는 고치지 않는다.
/// 2단계에서는 비어 있다(6단계에서 소환수 피해·현현 확률·출혈·약점 노출을 채운다).
/// </summary>
public static class RunFoodModifiers
{
    public static void Clear() { }
    public static void Set(FoodSO food, IReadOnlyList<string> boostedMinions) { }
}
