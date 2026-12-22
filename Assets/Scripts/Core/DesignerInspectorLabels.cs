using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>표시 사전(인스펙터·제작실 공용). 저장 키/애니메이션 태그/Resources 경로는 번역하지 않는다.</summary>
public static class DesignerInspectorLabels
{
    private static readonly Regex Tokens = new Regex(@"[A-Z]+(?=[A-Z][a-z]|\d|$)|[A-Z]?[a-z]+|\d+|[가-힣]+", RegexOptions.Compiled);
    private static readonly Dictionary<string, string> Words = ParseWords();
    private static readonly Dictionary<string, string[]> Specific = ParseSpecific();
    private static readonly Dictionary<string, string> Translations = new Dictionary<string, string>();

    private static Dictionary<string, string> ParseWords()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in WordData.Split(new[] {';', '\n', '\r'}, StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('='); if (eq > 0) result[pair.Substring(0, eq).Trim()] = pair.Substring(eq + 1).Trim();
        }
        return result;
    }
    // 단어 사전에 두 번 나온 키(대소문자 무시, ParseWords와 같다). 뒤의 값이 이기므로 앞의 줄을 고쳐도 화면이 바뀌지 않는다(X25-22).
    // DesignerInspectorCheck.RunWordKeys(-Suite Typography)가 비어 있는지 본다.
    internal static IEnumerable<string> DuplicateWordKeys()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in WordData.Split(new[] {';', '\n', '\r'}, StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0 && !seen.Add(pair.Substring(0, eq).Trim())) yield return pair.Substring(0, eq).Trim();
        }
    }
    private static Dictionary<string, string[]> ParseSpecific()
    {
        var result = new Dictionary<string, string[]>();
        foreach (string line in SpecificData.Split(new[] {'\n', '\r'}, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Trim().Split('|');
            if (parts.Length >= 3) result[parts[0]] = parts;
        }
        return result;
    }
    public static string Translate(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        if (Translations.TryGetValue(name, out var found)) return found;
        var words = new List<string>();
        foreach (Match token in Tokens.Matches(name))
            words.Add(Words.TryGetValue(token.Value, out var translated) ? translated : token.Value);
        string result = string.Join(" ", words).Trim();
        Translations[name] = result;
        return result;
    }
    public static IEnumerable<string> UnknownWords(string name)
    {
        foreach (Match token in Tokens.Matches(name))
            if (Regex.IsMatch(token.Value, "[a-zA-Z]") && !Words.ContainsKey(token.Value)) yield return token.Value;
    }
    private static string Key(FieldInfo f) => f.DeclaringType.Name + "." + f.Name;

    // 퇴역한 연출 번호(재생하는 코드 없음, X22-13·C-087). 카탈로그(FeedbackCatalog.asset)에 칸이 없고 FeedbackSetup의 누락 보충·
    // 등록 검사도 건너뛴다. 열거형 멤버와 번호는 정수 직렬화 때문에 남긴다(번호를 당기면 다른 효과가 된다).
    // 되살리려면 여기서 빼고 Tools/연출/프리팹 배선 확인 및 누락 연결을 실행한다(기본 칸이 다시 생긴다).
    public static readonly HashSet<FeedbackCue> RetiredCues = new HashSet<FeedbackCue>
    {
        FeedbackCue.MinionReady, FeedbackCue.MinionReturn, FeedbackCue.ProjectileTrail, FeedbackCue.HomingTrail,
        FeedbackCue.ReflectedTrail, FeedbackCue.SoundVariation, FeedbackCue.ProjectileReflect,
        FeedbackCue.PerfectGuardFlash, FeedbackCue.PerfectGuardRing, FeedbackCue.GuardRaise
    };

    public static GUIContent Content(FieldInfo field, string fallback, string existingHelp, bool code = false)
    {
        if (field == null) return new GUIContent(fallback, existingHelp);
        string label = Translate(field.Name);
        string help = field.GetCustomAttribute<TooltipAttribute>()?.tooltip ?? existingHelp ?? "";
        if (Specific.TryGetValue(Key(field), out var exact) || Specific.TryGetValue("*." + field.Name, out exact)) { label = exact[1]; help = exact[2]; }
        // 화면에 보이는 [KoLabel] 이름을 써야 검색·대체 설명이 보이는 이름과 맞는다(KoLabelDrawer가 이 이름으로 그린다).
        var ko = field.GetCustomAttribute<KoLabelAttribute>();
        if (ko != null && !string.IsNullOrEmpty(ko.label)) label = ko.label;
        bool numeric = field.FieldType == typeof(float) || field.FieldType == typeof(int);
        string lower = field.Name.ToLowerInvariant();
        if (numeric && !label.Contains("("))
        {
            if (Regex.IsMatch(lower, "(duration|delay|interval|cooldown|time|seconds|windup|recovery|gap|pause|lifetime|displaytime)$") && !lower.Contains("ratio")) label += " (초)";
            else if (lower.EndsWith("angle") || lower.EndsWith("degrees")) label += " (도)";
        }
        if (string.IsNullOrEmpty(help) || !Regex.IsMatch(help, "[가-힣]"))
        {
            string original = help;
            if (field.FieldType == typeof(AnimationCurve)) help = "그래프를 클릭해 모양을 편집합니다. 시간·진행률 곡선의 축 의미는 이 컴포넌트의 사용 목적을 확인하세요.";
            else if (numeric && label.EndsWith("(초)")) help = "시간을 초 단위로 지정합니다. 값을 높이면 이 구간이 길어집니다. 0의 의미는 해당 동작의 설명을 확인하세요.";
            else if (numeric && lower.Contains("multiplier")) help = "기준 값에 곱합니다. 1 = 원래 값, 0.5 = 절반, 2 = 두 배.";
            else if (numeric && (lower.EndsWith("count") || lower.EndsWith("charges"))) help = "횟수 또는 개수입니다. 정수 단위로 조절합니다.";
            else if (numeric && (lower.EndsWith("radius") || lower.EndsWith("distance") || lower.EndsWith("length"))) help = "범위를 정하는 거리입니다. 값을 높이면 더 멀리까지 적용합니다. 월드 공간 값은 Unity 유닛 기준입니다.";
            else if (numeric && lower.EndsWith("speed")) help = "동작 속도입니다. 값을 높이면 더 빠르게 움직이거나 변합니다. 다른 배율 설정이 있으면 함께 적용됩니다.";
            else if (numeric && lower.EndsWith("ratio")) help = "기준 값에 대한 비율. 0.5 = 50%, 1 = 100%입니다.";
            else if (field.FieldType == typeof(Color)) help = "색상과 투명도를 지정합니다. A(알파)가 0이면 투명, 1이면 불투명합니다.";
            else if (field.FieldType == typeof(LayerMask)) help = "검사하거나 적용할 물리 레이어를 선택합니다. 그림의 앞뒤 순서(Sorting Layer)와는 다른 설정입니다.";
            else if (typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) help = "사용할 " + field.FieldType.Name + "을 연결합니다. 기존 연결을 바꾸기 전에 사용처를 확인하세요.";
            else if (field.FieldType == typeof(bool)) help = "체크하면 이 기능을 사용합니다.";
            else help = label + " 설정입니다.";
            if (!string.IsNullOrEmpty(original)) help += "\n기존 설명: " + original;
        }
        var range = field.GetCustomAttribute<RangeAttribute>();
        if (range != null) help += $"\n조절 범위: {range.min:g} ~ {range.max:g}.";
        var min = field.GetCustomAttribute<MinAttribute>();
        if (min != null) help += $"\n최솟값: {min.min:g}.";
        help += "\n코드: " + Key(field);
        if (code) label += " · " + field.Name;
        return new GUIContent(label, help);
    }

    // 제작실용 한 묶음: 라벨(단위 꼬리 없음), 설명(Tooltip·기본 설명·범위·코드 이름), 단위, 화면 배율(0.04 ↔ 4%).
    // SpecificData 4번째 칸은 단위, 5번째 칸은 배율이다. Content는 3칸까지만 읽으므로 에디터 표시는 그대로다.
    public static (string label, string help, string unit, float scale) Describe(FieldInfo field)
    {
        var c = Content(field, field.Name, null);
        string label = c.text, unit = null; float scale = 1f;
        if (label.EndsWith(" (초)", StringComparison.Ordinal)) { unit = "초"; label = label.Substring(0, label.Length - 4); }
        else if (label.EndsWith(" (도)", StringComparison.Ordinal)) { unit = "도"; label = label.Substring(0, label.Length - 4); }
        if (Specific.TryGetValue(Key(field), out var exact) || Specific.TryGetValue("*." + field.Name, out exact))
        {
            if (exact.Length > 3 && exact[3].Length > 0) unit = exact[3];
            if (exact.Length > 4 && exact[4].Length > 0) scale = float.Parse(exact[4], System.Globalization.CultureInfo.InvariantCulture);
        }
        var named = field.GetCustomAttribute<InspectorNameAttribute>();
        if (named != null && label == Translate(field.Name)) label = named.displayName; // 사전에 없을 때만 InspectorName
        return (label, c.tooltip, unit, scale);
    }
    public static string EnumLabel(Type type, string name) =>
        type.GetField(name)?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? name; // StatusType.Stun → "기절"

    private const string SpecificData = @"
FeedbackCatalog.dashTrailRampDuration|대시 잔상 간격 변화 시간|출발부터 이 시간이 지나면 끝 간격에 도달합니다.
FeedbackCatalog.dashTrailIntervalRange|대시 잔상 간격 배율 (시작/끝)|기존 잔상 간격에 곱합니다. 1은 기존과 같습니다.

FeedbackRecipe.enabled|사용|끄면 이 신규 연출만 중단합니다.
FeedbackRecipe.intensity|연출 강도|0은 끄기, 1은 기본 강도입니다. 원본 그림은 확대하지 않습니다.
FeedbackRecipe.cue|효과 번호|후보 문서와 같은 번호입니다.
FeedbackRecipe.title|이름|기획자가 찾는 표시 이름입니다.
FeedbackRecipe.description|설명|이 효과가 언제 나오는지 설명합니다.
FeedbackRecipe.prefab|월드 효과 프리팹|프리팹의 선과 아이콘을 사용합니다. 비어 있는 화면/소리 전용 효과도 있습니다.
FeedbackRecipe.shape|도형 형태|별·고리·점·연결선 등을 선택합니다.
FeedbackRecipe.color|색상|원본 캐릭터 색을 바꾸지 않습니다.
FeedbackRecipe.duration|지속 시간|이 시간이 지나면 효과를 정리합니다.
FeedbackRecipe.delay|시작 지연|호출된 뒤 기다리는 시간입니다.
FeedbackRecipe.count|빛 조각 수|프리팹에 있는 최대 16개 선에서 사용합니다.
FeedbackRecipe.radius|퍼지는 거리|월드 유닛입니다. 원본 도트 크기를 늘리지 않습니다.
FeedbackRecipe.width|선 굵기|0.03125는 32 PPU 기준 1픽셀입니다.
FeedbackRecipe.drift|진행 중 이동|효과 로컬 좌표의 이동량입니다.
FeedbackRecipe.minimumTier|최소 성장 단계|0 기본 / 1 강화 / 2 진화 / 3 최종.
FeedbackRecipe.scaleWithTier|성장에 따른 강약 적용|성장 단계의 입자 수·거리·강도를 곱합니다.
FeedbackRecipe.interval|같은 효과 최소 간격|짧은 시간에 몰리는 동일 효과의 출력을 제한합니다.
FeedbackRecipe.motion|움직임 곡선|가로는 수명 비율, 세로는 진행 비율입니다.
FeedbackTier.intensity|연출 강도|0은 끄기, 1은 기본 강도입니다. 원본 그림은 확대하지 않습니다.
FeedbackTier.title|이름|기획자가 찾는 표시 이름입니다.
FeedbackTier.density|입자 수 배율|원본 프리팹 한도 안에서 적용합니다.
FeedbackTier.reach|퍼지는 거리 배율|그림 배율은 바꾸지 않습니다.
FeedbackCatalog.enabled|전체 연출 사용|기존·신규 연출을 함께 켜고 끕니다. 게임 판정과 로딩 완료 대기는 유지합니다.
FeedbackCatalog.intensity|신규 연출 강도|번호별 연출(01~102) 전체 강도 배율. 0이면 시각 연출을 모두 끕니다. 소리(효과의 소리 묶음)에는 적용하지 않습니다. 기존 연출의 수치는 아래 원본 조절에서 변경합니다.
FeedbackCatalog.simultaneousBursts|동시에 남길 월드 효과 수|전투가 몰려도 이 수를 넘게 생성하지 않습니다.
FeedbackCatalog.burstsPerFrame|프레임당 월드 효과 제한|한 프레임에 생성할 최대 효과 수입니다.
FeedbackCatalog.soundsPerFrame|프레임당 추가 효과음 제한|기존 공격 소리 외에 덧붙이는 소리의 수입니다.
FeedbackCatalog.tiers|성장 단계|기본·강화·진화·최종 순서입니다.
FeedbackCatalog.effects|개별 연출|번호는 이펙트 후보 문서와 같습니다.
FeedbackCatalog.overlayPrefab|화면 연출 프리팹|GameManager에 실제 배치된 프리팹입니다.
FeedbackCatalog.lowHealthRatio|저체력 기준 비율|이 비율 아래일 때 화면 가장자리가 호흡합니다.
FeedbackCatalog.lowHealthInterval|저체력 호흡 주기|가장자리 밝기가 반복되는 시간입니다.
FeedbackCatalog.ambientInterval|환경 효과 반복 간격|포탈·드롭·환경 먼지의 생성 간격입니다.
FeedbackCatalog.trailInterval|탄환·대시 보조 잔광 간격|높이면 성기게 생성합니다.
FeedbackCatalog.waterInterval|물가 파문 간격|플레이어 주변 물가만 검사합니다.
FeedbackCatalog.dirtColor|흙 발걸음 색|기본 지면 색입니다.
FeedbackCatalog.stoneColor|돌 발걸음 색|타일 이름에 stone/rock/brick이 있는 지면입니다.
FeedbackCatalog.waterColor|물가 발걸음 색|인접 물 타일이 있을 때 적용합니다.
FeedbackCatalog.slowMotionScale|보스 처치 감속 배율|1이면 원래 속도입니다.
FeedbackCatalog.slowMotionSeconds|보스 처치 감속 시간|실제 시간 기준으로 끝납니다.
FeedbackBurst.lines|빛 조각 참조|프리팹에 실제 배치한 선입니다.
FeedbackBurst.icon|원본 아이콘|원본 배율 1배를 유지합니다.
FeedbackOverlay.canvasRect|화면 캔버스|좌표 변환 기준입니다.
FeedbackOverlay.iconSize|HUD 알림 아이콘 크기|중첩 알림 등에 쓰는 최대 UI 크기입니다. 습득 아이콘은 바닥에서 보이던 화면 크기를 유지합니다.
AutoDestroyEffect.catalogEffect|Catalog 연결 종류|해당 기존 연출의 사용 체크를 따릅니다. 연결 안 함이면 기존 동작을 유지합니다.
AutoDestroyEffect.playbackSpeed|그림 재생 배속|1은 기존 재생 속도입니다. 그림 크기와 이동 판정은 바꾸지 않습니다.
ExistingFeedbackEntry.cue|기존 연출 종류|기존 효과의 분류입니다.
ExistingFeedbackEntry.enabled|사용|이 종류의 기존 연출을 켜고 끕니다.
ExistingFeedbackEntry.title|이름|Catalog에서 보일 이름입니다.
ExistingFeedbackEntry.description|설명|조절 방법과 주의점입니다.
ExistingFeedbackEntry.sources|원본 설정 연결|값을 복사하지 않고 실제 원본의 설정을 편집합니다.
FeedbackCatalog.existingEffects|기존 연출|원본 값과 개체별 차이를 유지하는 조절 목록입니다.
FeedbackOverlay.healAbsorbDuration|회복 구슬 흡수 시간|체력바에 도착한 구슬이 작아지며 흡수되는 시간(초)입니다.
FeedbackOverlay.motes|화면 아이콘 풀|에디터에 미리 배치한 이미지입니다.
FeedbackOverlay.edges|가장자리 표시|상·우·하·좌 순서입니다.
FeedbackOverlay.bagAnchor|가방 도착점|아이템 아이콘이 날아갈 위치입니다.
FeedbackOverlay.healthAnchor|체력바 기본 도착점|미리보기용 기본 위치입니다. 실제 회복은 HUD의 회복될 빈 구간을 따라갑니다.
FeedbackOverlay.skillAnchor|스킬 준비 위치|스킬 준비 완료 표시 위치입니다.
FeedbackOverlay.goldAnchor|골드 표시 위치|구매 피드백 위치입니다.
FeedbackSurface.kind|환경 종류|포탈·풀·먼지·드롭 중 선택합니다.
FeedbackSurface.visibleDistance|주변 표시 거리|플레이어가 이 거리 안에 있을 때만 반복 효과를 만듭니다.
FeedbackSurface.touchDistance|풀 반응 거리|가까이 들어올 때 한 번 잎 파편을 만듭니다.
FeedbackSurface.offset|효과 위치 보정|게임 판정 위치를 바꾸지 않고 연출 위치만 옮깁니다.
MainMinionDataSO.feedbackTier|연출 성장 단계|미니언 강화 단계가 추가됩니다.
MainMinionDataSO.feedbackColor|계통 연출 색|기사·무사의 적중 연출 색입니다.
MainMinionDataSO.soundProfile|소리 프로필|비우면 그림 프리팹의 소리 프로필을 씁니다. 새 소환수(복제)에 다른 소리를 줄 때 고릅니다.
EnemyMinionDataSO.impactColor|피격 재질 색|금속은 노랑, 뼈는 흰색 등으로 조절합니다.
EnemyMinionDataSO.AttackSound|공격음|공격할 때 냅니다(소리 화면이 아니라 여기서 고릅니다).
MeleeDodgeController.upwardEffectState|위쪽 대시 이펙트 상태|위쪽 대시에 재생할 Animator 상태 이름입니다. 기본은 원본 Aseprite 태그 Up입니다.
MeleeDodgeController.downwardEffectState|아래·수평 대시 이펙트 상태|아래쪽 또는 수평 대시에 재생할 Animator 상태 이름입니다. 기본은 Down입니다. 좌우는 이동 방향에 맞춰 반전합니다.
BaseAIPatternSO.attackRangeInset|공격 거리 안쪽 여유 (유닛)|사거리에서 이 거리만큼 더 접근한 뒤 공격합니다. 0이면 사거리 경계에서 공격합니다.
BaseAIPatternSO.rangedFleeThreshold|후퇴하는 원거리 기준 (유닛)|공격 사거리가 이 값 이상인 일반 적은 공격 대기 중 후퇴합니다. 돌진형은 제외됩니다.
BaseAIPatternSO.fleeTriggerDistance|후퇴 시작 거리 (유닛)|공격 대기 중 플레이어가 이 거리 안에 있으면 후퇴합니다.
BaseAIPatternSO.fleeStepDistance|한 번에 후퇴할 거리 (유닛)|새 후퇴 목적지를 이 거리만큼 떨어진 곳에서 찾습니다.
BaseAIPatternSO.fleeArrivalDistance|후퇴 목적지 갱신 거리 (유닛)|현재 목적지까지 남은 거리가 이 값보다 작으면 다음 후퇴 방향을 고릅니다.
BaseAIPatternSO.fleeSpreadAngle|후퇴 방향 흔들림 (도)|플레이어 반대 방향에서 좌우로 무작위 선택할 각도입니다. 0이면 바로 뒤로 물러납니다.
BaseAIPatternSO.fallbackAttackWindup|타격 이벤트가 없을 때 예고 (초)|공격 애니메이션이나 OnHitEvent가 없을 때 사용할 준비 시간입니다. 이벤트가 있으면 해당 시각을 따릅니다.
BaseAIPatternSO.attackAnimationIntervalRatio|공격 간격 중 모션 비율|공격 간격의 이 비율 안에 모션이 끝나도록 빠르게 재생합니다. 0.9는 90%입니다.
NormalRoomEvent.spawnStartDelay|방 진입 후 소환 대기 (초)|방에 들어간 뒤 카메라가 자리 잡도록 기다리는 시간입니다. 0이면 바로 소환 절차를 시작합니다.
NormalRoomEvent.combineAllWaves|모든 웨이브를 한 번에 소환|이 방에서만 층의 모든 웨이브 적을 첫 웨이브에 합칩니다. 총 적 수와 웨이브별 증강은 유지합니다. 튜토리얼 직접 배치는 그대로 사용합니다.
AugmentReward.itemCount|아이템 개수|아이템 보상으로 바닥에 떨어뜨릴 개수입니다. 보유 중첩 한도를 초과하지 않도록 추첨합니다.
AugmentReward.maximumItemTier|아이템 허용 등급|4는 전체, 2는 1~2등급입니다. 해당 등급의 획득 가능한 아이템이 없으면 보상 후보에서 제외합니다.
PlayerOcclusionMist.bodyCoverageHeight|몸통 가림 기준|발에서 머리까지의 비율입니다. 이 높이를 가릴 때 안개가 펼쳐집니다.
NormalRoomEvent.spawnTelegraphDuration|몬스터 등장 예고 (초)|일반 웨이브와 튜토리얼 배치 몬스터가 등장하기 전 바닥 예고가 차오르는 시간입니다.
NormalRoomEvent.spawnTelegraphScale|등장 예고 크기 배율|몬스터 등장 위치 표시의 가로·세로 크기입니다. 몬스터 크기나 피해 판정은 바꾸지 않습니다.
NormalRoomEvent.superArmorEnemyCount|웨이브 슈퍼아머 몬스터 수|일반 랜덤 웨이브에서 슈퍼아머를 주는 몬스터 수입니다. 0이면 주지 않습니다. 튜토리얼 직접 배치에는 적용하지 않습니다.
NormalRoomEvent.spawnSuperArmorAmount|소환 시 슈퍼아머 게이지|무작위로 선정된 일반 몬스터에게 주는 슈퍼아머 양입니다. 엘리트·보스의 영구 슈퍼아머 설정과 별개입니다.
BossRoomEvent.spawnStartDelay|방 진입 후 소환 대기 (초)|방에 들어간 뒤 카메라가 자리 잡도록 기다리는 시간입니다. 0이면 바로 소환 절차를 시작합니다.
EliteRoomEvent.spawnStartDelay|방 진입 후 소환 대기 (초)|방에 들어간 뒤 카메라가 자리 잡도록 기다리는 시간입니다. 0이면 바로 소환 절차를 시작합니다.
BaseEntity.attackHitActiveDuration|기본 공격 판정 유지 (초)|공통 기본 공격 히트박스가 타격 순간 이후 남아 있는 시간입니다. 별도 보스·스킬 판정은 각 패턴 설정을 따릅니다.
BaseEntity.attackSoundVolume|공격 효과음 볼륨|유닛 공격 효과음의 볼륨입니다. 전체 효과음 볼륨과 곱해집니다.
MeleeCombatController.attackHitActiveDuration|평타 판정 유지 (초)|플레이어 평타 히트박스의 활성 시간입니다. 모션이나 콤보 수는 변경하지 않습니다.
PlayerController.walkAnimationReferenceSpeed|걷기 모션 1배속 기준 속도|이 이동속도일 때 걷기 모션을 원래 속도로 재생합니다. 실제 이동속도는 바꾸지 않습니다.
PlayerController.walkAnimationSpeedRange|걷기 모션 배속 범위|X는 최소, Y는 최대 재생 배속입니다. 이동·대시·공격 판정 시간에는 영향이 없습니다.
MinionActionSkillSO.teleportTargetDistance|근접 스킬의 대상과 간격 (유닛)|대상 앞이나 뒤로 순간이동하는 스킬에서 대상 중심과 떨어질 거리입니다. 원거리형 스킬에는 적용하지 않습니다.
EliteChargerAIPatternSO.leapImpactDelay|착지 후 타격 예고 (초)|착지 공격 히트박스의 마지막 예고 시간입니다. 실제 타격 대기도 같은 값을 사용합니다.
EliteChargerAIPatternSO.impactHitActiveDuration|휩쓸기·착지 판정 유지 (초)|휩쓸기와 착지 타격 히트박스가 활성 상태로 남아 있는 시간입니다.
EliteChargerAIPatternSO.wallChargeMaxDuration|벽 돌진 최대 시간 (초)|벽을 향한 특수 돌진의 최대 진행 시간입니다. 먼저 벽을 만나면 기존 벽 충돌 처리가 적용됩니다.
TitleCrystalBallSettingsSO.layer1|어둠 원 1 (뒤쪽)|원 바깥을 어둡게 덮는 뒤쪽 원. 2겹이 겹친 안쪽이 가장 밝습니다.
TitleCrystalBallSettingsSO.layer2|어둠 원 2 (앞쪽)|원 바깥을 어둡게 덮는 앞쪽 원. 마우스에 따라 더 많이 움직입니다.
DashCooldownUI.usedPipAlpha|충전 중 대시 칸 불투명도|사용한 대시 칸의 밝기입니다. 0이면 보이지 않고 1이면 완전히 표시됩니다.
PlayerController.uiIconGap|툴팁과 F 표시 간격 (유닛)|툴팁 위쪽 끝에서 F 아이콘 아래쪽 끝까지의 간격입니다. 상호작용 대상 선택에는 영향이 없습니다.
PlayerStateUI.unavailableSkillAlpha|사용 불가 스킬 불투명도|사용할 수 없는 스킬 아이콘의 불투명도입니다. 0이면 숨기고 1이면 원래 밝기로 표시합니다.
PlayerStateUI.healFillDuration|회복 게이지 채움 시간|구슬 도착 후 체력바와 숫자가 차오르는 시간(초)입니다. 실제 체력은 즉시 회복합니다.
PlayerStateUI.healFillCurve|회복 게이지 채움 곡선|구슬 도착 후 시간(가로)에 따른 회복 표시 진행률(세로, 0~1)입니다.
SkillExplainUI.statsRefreshInterval|스탯 표시 갱신 간격 (초)|정보창의 스탯 수치를 새로 읽는 간격입니다. 작을수록 빠르게 반영되지만 갱신 횟수가 늘어납니다.
DebuffIcon.triggeredScale|상태이상 아이콘 강조 배율|상태이상 아이콘을 표시할 때 적용하는 크기 배율입니다.
DebuffIcon.triggeredOutlineDistance|상태이상 아이콘 외곽선 두께|아이콘의 빨간 외곽선 두께입니다. X와 Y는 UI 픽셀 단위입니다.
DebuffIcon.triggeredOutlineColor|상태이상 아이콘 외곽선 색|상태이상이 활성화되었을 때 아이콘에 표시할 외곽선 색입니다.
SoundManager.bgmCrossfadeDuration|방 배경음 교체 시간 (초)|방 이동 시 이전 배경음에서 새 배경음으로 바뀌는 시간입니다. 0이면 즉시 전환합니다. 코드에서 시간을 명시하면 그 값이 우선합니다.
StatusBalanceSO.defaultDuration|공통 기본 지속시간|별도 시간이 없는 출혈·중독·비폭·취약의 지속시간(초)입니다. 공격이나 스킬에 명시한 시간은 그 설정을 따릅니다.
StatusBalanceSO.stunDuration|기절 기본 지속시간|공격에서 시간을 지정하지 않은 기절의 기본 지속시간(초)입니다.
StatusBalanceSO.stunMinDuration|기절 최소 시간|일반 공격으로 부여하는 기절의 최소 시간(초)입니다. 보스 그로기처럼 제한을 우회하는 기절에는 적용하지 않습니다.
StatusBalanceSO.stunMaxDuration|기절 최대 시간|일반 공격으로 부여하는 기절의 최대 시간(초)입니다. 최소 시간보다 작게 입력하면 최소 시간으로 보정합니다.
StatusBalanceSO.freezeDuration|빙결 기본 지속시간|공격에서 시간을 지정하지 않은 빙결의 기본 지속시간(초)입니다.
StatusBalanceSO.stunImmunityDuration|기절 종료 후 내성|기절이 자연 종료된 뒤 다시 기절하지 않는 시간(초)입니다. 0이면 내성이 없습니다.
StatusBalanceSO.freezeImmunityDuration|빙결 파괴 후 내성|피해로 빙결이 깨진 뒤 다시 얼지 않는 시간(초)입니다. 자연 종료에는 적용하지 않습니다.
StatusBalanceSO.freezeBreakDamage|빙결 파괴 추가 피해|일반 빙결을 타격으로 해제할 때 추가되는 고정 피해입니다. 무기 전용 빙결 효과와는 별개입니다.|피해
StatusBalanceSO.bleedAtkRatio|출혈 1회 피해 비율|출혈 틱 1회 피해 = 출혈을 건 공격자의 공격력(물리 증폭 포함) x 이 비율입니다. 0.1은 공격력의 10%입니다. 걸리는 순간의 공격력을 기억합니다.|%|100
StatusBalanceSO.bleedTickInterval|출혈 피해 간격|출혈 피해 사이의 간격(초)입니다. 초당 피해 = 1회 피해 / 이 값입니다.|초
StatusBalanceSO.bleedFallbackTickDamage|공격력 모를 때 1회 피해|공격력을 알 수 없는 출처(디버그 키 등)가 출혈을 걸었을 때 쓰는 틱 피해입니다.|피해
StatusBalanceSO.poisonTickDamage|중독 1회 피해|중독이 한 번 발동할 때의 고정 피해입니다. 초당 피해는 이 값 / 중독 피해 간격입니다.|피해
StatusBalanceSO.poisonTickInterval|중독 피해 간격|중독 피해 사이의 간격(초)입니다. 작을수록 자주 피해를 주므로 초당 피해도 늘어납니다.
StatusBalanceSO.bloodPopThreshold|비폭 발동 스택|이 스택에 도달하면 폭발하고 스택을 소모합니다.|스택
StatusBalanceSO.bloodPopDamage|비폭 폭발 피해|비폭이 자신과 주변 대상에게 주는 고정 피해입니다.|피해
StatusBalanceSO.bloodPopRadius|비폭 폭발 반지름|비폭의 폭발 반지름(Unity 유닛)입니다. 표시 크기와 타격 범위를 함께 바꿉니다.|유닛
StatusBalanceSO.bloodPopFuse|비폭 폭발 예고|비폭 폭발 전에 표시하는 예고 시간(초)입니다. 0이면 즉시 타격합니다.|초
StatusBalanceSO.bloodPopHitDuration|비폭 판정 유지 시간|비폭 폭발의 타격 판정이 남는 시간(초)입니다.
StatusBalanceSO.vulnerableDamageBonus|취약 추가 물리 피해 비율|취약 상태에서 받는 물리 피해의 추가 비율입니다. 0.2는 +20%입니다. 다른 피해 유형에는 적용하지 않습니다.|%|100
StatusBalanceSO.reactiveStackCap|반응형 스택 상한|출혈·취약이 쌓을 수 있는 최대 스택입니다. 지속시간이 끝나면 스택은 전부 사라집니다.|스택
StatusBalanceSO.reactiveStacksPerAction|동작 1회 스택|평타 1타(현현)·LShift 대시 1회·교대 때 나가는 대시 1회·진입 일격이 쌓는 스택입니다. 여러 번 맞아도 대상마다 한 번입니다.|스택
StatusBalanceSO.reactiveStacksPerSkill|우클릭 스킬 1회 스택|우클릭 스킬 1회가 쌓는 스택입니다. 다단히트도 대상마다 한 번입니다.|스택
StatusBalanceSO.bleedBurstAtkRatio|출혈 터짐 계수|교대 진입 일격으로 터질 때 피해 = 스택 × 공격력 × 이 값입니다. 방어 무시·치명타 없음·취약 보너스 없음.|%|100
StatusBalanceSO.exposeDuration|약점 노출 시간|취약이 터진 뒤 약점 노출이 유지되는 시간(초)입니다. 약점 노출은 다시 터지지 않습니다.|초
StatusBalanceSO.exposeBonusPerStack|약점 노출 스택당 피해 증가|약점 노출 중 받는 모든 피해 증가 = 터진 취약 스택 × 이 값입니다. 0.04는 스택당 +4%입니다.|%|100
*.closeRange|근거리 구간 (유닛)|이 거리 이내를 근거리로 봅니다. 보스의 근거리 후보는 휩쓸기/찌르기입니다.
*.midRange|중거리 구간 끝 (유닛)|근거리 밖부터 이 거리까지는 중거리(찌르기/도약), 더 멀면 원거리(도약)입니다.
*.engageRange|공격 개시 거리 (유닛)|이 거리 안에 들어오면 공격 후보를 고릅니다. 밖에 있으면 추격하되 추격 제한 시간을 따릅니다.
*.attackGap|다음 패턴 전 대기 (초)|패턴을 마친 뒤 다음 공격을 허용하기까지의 간격. 패턴 후 회복 시간과 함께 전체 템포를 결정합니다.
*.chaseTimeLimit|공격 전 최대 추격 시간 (초)|공격 개시 거리 밖에서도 이 시간 이상 추격하면 현재 거리의 패턴을 시도합니다.
*.postPatternRecovery|패턴 후 회복 시간 (초)|패턴 종료 뒤 쉬는 시간. 다음 패턴 전 대기와 함께 조절합니다.
*.sweepStepDistance|휩쓸기 전진 거리 (유닛)|0 = 제자리에서 휩쓸기. 양수면 해당 거리 전방에 부채꼴을 예고하고 그곳으로 전진해 타격합니다.
*.sweepHalfAngle|휩쓸기 반각 (도)|부채꼴 전체 각도의 절반. 90이면 전체 180도 반원입니다.
*.basicAttackWindup|평타 예고 시간 (초)|공격을 준비하는 시간. 늘리면 피하거나 카운터를 맞출 여유가 늘어납니다.
*.hitboxSize|타격 판정 크기 (가로 / 세로)|월드 공간의 타격 판정 크기입니다. 그림 크기와는 별도로 적용됩니다.
*.useUnscaledTime|일시정지 중에도 진행|켜면 히트스톱이나 일시정지에도 실제 시간 기준으로 연출을 진행합니다.
*.unscaledTime|일시정지 중에도 진행|켜면 일시정지와 무관하게 실제 시간으로 연출합니다.
*.turnSpeed|최대 회전 속도 (도/초)|초당 꺾을 수 있는 각도입니다. 작게 하면 완만하게 추적합니다. 0의 동작은 개별 스크립트의 사용처를 확인하세요.
*.hitFlashDuration|피격 섬광 시간 (초)|공격을 맞은 뒤 밝게 반짝이는 시간입니다.
*.hitFlashStrength|피격 섬광 강도 (0~1)|0 = 섬광 없음, 1 = 최대 섬광입니다.
*.damageMultiplier|피해 배율|기본 피해에 곱합니다. 1 = 기본 피해, 1.5 = 150% 피해.
*.castDuration|시전 시간 (초)|시전 동작의 전체 시간입니다. 애니메이션 이벤트가 있으면 실제 타격 시점은 해당 이벤트를 따릅니다.
*.normalPositionPunchTime|일반 숫자 위치 반동 시간 (초)|일반 데미지 숫자가 튀었다 제자리로 돌아오는 시간입니다.
*.normalScalePunchTime|일반 숫자 확대 시간 (초)|일반 데미지 숫자의 크기 반동 시간입니다.
*.criticalPunchTime|치명타 숫자 확대 시간 (초)|치명타 숫자가 커졌다 되돌아오는 시간입니다.
*.criticalShakeTime|치명타 숫자 회전 시간 (초)|치명타 숫자가 회전하며 흔들리는 시간입니다.
*.criticalShakeAngle|치명타 숫자 회전 강도 (도)|숫자 회전 흔들림의 각도입니다. 크게 하면 더 과장됩니다.
ItemSO.itemName|이름|화면에 보이는 이름입니다. 세이브는 에셋 이름(또는 새 콘텐츠 키)으로 저장하므로 바꿔도 세이브가 깨지지 않습니다.
ItemSO.description|설명|툴팁·보상 카드·주머니에 보이는 설명입니다.
ItemSO.shopDescription|상점 설명|상점 카드에만 보입니다. 비우면 설명을 씁니다.
ItemSO.icon|아이콘|비우면 바닥 픽업의 기본 아이콘을 씁니다.
ItemSO.tier|등급|가격과 색이 등급에서 정해집니다.
ItemSO.maxStack|최대 보유|같은 아이템을 가질 수 있는 최대 개수입니다.|개
ItemSO.exclusiveGroup|함께 못 갖는 묶음|이름이 같은 다른 아이템을 가지고 있으면 이 아이템을 얻을 수 없고 보상·상점에도 나오지 않습니다. 예: 목숨·죽음 유예 아이템에 같은 이름(부활)을 적습니다. 비우면 제한 없음.
ItemLivesEffect.lives|목숨(1개당)|맞는 피해 1번을 목숨 1개로 막습니다. 개수만큼 합산합니다.|개
ItemLivesEffect.tickThreshold|틱 기준 피해|상태이상 틱 한 번의 피해가 이 값 이상이면 목숨을 씁니다. 작으면 체력으로 받습니다.|
ItemLivesEffect.grace|잃은 뒤 보호 시간|목숨을 잃은 뒤 이 시간 동안은 맞는 피해를 목숨 없이 막습니다.|초
ItemReprieveEffect.duration|유예 시간|치명상을 입은 뒤 이 시간 안에 방을 클리어하면 살아납니다.|초
ItemReprieveEffect.tempHealth|유예 체력|유예 동안 보호막으로 보이고 시간에 따라 고르게 닳습니다. 이보다 큰 피해를 받으면 죽습니다.|
ItemReprieveEffect.reviveRatio|살아날 때 체력|최대 체력의 이 비율로 살아납니다.|%|100
ItemDashRuleEffect.interval|대시 간격|충전 횟수 대신 마지막 대시에서 이 시간이 지나면 다시 대시합니다.|초
ItemDashRuleEffect.intervalPerCopy|1개당 간격 감소|보유 개수가 1개 늘 때마다 간격을 이만큼 줄입니다.|초
ItemDashRuleEffect.minInterval|최소 간격|간격이 이보다 짧아지지 않습니다(0.1초 밑으로는 못 내립니다).|초
ItemDashRuleEffect.noInvulnerability|대시 무적 없음|켜면 대시하는 동안 무적이 걸리지 않습니다.
ItemSwapChargeEffect.perSecond|1초당 피해(1개당)|교대가 준비된 뒤 기다린 1초마다 다음 진입 일격 피해가 이만큼 오릅니다. 개수만큼 합산합니다.|%|100
ItemSwapChargeEffect.max|상한|피해 증가의 최대값입니다.|%|100
ItemSO.availableAsReward|보상·상점 등장|켜면 방 보상에 나오고, 상점 진열 후보면 상점에도 나옵니다.
ItemEffect.label|메모|게임에 보이지 않습니다. 자동 문구가 없는 효과에서만 표시 문구 대신 쓰입니다.
ItemEffect.displayText|표시 문구|주머니에 보일 문구입니다. 비우면 자동 문구를 씁니다.
ItemEffect.activation|켜지는 때|성장 목표 달성 후면 같은 아이템의 성장 목표를 채운 뒤에 켜집니다. 아이템에 성장 목표가 없으면 켜지지 않습니다.
ItemGrowthGoalEffect.goal|목표|무엇을 채울지입니다. 받은 피해는 체력이 실제로 깎인 양(보호막이 막은 양 제외), 전투 중은 적이 남아 있는 동안, 1칸은 방 격자 한 칸(0.5유닛)입니다.
ItemGrowthGoalEffect.target|목표량|채워야 하는 양입니다. 같은 아이템을 여러 개 가져도 목표와 진행도는 하나입니다.
ItemStatEffect.statType|능력치|
ItemStatEffect.value|수치|
ItemStatEffect.isPercent|비율 보정|켜면 비율(합연산), 끄면 고정치입니다.
ItemStatEffect.condition|조건|이 보정이 켜지는 때입니다. 체력 미만·이상·정확히는 아래 '체력 기준'과 비교하고, 교대 대기 중은 교대 재사용 대기가 도는 동안, 전투 중은 살아 있는 적이 남아 있는 동안입니다.
ItemStatEffect.threshold|체력 기준|체력 조건이 비교하는 최대 체력 비율입니다. 정확히는 반올림한 %가 같을 때입니다.|%|100
ItemStatEffect.scaling|비례|수치를 이것에 비례시킵니다. 진화 단계 합은 장착한 두 소환수의 진화 단계 합(진화 전 0), 보스 처치 수는 이번 판에 처치한 스테이지 보스 수, 잃은 목숨 수는 이번 판에 잃은 목숨 수입니다.
ItemStatEffect.stepTable|단계별 배수|선택 칸입니다. 쉼표로 0부터의 배수를 적으면 수치 × 배수가 됩니다(예: 0, 1, 2, 4). 마지막 뒤로는 마지막 값을 씁니다. 비우면 수치 × 단위 수입니다.
ItemAllStatsEffect.value|비율(1개당)|공격·최대 체력·방어력·이동 속도·공격 속도에 같은 비율을 더합니다. 개수만큼 합산합니다.|%|100
ItemAllStatsEffect.critChance|치명타 확률(1개당)|치명타 확률을 고정치로 더합니다(게임이 고정치만 읽습니다). 0이면 없음.|%p
ItemAllStatsEffect.critDamage|치명타 피해(1개당)|치명타 피해를 고정치로 더합니다. 0이면 없음.|%p
ItemAllStatsEffect.condition|조건|이 보정이 켜지는 때입니다. 체력 미만·이상·정확히는 아래 '체력 기준'과 비교하고, 교대 대기 중은 교대 재사용 대기가 도는 동안, 전투 중은 살아 있는 적이 남아 있는 동안입니다. 체력 조건이면 최대 체력 몫은 빠집니다.
ItemAllStatsEffect.threshold|체력 기준|체력 조건이 비교하는 최대 체력 비율입니다. 정확히는 반올림한 %가 같을 때입니다.|%|100
ItemAllStatsEffect.scaling|비례|수치를 이것에 비례시킵니다. 진화 단계 합은 장착한 두 소환수의 진화 단계 합(진화 전 0), 보스 처치 수는 이번 판에 처치한 스테이지 보스 수, 잃은 목숨 수는 이번 판에 잃은 목숨 수입니다.
ItemAllStatsEffect.stepTable|단계별 배수|선택 칸입니다. 쉼표로 0부터의 배수를 적으면 수치 × 배수가 됩니다(예: 0, 1, 2, 4). 마지막 뒤로는 마지막 값을 씁니다. 비우면 수치 × 단위 수입니다.
ItemHealProcEffect.value|회복량(1개당)|계기마다 회복하는 양입니다. 개수만큼 합산합니다.
ItemHealProcEffect.isPercent|최대 체력 비율|켜면 최대 체력의 비율로 회복합니다.
ItemShieldProcEffect.amount|보호막(1개당)|계기마다 보호막을 이 양 × 개수로 다시 채웁니다. 남은 보호막에 더하지 않습니다.
ItemDashChargeEffect.copiesPerCharge|몇 개마다 +1|대시 횟수가 1 늘어나는 개수입니다.|개
ItemStatusDurationEffect.bonus|지속 시간 증가(1개당)|적에게 거는 상태이상의 지속 시간이 늘어납니다. 개수만큼 합산합니다. 경직·약점 노출은 늘지 않고, 기절은 2초를 넘지 않습니다.|%|100
ItemTriggerBuffEffect.duration|지속 시간|버프가 유지되는 시간입니다. 개수가 늘어도 그대로입니다.|초
ItemTriggerBuffEffect.statType|능력치|
ItemTriggerBuffEffect.value|수치|1개당 보정치입니다. 개수만큼 합산하고, 음수면 감소합니다.
ItemTriggerBuffEffect.isPercent|비율 보정|켜면 비율(합연산), 끄면 고정치입니다.
ItemProcEffect.trigger|계기|이 일이 일어나면 행동합니다. 방 입장은 새 방에 들어갈 때 1번, 대시는 LShift 대시, 회피는 회피율로 공격이 빗나간 경우(대시 무적 아님), 기본 공격 적중은 평타가 적에게 맞은 경우입니다.
ItemProcEffect.chance|발동 확률|계기가 일어났을 때 발동할 확률입니다. 100 = 늘 발동. 실패하면 재사용 대기를 쓰지 않습니다.|%|100
ItemProcEffect.chancePerCopy|확률 개수 합산|켜면 확률이 보유 개수만큼 더해집니다(최대 100%).
ItemProcEffect.everyNth|N번째마다|계기를 세어 N번째마다 발동합니다. 0·1이면 매번입니다.|번째
ItemProcEffect.nthPerCopy|1개당 N 감소|보유 개수가 1개 늘 때마다 N을 이만큼 줄입니다.|
ItemProcEffect.nthMin|N 최소|줄어도 N은 이 값 밑으로 내려가지 않습니다.|
ItemProcEffect.streakCount|연속 횟수|연속 조건입니다. 정한 시간 안에 계기가 이 횟수만큼 일어나면 발동하고 기록을 비웁니다. 0·1이면 끕니다.|번
ItemProcEffect.streakWindow|연속 시간|연속 조건의 시간입니다.|초
ItemProcEffect.choiceGroup|택일 묶음|같은 아이템에서 번호가 같은 계기 효과는 계기마다 하나만 무작위로 발동합니다. 0이면 묶지 않습니다.
ItemTriggerBuffEffect.untilRoomExit|그 방에 있는 동안|켜면 시간 대신 지금 방에 있는 동안 유지하고, 다른 방에 들어가면 끝납니다.
ItemSwapCooldownCutEffect.mode|줄이는 방식|남은 대기 %는 남은 교대 대기의 비율, 초는 고정 초, 초기화는 대기를 바로 끝냅니다.
ItemSwapCooldownCutEffect.amount|양(1개당)|남은 대기 %면 비율(5 = 5%), 초면 초입니다. 개수만큼 합산합니다.
ItemDashGaugeEffect.amount|충전(1개당)|대시 충전 시간의 이 비율만큼 게이지를 채웁니다. 개수만큼 합산합니다.|%|100
ItemEmpowerEffect.target|대상|강화할 공격입니다.
ItemEmpowerEffect.damage|피해 증가(1개당)|강화된 공격의 피해 증가입니다. 개수만큼 합산합니다.|%|100
ItemEmpowerEffect.charges|강화 횟수|강화되는 공격 횟수입니다. 다시 일어나면 이 횟수까지만 채웁니다.|회
ItemEmpowerEffect.duration|유지 시간|강화가 남아 있는 시간입니다. 0이면 쓸 때까지입니다.|초
ItemProcEffect.cooldown|재사용 대기|발동한 뒤 이 시간 동안은 계기가 다시 일어나도 무시합니다. 계기가 'N초마다'면 이 값이 간격입니다. 0이면 대기 없음. 게임 시간이라 일시정지 중엔 멈추고 방을 옮기는 중에도 흐릅니다.|초
ItemHitBlockEffect.rechargeAfterBlock|다시 채우는 시간|막아서 횟수가 모자라면 이 시간이 지난 뒤 무효 횟수로 다시 채웁니다. 0이면 계기로만 채웁니다.|초
ItemHitBlockEffect.charges|무효 횟수|계기마다 다음 피격을 이 횟수만큼 무효로 합니다. 쌓이지 않고 이 값으로 맞춰지며, 상태이상 피해(중독·출혈 틱 등)에는 쓰지 않습니다.|회
ItemProjectileEffect.attackRatio|피해(공격력 비율)|1개당 피해입니다. 25 = 공격력 25%. 보유 개수만큼 합산하며 치명타는 없습니다.|%|100
ItemProjectileEffect.speed|속도|날아가는 속도입니다.|유닛/초
ItemProjectileEffect.range|사거리|날아가는 거리입니다. 벽에 닿으면 먼저 멈춥니다.|유닛
ItemProjectileEffect.pierce|관통|켜면 길 위의 적을 한 번씩 모두 맞히고, 끄면 첫 적에서 사라집니다.
ItemProjectileEffect.windBlade|바람 칼날로 셈|켜면 능력치 '바람 칼날 피해'와 '바람 칼날 사거리'를 받습니다. 바람 칼날 가족 아이템의 투사체에 켭니다.
ItemProjectileEffect.sprite|그림|날아가는 그림입니다. 오른쪽을 향한 그림을 넣으면 날아가는 방향으로 돌아갑니다. 비우면 임시 그림을 씁니다.
MinionDataSO.minionName|이름|게임과 제작실에 보이는 이름입니다. 에셋 이름과 따로 바꿀 수 있습니다.
EnemyMinionDataSO.maxHP|최대 체력||체력
EnemyMinionDataSO.attack|공격력|한 번 공격의 기본 피해입니다.|피해
EnemyMinionDataSO.attackSpeed|공격 속도|공격이 끝난 뒤 다음 공격까지 1/값 초를 기다립니다. 실제 주기는 공격 모션 + 1/값 초입니다.|회/초
EnemyMinionDataSO.defense|방어력|그 자체가 피해 감소율입니다. 75%에서 잘립니다.|%
EnemyMinionDataSO.moveSpeed|이동 속도|1초에 움직이는 거리(유닛)입니다.
EnemyMinionDataSO.attackRange|공격 사거리|이 거리 안이면 공격합니다.|유닛
EnemyMinionDataSO.detectRange|감지 범위|이 거리 안의 플레이어를 발견하고 쫓아옵니다.|유닛
EnemyMinionDataSO.baseEvasion|회피율|0이면 회피하지 않습니다.|%|100
EnemyMinionDataSO.baseAccuracy|명중률|100%면 무조건 맞힙니다.|%|100
EnemyMinionDataSO.onHitSlow|적중 감속|평타가 맞힌 대상의 이동 속도를 이만큼 줄입니다. 0이면 감속하지 않습니다.|%|100
EnemyMinionDataSO.onHitSlowSeconds|적중 감속 시간|감속이 이어지는 시간입니다. 다시 맞으면 처음부터 다시 적용합니다.|초
EnemyMinionDataSO.attackType|공격 속성|물리·마법 태그입니다. 피해는 공격력으로 계산합니다.
EnemyMinionDataSO.tier|등급|피해 갈래·엘리트 방 추첨·미니맵 표시가 이 값으로 정해집니다.
EnemyMinionDataSO.isPhaseVariant|2페이즈 데이터|켜져 있으면 스폰 추첨에서 빠집니다. 2페이즈 연결은 Unity에서 합니다.
EnemyMinionDataSO.aiPattern|AI 패턴|대기·추격·공격을 정하는 행동 패턴입니다. 같은 종류의 패턴만 고를 수 있습니다.
EnemyClusterSO.clusterName|군집 이름|제작실과 전투 설정에 보이는 이름입니다.
EnemyCount.enemyData|적|
EnemyCount.count|마릿수|웨이브 하나에 나오는 수입니다. 층 마릿수 배율이 곱해집니다.|마리
FloorBossEntry.floor|층|
FloorBossEntry.boss|보스|
GrowthRegistrySO.startingItem|시작 아이템|새 게임과 옛 세이브에 없을 때 1개 지급합니다.
ShopRegistrySO.itemPool|상점 아이템 후보|진열할 아이템 후보입니다. 구매하면 바로 주머니에 들어갑니다. 중첩 한도가 찬 아이템은 골드를 쓰기 전에 구매를 막고, 주머니가 없을 때만 바닥에 드롭합니다.
ShopRegistrySO.itemTierPrice|아이템 등급별 가격 (골드)|상점 구매가입니다. 칸 0 = 1등급 … 칸 3 = 4등급. 아이템마다 적지 않고 등급으로 정합니다.
ShopRegistrySO.itemTierRewardWeight|아이템 등급별 보상 등장 비중|방 보상으로 아이템이 떨어질 때 이 등급 아이템 한 개가 뽑힐 상대 비중입니다. 칸 0 = 1등급 … 칸 3 = 4등급. 모두 같으면 후보 아이템마다 같은 확률이고, 0 이면 그 등급은 방 보상으로 나오지 않습니다. 상점 진열에는 영향이 없습니다.
ShopRegistrySO.normalClearGold|일반 방 클리어 골드|일반 방 · 증강 방을 깼을 때 기본으로 주는 골드입니다. 증강 '골드' 보상과 증강 카드 문구의 골드 수치도 이 값을 따릅니다.
ShopRegistrySO.enhanceCostPerLevel|강화 단계당 추가 비용 (골드)|기본 강화 비용 + 현재 단계 × 이 값. 상점당 강화 제한은 강화 NPC/디버그 옵션에서 결정합니다.
MainMinionDataSO.isEvolvedForm|진화로만 얻음|켜면 마을 소환수 선택과 보상 카드에서 빠지고 진화로만 얻습니다.|
MainMinionDataSO.evolutions|진화 형태|이 소환수가 진화할 수 있는 소환수입니다. 보통 둘입니다.|
MainMinionDataSO.evolveRequiredLevelOverride|진화 필요 강화 단계|-1이면 공통값(InventoryManager)을 씁니다.|단계
MainMinionDataSO.minionSkill|우클릭 스킬|활성 소환수의 우클릭 스킬입니다. 여러 소환수가 함께 쓰면 고칠 때 모두 바뀝니다.|
MinionFinisher.hitCount|타수|0이면 자동 공격을 하지 않습니다.|회
MinionFinisher.damageMultiplier|피해 배율|1타 피해 = 플레이어 공격력 × 이 값 × 강화 × 무기 × 자동 공격 공통 배율(플레이어 화면).|배
MinionFinisher.summonAttackDistance|공격 거리|적과 이 거리까지 다가가 공격합니다.|유닛
MinionFinisher.element|속성|마법이면 플레이어의 마법 피해 증폭을 탑니다.|
MinionFinisher.onHitStatus|적중 상태이상|타격 때 거는 상태이상입니다. 없음이면 걸지 않습니다(지속은 상태이상 공통값).|
MinionFinisher.hitBoxSize|판정 크기|자동 공격 판정 상자의 폭·높이(유닛)입니다.|유닛
MinionFinisher.spawnOffset|조준 방향 밀기|소환수를 조준 방향으로 미는 거리입니다. 대각선 조준에서 판정을 적 높이에 맞춥니다.|유닛
MinionFinisher.causesHitstun|경직|켜면 맞은 적이 잠깐 멈춥니다.|
MinionFinisher.knockbackForce|넉백 세기|0이면 밀지 않습니다.|
MinionFinisher.superArmorDamage|슈퍼아머 삭감|맞은 적의 슈퍼아머를 이만큼 깎습니다.|
MinionDashModifier.element|속성|마법이면 플레이어의 마법 피해 증폭을 탑니다.|
MinionDashModifier.onHitStatus|적중 상태이상|타격 때 거는 상태이상입니다. 없음이면 걸지 않습니다(지속은 상태이상 공통값).|
MinionDashModifier.pushesEnemies|밀침|켜면 맞은 적을 대쉬 방향으로 밀칩니다.|
MinionDashModifier.pushForce|밀침 거리|밀침이 켜졌을 때만 씁니다.|유닛
MinionActionSkillSO.element|속성|마법이면 플레이어의 마법 피해 증폭을 탑니다.|
MinionActionSkillSO.onHitStatus|적중 상태이상|타격 때 거는 상태이상입니다. 없음이면 걸지 않습니다(지속은 상태이상 공통값).|
MinionDashModifier.hitAtOrigin|출발점 판정|켜면 대쉬 경로 대신 출발 지점에 원형 판정 하나를 남깁니다.|
MinionDashModifier.width|경로 폭|경로 판정의 폭입니다. 0이면 경로 판정이 없습니다.|유닛
MinionDashModifier.originRadius|출발점 반지름|출발점 판정 원의 반지름입니다.|유닛
MinionDashModifier.hitCount|타수|0이면 피해 없음(연출만)입니다.|회
MinionDashModifier.damageMultiplier|피해 배율|타당 피해 = 플레이어 공격력 × 이 값.|배
MainMinionDataSO.entryStrike|교대 진입 일격|Space 교대 때 이 소환수가 들어오면서 내는 일격입니다. 다른 반응형 상태이상을 터뜨리고 이 소환수의 상태이상을 겁니다.|
MinionEntryStrike.damageMultiplier|진입 일격 피해 배율|피해 = 플레이어 공격력 × 이 값. 0이면 진입 일격을 내지 않습니다(터짐·부여도 없음).|배
MinionEntryStrike.radius|진입 일격 반지름|고른 적을 중심으로 한 원형 판정의 반지름입니다.|유닛
MinionEntryStrike.causesHitstun|진입 일격 경직|켜면 맞은 적이 잠깐 멈춥니다.|
MinionEntryStrike.hitBoxPrefab|진입 일격 히트박스|비우면 플레이어 프리팹의 출발점 원형 히트박스를 씁니다.|
MainMinionDataSO.standbyInfusions|현현 효과|필드에 현현해 있을 때(활성 칸) 플레이어 평타에 붙는 상태이상들입니다. 효과마다 따로 추첨합니다.|
MinionStandbyInfusion.status|상태이상|현현 중일 때 플레이어 평타에 거는 상태이상입니다.|
MinionStandbyInfusion.chance|확률|휘두르기 1회마다 효과마다 따로 추첨합니다. 100%면 항상 붙습니다.|%|100
MinionStandbyInfusion.swings|적용 타|모든 타 또는 3타만.|
MinionStandbyInfusion.duration|지속 시간|0이면 상태이상 공통 지속시간입니다.|초
MinionEnhanceStep.basicAttackMultiplier|자동 공격 강화 배율|기본 대비 총 배율입니다. 1 = 강화 없음.|배
MinionEnhanceStep.dashDamageMultiplier|대쉬 강화 배율|기본 대비 총 배율입니다. 1 = 강화 없음.|배
MinionEnhanceStep.skillDamageMultiplier|스킬 강화 배율|기본 대비 총 배율입니다. 1 = 강화 없음.|배
MinionAnimSet.duration|시전 시간|애니메이션 전체가 이 길이에 맞춰 재생됩니다. 0이면 1초.|초
MinionDashAnim.clipDuration|대쉬 연출 클립 시간|0이면 클립의 원래 길이입니다.|초
SkillSO.cooldownTime|재사용 대기|우클릭 스킬의 쿨타임입니다(쿨감 적용 전).|초
SkillSO.skillSound|시전음|스킬을 쓸 때 냅니다.
SkillSO.skillSoundVolume|시전음 볼륨||%|100
PlayerAttackSoundData.attackClips|공격 소리|콤보 공격마다 이 중 하나를 냅니다(직전과 같은 파일은 피함).
PlayerAttackSoundData.playerHurtClips|플레이어 피격 소리|플레이어가 맞을 때 냅니다.
PlayerAttackSoundData.pitchIncreasePerCombo|콤보당 음높이 상승|콤보 단계마다 공격 소리 음높이에 더합니다.
PlayerAttackSoundData.maxPitch|최대 음높이|콤보 음높이 상승의 상한입니다.
PlayerAttackSoundData.dodgeClips|구르기 소리|연출 '20 대시 출발'에 소리가 있으면 그것이 대신 납니다.
PlayerAttackSoundData.dodgeVolume|구르기 볼륨|
PlayerAttackSoundData.attackVolume|공격 볼륨|
PlayerAttackSoundData.playerHurtVolume|플레이어 피격 볼륨|
MinionActionSkillSO.hitBoxSize|판정 크기|스킬 판정 상자의 폭·높이(유닛)입니다.|유닛
MinionActionSkillSO.damageMultiplier|타당 피해 배율|타당 피해 = 플레이어 공격력 × 이 값 × 강화.|배
MinionActionSkillSO.hitCount|타수|구역 충격파(구역 2 이상)면 무시되고 구역마다 1타입니다.|회
MinionActionSkillSO.zoneCount|구역 수|1이면 끔. 2 이상이면 직선 박스를 나눠 차례로 터집니다.|개
PlayerController.movementAccelerationTime|출발 가속 시간 (초)|이동 입력 후 목표 속도에 도달하는 부드러움. 작으면 즉각 출발, 크면 천천히 출발합니다.
PlayerController.movementSmoothTime|정지 감속 시간 (초)|입력을 놓았을 때 멈추는 부드러움. 작으면 단단하게 멈추고, 크면 미끄러지는 느낌입니다.
PlayerController.movementTurnTime|방향 전환 시간 (초)|반대 방향 입력에 반응하는 시간. 작으면 빠르게 꺾입니다.
PlayerController.cornerSlideDistance|모서리 비키기 거리 (유닛)|걷다가 벽·사물 모서리에 이 거리 이하로만 걸리면 멈추지 않고 옆으로 비켜 지나갑니다. 0이면 끕니다. 벽·물은 뚫지 않습니다.
MeleeDodgeController.dashSpeed|일반 대시 속도 (유닛/초)|대시 이동 속도. 총 거리는 속도와 지속 시간의 영향을 함께 받습니다.
MeleeDodgeController.dashDuration|일반 대시 지속 시간 (초)|대시 동작의 전체 시간. 속도와 함께 조절합니다.
PlayerController.attackDashSpeed|평타 준비 이동 속도 (유닛/초)|공격 모션 전에 입력 방향으로 움직입니다. 속도와 시간을 곱하면 기본 이동 거리가 됩니다.
PlayerController.attackDashDuration|평타 준비 이동 시간 (초)|이동 입력이 있는 평타에서 공격 모션 전 이동에 쓰는 시간입니다.
MeleeCombatController.comboResetTime|콤보 유지 시간 (초)|다음 평타를 이어갈 수 있는 시간입니다. 끊기면 첫 타부터 다시 시작합니다.
MeleeCombatController.lightAttackDashMultiplier|평타 준비 이동 거리 배율|1은 기본 거리입니다. 0을 설정하면 방향키를 누른 중에도 바로 공격 모션을 재생합니다.
MeleeCombatController.attackWalkSpeedMultiplier|평타 중 걷기 속도 배율|공격 모션과 후딜레이 중의 걷기 속도입니다. 0.25는 평소 걷기 속도의 25%입니다.
MeleeDodgeController.rechargeTime|대시 1회 충전 시간 (초)|소모한 대시를 충전하는 기본 시간입니다. 아이템 충전 속도 보정은 별도로 적용됩니다.
VisualSquashStretch.visual|변형할 그림 전용 오브젝트|충돌체·카메라·UI가 없는 그림 전용 Transform을 연결합니다. 물리 루트를 연결하지 마세요.
VisualSquashStretch.deformRenderer|몬스터 그림 렌더러|물리와 그림이 같은 루트인 몬스터용. _FeedbackScale 지원 재질의 정점만 변형합니다. 지정하면 그림 전용 오브젝트보다 우선합니다.
Pulse.name|동작 이름 (호출 키)|Attack / Dash / Land / Hit / Guard / Appear 등의 코드 호출 키입니다. 번역하거나 임의로 바꾸면 해당 동작이 재생되지 않습니다.
Pulse.scale|최대 변형 배율 (가로 / 세로)|1,1 = 원래 모양. 1.2,0.8 = 가로 20% 늘리고 세로 20% 압축. 물리 판정은 변하지 않습니다. 최종 변형은 각 축 0.5~1.5로 제한됩니다.
Pulse.curve|눌림·반동 곡선|X=전체 시간 중 진행률(0~1), Y=변형 적용량. 0=원래 모양, 1=설정한 최대 변형, 음수=반대 방향 반동. 양 끝은 0을 권장합니다.
AnimPhase.tag|애니메이션 태그 (호출 키)|Aseprite/Animator의 실제 태그 이름과 정확히 일치해야 합니다. 한글로 번역하지 마세요.
ImpactFeedback.arcDelay|파동 사이 간격 (초)|원형 파동이 순차적으로 퍼지는 시간차. 0이면 동시에 재생합니다.
ImpactFeedback.sparks|작은 빛 파편 목록|프리팹에 배치한 선 도형. 슬래시 원본 그림의 도트 크기와 독립적으로 움직입니다.
ImpactFeedback.sparkDuration|빛 파편 수명 (초)|파편 하나가 사라질 때까지 걸리는 시간. 전체 이펙트 수명을 넘기지 않습니다.
ImpactFeedback.sparkDelayStep|빛 파편 출발 간격 (초)|파편별 출발 시간차. 0이면 동시에 퍼집니다.
ImpactFeedback.sparkTravelDistance|빛 파편 확산 거리 (유닛)|중심에서 바깥으로 날아갈 거리. 파편 크기는 바꾸지 않습니다.
ImpactFeedback.sparkDropDistance|빛 파편 낙하 거리 (유닛)|수명이 끝날 때까지 아래로 내려갈 거리.
ImpactFeedback.emission|슬래시 발광 곡선|X=수명 진행률(0~1), Y=발광 배율. 1이 기본 밝기이며 크게 하면 더 밝습니다.
ImpactFeedback.opacity|슬래시 불투명도 곡선|X=수명 진행률(0~1), Y=원래 알파에 곱할 비율. 1=유지, 0=사라짐.
ImpactFeedback.streakLifetimeRatio|선 파편 수명 비율 (0~1)|전체 이펙트 수명 중 파편이 보이는 비율. 0.65 = 수명의 65% 지점에서 사라집니다.
ImpactFeedback.arcLifetimeRatio|원형 파동 수명 비율 (0~1)|전체 이펙트 수명 중 원형 파동이 보이는 비율입니다.
ImpactFeedback.streakScaleRange|선 파편 크기 (시작 / 끝)|원래 선 크기에 곱하는 배율. X=처음, Y=마지막.
ImpactFeedback.arcScaleRange|원형 파동 크기 (시작 / 끝)|X=처음 크기, Y=마지막 크기. 원래 선 크기에 곱합니다.
ImpactFeedback.flashScaleRange|순간 섬광 크기 (시작 / 끝)|X=처음, Y=끝. 섬광 지속 시간 동안 커집니다.
CombatTextLibrary.fallFromCenter|피해 숫자 아래로 떨어짐|켜면 피해 숫자가 맞은 대상의 몸 중심에서 나와 아래로 떨어집니다. 끄면 머리 위에서 떠오릅니다.
CombatTextLibrary.fallScale|떨어지는 거리 배율|떨어지는 거리 = 각 스타일의 떠오르는 픽셀 × 이 값입니다.|배
TextFloating.displaytime|숫자 표시 시간 (초)|숫자가 떠 있는 전체 시간입니다.
TextFloating.horizontalJitter|숫자 가로 흩어짐 (유닛)|생성 위치의 좌우 무작위 범위. 0이면 가운데에 겹칩니다.
EquipmentSO.basicRepeatHitInterval|추가 타격 사이 간격 (초)|마리오네트 등 같은 공격의 반복 타격 사이 간격입니다. 늘리면 연속 타격이 더 또렷하게 분리됩니다.
EquipmentSO.comboMultipliers|콤보별 평타 피해 배율|목록 순서가 플레이어 1타, 2타, 3타 순서입니다. 현재 3타 콤보이므로 세 항목을 유지하세요. 소환수의 평타 피해는 소환수 데이터에서 별도로 조절합니다.
EquipmentSO.basicDamagePerHit|반복 타격의 1회 피해 배율|각 추가 타격에 곱할 배율. 마리오네트 0.6 = 원래 피해의 60%.
EquipmentSO.equipmentName|이름|화면에 보이는 이름입니다. 세이브는 에셋 이름(새 콘텐츠는 content_<id>)으로 저장하므로 바꿔도 세이브가 깨지지 않습니다.
EquipmentSO.description|설명|강화 상점 카드와 설명창(V)에 보입니다.
EquipmentSO.icon|아이콘|강화 상점 카드·설명창·포탈 아이템 줄에 보입니다.
EquipmentSO.handAnimationOverride|손 애니메이션|플레이어 손 모양 덮어쓰기입니다. 비우면 기본 손입니다. 새 손은 Unity(HandPoseImporter·Viper 손 설정)에서 만듭니다.
EquipmentSO.passives|패시브|장비를 들고 있는 동안 주는 효과입니다.
EquipmentSO.upgradeOptions|강화 선택지|강화 상점이 카드로 보여 줄 다음 장비입니다. 카드는 3장까지 보입니다. 비우면 최종 장비입니다.
EquipmentSO.upgradeStage|강화 단계|착용하면 이 값이 강화 레벨입니다. 패시브의 단계당 값, 다음 강화 비용, 설명창 '강화 단계 n/3'이 씁니다.|단계
EquipmentSO.basicHitsPerContact|접촉당 타격 횟수|평타가 한 번 닿을 때 때리는 횟수입니다. 플레이어와 소환수 평타 모두입니다.|회
EquipmentSO.minionDashDamageMultiplier|소환수 대쉬 피해 배율|소환수 대쉬 공격 피해에 곱합니다.|배
EquipmentSO.serendipity|세렌디피티|켜면 평타 첫 적중마다 확률로 소환수 스킬 재사용 대기를 초기화하고 이동 속도를 올립니다.
EquipmentSO.resetChance|초기화 확률|행운만큼 더해집니다.|%|100
EquipmentSO.guaranteedProcSeconds|확정 발동 시간|이 시간 동안 안 터지면 확정으로 발동합니다.|초
EquipmentSO.moveBuffSeconds|이동 버프 시간||초
EquipmentSO.moveBuffPercent|이동 속도 증가||%|100
EquipmentPassive.label|메모|제작실 식별용. 게임에는 나오지 않습니다.
EquipmentStatPassive.effect|능력치 보정|
StatEffect.statType|능력치|
StatEffect.value|수치|
StatEffect.isPercent|비율 보정|켜면 비율(합연산), 끄면 고정치입니다.
StatEffect.valuePerLevel|단계당 증가|강화 단계마다 더하는 값(수치와 같은 단위)입니다. 0이면 단계와 무관합니다.
EquipmentConditionBuffPassive.reapplyDelay|필요한 무피격 시간|이 시간 동안 맞지 않으면 버프가 켜집니다.|초
EquipmentConditionBuffPassive.reapplyDelayPerLevel|단계당 시간 변화|음수면 단계가 오를수록 짧아집니다.|초
EquipmentConditionBuffPassive.effects|버프 능력치|
EquipmentTriggerBuffPassive.buffDuration|유지 시간|이 안에 타격하지 않으면 사라집니다.|초
EquipmentTriggerBuffPassive.damageBonus|다음 타격 피해 증가||%|100
EquipmentTriggerBuffPassive.damageBonusPerLevel|단계당 증가||%|100
GrowthRegistrySO.startingEquipment|시작 장비|새 게임의 장비이자, 세이브의 장비를 찾지 못할 때 쓰는 장비입니다.
BoneMasterBrainBase.sweepTurnSpeed|휩쓸기 최대 조준 회전 속도 (도/초)|0이면 속도 제한 없이 조준합니다. 공격 직전 조준 고정 시간에는 이 값과 무관하게 방향이 고정됩니다.
BoneMasterPhase2AIPatternSO.executionCounterAttempts|집행 카운터 시도 횟수|성공 횟수가 아니라 카운터 기회를 준 횟수입니다. 이 횟수 후 집행을 끝냅니다.
BoneMasterPhase2AIPatternSO.executionCastSpeedScale|집행 시전 시간 배율|1 = 원래 시간, 0.75 = 25% 짧은 시간. 작을수록 빨라집니다.
BoneMasterBrainBase.realCounterChance|진짜 카운터 확률 (0~1)|노란색 카운터의 확률. 0.3 = 30%. 페이크 확률과의 나머지는 일반(회색) 패턴입니다.
BoneMasterBrainBase.fakeCounterChance|페이크 카운터 확률 (0~1)|빨간색 카운터 확률. 0.2 = 20%. 맞으면 보스가 회복하며 즉시 시전하지 않습니다.
CameraSettingsSO.sunIntensity|빛 강도|F8 태양 › 빛 강도. 방 기본광·하이라이트·구름 그늘에 곱합니다.
CameraSettingsSO.sunHighlight|하이라이트|F8 태양 › 하이라이트. 해를 향한 가장자리의 밝기입니다.
CameraSettingsSO.sunColor|햇빛 색|F8 태양 › 빨강·초록·파랑. 방 기본광 색에 곱합니다.
CameraSettingsSO.bloomThreshold|블룸 밝기 기준|이보다 밝은 픽셀이 번집니다. 낮을수록 많이 번집니다.
CameraSettingsSO.bloomRadius|블룸 반경|빛이 번지는 거리입니다.
CameraSettingsSO.shaftScale|빛줄기 배율|방 프로필의 빛줄기 세기에 곱합니다.
CameraSettingsSO.mistWindScale|안개 바람 배율|안개·구름이 흐르는 속도에 곱합니다. 0이면 멈춥니다.
CameraSettingsSO.depthSuppression|공간 깊이 줄임|1이면 원경·지면 음영·공간 시차를 끕니다. F8 공간 깊이 = 1 − 이 값.
CameraSettingsSO.cloudSuppression|구름 그림자 줄임|1이면 바닥의 구름 그늘을 끕니다. F8 구름 그림자 = 1 − 이 값.
CameraSettingsSO.airSuppression|환경 입자 줄임|1이면 원경·근경 환경 입자를 끕니다. F8 환경 입자량 = 1 − 이 값.
CameraSettingsSO.roomBoundsEnabled|방 카메라 범위 사용|켜면 카메라가 지금 있는 방의 범위 밖을 비추지 않습니다. 방이 화면보다 작은 쪽은 방 가운데에 고정됩니다.
CameraSettingsSO.roomBoundsBasis|기본 범위 기준|방 그림 전체 = 벽 타일 끝까지, 바닥 끝 = 걸을 수 있는 바닥 타일 끝까지. 아래 여백은 이 선에서 더하거나 뺍니다.
CameraSettingsSO.roomBoundsMarginLeft|기본 여백 · 왼쪽|기준선에서 왼쪽으로 더 보여줄 칸 수. 음수면 그만큼 안쪽까지만 보입니다. 1칸 = 타일 한 칸.|칸
CameraSettingsSO.roomBoundsMarginRight|기본 여백 · 오른쪽|기준선에서 오른쪽으로 더 보여줄 칸 수. 음수면 그만큼 안쪽까지만 보입니다.|칸
CameraSettingsSO.roomBoundsMarginBottom|기본 여백 · 아래|기준선에서 아래로 더 보여줄 칸 수. 음수면 그만큼 안쪽까지만 보입니다.|칸
CameraSettingsSO.roomBoundsMarginTop|기본 여백 · 위|기준선에서 위로 더 보여줄 칸 수. 음수면 그만큼 안쪽까지만 보입니다.|칸
CameraSettingsSO.roomBoundsShakeOverflowPixels|흔들림 허용 넘침|화면 흔들림·타격 반동이 범위 밖으로 나갈 수 있는 최대 픽셀(640×360 기준). 0이면 범위 끝에서 흔들림이 막힙니다.|px
MapGenerationDataSO.restaurantCount|식당 수|층마다 놓는 야전식당 방의 수입니다. 전투 없는 특수방이고 보스 층에서는 보스방보다 앞에 놓입니다. 0이면 나오지 않습니다.|개
FloorTuningEntry.restaurantCount|식당 수|이 층의 야전식당 방 수입니다. -1이면 전역값을 씁니다.|개
FoodSO.foodName|이름|메뉴 카드와 레시피북에 보이는 요리 이름입니다. 세이브는 에셋 이름으로 저장하므로 바꿔도 깨지지 않습니다.
FoodSO.description|설명|메뉴 카드 설명입니다. 회복·버프 문구는 자동으로 덧붙습니다.
FoodSO.icon|아이콘|메뉴 카드 아이콘입니다.
FoodSO.kind|종류|고정 = 항상 메뉴(주먹밥), 일반 = 마을 레시피, 특산 = 특산 재료가 있어야 열립니다.
FoodSO.style|스타일|소환수 선호 판정에 씁니다(서양 = 기사·용사, 동양 = 무사·장수, 구이 = 전사). 특산 요리가 '없음'이면 연결된 일반 레시피를 따릅니다.
FoodSO.onHold|보류|켜면 메뉴와 마을 후보에 나오지 않습니다(데이터만 둡니다).
FoodSO.startsUnlocked|처음부터 해금|새 프로필에서 이미 해금된 일반 레시피입니다. 연결된 특산 레시피의 힌트도 처음부터 보입니다.
FoodSO.healRatio|회복|먹는 즉시 회복하는 최대 체력 비율입니다.|%|100
FoodSO.price|가격|골드 가격입니다. -1이면 식당 규칙의 종류별 기본 가격입니다.|G
FoodSO.buffEffects|버프|다음 식사 전까지 유지되는 효과입니다. 비우면 버프 없는 요리가 되어 기존 버프를 지우지 않습니다.
FoodSO.tag|태그|빌드 태그입니다. 특산 메뉴 가중치와 '태그 1개당' 효과에 씁니다.
FoodSO.tagBonus|태그 보너스|먹는 동안 이 태그를 몇 개 더 가진 것으로 칠지입니다(특산 요리 +2). 식당 규칙의 상한을 넘지 않습니다.|개
FoodSO.linkedRecipe|연결 레시피|특산 요리의 일반 레시피입니다. 그 레시피를 해금하면 힌트가 공개되고 연구 ★도 함께 적용됩니다.
FoodSO.ingredient|필요 재료|특산 요리를 만들 때 쓰는 특산 재료입니다(먹을 때 1개 소모).
FoodSO.hintDialogue|힌트 대사|마을에서 이 레시피를 해금하면 요리사가 말하는 대사 ID입니다(글 › 대사 편집).
FoodSO.unlockDialogue|해금 대사|재료를 들고 요리사에게 말을 걸어 이 특산 레시피를 해금할 때의 대사 ID입니다.
SpecialIngredientSO.ingredientName|이름|화면에 보이는 재료 이름입니다.
SpecialIngredientSO.description|설명|획득 문구와 판매 카드에 보입니다.
SpecialIngredientSO.icon|아이콘|판매 카드 아이콘입니다.
SpecialIngredientSO.onHold|보류|켜면 드랍과 메뉴에 나오지 않습니다(아직 정하지 않은 재료).
SpecialIngredientSO.stage|스테이지|이 재료가 나오는 스테이지입니다(층 ÷ 스테이지당 층 수, 올림).
SpecialIngredientSO.dropFromElite|엘리트 드랍|엘리트를 처치하면 떨어뜨립니다.
SpecialIngredientSO.dropFromBoss|보스 드랍|스테이지 보스를 처치하면 떨어뜨립니다.
SpecialIngredientSO.dropCount|드랍 개수|한 번에 얻는 개수입니다.|개
SpecialIngredientSO.sellRatio|매입 비율|요리사가 사 주는 가격 = 특산 요리 기본 가격 × 이 비율입니다. -1이면 식당 규칙 값입니다.|%|100
MinionFoodPreferenceSO.preferences|선호 음식|소환수 형태 하나가 한 줄입니다.
MinionFoodPreference.minion|소환수 형태|이 선호를 가진 소환수 형태(진화 형태 기준)입니다.
MinionFoodPreference.style|좋아하는 스타일|이 스타일 요리를 이 소환수를 데리고 먹으면 고유 강화가 다음 식사 전까지 붙습니다.
MinionFoodPreference.damageBonus|소환수 피해 증가|자동 공격·대시·우클릭 스킬 피해 증가입니다.|%|100
MinionFoodPreference.infusionChanceBonus|현현 확률 증가|평타 상태이상(현현 효과) 확률에 더합니다. 대시는 확률 없이 항상 걸려 영향이 없습니다.|%p|100
MinionFoodPreference.bleedDurationBonus|출혈 지속 증가|먹는 동안 모든 출혈의 지속시간에 더합니다.|초
MinionFoodPreference.bleedBurstRatioBonus|출혈 터짐 계수 증가|출혈 터짐 계수에 더합니다. 0.06이면 0.3 → 0.36입니다.
MinionFoodPreference.exposeBonusPerStackBonus|약점 노출 스택당 증가|약점 노출 스택당 피해 증가에 더합니다. 약점 노출은 취약이 가득 찼을 때만 걸립니다.|%p|100
MinionFoodPreference.reactionText|반응 문구|처음 먹었을 때 소환수 머리 위에 뜨는 문구입니다.
RestaurantRulesSO.fixedFood|고정 요리|항상 메뉴에 있는 요리(야전 주먹밥)입니다.
RestaurantRulesSO.mealTicket|식권 아이템|식권으로 쓰는 주머니 아이템입니다. 비우면 식권 기능이 꺼집니다.
RestaurantRulesSO.normalSlots|일반 메뉴 칸|해금한 일반 레시피 중 무작위로 고르는 칸 수입니다.|칸
RestaurantRulesSO.specialSlots|특산 메뉴 칸|특산 재료가 있을 때 여는 칸 수입니다.|칸
RestaurantRulesSO.fixedPrice|고정 요리 가격|주먹밥 기본 가격입니다.|G
RestaurantRulesSO.normalPrice|일반 요리 가격|일반 요리 기본 가격입니다. 식권 가격의 기본값입니다.|G
RestaurantRulesSO.specialPrice|특산 요리 가격|특산 요리 기본 가격입니다. 재료 매입가의 기준입니다.|G
RestaurantRulesSO.specialWeightBase|특산 가중치 기본|특산 메뉴 추첨 가중치의 기본값입니다.
RestaurantRulesSO.specialWeightPerTag|특산 가중치 태그당|그 요리의 태그를 1개 가질 때마다 더하는 가중치입니다.
RestaurantRulesSO.mealsPerFloor|층당 식사|한 층에서 골드로 먹을 수 있는 끼니 수입니다.|끼
RestaurantRulesSO.clearBuffOnStageBoss|보스 처치 시 버프 해제|스테이지 보스를 처치하면 음식 버프를 풉니다(엘리트는 제외).
RestaurantRulesSO.floorsPerStage|스테이지당 층|스테이지 하나의 층 수입니다. 특산 재료의 스테이지를 정합니다.|층
RestaurantRulesSO.ticketsPerVisit|방문당 식권|식당 방문 한 번에 쓸 수 있는 식권 수입니다.|장
RestaurantRulesSO.ticketExtraMeals|식권당 추가 식사|식권 한 장이 늘려 주는 이번 층 식사 횟수입니다.|끼
RestaurantRulesSO.ticketRewardChance|식권 방 보상 확률|일반·증강 방 클리어 때 식권이 함께 떨어질 확률입니다.|%|100
RestaurantRulesSO.ticketPrice|식권 상점 가격|-1이면 일반 요리 기본 가격과 같습니다.|G
RestaurantRulesSO.ingredientSellRatio|재료 매입 비율|요리사가 사 주는 가격 = 특산 요리 기본 가격 × 이 비율입니다.|%|100
RestaurantRulesSO.maxTagBonus|음식 태그 상한|음식으로 늘어나는 태그의 상한입니다.|개
RestaurantRulesSO.cookName|요리사 이름|메뉴 창 제목과 대사 화자 이름입니다.
VillageKitchenSO.expandCandidates|메뉴 늘리기 후보 수|요리사가 보여 주는 후보 수입니다. 남은 레시피가 적으면 그만큼만 나옵니다.|개
VillageKitchenSO.expandBaseCost|메뉴 늘리기 기본 비용|첫 메뉴 늘리기 비용입니다.|페소
VillageKitchenSO.expandCostGrowth|메뉴 늘리기 비용 증가|늘릴 때마다 비용에 곱하는 값입니다.|배
VillageKitchenSO.researchBaseCost|연구 기본 비용|★1 → ★2 연구 비용입니다.|페소
VillageKitchenSO.researchCostGrowth|연구 비용 증가|★가 오를 때마다 비용에 곱하는 값입니다.|배
VillageKitchenSO.maxStars|최대 ★|해금하면 ★1입니다.|★
VillageKitchenSO.buffBonusPerStar|★당 버프 증가|★가 하나 오를 때마다 버프 수치에 더하는 비율입니다. 연결된 특산 요리에도 적용됩니다.|%|100
VillageKitchenSO.goldToCoinRatio|골드 → 페소 비율|런이 끝날 때 남은 골드를 페소로 바꾸는 비율입니다.|%|100
VillageKitchenSO.eliteCoins|엘리트 페소|엘리트 1마리 처치당 페소입니다.|페소
VillageKitchenSO.bossCoins|보스 페소|스테이지 보스 처치당 페소입니다.|페소
VillageKitchenSO.settleOnDeath|죽어도 정산|끄면 보스를 잡고 끝난 런만 정산합니다.
ItemSO.priceOverride|가격 직접 지정|-1이면 등급 가격입니다. 0 이상이면 상점에서 이 가격에 팝니다.|G
ItemSO.consumable|소모품|켜면 다른 시스템이 써서 없애는 아이템입니다(식권). 능력치 효과·태그 집계에 들지 않습니다.
";

    private const string WordData = @"
art=아트;budget=예산;coverage=가림 범위;decay=감쇠;emphasis=강조;fit=맞춤;fully=완전히;layout=배치;local=로컬;locator=방향 표시;logical=논리;merge=병합;ms=밀리초;occludes=가림;profiles=프리셋;seed=시드;stroke=선;tie=동일 깊이;triangles=삼각형;vector=벡터;vertices=꼭짓점
feedback=연출;intensity=강도;low=낮음;minimum=최소;motion=움직임;shape=형태;sounds=소리;trail=잔광;water=물;with=함께;
bursts=효과;motes=빛조각;edges=가장자리;cue=효과번호;recipe=효과설정;recipes=효과설정;density=입자밀도;reach=거리;drift=이동;distortion=굴절;surface=지면;dirt=흙;stone=돌;foliage=풀;ambient=환경;catalog=전체설정;tiers=단계;variation=변화;touch=접근;bag=가방;simultaneous=동시;skills=스킬;
Upward=위쪽;Downward=아래쪽;
Alpha=불투명도;Immunity=내성;Impact=타격;Refresh=갱신;Return=복귀;Two=2;
Flee=후퇴;Arrival=도착;Reference=기준;Crossfade=교차 전환;Triggered=활성;Unavailable=사용 불가;
absorb=흡수;all=모든;assets=에셋;bob=떠다님;combine=합치기;cutoff=경계값;editor=에디터;excluded=제외;existing=기존;extra=추가;first=첫;frames=프레임 수;height=높이;ignore=무시;infusion=부여 효과;infusions=부여 효과 목록;leash=복귀;levels=단계 목록;link=연계;look=둘러보기;materialize=실체화;maximum=최대;orb=구슬;orthographic=직교 투영;outlines=외곽선 목록;outside=바깥;pan=이동 폭;parallax=시차 이동;period=주기;pillar=기둥;playback=재생;positions=위치 목록;ppu=PPU;preview=미리보기;prewarm=미리 준비;refill=보충;relative=상대;render=렌더링;resolution=해상도;rise=상승 높이;rows=행 목록;same=같은;search=탐색;select=선택;separation=분리;shader=셰이더;sources=원본 목록;standby=대기;swap=스왑;swings=적용 타;triggers=발동;upscale=업스케일;vanish=사라짐;voice=동시 재생 수;
spark=빛 파편;sparks=빛 파편;travel=이동;duration=지속 시간;color=색상;prefab=프리팹;text=텍스트;time=시간;hit=타격;room=방;count=개수;speed=속도;telegraph=공격 예고;radius=반경;max=최대;state=상태;attack=공격;icon=아이콘;entity=개체;damage=피해;charge=돌진;base=기본;name=이름;slam=내려찍기;dash=대시;per=매;minion=소환수;anim=애니메이션;data=데이터;reward=보상;offset=위치 보정;sweep=휩쓸기;label=표시 문구;fill=채움;box=상자;player=플레이어;effect=효과;on=발생 시;volume=음량;is=여부;multiplier=배율;ui=UI;counter=카운터;sprite=스프라이트;panel=패널;spawn=생성;windup=준비 시간;dir=방향;type=종류;arrow=화살표;delay=지연;item=아이템;basic=평타;thrust=찌르기;pattern=패턴;curve=곡선;interval=간격;normal=일반;range=범위;leap=도약;debug=디버그;elite=엘리트;hp=체력;target=대상;armor=아머;super=슈퍼;execution=집행;description=설명;shop=상점;map=맵;current=현재;scale=배율;force=강제;skill=스킬;enhance=강화;level=단계;guard=가드;movement=이동;phase=단계;to=대상;layer=레이어;wall=벽;bonus=추가량;root=루트;width=너비;gauge=게이지;move=이동;line=선;image=이미지;door=문;sound=소리;slot=슬롯;angle=각도;distance=거리;origin=시작점;start=시작;source=원본;show=표시;cooldown=재사용 대기;default=기본값;enemy=적;size=크기;manager=관리자;button=버튼;tilemap=타일맵;custom=사용자 지정;use=사용;step=전진;chance=확률;break=파괴;outline=외곽선;clip=클립;min=최소;right=오른쪽;crit=치명타;explosion=폭발;fade=페이드;floor=층;visual=외형;title=제목;point=지점;fake=페이크;amount=양;end=종료;flash=섬광;lead=선행 시간;augment=증강;sfx=효과음;wave=파동;gold=골드;starting=시작 시;global=전체;clips=클립 목록;parry=패링;push=밀기;strength=강도;threshold=기준값;fallback=대체값;info=정보;close=근거리;recovery=회복;check=검사;heal=회복;boss=보스;combat=전투;id=ID;a=A;b=B;mini=짧은;pursuit=추격;seconds=시간;summon=소환;pool=풀;cursor=커서;shadow=그림자;hud=HUD;terrain=지형;projectile=투사체;entries=항목;dictionary=사전;object=오브젝트;card=카드;half=절반;length=길이;cast=시전;margin=여백;aim=조준;center=중앙;shake=흔들림;tint=덧칠 색;material=재질;slots=슬롯 목록;scene=씬;stab=찌르기;burst=순간 가속;override=덮어쓰기;equipment=장비;cost=비용;status=상태이상;out=사라짐;hold=유지;ally=아군;animator=애니메이터;tutorial=튜토리얼;rooms=방 목록;tile=타일;from=시작;active=활성;full=최대;punch=튀는 동작;fire=발사;spike=가시;indicator=인디케이터;direction=방향;timer=경과 시간;frame=프레임;tier=등급;gap=간격;turn=방향 전환;circle=원형;real=진짜;success=성공;groggy=그로기;jump=점프;part=부위;empty=없음;window=판정 시간;atk=공격력;pop=튀어오름;next=다음;vfx=시각 효과;keyword=키워드;registry=목록 데이터;cluster=몬스터 묶음;stack=중첩;enable=활성화;body=몸체;idle=대기;drop=드롭;n=N;open=열기;keep=유지;enemies=적 목록;value=값;canvas=캔버스;selection=선택;stage=단계;combo=콤보;reset=초기화;r=R;spacing=간격;renderer=렌더러;ground=바닥;items=아이템 목록;life=수명;main=메인;total=전체;overlay=덧그림;detail=상세;shot=발사;plate=판;loading=로딩;include=포함;bombardment=폭격;stun=기절;transform=트랜스폼;disable=비활성화;camera=카메라;rewards=보상 목록;stat=능력치;remaining=남은;x=X;y=Y;lock=고정;post=종료 후;reduction=감소;ratio=비율;pause=멈춤;ring=고리;lines=선 목록;kind=종류;portal=포탈;clear=클리어;reactions=신호별 반응;signal=신호;magic=마법;has=보유;blood=혈액;debuff=디버프;launch=발사;stop=정지;effects=효과 목록;world=월드;freeze=빙결;dialogue=대화;click=클릭;names=이름 목록;hitbox=타격 판정;upgrade=업그레이드;buff=강화 효과;percent=백분율;action=행동;inventory=인벤토리;pouch=주머니;candidate=후보;details=상세 내용;skip=건너뛰기;pulse=반동;evolve=진화;job=작업;grid=그리드;down=아래;generation=생성;light=약한;hide=숨기기;element=항목;zone=영역;opened=열림;so=SO;bgm=배경음;change=변경;parent=부모;scroll=스크롤;sort=정렬;group=그룹;container=컨테이너;template=원본;stats=능력치;amplitude=진폭;dot=지속 피해;warning=경고;arrows=화살표 목록;cards=카드 목록;no=없음;team=진영;detect=감지;last=마지막;finish=마무리;tick=주기;filling=채우는 중;particle=파티클;frozen=빙결 상태;style=방식;walk=걷기;mid=중거리;engage=공격 개시;chase=추격;limit=제한;warn=경고;lane=직선;none=없음;fall=낙하;tele=텔레포트;transition=전환;invincible=무적;bounds=영역;between=사이;attempts=시도 횟수;appear=등장;res=결과;thickness=두께;pips=표시 구슬;broken=파괴 상태;controller=컨트롤러;up=위;smooth=부드러움;left=왼쪽;evasion=회피율;accuracy=명중률;cdr=재사용 대기 감소;increase=증가;freezing=빙결;pulses=동작별 변형;head=머리;perfect=퍼펙트;ai=AI;table=표;bleed=출혈;poison=중독;hitstun=경직;play=재생;once=한 번만;complete=완료;chars=글자;second=초;speaker=화자;pixels=픽셀;input=입력;split=분할;slow=느림;ready=준비;special=특수;expand=확장;forced=강제;wait=대기;bubble=말풍선;reapply=재적용;rarity=등급;hand=손;weakness=약점;apply=적용;trigger=트리거;goal=목표;visible=보임;notice=알림;config=설정;mouse=마우스;test=테스트;mode=모드;auto=자동;game=게임;disassemble=분해;position=위치;localized=번역된;treasures=보물 목록;equipments=장비 목록;clicks=클릭 목록;anchor=기준점;required=필요;minions=소환수 목록;gain=획득;equipped=장착;exit=나가기;finisher=마무리 공격;steps=단계;waves=파동;corridor=복도;log=로그;unsteppable=이동 불가 바닥;needed=필요;depth=깊이;dist=거리;col=색상;caster=시전자;squash=눌림;e=E;face=바라보기;cell=칸;pos=위치;popup=팝업;sorting=표시 정렬;menu=메뉴;slider=슬라이더;index=순번;hurt=피격;pitch=음 높이;dodge=회피;fail=실패;invincibility=무적;interact=상호작용;silhouette=실루엣;layers=레이어 목록;regen=자연 회복;saved=저장된;passive=패시브;shield=보호막;content=내용;desc=설명;visited=방문한;icons=아이콘 목록;price=가격;buy=구매;summary=요약;brightness=밝기;jitter=흩어짐;rainbow=무지개;background=배경;priority=우선순위;unscaled=일시정지 무시;tag=태그;snap=즉시 맞춤;ramp=변화;fan=부채꼴;spread=퍼짐;archer=궁수;loop=반복;death=사망;colliders=충돌체 목록;behaviours=컴포넌트 목록;pooling=풀 재사용;flavor=분위기;risk=위험;guarantee=확정;p=P;allow=허용;penalties=불이익;my=자신;opponent=상대;destroy=제거;continuous=지속;rate=비율;receiver=수신 대상;smog=연무;foot=발;startup=시작;ratios=비율 목록;incoming=받는;helmet=투구;pauldron=견갑;chest=상자;colors=색상 목록;motions=동작;strike=타격;spin=회전;cycle=주기;volley=동시 발사;followup=후속;cone=부채꼴;mask=마스크;filled=채워진;result=결과;countered=카운터 성공;hijacked=중단;elapsed=경과;catch=추격;specific=지정;aiming=조준;lean=기울기;weight=가중치;cur=현재;dead=사망;spd=속도;def=방어;luck=행운;mult=배율;set=설정;done=완료;actions=행동 목록;missed=빗나간;terminal=표시 연결;rb=리지드바디;iron=강철;mountain=산;stacks=중첩;off=꺼짐;buffer=버퍼;stuck=끼임;pixel=픽셀;tooltip=설명 도움말;footer=하단;resource=리소스;path=경로;ghost=잔상;pip=표시 구슬;fills=채움 목록;growth=성장;vulnerable=취약;csv=CSV;files=파일 목록;locale=언어;entry=항목;skips=건너뛰기;typing=타이핑;highlight=강조;block=차단;every=매;key=키;placeholder=대체 표시;upright=세워두기;child=자식;dungeon=던전;decel=감속;deceleration=감속;font=글꼴;match=맞추기;overshoot=초과 전진;pre=직전;melee=근접;air=공중;found=찾은;maxed=최대 강화;clusters=몬스터 묶음 목록;outer=바깥;boundary=경계;defense=방어;variant=변형;dedicated=전용;psi=PSI;inv=무적;condition=조건;animation=애니메이션;passives=패시브 목록;options=선택지;only=전용;multipliers=배율 목록;hits=타수;contact=접촉;repeat=반복;exploits=공략;serendipity=뜻밖의 행운;guaranteed=확정;proc=발동;in=진입;deactivate=비활성화;numbers=숫자;vec=벡터;float=실수;subscribed=구독;globalvolume=전체 음량;offscreen=화면 밖;generator=생성기;battle=전투;unlimited=무제한;enhancements=강화 횟수;arena=전투장;over=초과;align=맞춤;recycle=재활용;datas=데이터 목록;owner=소유자;comparison=비교;replace=교체;single=단일;confirm=확인;lifetime=수명;slash=베기;streaks=선 파편;arcs=원형 파동;echoes=지연 잔상;echo=지연 잔상;expansion=확장;emission=발광;opacity=불투명도;quantities=수량 목록;format=형식;treasure=보물;shattered=파편;quantity=수량;copies=복제 수;available=사용 가능;as=용도;load=불러오기;modifier=보정;evolutions=진화 선택지;evolved=진화 후;form=형태;former=이전;asset=에셋;unit=유닛;isaac=아이작식;placement=배치;randomly=무작위;inward=안쪽;outward=바깥쪽;spreading=퍼뜨리기;velocity=속도;physics=물리;iteration=반복;straight=직선;avoid=회피;tuning=튜닝;bosses=보스 목록;encounter=전투;dump=상세 출력;timings=시간 목록;came=이전;messages=문구 목록;types=종류 목록;reached=도달;unreached=미도달;third=3타;fin=마무리;charges=충전 횟수;recharge=충전;mod=보정;forward=앞쪽;closest=가장 가까운;invoked=호출;zones=영역 목록;at=시점;pushes=밀기 횟수;internal=내부;causes=유발;knockback=밀치기;choices=선택지;span=구간;fired=발사;sequence=재생 순서;tf=트랜스폼;phases=단계 목록;texture=텍스처;hotspot=커서 기준점;hover=마우스 올림;detection=감지;scan=탐색;nearest=가장 가까운;stride=간격;system=시스템;enabled=활성화;edge=가장자리;order=순서;settings=설정;language=언어;dropdown=드롭다운;num=개수;blink=깜빡임;interactable=상호작용 대상;can=가능;acceleration=가속;occluder=가림막;message=문구;common=공통;totals=전체 값;copy=복사;buttons=버튼 목록;inactive=비활성;rotate=회전;sector=부채꼴;display=표시;used=사용된;anchors=기준점 목록;revealed=발견한;minimap=미니맵;cleared=클리어한;been=이력;objects=오브젝트 목록;save=저장;version=버전;option=설정;stock=재고;rt=렉트 트랜스폼;npc=NPC;mover=이동체;header=상단;linked=연결된;new=새;old=이전;mixer=믹서;parabola=포물선;purchase=구매;keys=키 목록;physical=물리;fixed=고정;miss=빗나감;property=속성;emphasize=강조;mesh=메시;displaytime=표시 시간;frequency=빈도;saturation=채도;parse=해석;own=자신;degrees=각도;tracking=추적;inset=안쪽 여백;raycast=광선 검사;padding=안쪽 여백;fuse=점화;boom=폭발;activation=활성화;area=영역;quest=목표;rect=표시 영역;instead=대신;unvisited=미방문;overlap=겹침;marker=표식;tiles=타일 목록;sync=동기화;z=Z;rotation=회전;tr=트랜스폼;teleport=텔레포트;cam=카메라;delta=변화량;esc=ESC;closable=닫기 허용;vibrato=진동 횟수;screen=화면;back=뒤;sprites=스프라이트 목록;progress=진행률;selected=선택한;m=연결;deform=변형;health=체력;bar=바;dynamic=동적;precision=정밀도;pivot=피벗;critical=치명타;vignette=화면 가장자리;streak=선 파편;arc=원형 파동;amp=증폭;and=및;bomber=폭탄병;compare=비교;conversion=변환;descend=다음 층;early=초반;epic=영웅;flat=고정값;follow=추적;legendary=전설;magician=마법사;metamorphosis=변이;modal=모달;or=또는;overflow=초과분;phys=물리;priest=사제;pull=당기기;rare=희귀;recent=최근;shieldbearer=방패병;skeleton=해골;spearman=창병;stunned=기절; taken=받은;targeting=대상 조준;thief=도적;transitioning=전환 중;trap=함정;uniform=균일;warrior=전사;persist=유지;across=전환 후에도;scenes=씬;event=이벤트;portraits=초상화 목록;prefabs=프리팹 목록;blend=이전 반동 혼합;ability=능력;address=주소;attacker=공격자;badge=표시 배지;bypass=무시;category=분류;evolution=진화;expression=표정;ranged=원거리;redirected=방향 변경;throw=던지기;horizontal=가로;vertical=세로;elasticity=반동;amplification=증폭
corner=모서리;slide=비키기
";
}
