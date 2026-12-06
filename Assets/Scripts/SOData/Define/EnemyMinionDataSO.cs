using UnityEngine;

/// <summary>
/// 유닛 등급. 피해 갈래(<see cref="DamageCategory"/>)·엘리트 방 풀·미니맵 마커가 전부 이 값 하나에서 온다.
///
/// 예전엔 bool isElite 였고 보스는 프리팹 태그 "Boss" 또는 <b>이름에 "Boss" 포함</b>으로
/// 판정했다. 그래서 두 가지가 동시에 깨져 있었다:
///  · 'Summoner Boss Minions'(사실상 일반 몹)가 이름 때문에 보스로 잡혀 <b>카운터로 막을 수 없었다</b>.
///  · 엘리트 4종이 전부 Boss 태그를 달고 있어서 DamageCategory.EnemyElite 가 아예 도달 불가였다
///    (게다가 isElite 를 읽던 경로는 CharacterStatus 가 자식 오브젝트에 있어 항상 null 이었다).
/// 등급은 이제 데이터에서만 온다 — 데이터가 없는 유닛(보스가 소환한 잡몹 등)은 자동으로 Normal.
/// </summary>
public enum EnemyTier
{
    [UnityEngine.InspectorName("일반")] Normal = 0,
    [UnityEngine.InspectorName("엘리트")] Elite  = 1,
    [UnityEngine.InspectorName("보스")] Boss   = 2,
}

/// <summary>
/// 필드에 실제로 스폰되는 적/엘리트/보스의 마스터 데이터.
/// 소환수와 달리 전투 스탯과 AI 패턴, 프리팹이 필요하다.
/// </summary>
[CreateAssetMenu(fileName = "NewEnemyMinion", menuName = "Necromancer/Data/Enemy Minion")]
public class EnemyMinionDataSO : MinionDataSO
{
    [Header("피격 재질 연출")]
    [Tooltip("금속=노랑, 뼈=흰색 등 피격 파편의 색. 실제 방어력에는 영향이 없습니다.")]
    public Color impactColor = new Color(.9f,.85f,.7f);

    [Header("기본 능력치")]
    [Tooltip("공격력. 소환수와 달리 적은 이 값을 CharacterStat 이 그대로 쓴다.")]
    public float attack = 10f;
    public float maxHP = 100f;
    [Tooltip("공격 속도. 공격이 끝난 뒤 다음 공격까지 1/값 초를 기다린다. 실제 주기는 공격 모션 + 1/값 초다. 높을수록 빠르다.")]
    public float attackSpeed = 1f;
    public float attackRange = 2f;
    public float detectRange = 10f;
    [Tooltip("방어력(%). 그 자체가 감소율이다. 20 = 20% 감소. 감소율은 75%에서 잘린다.")]
    public float defense = 0f;
    public float moveSpeed = 5f;
    [Tooltip("회피율(0~1). 기본 0 = 절대 회피 안 함.")]
    [Range(0f, 1f)] public float baseEvasion = 0f;
    [Tooltip("적중률(0~1). 기본 1 = 무조건 맞힘.")]
    [Range(0f, 1f)] public float baseAccuracy = 1f;
    [Tooltip("이 유닛의 공격 속성. 마법 적도 데미지는 attack 으로 계산하고 태그만 다르다.\n" +
             "유닛 단위라 한 유닛이 물리/마법을 섞을 수는 없다 — 필요해지면 AI 패턴별 오버라이드를 열면 된다.")]
    public AttackType attackType = AttackType.Physical;
    [Tooltip("유닛 등급. 피해 갈래(EnemyMinion/EnemyElite/EnemyBoss)·엘리트 방 풀·미니맵 마커가 "
             + "이 값 하나만 본다. 프리팹 태그나 이름은 등급 판정에 쓰이지 않는다.\n"
             + "일반 ↔ 엘리트는 제작실 > 게임 콘텐츠 > 몬스터 등장 탭에서 바꾼다(엘리트 후보 목록이 함께 바뀐다).")]
    public EnemyTier tier = EnemyTier.Normal;

    [Tooltip("페이즈 전환 전용 데이터인가. 켜면 등급은 그대로 유지되지만 스폰 풀에서만 빠진다. "
             + "체력이 바닥났을 때 스탯/AI 를 통째로 갈아끼우는 용도라(ArcherBossAIPatternSO.phase2Data, "
             + "BoneMasterController.phase2Data), 이게 층 엘리트로 뽑히면 2페이즈 몸으로 1페이즈를 시작한다.")]
    [WorkshopReadOnly] public bool isPhaseVariant = false;   // 2페이즈 연결은 프리팹·패턴 배선이라 Unity에서만 바꾼다

    /// <summary>층 엘리트/엘리트 방에 실제로 뽑혀도 되는가. 등급이 Elite 이고 페이즈 전용이 아니어야 한다.
    /// 풀을 만드는 곳이 두 군데(EliteRoomEvent, MapGenerator)라 조건을 여기 한 곳에만 둔다.</summary>
    public bool IsSpawnableElite => tier == EnemyTier.Elite && !isPhaseVariant;

    // 예전엔 사자탈 분열 패턴(DualSplitAIPatternSO)이 들고 있어 패턴을 공유하는 적끼리 값이 묶였고, 다른 패턴으로 복제하면 사라졌다(X16-5a).
    [Header("적중 효과")]
    [InspectorName("적중 감속"), Range(0f, 1f)]
    [Tooltip("이 적의 평타가 맞힌 대상의 이동 속도를 줄이는 비율입니다. 0.3 = 30% 감속. 0이면 감속하지 않습니다.")]
    public float onHitSlow = 0f;
    [InspectorName("적중 감속 시간"), Min(0f)]
    [Tooltip("적중 감속이 이어지는 시간(초)입니다. 다시 맞으면 처음부터 다시 적용합니다. 0이면 감속하지 않습니다.")]
    public float onHitSlowSeconds = 0f;

    [Header("AI 행동 패턴")]
    public AIPatternSO aiPattern; // 이 유닛의 전체적인 AI 행동 (대기/추격/공격 통합)

    [Header("사운드 설정")]
    [Tooltip("공격이 타격하는 순간 한 번 나는 소리입니다(BaseAIPatternSO 공격 루틴). 비우면 근접 공격은 공용 검격음(88)을 냅니다. 공격 루틴을 따로 둔 브레인(돌진·엘리트·본마스터·궁수 보스)은 이 칸을 쓰지 않습니다.")]
    public AudioClip AttackSound;
    // 예전엔 PolishFeedback 이 브레인이 분열 패턴(DualSplitAIPatternSO)인지 보고 골랐다. 패턴을 복제하거나 바꾸면 소리가 따라 바뀌었다(X16-6a).
    [KoLabel("처치음")]
    [Tooltip("이 적이 죽을 때 나는 연출 효과음입니다. 기본은 92 몬스터 영혼 소멸, 사자탈 계열은 93 사자탈 분열입니다.")]
    public FeedbackCue deathSound = FeedbackCue.EnemyDeath;

    [Header("프리팹 설정")]
    public GameObject minionPrefab;

    [Header("엘리트 전용 방")]
    [Tooltip("이 엘리트가 나오는 방 프리팹. 맵 생성 때 이 층의 엘리트로 뽑히면 이 방이 배치된다.\n" +
             "비워두면 RoomPrefabData 에 등록된 일반 Elite 방으로 폴백한다. 엘리트 전용 — 일반 적·보스·페이즈 전용 데이터는 안 쓰는 칸.")]
    public GameObject dedicatedRoomPrefab;
}
