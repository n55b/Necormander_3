using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 제작실 아이템 화면의 효과 추가 목록에서 효과 종류를 고를 때 보여줄 한글 이름과 설명.
/// 새 효과 클래스를 만들면 이 속성만 달아 주면 "+ 효과 추가" 메뉴에 자동으로 나온다.
/// </summary>
[System.AttributeUsage(System.AttributeTargets.Class, Inherited = false)]
public sealed class ItemEffectInfoAttribute : System.Attribute
{
    public readonly string Name;
    public readonly string Help;
    /// <summary>효과 추가 메뉴의 분류(26/12/06). 비우면 계기 효과(ItemProcEffect)는 '계기 효과', 나머지는 '치명타·상태이상'. ItemAuthoring.EffectGroup.</summary>
    public string Group { get; set; } = "";
    // ItemAuthoring은 제작판·에디터 전용이라 배포판이 컴파일하는 속성 인자에 쓸 분류 이름은 여기 둔다.
    public const string GroupAlways = "상시", GroupTrigger = "계기 효과", GroupSpecial = "치명타·상태이상";
    public ItemEffectInfoAttribute(string name, string help = "") { Name = name; Help = help; }
}

/// <summary>
/// 아이템 효과 한 조각. ItemSO.effects 에 [SerializeReference] 로 담기므로 아이템 하나가
/// 여러 개를 가질 수 있고, 새 종류를 추가할 때 ItemSO 의 필드를 늘리지 않아도 된다.
///
/// 지금 있는 종류:
///   · ItemStatEffect            — 주머니에 있는 동안 상시 플레이어 스탯 보정 (최대 체력 +10 등)
///   · ItemDashChargeEffect      — N개마다 최대 대시 횟수 +1
///   · ItemCritOverflowEffect    — 치명타 확률 초과분을 치명타 피해로 변환
///   · ItemStatusDurationEffect  — 적에게 거는 상태이상 지속 시간 증가(CharacterStatus.ApplyStatus 가 읽는다)
///   · ItemProcEffect(계기 효과)  — 계기(대시·회피·피격·방 입장 등)가 일어나면 행동 하나. 행동마다 파생 클래스 하나:
///       능력치 버프(ItemTriggerBuffEffect, 정해진 시간 동안 능력치 — ItemPouch + ItemTriggerBuffs),
///       피격 무효(ItemHitBlockEffect), 투사체(ItemProjectileEffect), 보호막(ItemShieldProcEffect), 회복(ItemHealProcEffect)
///     옛 '방 입장 시 보호막'·'방 클리어 시 회복'은 26/12/06 계기 효과(방 입장 + 보호막, 방 클리어 + 회복)로 옮기고 지웠다.
///
/// [표시 문구] 주머니 UI 의 '개당 효과 / 현재 총 효과 / 1개 더 획득 시' 문구는 Describe() 가 만든다.
/// displayText 가 비어 있으면 종류별 자동 문구(AutoText)를, 채워져 있으면 그 문구에 {값} 같은
/// 치환어를 끼워 넣어 쓴다 — 기획자가 코드 수정 없이 효과 문구를 고칠 수 있게 하기 위함.
///
/// 강화/성장 개념은 없다 — 아이템 효과는 고정이다(장비의 enhanceLevel 과 다른 점).
/// </summary>
[System.Serializable]
public abstract class ItemEffect
{
    [HideInInspector, WorkshopKey] public string id;
    [Tooltip("기획 메모(게임에 표시되지 않음). 자동 문구가 없는 효과 종류에서만 표시 문구 대신 쓰인다.")]
    public string label;

    [Tooltip("주머니 UI(개당 효과 / 현재 총 효과 / 1개 더 획득 시)에 나올 문구. 비우면 자동 문구를 쓴다.\n" +
             "치환어: {값} = 보유 개수가 반영된 수치, {개수} = 보유 개수, {자동} = 자동 문구.\n" +
             "효과 종류별 추가 치환어는 제작실 효과 카드의 치환어 칩에 표시된다.")]
    [TextArea(1, 3)] public string displayText;

    /// <summary>보유 개수(count)를 반영한 표시 문구. 표시 문구가 비어 있으면 자동 문구.</summary>
    public string Describe(int count)
    {
        string auto = AutoText(count);
        if (string.IsNullOrWhiteSpace(displayText)) return auto;

        var tokens = new Dictionary<string, string>
        {
            ["개수"] = count.ToString(),
            ["자동"] = auto ?? "",
        };
        FillTokens(count, tokens);
        string text = displayText;
        foreach (var t in tokens) text = text.Replace("{" + t.Key + "}", t.Value);
        return text;
    }

    /// <summary>표시 문구를 무시한 자동 문구(에디터 미리보기용).</summary>
    public string AutoDescribe(int count) => AutoText(count);

    /// <summary>종류별 자동 문구. 기본은 메모(label) — 비어 있으면 ItemSO 가 아이템 설명으로 대신한다.</summary>
    protected virtual string AutoText(int count) => label;

    /// <summary>표시 문구에서 쓸 수 있는 종류별 치환어를 채운다. {개수}/{자동} 은 공통으로 들어간다.</summary>
    protected virtual void FillTokens(int count, Dictionary<string, string> tokens) { }

    /// <summary>에디터에 보여줄 치환어 안내.</summary>
    public virtual string TokenHelp => "{개수} 보유 개수 · {자동} 자동 문구";

    protected static string Num(float v) => v.ToString("0.##");
}

[ItemEffectInfo("최대 대시 횟수 증가", "같은 아이템을 N개 모을 때마다 최대 대시 횟수 +1. 아이템에 1번만 넣는다(여러 번 넣어도 중복 적용 안 됨).", Group = ItemEffectInfoAttribute.GroupAlways)]
[System.Serializable]
public class ItemDashChargeEffect : ItemEffect
{
    [Tooltip("몇 개 모일 때마다 최대 대시 횟수 +1 인지.")]
    [Min(1)] public int copiesPerCharge = 3;

    protected override string AutoText(int count)
        => $"최대 대시 횟수 +{count / Mathf.Max(1, copiesPerCharge)} ({copiesPerCharge}개마다 +1)";

    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        tokens["값"] = (count / Mathf.Max(1, copiesPerCharge)).ToString();
        tokens["기준"] = copiesPerCharge.ToString();
    }

    public override string TokenHelp => "{값} 늘어난 대시 횟수 · {기준} 몇 개마다 · " + base.TokenHelp;
}

/// <summary>소지 여부만 본다. 여러 개 소지해도 초과 확률을 중복 변환하지 않는다.</summary>
[ItemEffectInfo("치명타 초과분 변환", "치명타 확률 100% 초과분 10%마다 치명타 피해 +10%. 여러 개 가져도 1번만 적용된다.")]
[System.Serializable]
public class ItemCritOverflowEffect : ItemEffect
{
    protected override string AutoText(int count) => "초과 치명타 확률 10%마다 치명타 피해 +10%";
}

/// <summary>
/// 주머니에 들어 있는 동안 플레이어 스탯을 보정한다.
/// 실제 적용/회수는 ItemPouch 가 자기 자신을 source 키로 써서 통째로 다시 계산한다.
/// </summary>
[ItemEffectInfo("능력치 보정", "주머니에 있는 동안 플레이어 능력치를 올리거나 내린다. 보유 개수만큼 합산된다.", Group = ItemEffectInfoAttribute.GroupAlways)]
[System.Serializable]
public class ItemStatEffect : ItemEffect
{
    public StatType statType = StatType.Health;

    [Tooltip("보정치. isPercent 면 0.1 = +10%, 아니면 고정치.")]
    public float value = 10f;

    [Tooltip("true=비율(합연산), false=고정치.")]
    public bool isPercent = false;

    public void Apply(CharacterStat stat, object source)
    {
        if (stat == null) return;
        if (isPercent) stat.Mods.AddPercent(source, statType, value);
        else           stat.Mods.AddFlat(source, statType, value);
    }

    /// <summary>표시용 능력치 이름. 표에 없는 능력치는 StatType 의 한글 [InspectorName] 을 쓴다
    /// (메모 label 은 '게임에 안 보임'이라 여기서 쓰지 않는다).</summary>
    public string StatTitle => StatTitleFor(statType);

    /// <summary>능력치의 표시 이름(StatTitle 과 같은 표). 조건부 능력치도 쓴다.</summary>
    public static string StatTitleFor(StatType type) => type switch
    {
        StatType.CritChance => "치명타 확률", StatType.CritDamage => "치명타 피해",
        StatType.Defense => "방어력", StatType.MoveSpeed => "이동 속도",
        StatType.Evasion => "회피율", StatType.DashRechargeSpeed => "대시 충전 속도",
        StatType.DashDistance => "대시 거리", StatType.Health => "최대 체력",
        _ => StatName(type)
    };

    private static Dictionary<StatType, string> _statNames;

    /// <summary>StatType 의 [InspectorName] 한글 이름(없으면 enum 이름). 처음 한 번만 리플렉션으로 읽어 둔다.</summary>
    public static string StatName(StatType type)
    {
        if (_statNames == null)
        {
            var names = new Dictionary<StatType, string>();
            foreach (var f in typeof(StatType).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                var attr = (InspectorNameAttribute)System.Attribute.GetCustomAttribute(f, typeof(InspectorNameAttribute));
                names[(StatType)f.GetValue(null)] = attr != null ? attr.displayName : f.Name;
            }
            _statNames = names;
        }
        return _statNames.TryGetValue(type, out var name) ? name : type.ToString();
    }

    /// <summary>저장값(0.04)을 표시값(4)으로 바꿀 때 100 을 곱하는지. 비율 보정이거나, CharacterStat 이
    /// 고정치를 0~1 비율로 읽는 능력치(회피율 EVASION, 명중률 ACCURACY, 물리/마법 피해 증폭 PHYS_AMP/MAGIC_AMP)일 때.</summary>
    public static bool ScalesToPercentFor(StatType type, bool percent)
        => percent || type == StatType.Evasion || type == StatType.Accuracy
           || type == StatType.PhysDamageAmp || type == StatType.MagicDamageAmp;

    /// <summary>표시값 뒤에 % 를 붙이는지. 위 경우에 더해, CharacterStat 이 고정치만 읽고 그 고정치가 % 단위인 능력치
    /// (치명타 확률/피해, 스킬/대시 재사용 대기 감소 — SKILL_CDR/DASH_CDR 는 /100)는 %p 다.
    /// 방어력·행운은 고정/비율 둘 다 읽어서 고정치에 % 를 붙이면 비율 보정(+10% = ×1.1)과 문구가 같아지므로 붙이지 않는다.</summary>
    public static bool ShowsPercentSignFor(StatType type, bool percent)
        => ScalesToPercentFor(type, percent)
           || type == StatType.CritChance || type == StatType.CritDamage
           || type == StatType.SkillCooldownReduction || type == StatType.DashCooldownReduction;

    public bool ScalesToPercent => ScalesToPercentFor(statType, isPercent);
    public bool ShowsPercentSign => ShowsPercentSignFor(statType, isPercent);

    /// <summary>개수가 반영된 표시값.</summary>
    public float DisplayAmount(int count) => value * count * (ScalesToPercent ? 100f : 1f);

    protected override string AutoText(int count)
    {
        float amount = DisplayAmount(count);
        return $"{StatTitle} {amount:+0.##;-0.##;0}{(ShowsPercentSign ? "%" : "")}";
    }

    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        tokens["값"] = Num(DisplayAmount(count));
        tokens["1개값"] = Num(DisplayAmount(1));
        tokens["능력치"] = StatTitle;
    }

    public override string TokenHelp => "{값} 개수 반영 수치 · {1개값} 1개당 수치 · {능력치} 능력치 이름 · " + base.TokenHelp;
}

/// <summary>
/// 방을 클리어할 때 플레이어를 회복시킨다.
///
/// 예전엔 RoomInstance.MarkCleared 가 아이템과 무관하게 무조건 10 회복시켰다.
/// 그 로직을 이 효과로 옮겼다 — 이 효과를 가진 아이템이 주머니에 있어야만 회복한다.
/// 실제 발동은 ItemPouch 가 RoomInstance.OnAnyRoomCleared 를 구독해서 처리한다.
///
/// 같은 효과를 가진 아이템을 여러 개 들고 있으면 회복량은 그대로 합산된다(칸마다 1회).
/// </summary>
// ── 반응형 상태이상 아이템 효과(26/12/04 회의) ─────────────────────────────
// 아이템은 반응형 상태이상을 새로 만들지 못한다. 소환수가 건 것을 늘리거나(스택), 퍼뜨리거나(전이), 공통 조건(터짐)으로 읽기만 한다.
// 실행은 ItemReactionDriver 가 맡는다(피해 이벤트·처치 이벤트를 듣고 주머니의 효과를 센다).

[ItemEffectInfo("치명타 시 반응형 스택", "플레이어 평타가 치명타로 맞으면, 그 적에게 이미 걸린 반응형 상태이상(출혈·취약)의 스택을 늘린다. 새로 걸지는 않는다.")]
[System.Serializable]
public class ItemCritReactiveStackEffect : ItemEffect
{
    [Tooltip("평타 치명타 1번에 늘리는 스택(1개당). 상한은 상태이상 공통 '반응형 스택 상한'.")]
    [Min(1)] public int stacks = 1;

    protected override string AutoText(int count) => $"평타 치명타 시 대상의 반응형 상태이상 스택 +{stacks * count}";
    protected override void FillTokens(int count, Dictionary<string, string> tokens) => tokens["값"] = (stacks * count).ToString();
    public override string TokenHelp => "{값} 늘리는 스택 · " + base.TokenHelp;
}

[ItemEffectInfo("반응형 상태이상 퍼뜨리기", "소환수가 반응형 상태이상(출혈·취약)이 걸린 적을 때리면, 확률로 주변 적에게 같은 상태이상을 정해진 스택만큼 건다.")]
[System.Serializable]
public class ItemReactiveSpreadEffect : ItemEffect
{
    [Tooltip("소환수 타격 1번에 퍼질 확률(1개당). 개수만큼 합산하고 100%에서 멈춘다.")]
    [Range(0f, 1f)] public float chance = 0.2f;
    [Tooltip("맞은 적 중심, 퍼질 범위(유닛).")]
    [Min(0f)] public float radius = 3f;
    [Tooltip("퍼질 때 거는 스택.")]
    [Min(1)] public int stacks = 1;

    public float Chance(int count) => Mathf.Clamp01(chance * count);
    protected override string AutoText(int count) => $"소환수 적중 시 {Num(Chance(count) * 100f)}% 확률로 주변 적에게 같은 상태이상 {stacks}스택";
    protected override void FillTokens(int count, Dictionary<string, string> tokens) => tokens["값"] = Num(Chance(count) * 100f);
    public override string TokenHelp => "{값} 확률(%) · " + base.TokenHelp;
}

[ItemEffectInfo("터짐 치명타 허용", "교대 진입 일격으로 터지는 피해(출혈 터짐)도 플레이어의 치명타 확률·치명타 피해로 치명타가 날 수 있다. 여러 개 가져도 1번만 적용된다.")]
[System.Serializable]
public class ItemBurstCritEffect : ItemEffect
{
    protected override string AutoText(int count) => "교대 진입 터짐도 치명타가 터질 수 있음";
}

[ItemEffectInfo("처치 시 상태이상 전이", "상태이상이 걸린 적을 처치하면 가까운 적에게 같은 상태이상을 정해진 스택·짧은 지속시간으로 옮긴다.")]
[System.Serializable]
public class ItemStatusContagionEffect : ItemEffect
{
    [Tooltip("옮겨 갈 가까운 적 수.")]
    [Min(1)] public int targets = 1;
    [Tooltip("처치한 적 중심, 옮겨 갈 범위(유닛).")]
    [Min(0f)] public float radius = 5f;
    [Tooltip("옮긴 상태이상의 지속시간 = 그 상태이상 기본 지속 x 이 값(1개일 때).")]
    [Range(0f, 2f)] public float durationRatio = 0.5f;
    [Tooltip("2개째부터 1개당 더하는 지속 비율.")]
    [Range(0f, 1f)] public float durationRatioPerExtra = 0.15f;
    [Tooltip("옮길 때 거는 스택(반응형·비폭).")]
    [Min(1)] public int stacks = 1;

    public float Ratio(int count) => durationRatio + durationRatioPerExtra * Mathf.Max(0, count - 1);
    protected override string AutoText(int count)
        => $"상태이상 걸린 적 처치 시 가까운 적 {targets}명에게 같은 상태이상 {stacks}스택 전이(지속 {Num(Ratio(count) * 100f)}%)";
    protected override void FillTokens(int count, Dictionary<string, string> tokens) => tokens["값"] = Num(Ratio(count) * 100f);
    public override string TokenHelp => "{값} 지속 비율(%) · " + base.TokenHelp;
}

// ── 상태이상 지속 시간(26/12/05) ─────────────────────────────────────────
// 실행은 CharacterStatus.ApplyStatus 가 맡는다: 적에게 걸 때 지속 시간 x (1 + 주머니의 bonus 합).
// 경직(평타의 짧은 경직)·약점 노출(취약이 터진 결과)·자초한 그로기(bypassLimits)는 늘지 않고, 기절은 0.5~2초 상한을 지킨다.
[ItemEffectInfo("상태이상 지속 시간 증가", "적에게 거는 상태이상의 지속 시간을 늘린다. 보유 개수만큼 합산된다. 경직·약점 노출은 늘지 않고, 기절은 2초를 넘지 않는다.", Group = ItemEffectInfoAttribute.GroupSpecial)]
[System.Serializable]
public class ItemStatusDurationEffect : ItemEffect
{
    [Tooltip("1개당 지속 시간 증가율. 0.2 = +20%. 개수만큼 합산한다(+20% 두 개 = +40%).")]
    [Min(0f)] public float bonus = 0.2f;

    public float Bonus(int count) => Mathf.Max(0f, bonus) * count;
    protected override string AutoText(int count) => $"상태이상 지속 시간 +{Num(Bonus(count) * 100f)}%";
    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        tokens["값"] = Num(Bonus(count) * 100f);
        tokens["1개값"] = Num(Mathf.Max(0f, bonus) * 100f);
    }
    public override string TokenHelp => "{값} 개수 반영 증가율(%) · {1개값} 1개당 증가율(%) · " + base.TokenHelp;
}

// ── 계기 효과: 능력치 버프(26/12/05, 12/06 계기 효과로 묶음) ──────────────────────────────────────────────
/// <summary>계기 효과의 계기. 저장값을 지키려고 새 계기는 뒤에 추가한다.</summary>
public enum ItemBuffTrigger
{
    [UnityEngine.InspectorName("대시")] Dash = 0,                     // LShift 대시 성공(MeleeDodgeController.OnDodgeStarted)
    [UnityEngine.InspectorName("회피(회피율)")] Evade = 1,            // 회피율로 적의 공격이 빗나감(DamageEventBus.OnEvasionOccurred). 대시 무적으로 피한 것은 아니다
    [UnityEngine.InspectorName("피격")] Hurt = 2,                     // 플레이어가 실제 피해를 입음(DamageEventBus.OnDamageReceived)
    [UnityEngine.InspectorName("기본 공격 적중")] BasicAttackHit = 3, // 플레이어 평타가 적에게 맞음. 휘두르기만 한 것은 아니다(소환수 자동 공격 제외)
    [UnityEngine.InspectorName("적 처치")] Kill = 4,                  // 적이 죽음(처치 시 상태이상 전이와 같은 기준)
    [UnityEngine.InspectorName("교대")] Swap = 5,                     // Space 소환수 교대(PlayerSkillController.Swapped)
    [UnityEngine.InspectorName("치명타")] Crit = 6,                   // 아군(플레이어·소환수) 공격이 적에게 치명타로 맞음
    [UnityEngine.InspectorName("방 입장")] RoomEnter = 7,             // 새 방에 들어감(RoomInstance.OnPlayerEnteredRoom, 방마다 1번)
    [UnityEngine.InspectorName("N초마다")] Periodic = 8,              // 재사용 대기 칸이 간격(게임 시간, 일시정지 중 멈춤). 26/12/06
    [UnityEngine.InspectorName("방 클리어")] RoomClear = 9,           // 방을 클리어함(RoomInstance.OnAnyRoomCleared). 26/12/06
}

/// <summary>
/// 계기: 능력치 버프. 계기가 일어나면 duration 초 동안 능력치를 보정한다("대시 후 3초 동안 이동 속도 +10%").
/// 수치는 보유 개수만큼 합산하고 시간은 늘지 않는다. 버프 중 다시 일어나면 시간만 새로 잡는다(중첩 없음, 장비 이벤트 버프와 같다).
/// 실행은 ItemPouch 가 계기 이벤트를 듣고 ItemTriggerBuffs 규칙으로 켜고 끈다.
/// </summary>
[ItemEffectInfo("계기: 능력치 버프", "계기가 일어나면 정해진 시간 동안 능력치를 올리거나 내린다. 수치는 보유 개수만큼 합산되고 시간은 늘지 않는다. 버프 중 다시 일어나면 시간만 새로 잡는다.")]
[System.Serializable]
public class ItemTriggerBuffEffect : ItemProcEffect
{
    // 계기(trigger)는 바탕(ItemProcEffect)에 있다. DATA 경로는 그대로 effects/@<id>/trigger 다.
    [Tooltip("버프 유지 시간(초). 개수가 늘어도 그대로다. 버프 중 다시 일어나면 이 시간으로 새로 잡는다.")]
    [Min(0f)] public float duration = 3f;
    public StatType statType = StatType.MoveSpeed;
    [Tooltip("보정치(1개당). isPercent 면 0.1 = +10%, 아니면 고정치. 음수면 감소. 보유 개수만큼 합산한다.")]
    public float value = 0.1f;
    [Tooltip("true=비율(합연산), false=고정치.")]
    public bool isPercent = true;

    /// <summary>시간제 버프로 쓰지 않는 능력치: 최대 체력(끝날 때 현재 체력까지 깎일 수 있다), 대시 충전 횟수·치명타 초과분 변환(시간제로 의미가 없다).</summary>
    public static bool BlocksStat(StatType type)
        => type == StatType.Health || type == StatType.DashCharges || type == StatType.CritOverflowConversion;
    public static string StatBlockReason(StatType type)
        => BlocksStat(type) ? $"'{ItemStatEffect.StatTitleFor(type)}'은(는) 능력치 버프로 쓰지 않습니다. 상시 효과는 '능력치 보정'을 쓰세요." : null;

    public static string TriggerText(ItemBuffTrigger t) => t switch
    {
        ItemBuffTrigger.Dash => "대시", ItemBuffTrigger.Evade => "회피", ItemBuffTrigger.Hurt => "피격",
        ItemBuffTrigger.BasicAttackHit => "기본 공격 적중", ItemBuffTrigger.Kill => "적 처치",
        ItemBuffTrigger.Swap => "교대", ItemBuffTrigger.Crit => "치명타", ItemBuffTrigger.RoomEnter => "방 입장",
        ItemBuffTrigger.Periodic => "일정 시간", ItemBuffTrigger.RoomClear => "방 클리어", _ => t.ToString()
    };

    /// <summary>개수가 반영된 저장 단위 보정치.</summary>
    public float Amount(int count) => value * Mathf.Max(0, count);
    public bool ScalesToPercent => ItemStatEffect.ScalesToPercentFor(statType, isPercent);
    public bool ShowsPercentSign => ItemStatEffect.ShowsPercentSignFor(statType, isPercent);
    public float DisplayAmount(int count) => Amount(count) * (ScalesToPercent ? 100f : 1f);

    /// <summary>버프 하나를 건다. source 는 버프마다 다른 키(ItemTriggerBuffs.Buff)라 주머니의 상시 보정과 섞이지 않는다.</summary>
    public void Apply(CharacterStat stat, object source, int count)
    {
        if (stat == null || BlocksStat(statType)) return;
        if (isPercent) stat.Mods.AddPercent(source, statType, Amount(count));
        else           stat.Mods.AddFlat(source, statType, Amount(count));
    }

    protected override string AutoText(int count)
        => $"{(trigger == ItemBuffTrigger.Periodic ? WhenText : TriggerText(trigger) + " 후")} {Num(duration)}초 동안 {ItemStatEffect.StatTitleFor(statType)} {DisplayAmount(count):+0.##;-0.##;0}{(ShowsPercentSign ? "%" : "")}{CooldownNote}";

    // 버프는 시간이 있어 ItemPouch 가 ItemTriggerBuffs 규칙으로 켜고 끈다(계기 → Fire). 바로 끝나는 행동이 아니라 여기서는 하지 않는다.
    public override void Execute(in ItemProcContext context, int count) { }

    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        base.FillTokens(count, tokens);
        tokens["값"] = Num(DisplayAmount(count));
        tokens["1개값"] = Num(DisplayAmount(1));
        tokens["능력치"] = ItemStatEffect.StatTitleFor(statType);
        tokens["시간"] = Num(duration);
    }

    public override string TokenHelp => "{시간} 지속 시간(초) · {값} 개수 반영 수치 · {1개값} 1개당 수치 · {능력치} 능력치 이름 · " + base.TokenHelp;
}

// ── 계기 효과 바탕(26/12/05, 12/06 능력치 버프도 이 아래로) ──────────────────────────────────────────────────
// 계기 + 행동. 공통 바탕(ItemProcEffect)은 계기만 갖고, 행동마다 파생 클래스가 자기 칸만 가진다 — 툴에는 그 행동에 필요한 칸만 보인다.
// 새 행동은 파생 클래스 하나([ItemEffectInfo] + Execute)로 늘린다. 실행은 ItemPouch 가 계기 이벤트를 듣고 부른다.

/// <summary>계기 효과가 실행될 때 받는 정보.</summary>
public readonly struct ItemProcContext
{
    public readonly CharacterStat player;
    public readonly Vector2 origin;      // 플레이어 몸 가운데
    public readonly Vector2 direction;   // 대시 계기면 대시 방향, 아니면 바라보는 방향
    private readonly System.Func<ItemProcEffect, object> sourceFor;   // 효과마다 다른 출처(보호막 등). 없으면 효과 객체
    public ItemProcContext(CharacterStat player, Vector2 origin, Vector2 direction, System.Func<ItemProcEffect, object> sourceFor = null)
    { this.player = player; this.origin = origin; this.direction = direction; this.sourceFor = sourceFor; }
    /// <summary>이 효과의 출처 키. ItemPouch 가 아이템+효과 id 마다 하나를 주어 값을 고쳐 효과가 다시 만들어져도 같은 출처로 덮어쓴다.</summary>
    public object SourceFor(ItemProcEffect effect) => sourceFor?.Invoke(effect) ?? effect;
}

[System.Serializable]
public abstract class ItemProcEffect : ItemEffect
{
    [Tooltip("이 일이 일어나면 행동한다.")]
    public ItemBuffTrigger trigger = ItemBuffTrigger.Dash;
    [Tooltip("발동한 뒤 이 시간(초) 동안은 계기가 다시 일어나도 무시한다. 계기가 'N초마다'면 이 값이 간격이다. 0 = 대기 없음.")]
    [Min(0f)] public float cooldown = 0f;

    /// <summary>문장 앞머리. 'N초마다'는 간격을 넣어 "45초마다".</summary>
    public string WhenText => trigger == ItemBuffTrigger.Periodic ? $"{Num(cooldown)}초마다" : When(trigger);
    /// <summary>자동 문구 끝에 붙는 재사용 대기 안내('N초마다'는 간격이라 붙이지 않는다).</summary>
    protected string CooldownNote => trigger != ItemBuffTrigger.Periodic && cooldown > 0f ? $" (재사용 대기 {Num(cooldown)}초)" : "";

    /// <summary>계기가 일어났을 때 ItemPouch 가 부른다. count = 이 아이템 보유 개수.</summary>
    public abstract void Execute(in ItemProcContext context, int count);

    /// <summary>문장 앞머리: "대시할 때", "방에 들어갈 때" 등.</summary>
    public static string When(ItemBuffTrigger t) => t switch
    {
        ItemBuffTrigger.Dash => "대시할 때", ItemBuffTrigger.Evade => "회피할 때", ItemBuffTrigger.Hurt => "피격될 때",
        ItemBuffTrigger.BasicAttackHit => "기본 공격이 적중할 때", ItemBuffTrigger.Kill => "적을 처치할 때",
        ItemBuffTrigger.Swap => "교대할 때", ItemBuffTrigger.Crit => "치명타가 날 때", ItemBuffTrigger.RoomEnter => "방에 들어갈 때",
        ItemBuffTrigger.Periodic => "일정 시간마다", ItemBuffTrigger.RoomClear => "방을 클리어할 때",
        _ => t.ToString()
    };

    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        tokens["계기"] = trigger == ItemBuffTrigger.Periodic ? $"{Num(cooldown)}초마다" : ItemTriggerBuffEffect.TriggerText(trigger);
        tokens["대기"] = Num(cooldown);
    }
    public override string TokenHelp => "{계기} 계기 이름 · {대기} 재사용 대기(초) · " + base.TokenHelp;
}

/// <summary>
/// 계기: 피격 무효. 계기가 일어나면 플레이어의 '피격 무효' 횟수를 이 값으로 맞춘다(더해서 쌓지 않는다 — 남은 횟수가 더 많으면 그대로).
/// 무효는 CharacterHealth 가 실제로 맞는 피해 1번에 쓴다: 회피·무적으로 끝난 접촉과 상태이상 피해(중독·출혈 틱 등)에는 쓰지 않는다.
/// 예: 수호의 부적 = 계기 '방 입장', 횟수 1 → 방마다 첫 피격 무효.
/// </summary>
[ItemEffectInfo("계기: 피격 무효", "계기가 일어나면 다음 피격을 정한 횟수만큼 무효로 한다(피해·경직·넉백·상태이상 모두). 횟수는 쌓이지 않고 맞춰진다. 상태이상 피해(중독·출혈 틱 등)에는 쓰지 않는다. 예: 방 입장 + 1회 = 방마다 첫 피격 무효.")]
[System.Serializable]
public class ItemHitBlockEffect : ItemProcEffect
{
    [Tooltip("계기마다 맞출 무효 횟수. 개수가 늘어도 그대로다.")]
    [Min(1)] public int charges = 1;
    [Tooltip("막아서 횟수가 모자라면 이 시간(초)이 지난 뒤 무효 횟수로 다시 채운다(게임 시간). 0 = 계기로만 채운다. 26/12/06")]
    [Min(0f)] public float rechargeAfterBlock = 0f;

    public ItemHitBlockEffect() { trigger = ItemBuffTrigger.RoomEnter; }

    public override void Execute(in ItemProcContext context, int count)
    {
        var health = context.player != null ? context.player.Health : null;
        if (health != null) health.SetHitBlocks(Mathf.Max(health.HitBlocks, charges));
    }

    protected override string AutoText(int count)
        => $"{(trigger == ItemBuffTrigger.Periodic ? WhenText : When(trigger) + "마다")} 다음 피격 {charges}회 무효"
           + (rechargeAfterBlock > 0f ? $", 막은 뒤 {Num(rechargeAfterBlock)}초가 지나면 다시 채움" : "") + CooldownNote;
    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        base.FillTokens(count, tokens);
        tokens["값"] = charges.ToString();
        tokens["채움"] = Num(rechargeAfterBlock);
    }
    public override string TokenHelp => "{값} 무효 횟수 · {채움} 다시 채우는 시간(초) · " + base.TokenHelp;
}

/// <summary>
/// 계기: 투사체. 계기가 일어나면 투사체 1발(ItemProjectile)을 쏜다. 대시 계기면 대시 방향, 아니면 바라보는 방향.
/// 피해 = 플레이어 공격력 x 비율(1개당) x 보유 개수. 발 수·속도·사거리는 개수와 무관. 피해 갈래는 아이템(치명타 없음).
/// 예: 바람 칼날 = 계기 '대시', 비율 0.25, 관통 → 3개면 공격력 75%.
/// </summary>
[ItemEffectInfo("계기: 투사체", "계기가 일어나면 투사체 1발을 쏜다(대시 계기면 대시 방향, 아니면 바라보는 방향). 피해는 공격력 비율이고 보유 개수만큼 합산된다. 치명타는 없다. 그림 칸을 비우면 임시 그림을 쓴다.")]
[System.Serializable]
public class ItemProjectileEffect : ItemProcEffect
{
    [Tooltip("피해 = 공격력 x 이 값(1개당). 0.25 = 공격력 25%. 보유 개수만큼 합산한다.")]
    [Min(0f)] public float attackRatio = 0.25f;
    [Tooltip("날아가는 속도(유닛/초).")]
    [Min(0.1f)] public float speed = 14f;
    [Tooltip("날아가는 거리(유닛). 다 날면 사라진다. 벽에 닿으면 먼저 멈춘다.")]
    [Min(0.1f)] public float range = 7f;
    [Tooltip("켜면 길 위의 적을 한 번씩 모두 맞히고, 끄면 첫 적에서 사라진다.")]
    public bool pierce = true;
    [Tooltip("날아가는 그림. 오른쪽을 향한 그림을 넣으면 날아가는 방향으로 돌아간다. 비우면 임시 그림.")]
    public Sprite sprite;

    /// <summary>개수가 반영된 피해.</summary>
    public float Damage(float attack, int count) => Mathf.Max(0f, attack) * Mathf.Max(0f, attackRatio) * Mathf.Max(0, count);

    public override void Execute(in ItemProcContext context, int count)
    {
        if (context.player == null) return;
        ItemProjectile.Launch(context.player.gameObject, context.origin, context.direction, Damage(context.player.ATK, count), speed, range, pierce, sprite);
    }

    private string Way => trigger == ItemBuffTrigger.Dash ? "진행 방향" : "바라보는 방향";
    protected override string AutoText(int count)
        => $"{WhenText} {Way}으로 투사체 1발 (공격력 {Num(Mathf.Max(0f, attackRatio) * count * 100f)}%{(pierce ? ", 관통" : "")}){CooldownNote}";
    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        base.FillTokens(count, tokens);
        tokens["값"] = Num(Mathf.Max(0f, attackRatio) * count * 100f);
        tokens["1개값"] = Num(Mathf.Max(0f, attackRatio) * 100f);
    }
    public override string TokenHelp => "{값} 개수 반영 공격력 비율(%) · {1개값} 1개당 비율(%) · " + base.TokenHelp;
}

/// <summary>
/// 계기: 보호막(26/12/06). 계기가 일어나면 보호막을 1개당 양 x 보유 개수로 다시 채운다(남은 보호막에 더하지 않는다 — 효과마다 출처가 하나).
/// 예: 휴대용 방어막 장치 = 계기 '방 입장', 1개당 6 → 방마다 보호막. 옛 '방 입장 시 보호막'을 옮긴 것.
/// 야전식당 요리 버프도 이 효과를 '방 입장 보호막'으로 읽는다(RestaurantRun.ShieldAmount).
/// </summary>
[ItemEffectInfo("계기: 보호막", "계기가 일어나면 보호막을 준다. 개수만큼 합산되고, 다시 일어나면 남은 보호막에 더하지 않고 다시 채운다. 예: 방 입장 = 방마다 보호막.")]
[System.Serializable]
public class ItemShieldProcEffect : ItemProcEffect
{
    [Tooltip("1개당 보호막 양. 보유 개수만큼 합산한다.")]
    [Min(0f)] public float amount = 6f;

    public ItemShieldProcEffect() { trigger = ItemBuffTrigger.RoomEnter; }

    public float Amount(int count) => Mathf.Max(0f, amount) * Mathf.Max(0, count);

    public override void Execute(in ItemProcContext context, int count)
    {
        var status = context.player != null ? context.player.Status : null;
        if (status != null) status.SetShield(context.SourceFor(this), Amount(count));
    }

    private string Lead => trigger == ItemBuffTrigger.Periodic ? WhenText : When(trigger) + "마다";
    protected override string AutoText(int count) => $"{Lead} 보호막 {Num(Amount(count))}{CooldownNote}";
    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        base.FillTokens(count, tokens);
        tokens["값"] = Num(Amount(count));
        tokens["1개값"] = Num(Mathf.Max(0f, amount));
    }
    public override string TokenHelp => "{값} 개수 반영 보호막 · {1개값} 1개당 보호막 · " + base.TokenHelp;
}

/// <summary>
/// 계기: 회복(26/12/06). 계기가 일어나면 체력을 회복한다(고정치 또는 최대 체력 비율, 보유 개수만큼 합산). 음수는 0 — 회복 효과가 피해를 주지 않는다.
/// 예: 회복의 부적 = 계기 '방 클리어', 10 → 방을 클리어할 때마다 체력 +10. 옛 '방 클리어 시 회복'을 옮긴 것.
/// </summary>
[ItemEffectInfo("계기: 회복", "계기가 일어나면 체력을 회복한다. 고정치 또는 최대 체력 비율이고 개수만큼 합산된다. 예: 방 클리어 = 방을 클리어할 때마다 회복.")]
[System.Serializable]
public class ItemHealProcEffect : ItemProcEffect
{
    [Tooltip("회복량(1개당). isPercent 면 0.1 = 최대 체력의 10%, 아니면 고정치.")]
    public float value = 10f;
    [Tooltip("true=최대 체력 비율, false=고정치.")]
    public bool isPercent = false;

    public ItemHealProcEffect() { trigger = ItemBuffTrigger.RoomClear; }

    /// <summary>1개당 회복량. 음수는 0.</summary>
    public float ResolveAmount(CharacterHealth health)
    {
        if (health == null) return 0f;
        return Mathf.Max(0f, isPercent ? health.MaxHP * value : value);
    }

    public override void Execute(in ItemProcContext context, int count)
    {
        var health = context.player != null ? context.player.Health : null;
        if (health == null || health.IsDead) return;
        float amount = ResolveAmount(health) * Mathf.Max(0, count);
        if (amount > 0f) health.Heal(amount);
    }

    private float DisplayAmount(int count) => value * count * (isPercent ? 100f : 1f);
    private string Lead => trigger == ItemBuffTrigger.Periodic ? WhenText : When(trigger) + "마다";
    protected override string AutoText(int count) => $"{Lead} 체력 회복 +{Num(DisplayAmount(count))}{(isPercent ? "%" : "")}{CooldownNote}";
    protected override void FillTokens(int count, Dictionary<string, string> tokens)
    {
        base.FillTokens(count, tokens);
        tokens["값"] = Num(DisplayAmount(count));
        tokens["1개값"] = Num(DisplayAmount(1));
    }
    public override string TokenHelp => "{값} 개수 반영 회복량 · {1개값} 1개당 회복량 · " + base.TokenHelp;
}
