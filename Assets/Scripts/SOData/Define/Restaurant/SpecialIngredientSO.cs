using UnityEngine;

/// <summary>
/// 스테이지 특산 재료. 엘리트(설정에 따라 보스도)가 드랍하고, 런 안에서만 쓴다(특산 요리를 먹을 때 1개 소모, 런이 끝나면 사라짐).
/// 다음 층 식당으로 들고 갈 수 있고, 요리사에게 팔 수 있다(특산 요리 가격 × 매입 비율).
/// </summary>
[CreateAssetMenu(fileName = "NewIngredient", menuName = "Necromancer/식당/특산 재료")]
public sealed class SpecialIngredientSO : ScriptableObject
{
    [Header("세이브 호환")]
    [Tooltip("세이브·식당 메타 저장은 에셋 이름으로 찾는다. 이름을 바꾸면 옛 이름이 여기 남는다(SaveKeyRenameRecorder, DATA 굽기의 content_<id>).")]
    [WorkshopReadOnly] public string[] formerAssetNames = new string[0];

    /// <summary>현재 에셋 이름이거나 예전 에셋 이름 중 하나인가.</summary>
    public bool MatchesSaveKey(string key)
        => !string.IsNullOrEmpty(key) && (name == key || (formerAssetNames != null && System.Array.IndexOf(formerAssetNames, key) >= 0));

    [Header("기본")]
    public string ingredientName;
    [TextArea(1, 3)] public string description;
    public Sprite icon;
    [Tooltip("켜면 드랍·메뉴에 나오지 않는다(아직 정하지 않은 2·3스테이지 재료).")]
    public bool onHold;

    [Header("드랍")]
    [Min(1), Tooltip("이 재료가 나오는 스테이지(층 ÷ 스테이지당 층 수, 올림).")]
    public int stage = 1;
    [Tooltip("엘리트를 처치하면 떨어뜨린다.")]
    public bool dropFromElite = true;
    [Tooltip("스테이지 보스를 처치하면 떨어뜨린다.")]
    public bool dropFromBoss = true;
    [Min(1), Tooltip("한 번에 얻는 개수.")]
    public int dropCount = 1;

    [Header("매입")]
    [Range(-1f, 1f), Tooltip("요리사가 사 주는 가격 = 특산 요리 기본 가격 × 이 비율. -1이면 식당 규칙의 매입 비율.")]
    public float sellRatio = -1f;

    public string DisplayName => string.IsNullOrWhiteSpace(ingredientName) ? name : ingredientName;
}
