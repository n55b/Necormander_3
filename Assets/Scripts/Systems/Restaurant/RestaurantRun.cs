using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// 야전식당 런 상태(노션 「야전식당」 2·3·4·5번): 이번 층 식사 횟수·식권 사용, 지금 버프 요리(다음 식사 전까지), 이번 층 메뉴 추첨,
/// 특산 재료, 엘리트·보스 처치 수(페소 정산). 정적 상태이고, 층을 옮길 때는 씬이 다시 로드되므로 SaveData.restaurant로 넘긴다
/// (GameManager.RunProgress). 플레이어가 새로 생기면 Refresh가 버프를 다시 건다(ItemPouch와 같은 출처 하나 방식).
/// </summary>
public static class RestaurantRun
{
    // StatModifierRegistry·보호막의 출처 키. 이 키 하나로 걷고 다시 건다.
    private static readonly object BuffSource = new object();

    public static FoodSO BuffFood { get; private set; }
    public static int BuffStars { get; private set; } = 1;
    public static int Floor { get; private set; }
    public static int MealsEaten { get; private set; }
    public static int TicketsUsed { get; private set; }
    public static int ElitesKilled { get; private set; }
    public static int BossesKilled { get; private set; }
    private static readonly List<string> normalMenu = new List<string>();
    private static readonly List<string> specialMenu = new List<string>();
    private static readonly Dictionary<string, int> ingredients = new Dictionary<string, int>();
    private static readonly List<string> boosted = new List<string>();   // 선호 강화가 걸린 소환수 형태(에셋 이름)
    // 세이브에서 찾지 못한 요리·재료 키(지웠거나 아직 굽지 않은 에셋). 다른 세이브 키처럼 원문 그대로 다음 저장에 되쓴다.
    private static string _keptBuffFood;
    private static readonly Dictionary<string, int> keptIngredients = new Dictionary<string, int>();

    private static CharacterStat _boundStat;
    private static RoomInstance _shieldRoom;

    /// <summary>상태가 바뀌었다(식사·재료·버프). 메뉴 창이 다시 그린다.</summary>
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Clear();
        Changed = null;
        RoomInstance.OnPlayerEnteredRoom -= OnRoomEntered;
        RoomInstance.OnPlayerEnteredRoom += OnRoomEntered;
    }

    private static void Clear()
    {
        BuffFood = null; BuffStars = 1; Floor = 0; MealsEaten = 0; TicketsUsed = 0; ElitesKilled = 0; BossesKilled = 0;
        normalMenu.Clear(); specialMenu.Clear(); ingredients.Clear(); boosted.Clear();
        _keptBuffFood = null; keptIngredients.Clear();
        _boundStat = null; _shieldRoom = null; _settled = false; LastSettledCoins = -1;
        RunFoodModifiers.Clear();
    }

    // ── 런 시작·저장 ──────────────────────────────────────────────────
    /// <summary>GameManager 초기화(InitializeRunGrowth). save가 없으면 새 런이다.</summary>
    public static void Initialize(SaveData save, int floor)
    {
        Clear();
        var data = save?.restaurant;
        if (data != null)
        {
            BuffFood = RestaurantData.FindFood(data.buffFood);
            if (BuffFood == null && !string.IsNullOrEmpty(data.buffFood)) _keptBuffFood = data.buffFood;
            BuffStars = Mathf.Max(1, data.buffStars);
            ElitesKilled = data.elitesKilled; BossesKilled = data.bossesKilled;
            for (int i = 0; i < data.ingredientNames.Count && i < data.ingredientCounts.Count; i++)
            {
                string key = data.ingredientNames[i];
                if (string.IsNullOrEmpty(key) || data.ingredientCounts[i] <= 0) continue;
                var found = RestaurantData.FindIngredient(key);
                // 옛 이름으로 찾았으면 지금 이름으로 옮긴다(재료 창·요리 비용은 지금 이름으로 센다).
                if (found != null) ingredients[found.name] = (ingredients.TryGetValue(found.name, out int had) ? had : 0) + data.ingredientCounts[i];
                else keptIngredients[key] = data.ingredientCounts[i];
            }
            boosted.AddRange(data.boostedMinions.Where(n => !string.IsNullOrEmpty(n)));
            if (data.floor == floor)
            {   // 같은 층을 이어 하면 식사·식권·메뉴가 그대로다(지금은 층 이동 때만 저장하므로 보통 다른 층이다).
                MealsEaten = data.meals; TicketsUsed = data.tickets;
                normalMenu.AddRange(data.normalMenu); specialMenu.AddRange(data.specialMenu);
            }
        }
        Floor = floor;
        RunFoodModifiers.Set(BuffFood, boosted);
    }

    public static void SaveToData(SaveData data)
    {
        if (data == null) return;
        data.restaurant = new RestaurantRunSaveData
        {
            buffFood = BuffFood != null ? BuffFood.name : _keptBuffFood ?? "",
            buffStars = BuffStars,
            floor = Floor, meals = MealsEaten, tickets = TicketsUsed,
            normalMenu = new List<string>(normalMenu), specialMenu = new List<string>(specialMenu),
            ingredientNames = ingredients.Keys.Concat(keptIngredients.Keys).ToList(),
            ingredientCounts = ingredients.Values.Concat(keptIngredients.Values).ToList(),
            elitesKilled = ElitesKilled, bossesKilled = BossesKilled,
            boostedMinions = new List<string>(boosted),
        };
    }

    // ── 버프 적용 ─────────────────────────────────────────────────────
    private static CharacterStat PlayerStat()
        => GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;

    private static float Scale()
    {
        var kitchen = RestaurantData.Kitchen;
        return kitchen != null ? kitchen.BuffScale(BuffStars) : 1f;
    }

    /// <summary>지금 버프 요리의 능력치 보정을 플레이어에게 다시 건다(멱등). 층 이동·로드로 플레이어가 새로 생겼을 때도 부른다.</summary>
    public static void Refresh()
    {
        var stat = PlayerStat();
        if (_boundStat != null && _boundStat != stat)
        {
            _boundStat.Mods.RemoveSource(BuffSource);
            _boundStat.Status?.SetShield(BuffSource, 0f);
        }
        _boundStat = stat;
        if (stat == null) return;
        float maxBefore = stat.MAXHP;
        stat.Mods.RemoveSource(BuffSource);
        float scale = Scale();
        if (BuffFood != null && BuffFood.buffEffects != null)
            foreach (var e in BuffFood.buffEffects)
                if (e is ItemStatEffect s)
                {
                    if (s.isPercent) stat.Mods.AddPercent(BuffSource, s.statType, s.value * scale);
                    else stat.Mods.AddFlat(BuffSource, s.statType, s.value * scale);
                }
        // 최대 체력 변화는 현재 체력도 같이 옮긴다(ItemPouch.Refresh와 같은 이유). 0 아래로는 내리지 않는다.
        if (stat.Health != null && stat.Health.CurHP > 0f)
        {
            float delta = stat.MAXHP - maxBefore;
            if (Mathf.Abs(delta) > 0.0001f) stat.Health.SetHP(Mathf.Max(1f, stat.Health.CurHP + delta));
        }
        if (BuffFood == null || ShieldAmount() <= 0f) stat.Status?.SetShield(BuffSource, 0f);
    }

    private static float ShieldAmount()
    {
        float amount = 0f;
        if (BuffFood != null && BuffFood.buffEffects != null)
            foreach (var e in BuffFood.buffEffects)
                if (e is ItemShieldProcEffect sh) amount += Mathf.Max(0f, sh.amount);   // 요리 보호막은 늘 방 입장(계기 칸은 쓰지 않는다)
        return amount * Scale();
    }

    // 방 입장 보호막(진골수 곰탕 등): 새 방마다 다시 설정한다(아이템 보호막과 출처가 달라 따로 쌓인다).
    private static void OnRoomEntered(RoomInstance room)
    {
        if (room == null || room == _shieldRoom) return;
        if (_boundStat != PlayerStat()) Refresh();
        _shieldRoom = room;
        if (_boundStat == null || _boundStat.Status == null) return;
        _boundStat.Status.SetShield(BuffSource, ShieldAmount());
    }

    private static void SetBuff(FoodSO food, IEnumerable<string> boostedMinions)
    {
        BuffFood = food;
        _keptBuffFood = null;   // 새로 먹은 요리가 못 찾은 옛 버프를 대신한다
        BuffStars = food != null ? RestaurantMeta.StarsOf(food.ResearchRecipe) : 1;
        boosted.Clear();
        if (boostedMinions != null) boosted.AddRange(boostedMinions);
        RunFoodModifiers.Set(BuffFood, boosted);
        Refresh();
        // 지금 방에서도 바로 보호막을 받는다(다음 방까지 기다리지 않는다).
        if (_boundStat != null && _boundStat.Status != null) _boundStat.Status.SetShield(BuffSource, ShieldAmount());
    }

    /// <summary>음식 버프를 푼다(스테이지 보스 처치).</summary>
    public static void ClearBuff()
    {
        SetBuff(null, null);
        Changed?.Invoke();
    }

    // ── 층·식사 ───────────────────────────────────────────────────────
    /// <summary>식당 방에 들어왔다. 층이 바뀌었으면 이번 층 식사·식권·메뉴를 새로 센다.</summary>
    public static void BeginFloor(int floor)
    {
        if (Floor == floor) return;
        Floor = floor; MealsEaten = 0; TicketsUsed = 0;
        normalMenu.Clear(); specialMenu.Clear();
    }

    /// <summary>이번 층 일반 메뉴(해금한 일반 레시피 중 무작위, 층마다 한 번 추첨해서 다시 들어와도 같다).</summary>
    public static List<FoodSO> NormalMenu()
    {
        var rules = RestaurantData.Rules;
        if (rules == null) return new List<FoodSO>();
        var menu = normalMenu.Select(RestaurantData.FindFood).Where(f => f != null && !f.onHold).ToList();
        if (menu.Count > 0 || normalMenu.Count > 0) return menu;
        var pool = RestaurantData.Foods().Where(f => f.kind == FoodKind.Normal && !f.onHold && RestaurantMeta.IsRecipeUnlocked(f)).ToList();
        for (int i = 0; i < rules.normalSlots && pool.Count > 0; i++)
        {
            int pick = UnityEngine.Random.Range(0, pool.Count);
            menu.Add(pool[pick]); pool.RemoveAt(pick);
        }
        normalMenu.AddRange(menu.Select(f => f.name));
        if (normalMenu.Count == 0) normalMenu.Add("");   // 해금한 레시피가 없어도 이번 층에는 다시 굴리지 않는다
        return menu;
    }

    public static int HeldTickets()
    {
        var ticket = RestaurantData.Rules?.mealTicket;
        return ticket != null && ItemPouch.Instance != null ? ItemPouch.Instance.CountOf(ticket) : 0;
    }

    public enum OrderKind { None, Gold, Ticket }

    /// <summary>지금 이 요리를 어떻게 주문할 수 있는가. None이면 reason에 이유.</summary>
    public static OrderKind HowToOrder(FoodSO food, out string reason)
    {
        reason = null;
        var rules = RestaurantData.Rules;
        if (rules == null || food == null) { reason = "식당 데이터가 없습니다"; return OrderKind.None; }
        int allowance = rules.mealsPerFloor + TicketsUsed * rules.ticketExtraMeals;
        if (food.kind == FoodKind.Special && IngredientCount(food.ingredient) <= 0) { reason = (food.ingredient != null ? food.ingredient.DisplayName : "특산 재료") + " 필요"; return OrderKind.None; }
        if (MealsEaten < allowance) return OrderKind.Gold;
        bool ticketFood = food.kind != FoodKind.Special;
        if (ticketFood && rules.mealTicket != null && rules.ticketExtraMeals > 0 && TicketsUsed < rules.ticketsPerVisit && HeldTickets() > 0) return OrderKind.Ticket;
        if (!ticketFood && HeldTickets() > 0 && TicketsUsed < rules.ticketsPerVisit) reason = "특산 요리는 식권으로 주문할 수 없습니다";
        else reason = "이번 층 식사를 마쳤습니다";
        return OrderKind.None;
    }

    /// <summary>주문해서 먹는다. 실패하면 이유, 성공하면 null.</summary>
    public static string Eat(FoodSO food)
    {
        var kind = HowToOrder(food, out string reason);
        if (kind == OrderKind.None) return reason;
        var rules = RestaurantData.Rules;
        var inventory = InventoryManager.Instance;
        if (kind == OrderKind.Gold)
        {
            int price = rules.PriceOf(food);
            if (inventory == null || !inventory.SpendGold(price)) return "골드가 부족합니다";
        }
        else
        {
            var pouch = ItemPouch.Instance;
            int slot = -1;
            if (pouch != null) for (int i = 0; i < pouch.SlotCount; i++) if (pouch.Get(i) == rules.mealTicket) { slot = i; break; }
            if (slot < 0) return "식권이 없습니다";
            pouch.RemoveAt(slot);
            TicketsUsed++;
        }
        if (food.kind == FoodKind.Special) TakeIngredient(food.ingredient);
        MealsEaten++;

        var health = PlayerStat()?.Health;
        if (health != null && !health.IsDead && food.healRatio > 0f) health.Heal(health.MaxHP * food.healRatio);
        // 버프가 없는 요리(주먹밥)는 지금 버프를 지우지 않는다(노션 2-4).
        if (food.HasBuff) SetBuff(food, RestaurantPreference.OnEat(food));
        Changed?.Invoke();
        return null;
    }

    // ── 특산 메뉴·해금·태그 ───────────────────────────────────────────
    /// <summary>음식이 더하는 태그 수(버프 요리의 태그면 그 요리의 태그 보너스, 식당 규칙 상한까지). 지금 버프 요리만 센다.</summary>
    public static int TagBonus(BuildTag tag)
    {
        if (BuffFood == null || tag == BuildTag.None || BuffFood.tag != tag) return 0;
        int cap = RestaurantData.Rules != null ? RestaurantData.Rules.maxTagBonus : 2;
        return Mathf.Clamp(BuffFood.tagBonus, 0, cap);
    }

    /// <summary>
    /// 이번 층 특산 메뉴: 해금했고 재료를 가진 특산 요리 중 가중치(기본 + 태그당 × 그 태그 수) 추첨. 층마다 한 번 굴려 다시 들어와도 같다.
    /// 재료가 없어 고를 것이 없으면 굴리지 않는다(나중에 재료를 얻으면 그때 굴린다).
    /// </summary>
    public static List<FoodSO> SpecialMenu()
    {
        var rules = RestaurantData.Rules;
        if (rules == null) return new List<FoodSO>();
        var menu = specialMenu.Select(RestaurantData.FindFood).Where(f => f != null && !f.onHold && RestaurantMeta.IsRecipeUnlocked(f)).ToList();
        if (menu.Count > 0) return menu;
        specialMenu.Clear();
        var pool = RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && !f.onHold && RestaurantMeta.IsRecipeUnlocked(f) && IngredientCount(f.ingredient) > 0).ToList();
        for (int i = 0; i < rules.specialSlots && pool.Count > 0; i++)
        {
            float total = pool.Sum(f => Weight(rules, f));
            float roll = UnityEngine.Random.value * total;
            int pick = pool.Count - 1;
            for (int k = 0; k < pool.Count; k++) { roll -= Weight(rules, pool[k]); if (roll < 0f) { pick = k; break; } }
            menu.Add(pool[pick]); pool.RemoveAt(pick);
        }
        specialMenu.AddRange(menu.Select(f => f.name));
        return menu;
    }
    private static float Weight(RestaurantRulesSO rules, FoodSO food) => Mathf.Max(0.0001f, rules.specialWeightBase + rules.specialWeightPerTag * BuildTags.Count(food.tag));

    /// <summary>방금 해금한 특산 레시피를 이번 방문 메뉴에 바로 올린다(칸이 차 있으면 맨 뒤를 밀어낸다).</summary>
    public static void AddToSpecialMenu(FoodSO special)
    {
        var rules = RestaurantData.Rules;
        if (special == null || rules == null) return;
        SpecialMenu();
        specialMenu.Remove(special.name);
        specialMenu.Insert(0, special.name);
        while (specialMenu.Count > Mathf.Max(1, rules.specialSlots)) specialMenu.RemoveAt(specialMenu.Count - 1);
        Changed?.Invoke();
    }

    /// <summary>재료를 들고 요리사에게 말을 걸면 해금되는 특산 레시피(힌트 공개 + 재료 보유 + 아직 해금 안 함, 보류 제외).</summary>
    public static IEnumerable<FoodSO> PendingUnlocks()
        => RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && !f.onHold && !RestaurantMeta.IsRecipeUnlocked(f)
            && RestaurantMeta.IsHintRevealed(f) && IngredientCount(f.ingredient) > 0);

    /// <summary>재료가 없을 때 특산 칸의 실루엣: 이 층 스테이지 재료를 쓰는 특산 요리 중 해금했거나 힌트가 공개된 것.</summary>
    public static List<FoodSO> SpecialSilhouettes()
    {
        var rules = RestaurantData.Rules;
        var stage = RestaurantData.IngredientForStage(RestaurantData.StageOf(Floor));
        return RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && !f.onHold && (stage == null || f.ingredient == stage)
                && (RestaurantMeta.IsRecipeUnlocked(f) || RestaurantMeta.IsHintRevealed(f)))
            .Take(rules != null ? rules.specialSlots : 3).ToList();
    }

    // ── 특산 재료 ─────────────────────────────────────────────────────
    public static int IngredientCount(SpecialIngredientSO ingredient)
        => ingredient != null && ingredients.TryGetValue(ingredient.name, out int n) ? n : 0;
    public static IEnumerable<(SpecialIngredientSO ingredient, int count)> Ingredients()
    {
        foreach (var pair in ingredients.ToArray())
        {
            var found = RestaurantData.FindIngredient(pair.Key);
            if (found != null && pair.Value > 0) yield return (found, pair.Value);
        }
    }
    public static void AddIngredient(SpecialIngredientSO ingredient, int count)
    {
        if (ingredient == null || count <= 0) return;
        ingredients[ingredient.name] = IngredientCount(ingredient) + count;
        Changed?.Invoke();
    }
    public static bool TakeIngredient(SpecialIngredientSO ingredient)
    {
        int have = IngredientCount(ingredient);
        if (have <= 0) return false;
        if (have == 1) ingredients.Remove(ingredient.name); else ingredients[ingredient.name] = have - 1;
        Changed?.Invoke();
        return true;
    }

    // ── 처치 기록(페소 정산·재료 드랍) ─────────────────────────────────
    public static void OnEliteDefeated(int floor)
    {
        ElitesKilled++;
        RestaurantDrops.Drop(RoomType.Elite, floor);
    }
    /// <summary>스테이지 보스 처치. 재료를 떨어뜨리고, 규칙이 켜져 있으면 음식 버프를 푼다(엘리트는 풀지 않는다).</summary>
    public static void OnStageBossDefeated(int floor)
    {
        BossesKilled++;
        RestaurantDrops.Drop(RoomType.Boss, floor);
        if (RestaurantData.Rules != null && RestaurantData.Rules.clearBuffOnStageBoss && BuffFood != null) ClearBuff();
    }

    // ── 페소 정산(런 종료) ─────────────────────────────────────────────
    private static bool _settled;
    /// <summary>방금 정산한 페소(게임 오버·클리어 화면 문구). 정산 전이면 -1.</summary>
    public static int LastSettledCoins { get; private set; } = -1;

    /// <summary>
    /// 런이 끝났다(사망 또는 스테이지 보스 클리어): 남은 골드 × 비율 + 엘리트·보스 처치 수로 페소를 정산해 메타 저장에 더한다. 한 런에 한 번.
    /// 마을 성장의 '죽어도 정산'을 끄면 사망한 런은 0이다.
    /// </summary>
    public static int SettleRun(bool died)
    {
        if (_settled) return 0;
        _settled = true;
        var kitchen = RestaurantData.Kitchen;
        if (kitchen == null || died && !kitchen.settleOnDeath) { LastSettledCoins = 0; return 0; }
        int gold = InventoryManager.Instance != null ? InventoryManager.Instance.GOLD : 0;
        int coins = Mathf.FloorToInt(gold * kitchen.goldToCoinRatio) + ElitesKilled * kitchen.eliteCoins + BossesKilled * kitchen.bossCoins;
        LastSettledCoins = Mathf.Max(0, coins);
        RestaurantMeta.AddCoins(LastSettledCoins);
        Debug.Log($"[Restaurant] 페소 정산 +{LastSettledCoins} (골드 {gold} × {kitchen.goldToCoinRatio}, 엘리트 {ElitesKilled}, 보스 {BossesKilled}, 사망 {died})");
        return LastSettledCoins;
    }

    /// <summary>선호 강화가 걸린 소환수 형태(표시용).</summary>
    public static IReadOnlyList<string> Boosted => boosted;
}

/// <summary>런 사이에 넘기는 식당 상태(SaveData.restaurant). 필드가 없는 옛 세이브는 null로 읽힌다.</summary>
[Serializable]
public class RestaurantRunSaveData
{
    public string buffFood = "";
    public int buffStars = 1;
    public int floor;
    public int meals;
    public int tickets;
    public List<string> normalMenu = new List<string>();
    public List<string> specialMenu = new List<string>();
    public List<string> ingredientNames = new List<string>();
    public List<int> ingredientCounts = new List<int>();
    public int elitesKilled;
    public int bossesKilled;
    public List<string> boostedMinions = new List<string>();
}
