using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 스테이지 1 엘리트 몬스터(해태) AI 패턴입니다.
///
/// 전투 흐름:
/// 1) 개전: 내려찍어 기둥 2개를 세운다(피해 없음)
/// 2) 기본 공격 ①찍기 / ②박치기 / ③휩쓸기를 8초간(광폭화 뒤 6초) 반복. ①②가 빗나가면 플레이어 위치에 맞춰 하나를 더 잇기도 하고(등 뒤면 ④뒷발차기),
///    멀리 떨어져 쫓고 있으면 ①찍기로 도약해 거리를 좁힌다
/// 3) 그 시간이 지나면 하던 기본 공격이 끝난 뒤 핵심 패턴 하나. 심판의 돌진(절반쯤), 바닥 내려찍기, 도넛 폭발 중에서 뽑고
///    같은 패턴이 세 번 이어지지는 않는다. 첫 패턴은 늘 돌진이다
///    돌진이 기둥이 아닌 것에 두 번 박히면(전투 내내 누적) 바로 해태의 분노가 이어진다. 분노는 기둥을 모두 부수고 하나를 새로 세운다
/// 4) 체력이 절반 이하가 되면 한 번 광폭화하고 곧바로 돌진한다: 돌진이 두 번 이어지고(하나는 붉은 섬광이라 스왑으로 못 끊는다),
///    도넛이 되돌아오며, 연속기와 핵심 패턴이 잦아진다
///
/// 파훼: 심판의 돌진은 청록 섬광 때 스왑, 도넛 폭발은 주황 섬광 때 소환수 스킬. 둘 다 거리 안에서 제때 누르면 된다.
///       돌진은 거기서 끝나지만, 도넛은 해태만 기절하고 바깥으로 나가는 폭발은 끝까지 터진다(광폭화의 되돌아오는 폭발만 사라진다).
/// 기둥은 ①찍기 도약과 ②박치기를 막아 해태를 조금 튕겨 내고, 심판의 돌진을 막으면 크게 튕겨 내며 기절시킨다.
/// 바닥 내려찍기와 분노 때는 기둥 뒤에 숨을 수 있다.
///
/// [중요] Unity 엔진의 BaseEntity.Update()는 IsAttacking == true인 동안(공격 windup~후딜레이)에는
/// CanExecuteAI()가 false를 반환해 브레인의 Execute()를 아예 호출하지 않습니다. 그래서 Execute 안에서
/// IsAttacking은 늘 false이고, 핵심 패턴은 기본 공격이 끝난 뒤 첫 Execute에서 나갑니다. 핵심 패턴 간격은
/// Time.deltaTime 누적이 아니라, "기본 공격 상태로 돌아온 절대 시각(Time.time)"부터 얼마나 지났는지로
/// 잽니다(BossActionScheduler). Execute()가 얼마나 뜸하게 불리든 상관없이 정확합니다.
///
/// - 플레이어의 기본 공격에는 슈퍼아머로 경직/넉백되지 않습니다.
/// - 현재 사용 중인 공격/패턴 이름을 보스 머리 위에 한글로 표시합니다(에디터에서만).
///
/// 파일 나눔: 이 파일은 인스펙터 값, 상태, 패턴 고르기, 끊김 처리와 여러 패턴이 함께 쓰는 도구.
/// 공격은 .BasicAttacks(기본 공격) .Charge(돌진) .Pillars(기둥) .Pound(내려찍기·분노) .Donut(도넛).
/// 인스펙터 칸은 순서가 섞이지 않게 모두 이 파일에 둔다.
/// </summary>
[CreateAssetMenu(fileName = "EliteChargerAIPattern", menuName = "Necromancer/AI/EliteChargerPattern")]
public partial class EliteChargerAIPatternSO : BossAIPatternSO
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0.01f), Tooltip("착지 공격 히트박스의 마지막 예고 시간입니다. 실제 타격 대기도 같은 값을 사용합니다.")]
    private float leapImpactDelay = 0.05f;
    [SerializeField, Min(0.01f), Tooltip("휩쓸기와 착지 타격 히트박스가 활성 상태로 남아 있는 시간입니다.")]
    private float impactHitActiveDuration = 0.25f;
    [SerializeField, Min(0.01f), Tooltip("심판의 돌진이 달리는 최대 시간(초). 보통은 그 전에 벽·기둥·플레이어에 부딪혀 끝난다. 벽이 없는 자리에서 끝없이 달리지 않게 하는 안전장치다.")]
    private float wallChargeMaxDuration = 3f;

    // ==============================================================
    // 기본 공격 4종 (공격별로 묶었다)
    // ==============================================================
    [Header("공통 설정 (4종 전체 공통 적용)")]
    [Tooltip("기본 공격 하나가 끝난 뒤 쉬는 시간(초). 연속기로 이어졌으면 아래 '연속기가 끝난 뒤 쉬는 시간'을 대신 쓴다")]
    public float basicAttackPostDelay = 1.0f;

    [Header("연속기 (찍기·박치기가 빗나갔을 때 플레이어 위치에 맞는 공격을 하나 더 잇는다)")]
    [Range(0f, 1f), Tooltip("이어서 공격할 확률. 등 뒤에 있는 플레이어를 차는 뒷발차기는 확률과 상관없이 이어진다. 연속기 바로 다음 공격은 잇지 않는다")]
    public float comboChance = 0.35f;
    [Min(0f), Tooltip("첫 공격이 끝나고 다음 공격의 예비동작이 시작되기까지의 틈(초)")]
    public float comboLinkDelay = 0.15f;
    [Min(0f), Tooltip("연속기가 끝난 뒤 쉬는 시간(초). 한 번만 공격했을 때는 위의 후딜레이를 쓴다")]
    public float comboRest = 1.4f;

    [Header("타격감 (카메라 흔들림. 1 = 보스 착지와 같은 세기, 0 = 없음)")]
    [Min(0f), Tooltip("가까운 찍기의 착지")]
    public float stabCameraShake = 0.6f;
    [Min(0f), Tooltip("최대 거리로 도약한 찍기의 착지. 그 사이 거리는 두 값 사이로 정해진다")]
    public float leapCameraShake = 1.4f;
    [Min(0f), Tooltip("찍기·박치기가 기둥에 막혔을 때")]
    public float basicPillarShake = 0.8f;
    [Min(0f), Tooltip("심판의 돌진이 기둥에 막혔을 때")]
    public float pillarChargeShake = 1.6f;


    [Header("① 찍기 (도약 후 착지)")]
    [Tooltip("비워두면 기본 원형 히트박스로 대체됩니다")]
    public GameObject stabHitboxPrefab;
    [Tooltip("도약해서 착지할 때까지의 체공 시간. 이 시간 내내 착지 예고 원이 차오른다")]
    public float stabWindup = 0.8f;
    [Min(0f), Tooltip("피해량 배율 (공격력 대비)")]
    public float stabDamageMultiplier = 0.9f;
    [Tooltip("착지 지점 원형 판정의 지름(월드 유닛) — 실제 판정 반경은 절반. 착지 예고 원도 같은 값으로 그려진다")]
    public float stabRadius = 4.4f;
    [Tooltip("가까울 때 도약해서 날아가는 거리. 벽에 막히면 그 앞에 착지하고, 길에 기둥이 있으면 부딪혀 찍기가 취소된다")]
    public float miniChargeDistance = 3.6f;
    [Min(0f), Tooltip("멀리 있는 플레이어를 쫓다가 도약할 때의 최대 거리")]
    public float leapMaxDistance = 7f;
    [Min(0f), Tooltip("평소 도약 거리보다 1 더 날아갈 때마다 늘어나는 착지 판정 '반지름'")]
    public float stabRadiusPerDistance = 0.5f;
    [Min(0f), Tooltip("플레이어가 이 거리 이상 떨어진 채로 아래 시간만큼 쫓으면 도약한다")]
    public float leapTriggerDistance = 5f;
    [Min(0f), Tooltip("먼 거리 도약 전에 쫓는 시간(초)")]
    public float leapChaseTime = 1f;
    [Min(0f), Tooltip("먼 거리 도약의 재사용 대기(초)")]
    public float leapCooldown = 4f;
    [Tooltip("벽·기둥 검사에 쓰는 몸의 반경. 착지 지점, 날아가는 길의 기둥, 뒤로 튕겨 나갈 때 함께 쓴다")]
    public float miniChargeCheckRadius = 0.6f;
    [Tooltip("찍기 도약의 이동 그래프. X=체공 시간 0~1, Y=착지점까지의 거리 0~1. 착지/예고 시점은 유지한다.")]
    public AnimationCurve miniChargeMovementCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Min(0f), Tooltip("찍기 도약이나 박치기가 기둥에 막혔을 때 뒤로 튕겨 나가는 거리(월드 단위). 기절은 없다")]
    public float basicPillarRecoil = 1f;

    [Header("② 박치기 (웅크렸다가 정면으로 짧게 들이받기)")]
    [Tooltip("웅크리는 예비동작 시간(초)")]
    public float normalChargeWindup = 0.6f;
    [Tooltip("들이받는 속도 배율 (이동속도 대비)")]
    public float normalChargeSpeedMultiplier = 5f;
    [Min(0.1f), Tooltip("들이받으며 나가는 최소 거리. 벽이나 플레이어에 먼저 닿으면 그 전에 멈춘다")]
    public float normalChargeMinDistance = 2.5f;
    [Min(0.1f), Tooltip("들이받으며 나가는 최대 거리. 실제 거리는 방향이 고정되는 순간 플레이어까지의 거리로 정해진다")]
    public float normalChargeMaxDistance = 4.2f;
    [Min(0f), Tooltip("플레이어가 있던 자리를 얼마나 지나쳐 들이받을지")]
    public float normalChargeOvershoot = 0.6f;
    [Tooltip("박치기 판정 반경(폭은 두 배)")]
    public float normalChargeHitRadius = 1.1f;
    [Tooltip("피해량 배율 (공격력 대비)")]
    public float normalChargeDamageMultiplier = 0.65f;

    [Header("④ 뒷발차기 (찍기·박치기가 끝나고 쉬는 동안 플레이어가 등 뒤로 들어오면 돌아보지 않고 찬다)")]
    public bool useBackKick = true;
    [Min(0.05f), Tooltip("뒷발을 들기까지의 예비동작 시간(초)")]
    public float backKickWindup = 0.6f;
    [Min(0.1f), Tooltip("등 뒤로 퍼지는 부채꼴의 반지름(월드 단위)")]
    public float backKickLength = 3f;
    [Min(0f), Tooltip("부채꼴이 시작되는 원의 반지름(월드 단위). 이 원의 위아래 끝에서 시작해 벌어진다. 원 안쪽은 맞지 않는다")]
    public float backKickInnerRadius = 1f;
    [Range(0f, 170f), Tooltip("양옆 선이 벌어지는 전체 각도(도). 0이면 원의 폭 그대로 곧게 뻗는다")]
    public float backKickAngle = 70f;
    [Tooltip("피해량 배율 (공격력 대비)")]
    public float backKickDamageMultiplier = 0.9f;
    [Min(0f), Tooltip("앞 공격에 맞은 플레이어가 등 뒤에 있을 때, 앞 공격이 끝나고 이만큼(초) 지나야 찬다")]
    public float backKickGraceAfterHit = 0.5f;

    [Header("③ 휩쓸기 공격")]
    [Tooltip("비워두면 기본 원형 히트박스로 대체됩니다")]
    public GameObject sweepHitboxPrefab;
    [Tooltip("휘두르기까지의 예비동작 시간(초)")]
    public float sweepWindup = 0.82f;
    [Min(0f), Tooltip("피해량 배율 (공격력 대비)")]
    public float sweepDamageMultiplier = 0.9f;
    [Min(0f), InspectorName("휘두르기 소리 선행 시간 (초)"), Tooltip("타격보다 이만큼 먼저 휘두르기 소리를 시작합니다. 0이면 판정 시작과 동시에 재생합니다.")]
    public float sweepSoundLead = .08f;
    [Tooltip("휩쓸기 원형 판정의 지름(월드 유닛) — 실제 판정 반경은 절반")]
    public float sweepRadius = 7.2f;

    // ==============================================================
    // 슈퍼아머 / 패턴 이름 표시
    // ==============================================================
    [Header("슈퍼아머")]
    [Tooltip("플레이어의 기본 공격으로는 경직/넉백되지 않도록 부여할 슈퍼아머 게이지 (사실상 무제한)")]
    public float superArmorGauge = 999999f;

    [Header("패턴 이름 표시 (보스 머리 위 한글 라벨. 개발 확인용)")]
    [Tooltip("에디터에서만 보인다. 켜 두어도 빌드한 게임에는 나오지 않는다")]
    public bool showPatternLabel = true;
    public Vector3 patternLabelOffset = new Vector3(0f, 1.3f, 0f);
    public string label_Stab = "찍기";
    public string label_NormalCharge = "박치기";
    public string label_BackKick = "뒷발차기";
    public string label_Sweep = "휩쓸기";
    public string label_Pattern1Windup = "돌진 조준";
    public string label_Pattern1 = "돌진!";
    public string label_Opening = "기둥 세우기";
    public string label_Pound = "바닥 내려찍기";
    public string label_Donut = "도넛 폭발";
    public string label_Enrage = "광폭화";
    public string label_Fury = "해태의 분노";

    // ==============================================================
    // 애니메이션 스테이트 이름
    // ==============================================================
    // 해태(Enemy_10_HaeTae)는 공격마다 모션이 달라 전용 AnimController_HaeTae 를 쓰고, 스테이트를 이름으로 고른다.
    // 공용 CharacterBase_Animator 는 쓰는 자리가 Idle/Follow/Attack/Die/Stun 5개뿐이고 스테이트를 더할 수 없다.
    // 비워 두면 공용 "Attack" 스테이트를 쓴다(PlayState).
    [Header("애니메이션 스테이트 이름 (비우면 공용 Attack 으로 폴백)")]
    [Tooltip("① 찍기, 해태의 분노(도약과 낙하). 해태 기준 도약 후 착지 내려찍기 모션.")]
    public string animState_Stab = "Jump_Attack";
    [Tooltip("② 박치기 / 심판의 돌진의 예비동작(웅크려 조준). 1프레임 포즈라 예비동작 내내 멈춰 있다.")]
    public string animState_ChargeReady = "Dash_Ready";
    [Tooltip("② 박치기 / 심판의 돌진이 달리는 중. 루프 클립이라 돌진이 길어져도 계속 굴러간다.")]
    public string animState_Charge = "Dash_Attack";
    [Tooltip("③ 휩쓸기. 해태 기준 꼬리 후리기 모션.")]
    public string animState_Sweep = "Slash_Attack";
    [Tooltip("④ 뒷발차기. 해태 기준 웅크렸다가 앞발로 짚고 뒷발을 드는 모션.")]
    public string animState_BackKick = "Back_Kick";
    [Tooltip("바닥 내려찍기·도넛 폭발·기둥 세우기(개전, 광폭화). 해태 기준 뒷발로 일어섰다 내려찍는 모션.")]
    public string animState_Slam = "ShockWave";
    [Tooltip("타격 프레임(OnHitEvent)이 예비동작이 끝나는 순간에 오도록 재생 속도를 자동 조절한다. " +
             "타격 프레임이 없는 클립은 클립 끝을 맞춘다. " +
             "끄면 클립이 원래 속도로 재생되어 그림과 판정이 어긋날 수 있다.")]
    public bool matchAnimSpeedToWindup = true;

    // ==============================================================
    // 핵심 패턴 공통 설정
    // ==============================================================
    [Header("핵심 패턴 공통 설정 (기본 공격 8초 -> 패턴 1회 -> 기본 공격 8초 -> ...)")]
    [Tooltip("앞 패턴이 끝나고 이 시간(초)이 지나면 핵심 패턴을 쓴다. 하던 기본 공격은 끊지 않고 끝난 뒤에 나간다. 광폭화 뒤에는 '광폭화 뒤의 핵심 패턴 간격'을 쓴다.")]
    public float specialPatternInterval = 8f;
    [Range(0f, 1f), Tooltip("핵심 패턴을 뽑을 때 심판의 돌진이 나올 비중. 나머지는 바닥 내려찍기와 도넛 폭발이 반씩 나눈다. 같은 패턴은 두 번까지만 이어지고, 4번 동안 안 나온 패턴은 다음에 반드시 나온다. 그 규칙 때문에 실제 비율은 이 값보다 낮다(0.75면 약 50%, 0.5면 약 40%)")]
    public float coreChargeWeight = 0.75f;

    [Header("파훼 섬광 (색 = 파훼 방법, 섬광 = 지금부터, 고리가 가운데에 닿는 순간 = 패턴이 나간다)")]
    [Min(0.05f), Tooltip("패턴이 나가기 몇 초 전에 섬광이 터질지 = 파훼할 수 있는 시간(초). 고리가 이 시간 동안 줄어 가운데에 닿으면 패턴이 나간다. 돌진(청록·빨강)과 도넛(주황)이 함께 쓴다.")]
    public float counterWindow = 0.75f;
    [Min(0f), Tooltip("고리가 가운데에 닿은 뒤에도 파훼로 인정하는 여유(초). 닿는 순간에 맞춰 누른 플레이어가 아깝게 실패하지 않게 한다.")]
    public float counterGrace = 0.1f;
    [Tooltip("뿔 위치. 왼쪽을 볼 때 몸 기준(월드 단위)")]
    public Vector2 hornFlashOffset = new Vector2(-0.875f, 1.47f);
    [Tooltip("일어선 자세의 방울 위치. 왼쪽을 볼 때 몸 기준(월드 단위)")]
    public Vector2 bellFlashOffset = new Vector2(-0.06f, 1.65f);

    // --- 패턴 1: 심판의 돌진 ---
    [Header("패턴 1 - 심판의 돌진 (조준 후 강한 돌진. 스왑으로 끊거나, 기둥·벽에 박게 하면 기절한다)")]
    [Tooltip("조준 시간(초). 방향은 끝나기 조금 전(조준 고정 시간)에 고정된다. 광폭화 때 이어지는 돌진은 따로 정한다")]
    public float chargeWindup = 1.8f;
    [Tooltip("돌진 속도 배율 (보스 이동속도 대비). 값이 클수록 돌진이 훨씬 빨라집니다.")]
    public float chargeSpeedMultiplier = 9f;
    [Tooltip("돌진 판정 반경(폭은 두 배). 바닥 경고도 같은 폭으로 그린다")]
    public float chargeHitRadius = 1.5f;
    [Min(0f), Tooltip("피해량 배율 (공격력 대비)")]
    public float chargeDamageMultiplier = 0.9f;
    [Tooltip("돌진 전조(바닥 경고 직사각형)의 최대 길이. 방 경계나 벽·장애물에 먼저 막히면 그 지점까지만 그립니다.")]
    public float chargeTelegraphLength = 35f;
    [Min(0f), Tooltip("돌진하기 전, 플레이어 쪽 벽까지 이 거리보다 가까우면 먼저 뒤로 물러난다(월드 단위). 0이면 물러나지 않는다")]
    public float chargeRunway = 4f;
    [Min(0f), Tooltip("뒤로 물러나는 최대 거리(월드 단위). 뒤에 벽이나 기둥이 있으면 그 앞까지만 간다")]
    public float chargeBackoffMax = 4f;
    [Min(0.05f), Tooltip("뒤로 물러나는 시간(초). 그다음에 조준을 시작하므로 전조 시간은 줄지 않는다")]
    public float chargeBackoffTime = 0.3f;
    [Min(0f), Tooltip("돌진·박치기가 벽에 박는 순간, 바닥이 끝나는 곳까지 앞으로 더 닿는 최대 거리(월드 단위). 몸이 위쪽 벽에 먼저 걸려 벽에 붙은 플레이어 앞에서 멈출 때를 위한 값이다. 비스듬히 박을수록 멀리 멈추므로 넉넉해야 한다. 바닥 경고도 같이 늘어난다. 기둥에 막혔을 때는 쓰지 않는다")]
    public float wallHitReach = 3f;

    // 대응에 따른 기절 시간: 기둥으로 유인(자리를 잡아야 하고 기둥을 쓴다) > 도넛 파훼(skillParryStunDuration. 남은 폭발이 다 터진 뒤에 깨어나야 한다) > 스왑 > 그냥 피하기.
    [Min(0f), Tooltip("청록 섬광 때 스왑으로 끊었을 때의 기절 시간(초). 스왑 공격이 닿는 거리(플레이어의 스왑 공격 탐지 범위) 안에서만 인정한다.")]
    public float swapParryStunDuration = 2.25f;
    [Min(0f), Tooltip("돌진이 기둥에 막혔을 때의 기절 시간(초)")]
    public float pillarStunDuration = 3.25f;
    [Min(0f), Tooltip("플레이어를 못 맞히고 벽에 박았을 때(그 밖의 빗나감 포함)의 기절 시간(초). 분노가 다 찼거나 광폭화 돌진이 남았으면 기절 없이 이어진다")]
    public float wallChargeStunDuration = 1f;
    [Min(0f), Tooltip("스왑으로 끊겼을 때 플레이어 반대쪽으로 밀려나는 거리(월드 단위)")]
    public float swapParryRecoil = 0.4f;

    [Min(0f), Tooltip("기둥에 막혔을 때 부딪힌 반대쪽으로 튕겨 나가는 거리(월드 단위). 그 뒤에 기절한다. 뒤가 벽이면 그 앞에서 멈춘다")]
    public float pillarChargeRecoil = 2.5f;

    // --- 기둥 ---
    [Header("기둥 (돌진·박치기·찍기 도약을 막고, 전체 공격 때 뒤에 숨을 수 있다. 한 번에 부서진다. 최대 2개, 서로 옆자리 금지)")]
    [Tooltip("비우면 기둥 없이 싸운다(개전 연출도 건너뛴다).")]
    public HaetaePillar pillarPrefab;
    [Tooltip("방 중앙에서 기둥 자리까지의 가로·세로 거리. 이 타원 위에 12 / 1.5 / 3 / 4.5 / 6 / 7.5 / 9 / 10.5시 8자리가 놓인다.")]
    public Vector2 pillarRing = new Vector2(6.5f, 4f);
    [Min(0.1f), Tooltip("기둥이 솟는 자리의 반지름. 분홍 표시와 '그 자리에 있었는가' 판정이 같은 값을 쓴다.")]
    public float pillarSpotRadius = 1.35f;
    [Min(0f), Tooltip("솟는 기둥에 맞았을 때의 피해(플레이어·해태 모두, 방어 무시). 개전 때는 피해가 없다.")]
    public float pillarRiseDamage = 8f;
    [Min(0.1f), Tooltip("개전 연출: 3시와 9시에 기둥이 솟기까지의 시간(초)")]
    public float openingWindup = 1.3f;

    // --- 패턴 2: 바닥 내려찍기 ---
    [Header("패턴 2 - 바닥 내려찍기 (맵 전체 피해 + 부족한 기둥 세우기. 대시로 피하거나, 기둥 뒤에 숨거나, 기둥이 솟는 자리에서 약한 피해만 받는다)")]
    [Min(0.1f), Tooltip("붉은 원이 맵 전체를 채우는 시간(초). 대시 충전(2초)보다 짧아서 대시를 다 쓴 플레이어는 기둥 뒤에 숨어야 한다. 회피를 아끼게 하려는 의도다.")]
    public float poundWindup = 1.75f;
    [Min(0.05f), Tooltip("바닥 내려찍기와 분노에서, 내려찍기 몇 초 전에 붉은 섬광(회피만 가능)을 터뜨릴지. 붉은 돌진의 섬광은 '파훼 섬광' 시간을 쓴다. 대시 무적이 0.2초라 보고 바로 대시하면 무적이 내려찍는 순간과 겹친다.")]
    public float dodgeFlashLead = 0.35f;
    [Tooltip("맵 전체 피해 배율 (공격력 대비)")]
    public float poundDamageMultiplier = 0.9f;
    [Tooltip("기둥 뒤에 숨으면 바닥 내려찍기와 분노를 막는다. 내려찍기는 플레이어를 막아 준 기둥만, 분노는 모든 기둥을 부순다.")]
    public bool pillarsShelter = true;
    [Min(0.1f), Tooltip("기둥이 막아 주는 폭의 절반(월드 단위). 해태에게서 이 폭의 기둥 뒤로 퍼지는 그늘이 안전 지대다.")]
    public float shelterHalfWidth = 0.95f;
    [Range(1f, 60f), Tooltip("그늘이 퍼지는 각도의 상한(중심에서 한쪽, 도). 해태가 기둥에 바짝 붙었을 때 방 절반이 안전해지는 것을 막는다.")]
    public float shelterMaxAngle = 25f;
    [Min(0f), Tooltip("내려찍는 순간 카메라 흔들림의 세기. 1 = 보스 착지와 같은 세기, 0 = 흔들지 않음. 개전 연출도 같은 값을 쓴다.")]
    public float poundCameraShake = 2f;
    [Min(0f), Tooltip("내려찍은 뒤 멈춰 있는 시간(초)")]
    public float poundRecovery = 0.5f;

    [Min(1f), Tooltip("방을 찾지 못했을 때 맵 전체 대신 쓰는 반경")]
    public float poundFallbackReach = 10f;

    // --- 패턴 3: 도넛 폭발 ---
    [Header("패턴 3 - 도넛 폭발 (해태에게서 바깥으로 한 칸씩 터진다. 방금 터진 안쪽 칸으로 들어가 피한다. 주황 섬광 때 미니언 스킬을 누르면 해태가 기절하고, 나가던 폭발은 계속 터진다)")]
    [Min(0.1f), Tooltip("첫 폭발까지의 예고 시간(초)")]
    public float donutWindup = 1.6f;
    [Range(1, 8), Tooltip("폭발 횟수. 첫 번째는 해태를 둘러싼 원, 그다음부터 도넛이 한 칸씩 바깥으로 나간다.")]
    public int donutCount = 5;
    [Min(0.5f), Tooltip("한 칸의 폭(월드 단위). 폭 × 횟수 = 마지막 폭발이 닿는 거리.")]
    public float donutRingWidth = 3.25f;
    [Min(0.1f), Tooltip("폭발 사이의 간격(초). 한 칸을 다 걸어서 건너는 데 0.65초(폭 ÷ 플레이어 속도 5)라, 그보다 짧으면 칸 안쪽에 미리 붙어 있어야 걸어서 피한다.")]
    public float donutInterval = 0.4f;
    [Min(0.1f), Tooltip("둘째 칸부터 터지기 몇 초 전에 바닥 경고를 보여 줄지. 간격보다 길면 다음 칸이 미리 옅게 보인다.")]
    public float donutWarnLead = 0.8f;
    [Min(0f), Tooltip("폭발 한 번의 피해 배율 (공격력 대비)")]
    public float donutDamageMultiplier = 0.65f;
    [Min(0f), Tooltip("주황 섬광 때 미니언 스킬(우클릭)을 눌러 파훼했을 때의 기절 시간(초). 바깥으로 나가는 폭발은 계속 터지고, 광폭화의 되돌아오는 폭발만 사라진다. 시간과 거리는 스왑 파훼와 같고, 스킬이 맞았는지는 보지 않는다.")]
    public float skillParryStunDuration = 2.5f;
    [Min(0f), Tooltip("폭발마다 카메라 흔들림의 세기. 1 = 보스 착지와 같은 세기, 0 = 흔들지 않음.")]
    public float donutCameraShake = 0.8f;

    [Min(0.05f), Tooltip("광폭화: 바깥까지 다 터진 뒤, 되돌아오는 첫 폭발까지의 틈(초)")]
    public float donutTurnPause = 0.6f;
    [Min(0.05f), Tooltip("광폭화: 안쪽으로 되돌아오며 터지는 간격(초). 나갈 때보다 빠르다")]
    public float donutReturnInterval = 0.3f;

    // --- 해태의 분노 ---
    [Header("해태의 분노 (심판의 돌진이 기둥이 아닌 것에 박힐 때마다 쌓여, 다 차면 바로 발동한다. 광폭화와 상관없다)")]
    [Min(0), Tooltip("몇 번 박으면 발동할지. 전투 내내 쌓이고 발동하면 0으로 돌아간다. 플레이어를 맞혔거나 스왑으로 끊긴 돌진은 세지 않는다. 0이면 쓰지 않는다")]
    public int furyWallHits = 2;
    [Min(0f), Tooltip("이 거리(월드 단위)보다 짧게 달리고 막힌 돌진은 세지 않는다. 구석에서 제자리 돌진으로 분노가 터지지 않게 한다. 기절은 그대로 준다")]
    public float furyMinRun = 3f;
    [Min(0.05f), Tooltip("하늘로 뛰어오르는 시간(초). 이때부터 내려찍을 때까지 피해를 받지 않는다")]
    public float furyLeapTime = 0.35f;
    [Min(0f), Tooltip("사라져 있다가 붉은 원이 퍼지기까지의 시간(초)")]
    public float furyHangTime = 0.45f;
    [Min(0.1f), Tooltip("붉은 원이 맵 전체를 채우는 시간(초). 다 차는 순간 맵 중앙에 내려찍는다")]
    public float furyWindup = 1.2f;
    [Tooltip("맵 전체 피해 배율 (공격력 대비). 대시하거나 기둥 뒤에 있으면 맞지 않고, 그 뒤 모든 기둥이 부서진다")]
    public float furyDamageMultiplier = 1.25f;
    [Min(0f), Tooltip("내려찍은 뒤 멈춰 있는 시간(초)")]
    public float furyRecovery = 1.5f;
    [Range(0, MaxPillars), Tooltip("내려찍으며 모든 기둥을 부순 뒤 새로 세우는 기둥의 수. 솟을 자리는 붉은 원이 퍼지는 동안 미리 보인다. 그 자리의 플레이어는 밀려나기만 한다")]
    public int furyRaisePillars = 1;
    [Min(0f), Tooltip("내려찍는 순간 카메라 흔들림의 세기. 1 = 보스 착지와 같은 세기")]
    public float furyCameraShake = 3f;
    [Tooltip("분노 동안 카메라가 물러나 전투 공간 전체를 보여 준다. 끄면 평소 화면 그대로다")]
    public bool furyCameraZoom = true;
    [Min(1f), Tooltip("물러나는 카메라 크기의 상한. 방 바닥이 다 보이는 크기로 자동으로 맞추되 이보다 커지지 않는다(평소 화면은 5.625)")]
    public float furyCameraMaxSize = 10f;
    [Min(0.05f), Tooltip("뛰어오르는 순간부터 화면이 다 물러날 때까지의 시간(초). 뛰어오르는 시간 + 사라져 있는 시간과 같으면 붉은 원이 퍼질 때 화면이 멈춘다")]
    public float furyCameraOut = 0.8f;
    [Min(0.05f), Tooltip("내려찍은 뒤 원래 화면으로 돌아오는 시간(초). 내려찍은 뒤 멈춰 있는 시간보다 짧아야 다음 공격 전에 끝난다")]
    public float furyCameraReturn = 0.9f;

    // --- 광폭화 ---
    [Header("광폭화 (체력이 줄면 한 번만. 피해량은 그대로이고 패턴이 한 번 더 꼬인다)")]
    [Range(0f, 1f), Tooltip("이 체력 비율 이하가 되면, 하던 공격이나 기절이 끝난 뒤 광폭화한다. 0이면 광폭화하지 않는다")]
    public float enrageHealthRatio = 0.5f;
    [Min(0.1f), Tooltip("전환 연출 시간(초). 부족한 기둥을 다시 세운다. 피해는 없다. 끝나면 기다리지 않고 바로 연속 돌진을 조준한다")]
    public float enrageWindup = 1.3f;
    [Tooltip("광폭화 뒤의 핵심 패턴 간격(초)")]
    public float enragedPatternInterval = 6f;
    [Range(0f, 1f), Tooltip("광폭화 뒤의 연속기 확률")]
    public float enragedComboChance = 0.7f;
    [Range(1, 4), Tooltip("광폭화 뒤 심판의 돌진 횟수. 파훼·기둥 충돌·명중이면 남은 돌진은 취소되고, 빗나가면 기절 없이 이어진다. 분노가 다 차면 남은 돌진 대신 바로 분노한다")]
    public int enragedChargeCount = 2;
    [Min(0.6f), Tooltip("이어지는 돌진의 전조 시간(초)")]
    public float enragedChargeWindup = 1f;
    [Range(0f, 1f), Tooltip("광폭화 연속 돌진이 붉은 섬광(회피만)으로 시작해 청록 섬광(스왑 가능)으로 끝날 확률. 나머지는 청록으로 시작해 붉은색으로 끝난다")]
    public float enragedRedFirstChance = 0.7f;

    // ==============================================================
    // 런타임 상태 (적마다 이 에셋의 복제본을 따로 써서 서로 섞이지 않는다)
    // ==============================================================
    private bool _isBusy = false; // 핵심 패턴·개전·광폭화 전환 중
    private bool _swingBlocked;  // 방금 기본 공격이 기둥에 막혔다
    private bool _justComboed;   // 바로 앞이 연속기였다. 이번 공격은 확률로 잇지 않는다
    private bool _openingDone;
    private bool _enraged;
    private int _lastCore = -1;      // 마지막에 쓴 핵심 패턴. 아직 없으면 -1
    private int _coreStreak;         // 그 패턴이 몇 번째 이어졌는가
    private readonly int[] _coreAbsence = new int[3]; // 핵심 패턴마다 마지막으로 나온 뒤 다른 패턴이 몇 번 나왔는가
    private int _furyCount;          // 벽에 박혀 쌓인 분노
    private bool _furyNow;           // 방금 돌진으로 분노가 다 찼다
    private HaetaeFuryGauge _furyGauge;
    private bool _chargeAgain;      // 방금 돌진이 빗나가 다음 돌진으로 이어진다

    private float PatternInterval => _enraged ? enragedPatternInterval : specialPatternInterval;
    private const int PillarSlots = 8, MaxPillars = 2, ChargePattern = 0, PoundPattern = 1, DonutPattern = 2, OpeningPattern = 3, EnragePattern = 4;
    private const int MaxCoreStreak = 2, MaxCoreAbsence = 4; // 같은 핵심 패턴이 이어지는 최대 횟수 / 이만큼 안 나왔으면 다음에 반드시 나온다
    private readonly HaetaePillar[] _pillars = new HaetaePillar[PillarSlots]; // 0 = 12시, 시계 방향으로 1.5시간씩
    private Vector2 _arenaCenter; // 방을 찾지 못했을 때 쓰는 기준점(처음 선 자리)
    private bool _superArmorApplied = false;
    private BossActionScheduler _scheduler; // 기본 공격 순서(같은 공격을 잇달아 쓰지 않는다)와 핵심 패턴 간격. 핵심 패턴의 순서는 NextCorePattern
    private EliteBossPatternLabel _label;
    private Coroutine _basicAttackCoroutine;
    private Coroutine _specialPatternCoroutine;

    private float _farSince, _lastChaseAt = -1f, _nextLeapAt; // 먼 거리 도약: 멀어진 채 쫓기 시작한 때 / 마지막으로 쫓은 때 / 다시 쓸 수 있는 때

    // 마지막으로 유효했던(0벡터가 아니었던) 조준 방향입니다. 목표와 완전히 겹치는 등 방향 계산이
    // 불가능한 순간에도, 임의의 고정 방향(예: 오른쪽) 대신 이 값을 사용해 "플레이어 반대 방향으로
    // 공격이 나가는" 것처럼 보이는 문제를 방지합니다.
    private Vector2 _lastAimDir = Vector2.down;

    private void OnDestroy()
    {
        EndAirborne();
        _parry.Close();
        EndHitWatch();
        ClearPatternObjects(); // 엔티티 사망/씬 언로드로 브레인 클론이 파괴될 때
    }

    public override void Init(BaseEntity entity)
    {
        base.Init(entity);
        _parry.Close();
        EndHitWatch();
        StopDonutWaves(entity);
        ClearPatternObjects();
        _isBusy = false;
        _swingBlocked = false;
        _justComboed = false;
        _openingDone = false;
        _enraged = false;
        _lastCore = -1;
        _coreStreak = 0;
        System.Array.Clear(_coreAbsence, 0, _coreAbsence.Length);
        _furyCount = 0;
        _furyNow = false;
        _chargeAgain = false;
        _arenaCenter = entity.transform.position;
        _superArmorApplied = false;
        // 핵심 패턴의 순서는 NextCorePattern 이 정한다. 스케줄러는 기본 공격 순서와 핵심 패턴 간격만 맡는다.
        _scheduler = new BossActionScheduler(3, 3);
        _label = null;
        _basicAttackCoroutine = null;
        _specialPatternCoroutine = null;
        _lastChaseAt = -1f;
        _nextLeapAt = 0f;
        _lastAimDir = Vector2.down;
        _scheduler.ResetBasicPhase(Time.time);
    }

    public override void Execute(BaseEntity entity)
    {
        // T25 타깃 규칙: 유효한 타깃은 유지하고, 없거나 무효(사망 등)면 GameManager 가 쥔 플레이어(매 프레임 태그 검색 대신).
        // 이 브레인은 AIPatternSO.Execute 를 거치지 않아 무효 타깃 해제를 여기서 한다.
        if (entity.Target != null && IsTargetInvalid(entity, entity.Target)) entity.Target = null;
        if (entity.Target == null) entity.Target = PlayerTarget();
        if (entity.Target == null)
        {
            entity.UpdateAnimation(AIState.Idle);
            return;
        }

        // 슈퍼아머: 플레이어의 기본 공격에 경직/넉백되지 않도록 최초 1회 부여합니다.
        // Init 이 아니라 첫 Execute 에서 거는 순서가 중요하다: 엘리트 방은 스폰·Init 뒤에 무작위 적에게 슈퍼아머 100 을 건다
        // (EliteRoomEvent → NormalRoomEvent.ApplySuperArmor). 여기서 그 위에 superArmorGauge 를 다시 써야 엘리트 슈퍼아머가
        // 부서지지 않는다. Init 으로 옮기면 100 이 나중에 덮어써 엘리트가 깨지는 적이 된다(EliteTelegraphCleanupCheck 가 본다).
        if (!_superArmorApplied && entity.Stats != null && entity.Stats.Status != null)
        {
            entity.Stats.Status.ApplySuperArmor(superArmorGauge);
            _superArmorApplied = true;
        }

        if (showPatternLabel && Application.isEditor && _label == null) // 개발 확인용이라 빌드에서는 만들지 않는다
        {
            _label = EliteBossPatternLabel.Create(entity.transform, patternLabelOffset);
        }
        if (furyWallHits > 0 && _furyGauge == null) _furyGauge = HaetaeFuryGauge.Create(entity, furyWallHits);

        if (!_isBusy && !_openingDone)
        {
            _openingDone = true;
            if (pillarPrefab != null)
            {
                StopNavAgent(entity);
                entity.LookAtTarget(entity.Target);
                _specialPatternCoroutine = entity.StartCoroutine(RunSpecialPattern(entity, OpeningPattern));
                return;
            }
        }

        // 공격 중이거나 기절해 있으면 Execute 가 불리지 않으므로, 여기까지 왔으면 하던 일이 끝난 것이다.
        if (!_isBusy && !_enraged && ShouldEnrage(entity))
        {
            _enraged = true;
            StopNavAgent(entity);
            entity.LookAtTarget(entity.Target);
            _specialPatternCoroutine = entity.StartCoroutine(RunSpecialPattern(entity, EnragePattern));
            return;
        }

        if (!_isBusy)
        {
            float now = Time.time;
            bool specialDue = _scheduler.ShouldTriggerSpecial(now, PatternInterval);

            entity.LookAtTarget(entity.Target);
            bool basicAttackReady = false;
            if (!specialDue)
            {
                entity.AtkTimer += Time.deltaTime;
                basicAttackReady = entity.AtkTimer >= entity.Stats.AttackInterval
                    && Vector2.Distance(entity.transform.position, entity.Target.position) <= entity.Stats.ATKRANGE;
            }

            switch (EnemyAIDecisions.Elite(specialDue, basicAttackReady))
            {
                case EliteAction.Special:
                    StartSpecialAttack(entity);
                    return;
                case EliteAction.BasicAttack:
                    StartBasicAttack(entity);
                    break;
                case EliteAction.Chase:
                    if (WantsFarLeap(entity, now, out float leap)) StartBasicAttack(entity, leap);
                    else Chase(entity);
                    break;
            }
        }

        entity.UpdateAnimation(entity.CurrentState);
    }

    /// <param name="leapDistance">0보다 크면 순번과 상관없이 그 거리만큼 도약하는 찍기.</param>
    private void StartBasicAttack(BaseEntity entity, float leapDistance = 0f)
    {
        entity.CurrentState = AIState.Attack;
        StopNavAgent(entity);
        entity.AtkTimer = 0f;
        _basicAttackCoroutine = entity.StartCoroutine(BasicAttackRoutine(entity, leapDistance));
    }

    private void StartSpecialAttack(BaseEntity entity)
    {
        StopNavAgent(entity); // 멈추지 않으면 추격하던 길을 계속 따라가 웅크린 채 미끄러진다
        _specialPatternCoroutine = entity.StartCoroutine(RunSpecialPattern(entity, NextCorePattern()));
    }

    /// <summary>
    /// 다음 핵심 패턴. 첫 패턴은 대표 기술인 돌진이고, 그다음부터 비중(coreChargeWeight)대로 뽑는다. 연속 제한이 돌진을 주로 막아 실제 비율은 비중보다 낮다.
    /// 같은 패턴은 두 번까지만 이어진다. 확률로만 뽑으면 전투 내내 못 보는 패턴이 생기므로, 오래 안 나온 것은 반드시 내보낸다.
    /// </summary>
    private int NextCorePattern()
    {
        int next = PickCorePattern();
        NoteCorePattern(next);
        return next;
    }

    private int PickCorePattern()
    {
        if (_lastCore < 0) return ChargePattern;
        for (int i = 0; i < _coreAbsence.Length; i++) if (_coreAbsence[i] >= MaxCoreAbsence) return i;

        float other = (1f - coreChargeWeight) * 0.5f;
        float charge = Blocked(ChargePattern) ? 0f : coreChargeWeight;
        float pound = Blocked(PoundPattern) ? 0f : other;
        float donut = Blocked(DonutPattern) ? 0f : other;
        float total = charge + pound + donut;
        // 비중을 0이나 1로 두어 뽑을 것이 없으면, 막힌 패턴이 아닌 것 중에서 고른다.
        if (total <= 0f) return _lastCore == ChargePattern ? (Random.value < 0.5f ? PoundPattern : DonutPattern) : ChargePattern;
        float roll = Random.value * total;
        if (roll < charge) return ChargePattern;
        return pound > 0f && (donut <= 0f || roll < charge + pound) ? PoundPattern : DonutPattern;
    }

    private bool Blocked(int pattern) => pattern == _lastCore && _coreStreak >= MaxCoreStreak;

    private void NoteCorePattern(int pattern)
    {
        _coreStreak = pattern == _lastCore ? _coreStreak + 1 : 1;
        _lastCore = pattern;
        for (int i = 0; i < _coreAbsence.Length; i++) _coreAbsence[i] = i == pattern ? 0 : _coreAbsence[i] + 1;
    }

    private bool ShouldEnrage(BaseEntity entity)
    {
        var health = entity.Stats != null ? entity.Stats.Health : null;
        return health != null && !health.IsDead && health.MaxHP > 0f && health.CurHP <= health.MaxHP * enrageHealthRatio;
    }

    /// <summary>
    /// 플레이어가 멀리 떨어진 채로 계속 쫓고 있으면 도약할 거리를 준다. 해태는 플레이어보다 느려서 거리를 좁히는 수단이 이 도약뿐이다.
    /// 추격이 끊기면(공격·기절) 시간을 처음부터 다시 잰다.
    /// </summary>
    private bool WantsFarLeap(BaseEntity entity, float now, out float distance)
    {
        distance = 0f;
        float toPlayer = Vector2.Distance(entity.transform.position, entity.Target.position);
        bool far = toPlayer >= leapTriggerDistance;
        if (!far || now - _lastChaseAt > 0.25f) _farSince = now;
        _lastChaseAt = now;
        if (!far || now - _farSince < leapChaseTime || now < _nextLeapAt) return false;

        float wanted = Mathf.Clamp(toPlayer, miniChargeDistance, Mathf.Max(miniChargeDistance, leapMaxDistance));
        Vector2 start = entity.transform.position;
        // 벽이나 물에 막혀 얼마 못 날아가면 뛰지 않고 걸어서 돌아간다.
        if (Vector2.Distance(start, ResolveLandingPoint(entity, start, GetAimDir(entity), wanted)) < miniChargeDistance) return false;
        distance = wanted;
        _nextLeapAt = now + leapCooldown;
        return true;
    }

    private void Chase(BaseEntity entity)
    {
        entity.CurrentState = AIState.Follow;
        var agent = entity.NavAgent;
        if (agent != null)
        {
            agent.isStopped = false;
            agent.speed = entity.Stats.MOVESPEED;
            // 일반 적과 같은 경로 갱신 간격(chasePathRefreshInterval)을 쓴다.
            ThrottledSetDestination(entity, entity.Target);
        }
    }

    /// <summary>
    /// 대상 방향을 계산합니다. 방향을 구할 수 없는 경우(대상이 없거나 완전히 겹쳐 0벡터가 되는 경우)
    /// 임의의 고정 방향 대신 마지막으로 유효했던 방향을 반환하여, 공격이 엉뚱한(반대) 방향으로
    /// 나가는 것처럼 보이는 문제를 방지합니다.
    /// </summary>
    private Vector2 GetAimDir(BaseEntity entity)
    {
        if (entity.Target != null)
        {
            Vector2 raw = (Vector2)entity.Target.position - (Vector2)entity.transform.position;
            if (raw.sqrMagnitude > 0.0001f)
            {
                Vector2 dir = raw.normalized;
                _lastAimDir = dir;
                return dir;
            }
        }
        return _lastAimDir;
    }

    // ==============================================================
    // 방 정보 헬퍼
    // ==============================================================
    private struct RoomMetrics
    {
        public bool found;
        public Bounds bounds;
    }

    private RoomMetrics GetRoomMetrics(BaseEntity entity)
    {
        RoomInstance room = GetCurrentRoom(entity);
        RoomMetrics m = new RoomMetrics();
        if (room == null)
        {
            m.found = false;
            return m;
        }

        // roomSize 는 타일맵 셀 단위(Grid 배율 0.5 라 월드의 2배)라 월드 단위인 WorldSize 를 쓴다.
        // 이 사각형은 장식 벽 띠까지 포함해 걸을 수 있는 바닥보다 훨씬 넓다. 벽을 놓쳤을 때의 안전장치와 전체 공격 범위로 쓴다.
        m.found = true;
        m.bounds = new Bounds(room.WorldCenter, new Vector3(room.WorldSize.x - 0.5f, room.WorldSize.y - 0.5f, 10f));
        return m;
    }

    /// <summary>
    /// origin이 bounds 내부에 있다고 가정하고, dir 방향으로 bounds를 빠져나가는 지점까지의 거리를 계산합니다.
    /// (UnityEngine.Bounds.IntersectRay는 origin이 내부에 있으면 0을 반환하므로 직접 슬랩(slab) 방식으로 계산합니다.)
    /// </summary>
    private float GetBoundsExitDistance(Bounds bounds, Vector2 origin, Vector2 dir)
    {
        float t = float.MaxValue;

        if (Mathf.Abs(dir.x) > 0.0001f)
        {
            float tx = dir.x > 0f ? (bounds.max.x - origin.x) / dir.x : (bounds.min.x - origin.x) / dir.x;
            if (tx > 0f) t = Mathf.Min(t, tx);
        }
        if (Mathf.Abs(dir.y) > 0.0001f)
        {
            float ty = dir.y > 0f ? (bounds.max.y - origin.y) / dir.y : (bounds.min.y - origin.y) / dir.y;
            if (ty > 0f) t = Mathf.Min(t, ty);
        }

        return t == float.MaxValue ? 0f : t;
    }

    // ==============================================================
    // 패턴 이름 라벨
    // ==============================================================
    private void ShowLabel(string text)
    {
        if (showPatternLabel && _label != null) _label.SetText(text);
    }

    private void ClearLabel()
    {
        if (_label != null) _label.Clear();
    }

    /// <summary>핵심 패턴(또는 개전·광폭화 전환) 하나를 돌리고, 어떻게 끝나든 상태를 되돌린다. 무엇을 쓸지는 NextCorePattern 이 정한다.</summary>
    private IEnumerator RunSpecialPattern(BaseEntity entity, int pattern)
    {
        _isBusy = true;
        entity.IsAttacking = true;
        entity.CurrentState = AIState.Attack;

        try
        {
            switch (pattern)
            {
                case ChargePattern:
                    yield return Pattern1_JudgementCharge(entity);
                    break;
                case DonutPattern:
                    yield return Pattern3_DonutBlast(entity);
                    break;
                case OpeningPattern:
                    yield return OpeningRoutine(entity);
                    break;
                case EnragePattern:
                    yield return EnrageRoutine(entity);
                    if (entity.Stats != null && entity.Stats.IsDead) break;
                    // 광폭화가 바로 느껴지도록 간격을 기다리지 않고 연속 돌진으로 잇는다. 방금 기둥을 채워 붉은 돌진도 막을 수 있다.
                    NoteCorePattern(ChargePattern);
                    entity.LookAtTarget(entity.Target);
                    yield return Pattern1_JudgementCharge(entity);
                    break;
                default:
                    yield return Pattern2_GroundPound(entity);
                    break;
            }
        }
        finally
        {
            _parry.Close();
            ClearLabel();
            ClearChargeTelegraph();
            // 배속은 애니메이터 전체에 걸린다. 패턴에서 바꿔 둔 채로 나가면 이후 Idle/Move 까지 느려진다.
            if (entity != null && entity.Animator != null) entity.Animator.speed = 1f;
            if (entity != null)
            {
                entity.IsAttacking = false;
                entity.ResetAnimationState();
            }
            _specialPatternCoroutine = null;
            _isBusy = false;

            // 이제부터 다시 기본 공격이다. 핵심 패턴 간격을 여기서부터 새로 잰다.
            _scheduler.ResetBasicPhase(Time.time);
        }
    }

    // 피격/스턴/사망으로 공격이 끊길 때.
    public override void OnAttackCancelled(BaseEntity entity)
    {
        base.OnAttackCancelled(entity);
        EndAirborne();
        _parry.Close();
        EndHitWatch();
        if (entity != null && entity.Animator != null) entity.Animator.speed = 1f; // 파훼 대기 중 멈춘 배속이 남지 않게
        CounterFlash.Stop(entity);
        BossAttackIndicator.Stop(entity); // 코루틴이 끊기면 Stop 줄까지 못 가서 게이지가 반쯤 찬 채로 얼어붙는다.
        // 도넛을 파훼해 기절한 것이면 나가던 폭발은 그대로 둔다. 죽었거나 다른 이유로 끊겼으면 함께 멈춘다.
        bool stunned = entity != null && entity.Stats != null && !entity.Stats.IsDead && entity.Stats.Status != null && entity.Stats.Status.HasStatus(StatusType.Stun);
        if (!stunned) StopDonutWaves(entity);
        ClearPatternObjects();
        ClearLabel();

        if (entity != null)
        {
            if (_basicAttackCoroutine != null)
            {
                entity.StopCoroutine(_basicAttackCoroutine);
                _basicAttackCoroutine = null;
            }
            if (_specialPatternCoroutine != null)
            {
                entity.StopCoroutine(_specialPatternCoroutine);
                _specialPatternCoroutine = null;
                // 끊긴 RunSpecialPattern 은 finally 를 거치지 않는다. 핵심 패턴 간격을 여기서 다시 센다.
                _scheduler?.ResetBasicPhase(Time.time);
            }

            var rb = entity.GetComponent<Rigidbody2D>();
            if (rb != null) rb.linearVelocity = Vector2.zero;
        }

        _isBusy = false;
    }

    // ==============================================================
    // 파훼 창 (돌진 = 청록 스왑, 도넛 = 주황 소환수 스킬). 시간과 거리는 ParryWindow 가 본다.
    // ==============================================================
    // 둘 다 제때 누르기만 하면 성공이다. 맞혀야 하면 느리거나 조준이 필요한 소환수를 든 플레이어만 불리해진다.
    private readonly ParryWindow _parry = new ParryWindow();

    // ==============================================================
    // 몸 옮기기 (여러 패턴이 함께 쓴다)
    // ==============================================================

    /// <summary>
    /// 코드가 직접 몸을 옮긴 뒤(돌진·도약·튕김·분노) 꺼 두었던 NavMeshAgent 를 되돌린다. 멈춘 상태로만 켠다.
    ///
    /// 여기서 이동까지 재개하면 안 된다. 공격 뒤 쉬는 동안에는 Execute() 가 불리지 않아,
    /// 에이전트가 옮기기 전에 잡아 둔 낡은 목적지로 혼자 걸어간다.
    /// 이동은 다음 Execute() 의 Chase 가 목적지를 새로 잡으며 재개한다.
    /// </summary>
    private void RestoreAgentAfterDash(BaseEntity entity, NavMeshAgent agent, bool wasAgentEnabled)
    {
        if (!wasAgentEnabled || agent == null) return;

        if (NavMesh.SamplePosition(entity.transform.position, out NavMeshHit navHit, 2f, entity.WalkableAreas))
        {
            entity.transform.position = navHit.position;
        }

        agent.enabled = true;
        if (!agent.isOnNavMesh) return; // NavMesh 밖으로 밀려났으면 경로 조작이 예외를 던진다

        agent.ResetPath();          // 낡은 목적지를 버린다
        agent.velocity = Vector3.zero;
        agent.isStopped = true;     // 브레인이 다시 굴러갈 때까지 정지
    }

    // 뒤가 벽·물·장애물이면 그 앞에서 멈춘다. 에이전트를 켜 둔 채 옮기면 옛 자리로 끌려오므로 밀리는 동안만 끈다.
    private IEnumerator RecoilRoutine(BaseEntity entity, Vector2 dir, float distance, float duration)
    {
        Vector2 from = entity.transform.position;
        RaycastHit2D behind = Physics2D.CircleCast(from, miniChargeCheckRadius, dir, distance, Layers.WallObjectMask);
        if (behind.collider != null) distance = Mathf.Min(distance, Mathf.Max(0f, behind.distance - 0.05f));
        yield return SlideRoutine(entity, from, SkillCombatUtil.GetSafeDestination(from, dir, distance, miniChargeCheckRadius), duration);
    }

    private IEnumerator SlideRoutine(BaseEntity entity, Vector2 from, Vector2 to, float duration)
    {
        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled) agent.enabled = false;
        for (float t = 0f; t < duration;)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);
            Warp(entity, Vector2.Lerp(from, to, 1f - (1f - p) * (1f - p)));
            yield return null;
        }
        if (entity.Stats == null || !entity.Stats.IsDead) RestoreAgentAfterDash(entity, agent, wasAgentEnabled);
    }

    private void HoldAt(BaseEntity entity, Rigidbody2D body, Vector2 position)
    {
        if (body != null) body.linearVelocity = Vector2.zero;
        Warp(entity, position);
    }

    private static void ShakeOnce(Vector2 direction, float strength)
    {
        if (strength > 0f && CameraManager.Instance != null) CameraManager.Instance.Request(ImpactKind.BossLanding, direction, strength: strength);
    }

    // ==============================================================
    // 예고 표시와 판정 (여러 패턴이 함께 쓴다)
    // ==============================================================

    private GameObject _chargeTelegraph; // 심판의 돌진과 박치기의 바닥 경고
    private readonly List<GameObject> _patternObjects = new List<GameObject>();

    private GameObject TrackPatternObject(GameObject obj)
    {
        _patternObjects.RemoveAll(item => item == null); // 자동 만료된 히트박스도 회수한다.
        _patternObjects.Add(obj);
        return obj;
    }

    private void DestroyPatternObject(GameObject obj)
    {
        _patternObjects.Remove(obj);
        if (obj == null) return;
        obj.SetActive(false);
        GameObject.Destroy(obj);
    }

    private void ClearPatternObjects()
    {
        // 월드 루트에 생성한 표시/판정은 코루틴 중단이나 적 사망으로 함께 사라지지 않는다.
        foreach (var obj in _patternObjects)
        {
            if (obj == null) continue;
            obj.SetActive(false);
            GameObject.Destroy(obj);
        }
        _patternObjects.Clear();
        _chargeTelegraph = null;
    }

    /// <summary>돌진 예고 레인 제거. 정상 종료/취소/파괴 모두에서 호출된다.</summary>
    private void ClearChargeTelegraph()
    {
        if (_chargeTelegraph != null)
        {
            DestroyPatternObject(_chargeTelegraph);
            _chargeTelegraph = null;
        }
    }

    /// <summary>center 반경 radius 안에서, 발을 딛은 자리가 inside 를 만족하는 대상에게 한 번씩. 폭탄 항아리도 터진다.</summary>
    private static void DealWhere(BaseEntity entity, Vector2 center, float radius, System.Func<Vector2, bool> inside, DamageInfo info)
    {
        var done = new HashSet<CharacterHealth>();
        foreach (var hit in Physics2D.OverlapCircleAll(center, radius, entity.opponentLayer | Layers.ObjectMask))
        {
            Vector2 at = hit.attachedRigidbody != null ? hit.attachedRigidbody.position : (Vector2)hit.transform.position;
            if (!inside(at)) continue;
            if (!TrapBombBarrel.IsPot(hit))
            {
                if (((1 << hit.gameObject.layer) & entity.opponentLayer.value) == 0) continue;
                var health = SkillCombatUtil.Find<CharacterHealth>(hit);
                if (health == null || !done.Add(health)) continue;
            }
            BossCombat.TryDamage(hit, info);
        }
    }

    // ==============================================================
    // 바닥 표시 만들기 (모두 TrackPatternObject 에 등록되어 끊겨도 함께 치워진다)
    // ==============================================================
    /// <summary>
    /// 판정 오브젝트에 BaseHitBox 를 보장한다. 프리팹을 비웠을 때 쓰는 대체 원(BossTelegraph 원)은 그림뿐이라 콜라이더도 붙인다.
    /// 지름 1 단위 스프라이트라 반경 0.5 트리거를 붙이면 localScale(= stabRadius·sweepRadius, 지름)과 판정이 맞는다.
    /// </summary>
    private static BaseHitBox EnsureHitBox(GameObject hitboxObj)
    {
        if (hitboxObj.TryGetComponent(out BaseHitBox hb)) return hb;
        if (!hitboxObj.TryGetComponent(out Collider2D _))
        {
            var circle = hitboxObj.AddComponent<CircleCollider2D>();
            circle.isTrigger = true;
            circle.radius = 0.5f;
        }
        return hitboxObj.AddComponent<BaseHitBox>();
    }

    private GameObject CreateFallbackCircle(Vector2 pos, float baseScale, Color color)
        => TrackPatternObject(BossTelegraph.SpawnCircle(pos, baseScale, color, 10, "Elite_Telegraph_Circle"));

    /// <summary>
    /// angle(도) 방향으로 양쪽 half 도씩 벌어진 부채꼴. 크기 0으로 시작하고 localScale(지름)로 키운다.
    /// 그림은 +x 를 보고 half 의 코사인을 받는다. half 가 90도를 넘어도 같은 식이다.
    /// </summary>
    private GameObject CreateCone(Vector2 center, float angle, float half, Color color, PixelVectorShape.Stroke stroke)
    {
        var mark = PixelVectorShape.Create("Elite_Telegraph_Sector", PixelVectorShape.Kind.Cone, color, 10, stroke,
            Mathf.Cos(half * Mathf.Deg2Rad), WorldDepthOrder.GroundEffectsLayerId).gameObject;
        mark.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, angle));
        mark.transform.localScale = Vector3.zero;
        return TrackPatternObject(mark);
    }

    private GameObject CreateFallbackRect(Color color)
        => TrackPatternObject(BossTelegraph.SpawnRect(color, 10, "Elite_Telegraph_Rect"));

    private GameObject CreateFallbackRing(Color color)
        => TrackPatternObject(BossTelegraph.SpawnRing(Vector2.zero, 1f, color, 10, "Elite_Telegraph_Ring", boundaryOnly: true));
}
