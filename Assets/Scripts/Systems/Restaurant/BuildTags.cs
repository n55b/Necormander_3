/// <summary>
/// 빌드 태그 집계 창구(아이템 '태그 1개당' 효과·특산 메뉴 가중치가 읽는다). 아이템에는 아직 태그 칸이 없어서
/// 지금은 음식이 더하는 태그(특산 요리 +2, 상한 있음)만 센다. 아이템 태그가 생기면 여기서 주머니 수를 더한다.
/// </summary>
public static class BuildTags
{
    public static int Count(BuildTag tag) => tag == BuildTag.None ? 0 : RestaurantRun.TagBonus(tag);
}
