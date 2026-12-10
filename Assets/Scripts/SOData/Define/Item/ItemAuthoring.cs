#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

// 아이템 편집 규칙: 확인할 것(경고), 능력치·보정 방식 조합, 수치 표시 배율, 효과 종류 목록.
// 제작실 아이템·장비 화면 전용이다. 에디터와 제작판(LEVEL_WORKSHOP)에만 컴파일되고 일반 배포판에는 들어가지 않는다.
public static class ItemAuthoring
{
    // field: 화면이 그 줄로 가는 DATA 경로(효과는 "effects/@<id>/…", 상점 진열은 "상점 진열", 빈 문자열은 줄 없음).
    // title: 미리보기 열 한 줄(Micro 8, 150px · 한글 18자 이내). text: 설명 칸 전문.
    public readonly struct Warning
    {
        public readonly string field, title, text;
        public Warning(string field, string title, string text) { this.field = field; this.title = title; this.text = text; }
    }

    private static readonly Regex Numbers = new Regex(@"\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex Token = new Regex(@"\{[^{}\s]+\}", RegexOptions.Compiled);
    private static string Norm(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    public static string EffectPath(ItemEffect e) => "effects/@" + Uri.EscapeDataString(e.id ?? "");

    // 설명 문구와 실제 효과 수치 비교에 쓰는 '1개당 대표 수치'.
    private static IEnumerable<double> KeyNumbers(ItemEffect e)
    {
        switch (e)
        {
            case ItemStatEffect s:
                if (!ItemStatGate.HasTable(s.scaling, s.stepTable)) yield return Math.Abs(s.DisplayAmount(1));
                if (ItemStatGate.IsHealthCondition(s.condition)) yield return s.threshold * 100.0;
                break;
            case ItemAllStatsEffect all:
                if (!ItemStatGate.HasTable(all.scaling, all.stepTable)) yield return Math.Abs(all.value * 100.0);
                if (all.critChance != 0f) yield return Math.Abs(all.critChance);
                if (all.critDamage != 0f) yield return Math.Abs(all.critDamage);
                if (ItemStatGate.IsHealthCondition(all.condition)) yield return all.threshold * 100.0;
                break;
            case ItemShieldProcEffect sh: yield return sh.amount; break;
            case ItemDashChargeEffect d: yield return d.copiesPerCharge; break;
            case ItemHealProcEffect h: yield return h.value * (h.isPercent ? 100.0 : 1.0); break;
            case ItemCritReactiveStackEffect cs: yield return cs.stacks; break;
            case ItemReactiveSpreadEffect sp: yield return sp.chance * 100.0; yield return sp.stacks; break;
            case ItemStatusContagionEffect c: yield return c.durationRatio * 100.0; yield return c.stacks; break;
            case ItemSwapCooldownCutEffect cut: if (cut.mode != ItemSwapCutMode.Reset) yield return cut.mode == ItemSwapCutMode.RemainingPercent ? cut.amount * 100.0 : cut.amount; break;
            case ItemDashGaugeEffect gauge: yield return gauge.amount * 100.0; break;
            case ItemEmpowerEffect emp: yield return Math.Abs(emp.damage * 100.0); break;
            case ItemGrowthGoalEffect goal: yield return goal.target; break;
            case ItemLivesEffect lv: yield return lv.lives; break;
            case ItemReprieveEffect rp: yield return rp.duration; yield return rp.tempHealth; yield return rp.reviveRatio * 100.0; break;
            case ItemDashRuleEffect dr: yield return dr.interval; break;
            case ItemSwapChargeEffect sc: yield return sc.perSecond * 100.0; break;
        }
        // 발동 조건(26/12/09): 확률·N번째·연속 조건도 설명에 있어야 한다.
        if (e is ItemProcEffect gate)
        {
            if (gate.chance < 1f) yield return gate.chance * 100.0;
            if (gate.everyNth > 1) yield return gate.everyNth;
            if (gate.UsesStreak) { yield return gate.streakCount; yield return gate.streakWindow; }
        }
    }

    private static IEnumerable<(ItemStatScaling scaling, string table)> StatGates(ItemEffect e)
    {
        if (e is ItemStatEffect s) yield return (s.scaling, s.stepTable);
        if (e is ItemAllStatsEffect a) yield return (a.scaling, a.stepTable);
    }

    // ItemStatEffect 의 보정 방식(비율/고정) 중 게임이 실제로 읽는 쪽. CharacterStat 게터를 옮긴 표이고, 게터와 맞는지는
    // StatReadRuleCheck(-Suite Combat)가 능력치마다 고정치·비율을 걸어 보고 판정한다. DashCharges는 MeleeDodgeController.MaxCharges가 고정치만 읽는다.
    internal static readonly HashSet<StatType> FlatOnlyStats = new HashSet<StatType>
    {
        StatType.PhysDamageAmp, StatType.MagicDamageAmp, StatType.CritChance, StatType.CritOverflowConversion,
        StatType.CritDamage, StatType.Evasion, StatType.Accuracy, StatType.SkillCooldownReduction,
        StatType.DashCooldownReduction, StatType.BasicAttackMultiplier, StatType.DashCharges,
    };
    internal static readonly HashSet<StatType> PercentOnlyStats = new HashSet<StatType>
    {
        StatType.DashDistance, StatType.DashRechargeSpeed,
        // 26/12/09 묶음 1
        StatType.SwapHaste, StatType.SwapDamage, StatType.MinionDamage, StatType.MinionBasicDamage, StatType.MinionDashDamage,
        StatType.DamageTaken, StatType.BasicLifesteal, StatType.ShieldGain, StatType.BladeDamage, StatType.BladeRange,
    };

    // 게임이 읽지 않는 능력치·보정 방식 조합의 이유. 읽으면 null.
    public static string StatReason(StatType stat, bool percent)
    {
        string title = new ItemStatEffect { statType = stat }.StatTitle;
        if (percent && FlatOnlyStats.Contains(stat)) return $"'{title}'은(는) 게임이 고정치만 읽습니다. 비율 보정을 끄세요.";
        if (!percent && PercentOnlyStats.Contains(stat)) return $"'{title}'은(는) 게임이 비율만 읽습니다. 비율 보정을 켜세요.";
        return null;
    }

    // 수치 칸의 표시 배율과 단위: 저장 0.04 ↔ 표시 4. 게임 문구(ItemStatEffect.AutoText)와 같은 판정이다.
    public static (float scale, string unit) StatUnit(ItemStatEffect e) =>
        (e.ScalesToPercent ? 100f : 1f, e.ShowsPercentSign ? (e.isPercent ? "%" : "%p") : null);
    public static (float scale, string unit) StatUnit(ItemTriggerBuffEffect e) =>
        (e.ScalesToPercent ? 100f : 1f, e.ShowsPercentSign ? (e.isPercent ? "%" : "%p") : null);
    // 조건부 능력치의 능력치 칸: 시간제로 쓰지 않는 능력치가 먼저, 그다음 보정 방식.
    public static string TriggerStatReason(StatType stat, bool percent) => ItemTriggerBuffEffect.StatBlockReason(stat) ?? StatReason(stat, percent);

    // 효과 추가 메뉴의 분류(26/12/06, 26/12/07 수정). 계기 효과는 행동마다 한 칸씩 나온다(행동은 카드에서도 바꿀 수 있다).
    // 상태이상 지속 시간 증가는 상시 효과지만 상태이상 효과끼리 모아 보이도록 '치명타·상태이상'에 둔다(26/12/07).
    // 값은 배포판에도 컴파일되는 ItemEffectInfoAttribute에 있다(효과 클래스의 [ItemEffectInfo]가 읽는다).
    public const string GroupAlways = ItemEffectInfoAttribute.GroupAlways, GroupTrigger = ItemEffectInfoAttribute.GroupTrigger, GroupSpecial = ItemEffectInfoAttribute.GroupSpecial, GroupUnique = ItemEffectInfoAttribute.GroupUnique;
    public static readonly string[] Groups = { GroupAlways, GroupTrigger, GroupSpecial, GroupUnique };
    public static string EffectGroup(Type type)
    {
        if (typeof(ItemProcEffect).IsAssignableFrom(type)) return GroupTrigger;
        string group = type.GetCustomAttribute<ItemEffectInfoAttribute>()?.Group;
        return string.IsNullOrEmpty(group) ? GroupSpecial : group;
    }
    /// <summary>설명의 첫 문장(메뉴·카드의 한 줄 요약).</summary>
    public static string Brief(string help) => string.IsNullOrEmpty(help) ? "" : help.Split(new[] { ". " }, StringSplitOptions.None)[0].TrimEnd('.') + ".";

    private static IReadOnlyList<(Type type, string name, string help)> effectTypes;
    // [ItemEffectInfo]가 있는 비추상 파생 타입, 이름순. 새 효과 클래스는 속성만 달면 '효과 추가' 목록에 나온다.
    public static IReadOnlyList<(Type type, string name, string help)> EffectTypes => effectTypes ??= typeof(ItemEffect).Assembly.GetTypes()
        .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition && typeof(ItemEffect).IsAssignableFrom(t))
        .Select(t => (type: t, info: t.GetCustomAttribute<ItemEffectInfoAttribute>()))
        .Where(x => x.info != null)
        .Select(x => (x.type, x.info.Name, x.info.Help))
        .OrderBy(x => x.Name, StringComparer.Ordinal).ToList();

    // growth·shop은 호출자가 넘긴다(편집 모드는 에셋, 실행 중은 DATA가 적용된 살아 있는 레지스트리).
    // reward·maxStack·inShop: 제작실 목록·표가 넘기는 초안 값(live가 아닌 미저장 초안). null이면 아이템·상점 SO 값이다.
    public static List<Warning> Warnings(ItemSO item, GrowthRegistrySO growth, ShopRegistrySO shop, bool? reward = null, int? maxStack = null, bool? inShop = null)
    {
        var list = new List<Warning>();
        if (item == null) return list;
        bool retired = growth != null && growth.retired.Contains(item);   // 삭제 표시: Rebuild가 목록에서 뺐다
        if (growth != null && growth.items != null && !growth.items.Contains(item) && !retired)
            list.Add(new Warning("", "아이템 목록에 없음",
                $"아이템 목록({growth.name})에 없어 보상으로 나오지 않고 세이브에서도 불러오지 못합니다. Unity의 Tools > 기획 > 레지스트리 새로고침으로 붙이세요."));
        bool available = reward ?? item.availableAsReward;
        bool listed = inShop ?? (shop != null && shop.itemPool != null && shop.itemPool.Contains(item));
        if (listed && !available)
            list.Add(new Warning("availableAsReward", "상점 진열인데 등장 꺼짐", "보상·상점 등장이 꺼져 있어 상점 진열 후보여도 진열되지 않습니다."));
        if (growth != null && growth.startingItem == item)
        {
            if (available) list.Add(new Warning("availableAsReward", "시작 아이템인데 등장 켜짐", "시작 아이템은 보상·상점에 나오지 않아야 합니다. 등장을 끄세요."));
            if (listed) list.Add(new Warning("상점 진열", "시작 아이템인데 상점 진열", "시작 아이템은 상점에 진열하지 않습니다. 상점 진열을 끄세요."));
            if ((maxStack ?? item.MaxStack) > 1) list.Add(new Warning("maxStack", "시작 아이템 최대 보유 > 1", "시작 아이템은 최대 보유 1개입니다."));
        }
        if (item.effects == null || item.effects.Count == 0)
        {
            list.Add(new Warning("effects", "효과 없음", "효과가 없습니다. 주머니에 넣어도 아무 일도 일어나지 않습니다."));
            if (available)
                list.Add(new Warning("availableAsReward", "효과 없이 등장 켜짐", "효과가 없는데 보상·상점 등장이 켜져 있습니다. 빈 아이템이 보상·상점에 나옵니다. 효과를 넣기 전까지는 끄세요."));
            return list;
        }
        if (item.effects.Any(e => e == null)) list.Add(new Warning("effects", "빈 효과 칸", "종류가 정해지지 않은 빈 효과 칸이 있습니다. 게임에서는 무시됩니다(Unity에서 정리)."));

        HashSet<string> NumbersIn(string text) => new HashSet<string>(Numbers.Matches(text ?? "").Cast<Match>()
            .Select(m => Norm(double.Parse(m.Value, CultureInfo.InvariantCulture))));
        var descNums = NumbersIn(item.description);
        // 상점 카드는 shopDescription 이 있으면 그것을 쓴다(ItemSO.ShopBody) — 따로 검사한다.
        var shopNums = string.IsNullOrEmpty(item.shopDescription) ? null : NumbersIn(item.shopDescription);
        foreach (var e in item.effects.Where(e => e != null))
        {
            foreach (var n in KeyNumbers(e))
            {
                if (!descNums.Contains(Norm(n)))
                    list.Add(new Warning("description", "설명에 수치 " + Norm(n) + " 없음", $"설명에 효과 수치 '{Norm(n)}'이(가) 없습니다. 설명이 실제 효과와 맞는지 확인하세요.\n실제 효과: {e.AutoDescribe(1)}"));
                if (shopNums != null && !shopNums.Contains(Norm(n)))
                    list.Add(new Warning("shopDescription", "상점 설명에 수치 " + Norm(n) + " 없음", $"상점 설명에 효과 수치 '{Norm(n)}'이(가) 없습니다.\n실제 효과: {e.AutoDescribe(1)}"));
            }
            if (e is ItemStatEffect s && StatReason(s.statType, s.isPercent) is string reason)
                list.Add(new Warning(EffectPath(e) + "/isPercent", "보정 방식이 무시됨", reason));
            if (e is ItemStatEffect gated && gated.IgnoredByGame)
                list.Add(new Warning(EffectPath(e) + "/condition", "체력 조건 + 최대 체력", "체력 조건에는 최대 체력을 쓸 수 없습니다(최대 체력이 바뀌면 조건이 켜졌다 꺼졌다 합니다). 이 효과는 게임에서 무시됩니다."));
            if (e is ItemAllStatsEffect allGated && ItemStatGate.IsHealthCondition(allGated.condition))
                list.Add(new Warning(EffectPath(e) + "/condition", "최대 체력 몫 빠짐", "체력 조건이라 최대 체력 몫은 빠지고 나머지 능력치만 오릅니다."));
            foreach (var (gateScaling, gateTable) in StatGates(e))
                if (gateScaling != ItemStatScaling.None && ItemStatGate.ParseTable(gateTable) is float[] steps && steps.Length == 0)
                    list.Add(new Warning(EffectPath(e) + "/stepTable", "단계별 배수를 읽을 수 없음", "단계별 배수는 쉼표로 나눈 숫자만 씁니다(예: 0, 1, 2, 4). 읽을 수 없어 배수가 늘 0입니다."));
            if (e.activation == ItemActivation.AfterGoal && !(e is ItemGrowthGoalEffect) && !item.effects.Any(o => o is ItemGrowthGoalEffect))
                list.Add(new Warning(EffectPath(e) + "/activation", "성장 목표 없음", "켜지는 때가 '성장 목표 달성 후'인데 이 아이템에 성장 목표가 없어 켜지지 않습니다."));
            if (e is ItemGrowthGoalEffect && item.effects.Count(o => o is ItemGrowthGoalEffect) > 1)
                list.Add(new Warning(EffectPath(e) + "/goal", "성장 목표 여러 개", "성장 목표는 아이템마다 첫 번째 하나만 씁니다."));
            if (e is ItemGrowthGoalEffect && !item.effects.Any(o => o != null && o.activation == ItemActivation.AfterGoal && !(o is ItemGrowthGoalEffect)))
                list.Add(new Warning(EffectPath(e) + "/goal", "달성 후 켜질 효과 없음", "켜지는 때가 '성장 목표 달성 후'인 효과가 없어, 목표를 채워도 아무 일도 없습니다."));
            if ((e is ItemLivesEffect || e is ItemReprieveEffect) && string.IsNullOrWhiteSpace(item.exclusiveGroup))
                list.Add(new Warning("exclusiveGroup", "함께 못 갖는 묶음 비어 있음", "목숨·죽음 유예 아이템은 서로 함께 가질 수 없게 '함께 못 갖는 묶음'에 같은 이름(예: 부활)을 적으세요."));
            if (e is ItemProcEffect gated2 && gated2.chance <= 0f)
                list.Add(new Warning(EffectPath(e) + "/chance", "발동 확률 0", "발동 확률이 0%라 발동하지 않습니다."));
            if (e is ItemProcEffect streak && streak.UsesStreak && streak.streakWindow <= 0f)
                list.Add(new Warning(EffectPath(e) + "/streakWindow", "연속 시간 0", "연속 조건의 시간이 0초라 발동하지 않습니다."));
            if (e is ItemProcEffect chosen && chosen.choiceGroup > 0 && item.effects.Count(o => o is ItemProcEffect op && op.choiceGroup == chosen.choiceGroup && op.trigger == chosen.trigger) < 2)
                list.Add(new Warning(EffectPath(e) + "/choiceGroup", "택일 묶음에 혼자", "같은 번호·같은 계기의 계기 효과가 이것 하나뿐이라 택일이 되지 않습니다(늘 발동)."));
            if (e is ItemCompanionDashEffect cd && cd.trigger != ItemBuffTrigger.Dash)
                list.Add(new Warning(EffectPath(e) + "/trigger", "함께 대시는 대시 계기", "소환수 함께 대시는 계기가 '대시'일 때만 동작합니다."));
            if (e is ItemProjectileEffect pe && pe.attackRatio <= 0f)
                list.Add(new Warning(EffectPath(e) + "/attackRatio", "투사체 피해 0", "피해(공격력 비율)가 0이라 투사체가 맞아도 피해가 없습니다."));
            if (e is ItemProcEffect timed && timed.trigger == ItemBuffTrigger.Periodic && timed.cooldown <= 0f)
                list.Add(new Warning(EffectPath(e) + "/cooldown", "N초마다 간격 0", "계기가 'N초마다'면 재사용 대기 칸이 간격입니다. 0초라 발동하지 않습니다."));
            if (e is ItemHitBlockEffect hb && hb.trigger != ItemBuffTrigger.RoomEnter && hb.trigger != ItemBuffTrigger.Periodic && hb.cooldown <= 0f && hb.rechargeAfterBlock <= 0f
                && hb.everyNth <= 1 && hb.chance >= 1f && !hb.UsesStreak)   // N번째·확률·연속 조건이 있으면 자주 채워지지 않는다(26/12/09)
                list.Add(new Warning(EffectPath(e) + "/trigger", "피격 무효 계기 확인", "피격 무효는 보통 '방 입장'에 씁니다. '" + ItemTriggerBuffEffect.TriggerText(hb.trigger) + "' 계기라면 그때마다 횟수가 다시 채워집니다. 의도한 것인지 확인하세요."));
            if (e is ItemTriggerBuffEffect tb)
            {
                if (ItemTriggerBuffEffect.StatBlockReason(tb.statType) is string blocked)
                    list.Add(new Warning(EffectPath(e) + "/statType", "능력치 버프로 쓰지 않는 능력치", blocked + " 이 효과는 게임에서 무시됩니다."));
                else if (StatReason(tb.statType, tb.isPercent) is string tbReason)
                    list.Add(new Warning(EffectPath(e) + "/isPercent", "보정 방식이 무시됨", tbReason));
                if (tb.duration <= 0f && !tb.untilRoomExit)
                    list.Add(new Warning(EffectPath(e) + "/duration", "지속 시간 0", "지속 시간이 0초라 버프가 켜지지 않습니다."));
            }
            if (!string.IsNullOrWhiteSpace(e.displayText))
                foreach (Match m in Token.Matches(e.Describe(1)))
                    list.Add(new Warning(EffectPath(e) + "/displayText", "모르는 치환어 " + m.Value, $"표시 문구에 알 수 없는 치환어 {m.Value}가 있습니다. 쓸 수 있는 치환어: {e.TokenHelp}"));
        }
        return list;
    }
}
#endif
