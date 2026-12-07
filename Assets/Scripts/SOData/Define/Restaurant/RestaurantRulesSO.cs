using UnityEngine;

/// <summary>
/// 야전식당 공통 규칙(메뉴 칸·가격·식사 횟수·식권·특산 재료·버프 해제). 방 개수는 맵 생성 설정(MapGenerationDataSO.restaurantCount)에 있다.
/// 요리·재료 목록과 요리사 프리팹은 Unity에서 연결한다(제작실에는 수치만 보인다).
/// </summary>
[CreateAssetMenu(fileName = "RestaurantRules", menuName = "Necromancer/식당/식당 규칙")]
public sealed class RestaurantRulesSO : ScriptableObject
{
    [Header("카탈로그")]
    [Tooltip("항상 메뉴에 있는 고정 요리(야전 주먹밥).")]
    public FoodSO fixedFood;
    [Tooltip("게임에 있는 모든 요리(고정 포함). Unity에서 연결한다.")]
    public FoodSO[] foods = new FoodSO[0];
    [Tooltip("게임에 있는 모든 특산 재료. Unity에서 연결한다.")]
    public SpecialIngredientSO[] ingredients = new SpecialIngredientSO[0];
    [Tooltip("식권 아이템(주머니 소모품). 비우면 식권 기능이 꺼진다.")]
    public ItemSO mealTicket;
    [Tooltip("던전 식당 방 가운데에 세우는 요리사 프리팹.")]
    public GameObject cookPrefab;

    [Header("메뉴")]
    [Min(0), Tooltip("일반 메뉴 칸 수(해금한 일반 레시피 중 무작위).")]
    public int normalSlots = 3;
    [Min(0), Tooltip("특산 메뉴 칸 수(특산 재료가 있을 때만, 보유 태그가 많은 계열에 가중치).")]
    public int specialSlots = 3;
    [Min(0), Tooltip("고정 요리(주먹밥) 기본 가격(골드).")]
    public int fixedPrice = 30;
    [Min(0), Tooltip("일반 요리 기본 가격(골드). 식권 가격의 기본값이기도 하다.")]
    public int normalPrice = 60;
    [Min(0), Tooltip("특산 요리 기본 가격(골드). 특산 재료 매입가의 기준이다.")]
    public int specialPrice = 120;
    [Min(0f), Tooltip("특산 메뉴 추첨 가중치의 기본값(태그가 0개여도 이만큼).")]
    public float specialWeightBase = 1f;
    [Min(0f), Tooltip("특산 메뉴 추첨 가중치: 그 요리 태그를 1개 가질 때마다 더하는 값.")]
    public float specialWeightPerTag = 1f;

    [Header("식사")]
    [Min(1), Tooltip("한 층에서 골드로 먹을 수 있는 끼니 수.")]
    public int mealsPerFloor = 1;
    [Tooltip("스테이지 보스를 처치하면 음식 버프를 푼다(엘리트는 제외).")]
    public bool clearBuffOnStageBoss = true;
    [Min(1), Tooltip("스테이지 하나의 층 수. 특산 재료의 스테이지를 정한다.")]
    public int floorsPerStage = 3;

    [Header("식권")]
    [Min(0), Tooltip("식당 방문 한 번에 쓸 수 있는 식권 수.")]
    public int ticketsPerVisit = 1;
    [Min(0), Tooltip("식권 한 장이 늘려 주는 이번 층 식사 횟수.")]
    public int ticketExtraMeals = 1;
    [Range(0f, 1f), Tooltip("일반·증강 방을 클리어할 때 식권이 함께 떨어질 확률. 0.05 = 5%.")]
    public float ticketRewardChance = 0.05f;
    [Min(-1), Tooltip("상점의 식권 가격. -1이면 일반 요리 기본 가격과 같다.")]
    public int ticketPrice = -1;

    [Header("특산 재료")]
    [Range(0f, 1f), Tooltip("요리사가 사 주는 가격 = 특산 요리 기본 가격 × 이 비율. 먹는 것이 늘 이득이도록 1보다 작게 둔다.")]
    public float ingredientSellRatio = 0.45f;
    [Min(0), Tooltip("음식으로 늘어나는 태그의 상한(특산 요리 +2).")]
    public int maxTagBonus = 2;

    [Header("요리사")]
    [Tooltip("메뉴 창 제목과 대사 화자 이름.")]
    public string cookName = "요리사";

    public int TicketPrice => ticketPrice >= 0 ? ticketPrice : normalPrice;
    public int BasePrice(FoodKind kind) => kind == FoodKind.Fixed ? fixedPrice : kind == FoodKind.Special ? specialPrice : normalPrice;
    public int PriceOf(FoodSO food) => food == null ? 0 : food.price >= 0 ? food.price : BasePrice(food.kind);
}
