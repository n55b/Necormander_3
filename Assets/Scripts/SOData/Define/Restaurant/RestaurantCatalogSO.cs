using UnityEngine;

/// <summary>
/// 야전식당 데이터 입구(Resources/Restaurant/RestaurantCatalog). 실제 수치는 Assets/SOData/Restaurant의 SO에 있고
/// 제작실(게임 콘텐츠 › 식당)이 DATA로 덮어쓴다. 이 SO는 세 문서를 가리키기만 한다.
/// </summary>
[CreateAssetMenu(fileName = "RestaurantCatalog", menuName = "Necromancer/식당/식당 카탈로그(입구)")]
public sealed class RestaurantCatalogSO : ScriptableObject
{
    public const string ResourcePath = "Restaurant/RestaurantCatalog";
    public RestaurantRulesSO rules;
    public MinionFoodPreferenceSO preferences;
    public VillageKitchenSO kitchen;
}
