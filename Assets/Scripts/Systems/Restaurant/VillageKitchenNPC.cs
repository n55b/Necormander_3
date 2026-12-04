using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 마을 요리사(노션 6번). 금화로 메뉴 늘리기(후보 N개 중 하나 → 일반 레시피 해금 + 연결 특산 힌트 공개 + 힌트 대사)와
/// 연구(일반 레시피 ★, 연결된 특산 요리에도 적용), 레시피북(해금·힌트·선호 발견 기록)을 상점 창(IShopVendor)으로 보인다.
/// 마을 편집기(제작실 레벨 › 게임 설정 › 마을)가 workshopId로 위치·인사말·표시를 DATA WORLD/VILLAGES/main에 저장한다.
/// </summary>
public class VillageKitchenNPC : NPCBase, IShopVendor
{
    private enum Page { Home, Expand, Research, Book }
    private sealed class Flip { public Page page; public int sheet; }
    private const int PerSheet = 4;   // 카드 5장 중 하나는 넘김 카드

    private static readonly Color CoinColor = new Color(1f, 0.82f, 0.25f, 1f);
    private Page _page = Page.Home;
    private int _sheet;
    private readonly List<ShopOffer> _stock = new List<ShopOffer>();

    public override string InteractionPrompt => "F : 요리사와 이야기하기";
    public IReadOnlyList<ShopOffer> Stock { get { Rebuild(); return _stock; } }
    public string Title => "마을 요리사 · " + (_page == Page.Expand ? "메뉴 늘리기" : _page == Page.Research ? "연구" : _page == Page.Book ? "레시피북" : "야전식당 준비");
    public int Balance => RestaurantMeta.Coins;
    public string BalanceText(int balance) => $"보유 금화  <color=#{ColorUtility.ToHtmlStringRGB(CoinColor)}>{balance:N0}</color>";
    public Component Owner => this;

    public override bool Interact(GameObject interactor)
    {
        _page = Page.Home; _sheet = 0;
        return ShopPopupUI.Open(this);
    }

    public bool TryPurchase(ShopOffer offer)
    {
        if (offer == null || !_stock.Contains(offer) || offer.locked) return false;
        var kitchen = RestaurantData.Kitchen;
        switch (offer.payload)
        {
            case Flip flip:
                _page = flip.page; _sheet = flip.sheet;
                return true;
            case ExpandChoice choice:
                if (kitchen == null || !RestaurantMeta.SpendCoins(offer.Price)) return false;
                RestaurantMeta.UnlockRecipe(choice.recipe);
                RestaurantMeta.CountExpand();
                _page = Page.Home;
                PlayHint(choice.recipe);
                return true;
            case ResearchChoice research:
                if (kitchen == null || !RestaurantMeta.SpendCoins(offer.Price)) return false;
                RestaurantMeta.SetStars(research.recipe, RestaurantMeta.StarsOf(research.recipe) + 1);
                return true;
        }
        return false;
    }
    private sealed class ExpandChoice { public FoodSO recipe; }
    private sealed class ResearchChoice { public FoodSO recipe; }

    // 새 레시피의 힌트 대사(연결 특산 레시피를 짐작하게 한다). 창을 닫고 대사를 튼 뒤 다시 연다.
    private void PlayHint(FoodSO recipe)
    {
        if (string.IsNullOrWhiteSpace(recipe.hintDialogue) || DialogueUI.Instance == null || DialogueUI.Instance.IsPlaying) return;
        var popup = Object.FindFirstObjectByType<ShopPopupUI>();
        if (popup != null) popup.Close();
        DialogueUI.Instance.Play(recipe.hintDialogue, () => { if (this != null) ShopPopupUI.Open(this); });
    }

    private void Rebuild()
    {
        _stock.Clear();
        var kitchen = RestaurantData.Kitchen;
        if (kitchen == null) return;
        switch (_page)
        {
            case Page.Home: BuildHome(kitchen); break;
            case Page.Expand: BuildExpand(kitchen); break;
            case Page.Research: BuildResearch(kitchen); break;
            case Page.Book: BuildBook(); break;
        }
    }

    private static IEnumerable<FoodSO> NormalRecipes() => RestaurantData.Foods().Where(f => f.kind == FoodKind.Normal && !f.onHold);

    private void BuildHome(VillageKitchenSO kitchen)
    {
        int locked = NormalRecipes().Count(f => !RestaurantMeta.IsRecipeUnlocked(f));
        _stock.Add(Nav("메뉴 늘리기", locked > 0 ? $"요리사가 후보 {Mathf.Min(kitchen.expandCandidates, locked)}개 중 하나를 배웁니다.\n다음 비용 {kitchen.ExpandCost(RestaurantMeta.ExpandCount)} 금화. 배우면 연결된 특산 레시피의 힌트가 공개됩니다." : "배울 수 있는 레시피를 모두 배웠습니다.", Page.Expand, 0));
        _stock.Add(Nav("연구", $"해금한 일반 레시피의 ★를 올립니다(최대 ★{kitchen.maxStars}). ★마다 버프 +{kitchen.buffBonusPerStar * 100f:0}%, 연결된 특산 요리에도 적용됩니다.", Page.Research, 0));
        _stock.Add(Nav("레시피북", "해금한 레시피, 공개된 특산 레시피 힌트, 소환수가 좋아하는 음식을 봅니다.", Page.Book, 0));
    }

    private void BuildExpand(VillageKitchenSO kitchen)
    {
        var candidates = RestaurantMeta.Data.expandCandidates.Select(RestaurantData.FindFood).Where(f => f != null && !f.onHold && !RestaurantMeta.IsRecipeUnlocked(f)).ToList();
        if (candidates.Count == 0)
        {   // 후보는 고를 때까지 유지한다(창을 다시 열어도 같은 후보).
            var pool = NormalRecipes().Where(f => !RestaurantMeta.IsRecipeUnlocked(f)).ToList();
            for (int i = 0; i < kitchen.expandCandidates && pool.Count > 0; i++) { int pick = Random.Range(0, pool.Count); candidates.Add(pool[pick]); pool.RemoveAt(pick); }
            if (candidates.Count > 0) RestaurantMeta.SetExpandCandidates(candidates);
        }
        int cost = kitchen.ExpandCost(RestaurantMeta.ExpandCount);
        foreach (var recipe in candidates.Take(PerSheet))
        {
            var linked = RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && f.linkedRecipe == recipe && !f.onHold).ToList();
            string body = RestaurantText.Describe(recipe, 1, RestaurantPreference.IsDiscovered) + (linked.Count > 0 ? "\n배우면 특산 레시피 힌트 " + linked.Count + "개 공개" : "");
            _stock.Add(new ShopOffer(recipe.DisplayName, body, recipe.icon, cost, new ExpandChoice { recipe = recipe }) { priceText = cost + " 금화", buyText = "배우기", poorText = "금화 부족" });
        }
        if (candidates.Count == 0) _stock.Add(Info("더 배울 레시피가 없습니다", "마을에서 배울 수 있는 일반 레시피를 모두 배웠습니다."));
        _stock.Add(Nav("◀ 처음으로", "요리사의 첫 화면으로 돌아갑니다.", Page.Home, 0));
    }

    private void BuildResearch(VillageKitchenSO kitchen)
    {
        var recipes = NormalRecipes().Where(RestaurantMeta.IsRecipeUnlocked).ToList();
        int sheets = Mathf.Max(1, (recipes.Count + PerSheet - 1) / PerSheet);
        _sheet = Mathf.Clamp(_sheet, 0, sheets - 1);
        foreach (var recipe in recipes.Skip(_sheet * PerSheet).Take(PerSheet))
        {
            int stars = RestaurantMeta.StarsOf(recipe);
            var specials = RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && f.linkedRecipe == recipe && RestaurantMeta.IsRecipeUnlocked(f)).Select(f => f.DisplayName).ToList();
            string body = RestaurantText.Describe(recipe, stars, RestaurantPreference.IsDiscovered) + (specials.Count > 0 ? "\n함께 오름: " + string.Join(", ", specials) : "");
            if (stars >= kitchen.maxStars) { _stock.Add(new ShopOffer(recipe.DisplayName + " " + new string('★', stars), body, recipe.icon, 0, null) { priceText = "", locked = true, lockedText = "최대 ★" }); continue; }
            int cost = kitchen.ResearchCost(stars);
            _stock.Add(new ShopOffer(recipe.DisplayName + " ★" + stars + " → ★" + (stars + 1), body, recipe.icon, cost, new ResearchChoice { recipe = recipe }) { priceText = cost + " 금화", buyText = "연구", poorText = "금화 부족" });
        }
        _stock.Add(sheets > 1 && _sheet < sheets - 1 ? Nav("다음 쪽 ▶", "다음 레시피를 봅니다.", Page.Research, _sheet + 1) : Nav("◀ 처음으로", "요리사의 첫 화면으로 돌아갑니다.", Page.Home, 0));
    }

    // 레시피북: 일반 레시피 한 장 = 그 레시피(해금·★) + 연결 특산 레시피(해금·힌트·모름) + 좋아하는 소환수(발견한 것만).
    private void BuildBook()
    {
        var recipes = NormalRecipes().ToList();
        int sheets = Mathf.Max(1, (recipes.Count + PerSheet - 1) / PerSheet);
        _sheet = Mathf.Clamp(_sheet, 0, sheets - 1);
        foreach (var recipe in recipes.Skip(_sheet * PerSheet).Take(PerSheet))
        {
            bool known = RestaurantMeta.IsRecipeUnlocked(recipe);
            var lines = new List<string>();
            lines.Add(known ? "해금 · " + new string('★', RestaurantMeta.StarsOf(recipe)) + " · " + RestaurantText.StyleLabel(recipe.style) : "아직 배우지 않았습니다");
            foreach (var special in RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && f.linkedRecipe == recipe))
                lines.Add("특산: " + (special.onHold ? "(준비 중)" : RestaurantMeta.IsRecipeUnlocked(special) ? special.DisplayName : RestaurantMeta.IsHintRevealed(special) ? "??? · " + (special.ingredient != null ? special.ingredient.DisplayName : "특산 재료") + " 필요" : "???"));
            var liked = RestaurantData.PreferencesFor(recipe).Select(p => RestaurantMeta.IsPreferenceDiscovered(p.minion) ? p.minion.minionName : "?").ToList();
            if (liked.Count > 0) lines.Add("좋아함: " + string.Join(", ", liked));
            _stock.Add(new ShopOffer(known ? recipe.DisplayName : "??? (실루엣)", string.Join("\n", lines), known ? recipe.icon : null, 0, null) { priceText = "", locked = true, lockedText = known ? "기록" : "미해금" });
        }
        _stock.Add(sheets > 1 && _sheet < sheets - 1 ? Nav("다음 쪽 ▶", "다음 레시피를 봅니다.", Page.Book, _sheet + 1) : Nav("◀ 처음으로", "요리사의 첫 화면으로 돌아갑니다.", Page.Home, 0));
    }

    private static ShopOffer Nav(string title, string body, Page page, int sheet)
        => new ShopOffer(title, body, null, 0, new Flip { page = page, sheet = sheet }) { priceText = "", buyText = "보기" };
    private static ShopOffer Info(string title, string body)
        => new ShopOffer(title, body, null, 0, null) { priceText = "", locked = true, lockedText = "-" };
}
