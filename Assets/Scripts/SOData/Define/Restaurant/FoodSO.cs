using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 야전식당 요리 하나(고정·일반·특산). 버프는 아이템 효과 조각(ItemEffect)을 그대로 쓴다 — 지금은 능력치 보정과 방 입장 보호막만 적용한다.
/// 버프는 다음 식사 전까지 유지되고, 버프가 없는 요리(주먹밥 등)는 기존 버프를 지우지 않는다(RestaurantRun).
/// 세이브·메타 저장은 에셋 이름(name)으로 이 요리를 찾는다.
/// </summary>
[CreateAssetMenu(fileName = "NewFood", menuName = "Necromancer/식당/요리")]
public sealed class FoodSO : ScriptableObject
{
    [Header("세이브 호환")]
    [Tooltip("세이브·식당 메타 저장은 에셋 이름으로 찾는다. 이름을 바꾸면 옛 이름이 여기 남는다(SaveKeyRenameRecorder, DATA 굽기의 content_<id>).")]
    [WorkshopReadOnly] public string[] formerAssetNames = new string[0];

    /// <summary>현재 에셋 이름이거나 예전 에셋 이름 중 하나인가.</summary>
    public bool MatchesSaveKey(string key)
        => !string.IsNullOrEmpty(key) && (name == key || (formerAssetNames != null && System.Array.IndexOf(formerAssetNames, key) >= 0));

    [Header("기본")]
    [Tooltip("화면에 보이는 요리 이름.")]
    public string foodName;
    [TextArea(2, 4), Tooltip("메뉴 카드 설명. 회복·버프 문구는 자동으로 덧붙는다.")]
    public string description;
    public Sprite icon;
    [Tooltip("고정 = 항상 메뉴(주먹밥) · 일반 = 마을 레시피 · 특산 = 특산 재료 필요")]
    public FoodKind kind = FoodKind.Normal;
    [Tooltip("소환수 선호 판정에 쓰는 스타일. 특산 요리가 '없음'이면 연결된 일반 레시피의 스타일을 따른다.")]
    public FoodStyle style = FoodStyle.None;
    [Tooltip("켜면 메뉴·마을 후보에 나오지 않는다(데이터만 둔다). 예: 서리 골수 냉채(빙결 계열 확정 전 보류).")]
    public bool onHold;
    [Tooltip("새 프로필(처음 시작)에서 이미 해금된 일반 레시피인가. 연결된 특산 레시피의 힌트도 처음부터 공개된다.")]
    public bool startsUnlocked;

    [Header("회복·가격")]
    [Range(0f, 1f), Tooltip("먹는 즉시 회복하는 최대 체력 비율. 0.3 = 30%.")]
    public float healRatio = 0.3f;
    [Min(-1), Tooltip("골드 가격. -1이면 식당 규칙의 종류별 기본 가격.")]
    public int price = -1;

    [Header("버프")]
    [SerializeReference, Tooltip("먹은 뒤 다음 식사 전까지 유지되는 효과. 아이템 효과와 같은 조각을 쓴다. 비우면 '버프 없는 요리'가 되어 기존 버프를 지우지 않는다.")]
    public List<ItemEffect> buffEffects = new List<ItemEffect>();

    [Header("태그")]
    [Tooltip("빌드 태그. 특산 메뉴의 가중치와 '태그 1개당' 효과에 쓴다.")]
    public BuildTag tag = BuildTag.None;
    [Min(0), Tooltip("먹는 동안 이 태그를 몇 개 더 가진 것으로 칠지(특산 요리 +2). 식당 규칙의 상한을 넘지 않는다.")]
    public int tagBonus = 0;

    [Header("특산 연결")]
    [Tooltip("특산 요리: 연결된 일반 레시피. 그 레시피를 마을에서 해금하면 이 요리의 힌트가 공개되고, 연구 ★도 함께 적용된다.")]
    public FoodSO linkedRecipe;
    [Tooltip("특산 요리: 만들 때 쓰는 특산 재료(먹을 때 1개 소모, 해금할 때는 소모하지 않음).")]
    public SpecialIngredientSO ingredient;

    [Header("대사")]
    [Tooltip("일반 레시피: 마을에서 해금했을 때 요리사가 말하는 힌트 대사 ID(대사 편집). 비우면 대사 없이 힌트만 공개된다.")]
    public string hintDialogue;
    [Tooltip("특산 요리: 재료를 들고 요리사에게 말을 걸어 해금할 때의 대사 ID(대사 편집).")]
    public string unlockDialogue;

    public string DisplayName => string.IsNullOrWhiteSpace(foodName) ? name : foodName;
    public bool HasBuff
    {
        get
        {
            if (buffEffects == null) return false;
            foreach (var e in buffEffects) if (e != null) return true;
            return false;
        }
    }
    /// <summary>선호 판정 스타일: 특산 요리가 '없음'이면 연결 레시피의 스타일.</summary>
    public FoodStyle EffectiveStyle => style != FoodStyle.None || linkedRecipe == null || linkedRecipe == this ? style : linkedRecipe.style;
    /// <summary>연구 ★를 읽는 레시피: 특산 요리는 연결된 일반 레시피, 그 밖은 자기 자신.</summary>
    public FoodSO ResearchRecipe => kind == FoodKind.Special && linkedRecipe != null ? linkedRecipe : this;

    private void OnValidate() => ProjectParameters.IssueKeys(this, buffEffects);
}
