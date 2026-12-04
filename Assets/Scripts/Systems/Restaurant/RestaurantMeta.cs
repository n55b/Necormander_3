/// <summary>
/// 야전식당 메타 진행(런이 끝나도 남는 것): 해금한 레시피·★·힌트·특산 해금·선호 발견·금화.
/// 2단계에서는 '처음부터 해금' 칸만 읽는다. 4단계(메타 저장)에서 파일로 저장한다.
/// </summary>
public static class RestaurantMeta
{
    public static bool IsRecipeUnlocked(FoodSO food) => food != null && (food.kind == FoodKind.Fixed || food.startsUnlocked);
    public static int StarsOf(FoodSO recipe) => 1;
}
