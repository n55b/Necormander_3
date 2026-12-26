using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 스테이지 1 엘리트 몬스터(해태) AI 패턴입니다.
///
/// 전투 흐름:
/// 1) 개전: 내려찍어 기둥 2개를 세운다(피해 없음)
/// 2) 기본 공격 ①찍기 / ②박치기 / ③휩쓸기를 8초간 반복. ①②가 빗나가면 플레이어 위치에 맞춰 하나를 더 잇기도 하고(등 뒤면 ④뒷발차기),
///    멀리 떨어져 쫓고 있으면 ①찍기로 도약해 거리를 좁힌다
/// 3) 8초가 지나면 하던 기본 공격이 끝난 뒤 핵심 패턴 하나. 심판의 돌진과 나머지(바닥 내려찍기 / 도넛 폭발)가 번갈아 나온다
///    돌진이 기둥이 아닌 것에 두 번 박히면 바로 해태의 분노가 이어진다
///
/// 4) 체력이 40% 이하가 되면 한 번 광폭화한다: 돌진이 두 번 이어지고, 도넛이 되돌아오며, 연속기와 핵심 패턴이 잦아진다
///
/// 기둥은 ①찍기 도약과 ②박치기를 막아 해태를 조금 튕겨 내고, 심판의 돌진을 막으면 크게 튕겨 내며 기절시킨다.
///
/// [중요] Unity 엔진의 BaseEntity.Update()는 IsAttacking == true인 동안(공격 windup~후딜레이)에는
/// CanExecuteAI()가 false를 반환해 브레인의 Execute()를 아예 호출하지 않습니다. 그래서 Execute 안에서
/// IsAttacking은 늘 false이고, 특수 패턴은 기본 공격이 끝난 뒤 첫 Execute에서 나갑니다. 8초 판정은
/// Time.deltaTime 누적이 아니라, "기본 공격 상태로 돌아온 절대 시각(Time.time)"을 기록해두고 그로부터
/// 8초가 지났는지를 비교하는 방식으로 계산합니다. Execute()가 얼마나 뜸하게 불리든 상관없이 정확합니다.
///
/// - 플레이어의 기본 공격에는 슈퍼아머로 경직/넉백되지 않습니다.
/// - 현재 사용 중인 공격/패턴 이름을 보스 머리 위에 한글로 표시합니다.
/// </summary>
[CreateAssetMenu(fileName = "EliteChargerAIPattern", menuName = "Necromancer/AI/EliteChargerPattern")]
public class EliteChargerAIPatternSO : BossAIPatternSO
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0.01f), Tooltip("착지 공격 히트박스의 마지막 예고 시간입니다. 실제 타격 대기도 같은 값을 사용합니다.")]
    private float leapImpactDelay = 0.05f;
    [SerializeField, Min(0.01f), Tooltip("휩쓸기와 착지 타격 히트박스가 활성 상태로 남아 있는 시간입니다.")]
    private float impactHitActiveDuration = 0.25f;
    [SerializeField, Min(0.01f), Tooltip("벽을 향한 특수 돌진의 최대 진행 시간입니다. 먼저 벽을 만나면 기존 벽 충돌 처리가 적용됩니다.")]
    private float wallChargeMaxDuration = 3f;

    // ==============================================================
    // 기본 공격 4종 (v1.3, 인스펙터에서 알아보기 쉬도록 공격별로 그룹화)
    // ==============================================================
    [Header("공통 설정 (4종 전체 공통 적용)")]
    [Tooltip("모든 기본 공격 후 공통으로 부여되는 후딜레이")]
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
    [Tooltip("착지 지점을 정할 때 벽 충돌 검사에 쓰는 반경")]
    public float miniChargeCheckRadius = 0.6f;
    [Tooltip("짧은 도약의 이동 그래프. X=체공 시간 0~1, Y=착지점까지의 거리 0~1. 착지/예고 시점은 유지한다.")]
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
    public float normalChargeDamageMultiplier = 0.75f;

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
    public float backKickDamageMultiplier = 1f;
    [Min(0f), Tooltip("앞 공격에 맞은 플레이어가 등 뒤에 있을 때, 앞 공격이 끝나고 이만큼(초) 지나야 찬다")]
    public float backKickGraceAfterHit = 0.5f;

    [Header("③ 휩쓸기 공격")]
    [Tooltip("비워두면 기본 원형 히트박스로 대체됩니다")]
    public GameObject sweepHitboxPrefab;
    [Tooltip("휘두르기까지의 예비동작 시간(초)")]
    public float sweepWindup = 0.82f;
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
    // 해태(Enemy_10_HaeTae) 아트가 들어오면서 공격마다 전용 모션이 생겼다.
    // 예전엔 공격 종류와 무관하게 Animator.Play("Attack") 하나만 불렀는데,
    // 공용 CharacterBase_Animator 의 실사용 슬롯이 Idle/Follow/Attack/Die/Stun 5개뿐이라
    // 공격 5종을 담을 수 없었기 때문이다(AnimatorOverrideController 는 스테이트 추가가 안 된다).
    // 그래서 해태는 전용 AnimController_HaeTae 를 쓰고, 여기서 스테이트를 이름으로 지정한다.
    // 이름을 인스펙터로 뺀 이유는 다음 보스가 자기 태그 이름만 적으면 되게 하기 위해서다.
    // 비워두면 공용 "Attack" 스테이트로 폴백하므로, 아트가 없는 보스도 그대로 굴러간다.
    [Header("애니메이션 스테이트 이름 (비우면 공용 Attack 으로 폴백)")]
    [Tooltip("① 미니 돌진 찍기. 해태 기준 도약 후 착지 내려찍기 모션.")]
    public string animState_Stab = "Jump_Attack";
    [Tooltip("② 일반 돌진 / 패턴1 강한 돌진의 예비동작(웅크려 조준). 1프레임 포즈라 windup 동안 정지 홀드된다.")]
    public string animState_ChargeReady = "Dash_Ready";
    [Tooltip("② 일반 돌진 / 패턴1 강한 돌진의 질주 중. 루프 클립이라 돌진이 길어져도 계속 굴러간다.")]
    public string animState_Charge = "Dash_Attack";
    [Tooltip("③ 휩쓸기. 해태 기준 꼬리 후리기 모션.")]
    public string animState_Sweep = "Slash_Attack";
    [Tooltip("④ 뒷발차기. 해태 기준 웅크렸다가 앞발로 짚고 뒷발을 드는 모션.")]
    public string animState_BackKick = "Back_Kick";
    [Tooltip("바닥 내려찍기·도넛 폭발. 해태 기준 뒷발로 일어섰다 내려찍는 모션.")]
    public string animState_Slam = "ShockWave";
    [Tooltip("클립 길이를 예비동작 시간에 맞춰 Animator.speed 를 자동 조절한다. " +
             "예: Jump_Attack(0.775초) 클립을 stabWindup(1.0초)에 맞추면 speed 0.775 로 느리게 늘린다. " +
             "끄면 클립이 원래 속도로 재생되고 남는 시간 동안 마지막 프레임에서 멈춰 있는다.")]
    public bool matchAnimSpeedToWindup = true;

    // ==============================================================
    // 특수 패턴 공통 설정
    // ==============================================================
    [Header("특수 패턴 공통 설정 (기본 공격 8초 -> 패턴 1회 -> 기본 공격 8초 -> ...)")]
    [Tooltip("기본 공격 상태로 돌아온 뒤 이 시간(초)이 지나면, 하던 행동을 강제로 중단하고 패턴을 발동합니다.")]
    public float specialPatternInterval = 8f;

    [Header("파훼 섬광 (색 = 파훼 방법, 섬광 = 지금부터, 고리가 가운데에 닿는 순간 = 패턴이 나간다)")]
    [Min(0.05f), Tooltip("패턴이 나가기 몇 초 전에 섬광이 터질지 = 파훼할 수 있는 시간(초). 고리가 이 시간 동안 줄어 가운데에 닿으면 패턴이 나간다.")]
    public float counterWindow = 0.75f;
    [Min(0f), Tooltip("고리가 가운데에 닿은 뒤에도 파훼로 인정하는 여유(초). 닿는 순간에 맞춰 누른 플레이어가 아깝게 실패하지 않게 한다.")]
    public float counterGrace = 0.1f;
    [Tooltip("뿔 위치. 왼쪽을 볼 때 몸 기준(월드 단위)")]
    public Vector2 hornFlashOffset = new Vector2(-0.875f, 1.47f);
    [Tooltip("일어선 자세의 방울 위치. 왼쪽을 볼 때 몸 기준(월드 단위)")]
    public Vector2 bellFlashOffset = new Vector2(-0.06f, 1.65f);

    // --- 패턴 1: 돌진 조준 (v1.5, 구 '기둥과 돌진') ---
    [Header("패턴 1 - 심판의 돌진 (조준 후 강한 돌진. 스왑으로 끊거나, 기둥·벽에 박게 하면 기절한다)")]
    public float chargeWindup = 1.8f;
    [Tooltip("돌진 속도 배율 (보스 이동속도 대비). 값이 클수록 돌진이 훨씬 빨라집니다.")]
    public float chargeSpeedMultiplier = 9f;
    [Tooltip("돌진 판정 반경 (일반 차저보다 3배 이상 넓게)")]
    public float chargeHitRadius = 1.5f;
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

    // 위험할수록 보상이 크다: 돌진 정면에서 스왑 > 기둥으로 유인 > 그냥 피하기.
    [Min(0f), Tooltip("청록 섬광 때 스왑으로 끊었을 때의 기절 시간(초). 스왑 공격이 닿는 거리(플레이어의 스왑 공격 탐지 범위) 안에서만 인정한다.")]
    public float swapParryStunDuration = 3f;
    [Min(0f), Tooltip("돌진이 기둥에 막혔을 때의 기절 시간(초)")]
    public float pillarStunDuration = 2f;
    [Min(0f), Tooltip("플레이어를 못 맞히고 벽에 박았을 때(그 밖의 빗나감 포함)의 기절 시간(초)")]
    public float wallChargeStunDuration = 1f;
    [Min(0f), Tooltip("스왑으로 끊겼을 때 플레이어 반대쪽으로 밀려나는 거리(월드 단위)")]
    public float swapParryRecoil = 0.4f;

    [Min(0f), Tooltip("기둥에 막혔을 때 부딪힌 반대쪽으로 튕겨 나가는 거리(월드 단위). 그 뒤에 기절한다. 뒤가 벽이면 그 앞에서 멈춘다")]
    public float pillarChargeRecoil = 2.5f;

    // --- 기둥 ---
    [Header("기둥 (박치기와 강한 돌진을 막고 한 번에 부서진다. 최대 2개, 서로 옆자리 금지)")]
    [Tooltip("비우면 기둥 없이 싸운다(개전 연출도 건너뛴다).")]
    public HaetaePillar pillarPrefab;
    [Tooltip("방 중앙에서 기둥 자리까지의 가로·세로 거리. 이 타원 위에 12 / 1.5 / 3 / 4.5 / 6 / 7.5 / 9 / 10.5시 8자리가 놓인다.")]
    public Vector2 pillarRing = new Vector2(6.5f, 4f);
    [Min(0.1f), Tooltip("기둥이 솟는 자리의 반지름. 분홍 표시와 '그 자리에 있었는가' 판정이 같은 값을 쓴다.")]
    public float pillarSpotRadius = 1.35f;
    [Min(0f), Tooltip("솟는 기둥에 맞았을 때의 피해(플레이어·해태 모두, 방어 무시). 개전 때는 피해가 없다.")]
    public float pillarRiseDamage = 10f;
    [Min(0.1f), Tooltip("개전 연출: 3시와 9시에 기둥이 솟기까지의 시간(초)")]
    public float openingWindup = 1.3f;

    // --- 패턴 2: 바닥 내려찍기 ---
    [Header("패턴 2 - 바닥 내려찍기 (맵 전체 피해 + 부족한 기둥 세우기. 대시로 피하거나, 기둥 뒤에 숨거나, 기둥 자리에서 10만 받는다)")]
    [Min(0.1f), Tooltip("붉은 원이 맵 전체를 채우는 시간(초). 대시 충전(2초)보다 짧아서 대시를 다 쓴 플레이어는 피할 수 없다. 회피를 아끼게 하려는 의도다.")]
    public float poundWindup = 1.75f;
    [Min(0.05f), Tooltip("내려찍기 몇 초 전에 붉은 섬광(회피만 가능)을 터뜨릴지. 대시 무적이 0.2초라 보고 바로 대시하면 무적이 내려찍는 순간과 겹친다.")]
    public float dodgeFlashLead = 0.35f;
    [Tooltip("맵 전체 피해 배율 (공격력 대비)")]
    public float poundDamageMultiplier = 1f;
    [Tooltip("기둥 뒤에 숨으면 내려찍기를 막는다. 플레이어를 막아 준 기둥은 부서진다.")]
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
    [Header("패턴 3 - 도넛 폭발 (해태에게서 바깥으로 한 칸씩 터진다. 방금 터진 안쪽 칸으로 들어가 피하거나, 주황 섬광 때 미니언 스킬로 끊는다)")]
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
    public float donutDamageMultiplier = 0.75f;
    [Min(0f), Tooltip("주황 섬광 때 미니언 스킬(우클릭)을 맞혀 끊었을 때의 기절 시간(초). 거리는 스왑 파훼와 같다.")]
    public float skillParryStunDuration = 3f;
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
    public float enrageHealthRatio = 0.4f;
    [Min(0.1f), Tooltip("전환 연출 시간(초). 부족한 기둥을 다시 세운다. 피해는 없다")]
    public float enrageWindup = 1.3f;
    [Tooltip("광폭화 뒤의 핵심 패턴 간격(초)")]
    public float enragedPatternInterval = 6f;
    [Range(0f, 1f), Tooltip("광폭화 뒤의 연속기 확률")]
    public float enragedComboChance = 0.7f;
    [Range(1, 4), Tooltip("광폭화 뒤 심판의 돌진 횟수. 파훼·기둥 충돌·명중이면 남은 돌진은 취소되고, 빗나가면 기절 없이 이어진다")]
    public int enragedChargeCount = 2;
    [Min(0.6f), Tooltip("이어지는 돌진의 전조 시간(초)")]
    public float enragedChargeWindup = 1f;
    [Range(0f, 1f), Tooltip("광폭화 연속 돌진이 붉은 섬광(회피만)으로 시작해 청록 섬광(스왑 가능)으로 끝날 확률. 나머지는 청록으로 시작해 붉은색으로 끝난다")]
    public float enragedRedFirstChance = 0.7f;

    // ==============================================================
    // 런타임 상태 (ScriptableObject 공유 인스턴스 기준 - 다른 보스 패턴들과 동일한 구조)
    // ==============================================================
    private bool _isBusy = false;
    private bool _swingBlocked;  // 방금 기본 공격이 기둥에 막혔다
    private bool _justComboed;   // 바로 앞이 연속기였다. 이번 공격은 확률로 잇지 않는다
    private bool _openingDone;
    private bool _enraged;
    private bool _chargeTurn = true; // 핵심 패턴 순서: 돌진과 나머지(내려찍기·도넛)가 번갈아 나온다
    private int _lastOther = -1;     // 돌진이 아닌 핵심 패턴 중 마지막에 쓴 것
    private bool _pillarsOwed;       // 분노로 기둥이 다 부서졌다. 내려찍기로 채우기 전에는 돌진하지 않는다
    private int _furyCount;
    private bool _furyNow;
    private HaetaeFuryGauge _furyGauge;
    private bool _chargeAgain;      // 방금 돌진이 빗나가 다음 돌진으로 이어진다

    private float PatternInterval => _enraged ? enragedPatternInterval : specialPatternInterval;
    private const int PillarSlots = 8, MaxPillars = 2, ChargePattern = 0, PoundPattern = 1, DonutPattern = 2, OpeningPattern = 3, EnragePattern = 4;
    private readonly HaetaePillar[] _pillars = new HaetaePillar[PillarSlots]; // 0 = 12시, 시계 방향으로 1.5시간씩
    private Vector2 _arenaCenter; // 방을 찾지 못했을 때 쓰는 기준점(처음 선 자리)
    private bool _superArmorApplied = false;
    private BossActionScheduler _scheduler; // 기본 no-repeat + 특수 무반복풀 + 타이머 선택 로직 일원화
    private EliteBossPatternLabel _label;
    private Coroutine _basicAttackCoroutine;
    private Coroutine _specialPatternCoroutine;

    private float _farSince, _lastChaseAt = -1f, _nextLeapAt; // 먼 거리 도약: 멀어진 채 쫓기 시작한 때 / 마지막으로 쫓은 때 / 다시 쓸 수 있는 때

    // 마지막으로 유효했던(0벡터가 아니었던) 조준 방향입니다. 목표와 완전히 겹치는 등 방향 계산이
    // 불가능한 순간에도, 임의의 고정 방향(예: 오른쪽) 대신 이 값을 사용해 "플레이어 반대 방향으로
    // 공격이 나가는" 것처럼 보이는 문제를 방지합니다.
    private Vector2 _lastAimDir = Vector2.down;

    /// <summary>
    /// [정리] 벽과 플레이어를 모두 CircleCast로 검사해 더 가까운 쪽을 우선한다. 벽부터 무조건
    /// 검사하면 플레이어가 벽에 바짝 붙어 있을 때 항상 벽에 막힌 것으로 처리되는 사각지대가
    /// 생긴다(플레이어가 벽과 같거나 더 가까우면 맞아야 정상). 패턴 1 강한 돌진과 ②일반 돌진이
    /// 완전히 같은 로직을 썼던 걸 여기로 뽑아 중복을 없앴다.
    /// </summary>
    private readonly struct ChargeHitCheck
    {
        public readonly bool WallBlocksFirst;
        public readonly bool PlayerHittable;
        public readonly RaycastHit2D PlayerHit;
        public readonly Collider2D Obstacle;

        public ChargeHitCheck(bool wallBlocksFirst, bool playerHittable, RaycastHit2D playerHit, Collider2D obstacle)
        {
            WallBlocksFirst = wallBlocksFirst;
            PlayerHittable = playerHittable;
            PlayerHit = playerHit;
            Obstacle = obstacle;
        }
    }

    private static readonly RaycastHit2D[] ChargeObstacles = new RaycastHit2D[16];

    private static bool TryGetChargeObstacle(Collider2D body, Vector2 dir, float distance, LayerMask wallMask, out RaycastHit2D obstacle)
    {
        obstacle = default;
        if (body == null) return false;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(wallMask);
        int count = body.Cast(dir, filter, ChargeObstacles, distance);
        for (int i = 0; i < count; i++)
        {
            var hit = ChargeObstacles[i];
            if (hit.distance <= 0.001f)
            {
                Vector2 toWall = hit.collider.ClosestPoint(body.bounds.center) - (Vector2)body.bounds.center;
                // 출발부터 닿아 있던 뒤/옆 벽은 진행 방향을 막지 않는다.
                if (toWall.sqrMagnitude > 0.0001f && Vector2.Dot(toWall.normalized, dir) <= 0.001f) continue;
            }
            if (obstacle.collider == null || hit.distance < obstacle.distance) obstacle = hit;
        }
        return obstacle.collider != null;
    }

    /// <param name="body">엔티티 몸 콜라이더. 돌진 루프가 매 프레임 GetComponent 하지 않도록 루프 밖에서 한 번 찾아 넘긴다.</param>
    private static ChargeHitCheck CheckChargeHit(BaseEntity entity, Collider2D body, Vector2 dir, float radius, float checkDist, LayerMask wallMask, LayerMask playerMask)
    {
        // 벽은 실제 몸통(중심 오프셋 포함), 플레이어는 넓은 공격 범위로 따로 검사한다.
        TryGetChargeObstacle(body, dir, checkDist, wallMask, out var obstacleHit);
        RaycastHit2D playerHit = Physics2D.CircleCast(entity.transform.position, radius, dir, checkDist, playerMask);
        // [최적화] LayerMask.NameToLayer는 문자열 조회다. 이미 캐싱된 Layers.PlayerDash(정수 비교)를 쓴다.
        bool playerHittable = playerHit.collider != null && playerHit.collider.gameObject.layer != Layers.PlayerDash;
        bool wallBlocksFirst = obstacleHit.collider != null && (!playerHittable || obstacleHit.distance <= playerHit.distance);
        return new ChargeHitCheck(wallBlocksFirst, playerHittable, playerHit, obstacleHit.collider);
    }


    private void OnDestroy()
    {
        EndAirborne();
        CloseParryWindow();
        EndHitWatch();
        ClearPatternObjects(); // 엔티티 사망/씬 언로드로 브레인 클론이 파괴될 때
    }

    public override void Init(BaseEntity entity)
    {
        base.Init(entity);
        CloseParryWindow();
        EndHitWatch();
        ClearPatternObjects();
        _isBusy = false;
        _swingBlocked = false;
        _justComboed = false;
        _openingDone = false;
        _enraged = false;
        _chargeTurn = true;
        _lastOther = -1;
        _pillarsOwed = false;
        _furyCount = 0;
        _furyNow = false;
        _chargeAgain = false;
        _arenaCenter = entity.transform.position;
        _superArmorApplied = false;
        // 특수 패턴의 순서는 NextCorePattern 이 정한다. 스케줄러는 기본 공격 순서와 특수 간격만 맡는다.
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
            _chargeTurn = true;   // 광폭화 뒤 첫 핵심 패턴은 늘 연속 돌진이다
            _pillarsOwed = false; // 전환 연출이 기둥을 채운다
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

    private static Vector2 BackDir(BaseEntity entity) => entity.IsFacingRight ? Vector2.left : Vector2.right;

    /// <summary>플레이어가 지금 보는 방향의 등 뒤, 뒷발차기가 닿는 범위 안에 있는가.</summary>
    private bool IsTargetBehind(BaseEntity entity)
    {
        Vector2 offset = entity.Target.position - entity.transform.position;
        return offset.magnitude <= backKickLength && InBackKickFan(offset, BackDir(entity));
    }

    // 부채꼴의 안쪽 원과 양옆 선. 바닥 그림(PixelVectorShape 의 Fan)과 같은 식이다. 바깥 반지름은 부르는 쪽이 본다.
    private bool InBackKickFan(Vector2 offset, Vector2 dir)
    {
        float along = Vector2.Dot(offset, dir);
        float across = Mathf.Abs(offset.x * dir.y - offset.y * dir.x);
        return along >= 0f && offset.magnitude >= backKickInnerRadius
            && across <= backKickInnerRadius + along * Mathf.Tan(backKickAngle * 0.5f * Mathf.Deg2Rad);
    }

    private void StartSpecialAttack(BaseEntity entity)
    {
        StopNavAgent(entity); // 멈추지 않으면 추격하던 길을 계속 따라가 웅크린 채 미끄러진다
        _specialPatternCoroutine = entity.StartCoroutine(RunSpecialPattern(entity, NextCorePattern()));
    }

    /// <summary>
    /// 돌진 → 내려찍기/도넛 → 돌진 → … 돌진이 해태의 대표 기술이고 분노도 돌진으로만 쌓여서 한 번 걸러 한 번 나온다.
    /// 분노로 기둥이 사라졌으면 내려찍기가 다시 세울 때까지 돌진을 미룬다(기둥 없이 또 벽에 박혀 분노가 되풀이되지 않게).
    /// </summary>
    private int NextCorePattern()
    {
        if (_chargeTurn && !_pillarsOwed)
        {
            _chargeTurn = false;
            return ChargePattern;
        }
        int next = _lastOther < 0 || (_pillarsOwed && !_chargeTurn) ? (Random.value < 0.5f ? PoundPattern : DonutPattern)
            : _lastOther == PoundPattern ? DonutPattern : PoundPattern;
        if (_pillarsOwed && _chargeTurn) next = PoundPattern; // 분노 다음이 도넛이었다. 이번에는 기둥부터 세운다
        if (next == PoundPattern) _pillarsOwed = false;
        _lastOther = next;
        _chargeTurn = true;
        return next;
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
            // 일반 적과 같은 경로 갱신 간격(chasePathRefreshInterval). 예전엔 매 프레임 경로를 다시 요청했다.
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

        // roomSize 는 타일맵 셀 단위(Grid 배율 0.5 라 월드의 2배)다. 예전엔 그걸 월드로 읽어 방 경계 안전장치(돌진·도약 클램프,
        // 예고 레인 길이)가 실제 방보다 두 배 넓어 사실상 꺼져 있었다. 경계 사각형은 장식 벽 띠를 포함한다.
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

    // ==============================================================
    // 기본 공격 3종
    // ==============================================================
    // 기본/특수 선택 로직은 BossActionScheduler(_scheduler)로 이관됨 (기존 PickBasicAttack/DrawFromSpecialPool 대체)

    private const int Stab = 0, Headbutt = 1, Sweep = 2, BackKick = 3; // 뒷발차기는 순번 밖

    /// <summary>기본 공격 하나. 빗나갔으면 플레이어 위치에 맞춰 하나를 더 이을 수 있다(최대 2번). 끝나면 쉰다.</summary>
    private IEnumerator BasicAttackRoutine(BaseEntity entity, float leapDistance = 0f)
    {
        entity.IsAttacking = true;
        int attack = Stab;
        if (leapDistance > 0f) _scheduler.NoteBasic(Stab);
        else attack = _scheduler.NextBasic();

        BeginHitWatch(entity, PlayerHealth());
        yield return BasicSwing(entity, attack, leapDistance);

        // 판정은 공격이 끝난 뒤 한두 프레임 늦게 날 수 있다. 틈을 두고 맞았는지와 플레이어 위치를 함께 본다.
        yield return new WaitForSeconds(comboLinkDelay);
        bool hitPlayer = EndHitWatch();
        int next = PickFollowUp(entity, attack, leapDistance > 0f, hitPlayer);
        // 이을 공격이 없으면 쉰다. 쉬는 동안 돌아보지 않으므로, 때리러 등 뒤로 들어온 플레이어를 찬다.
        // 방금 맞은 플레이어에게는 빠져나갈 시간을 조금 준다.
        for (float t = comboLinkDelay; next < 0 && t < basicAttackPostDelay; t += Time.deltaTime)
        {
            if (t >= (hitPlayer ? backKickGraceAfterHit : 0f) && WantsBackKick(entity, attack)) next = BackKick;
            else yield return null;
        }
        _justComboed = next >= 0;
        if (next >= 0)
        {
            if (next != BackKick)
            {
                entity.LookAtTarget(entity.Target);
                _scheduler.NoteBasic(next);
            }
            yield return BasicSwing(entity, next, 0f);
            yield return new WaitForSeconds(comboRest);
        }

        entity.IsAttacking = false;
        _basicAttackCoroutine = null;
    }

    private static CharacterHealth PlayerHealth()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        return player != null && player.Stat != null ? player.Stat.Health : null;
    }

    // 기본 공격이 플레이어에게 닿았는지 본다. 체력을 비교하면 보호막·피격 무효로 막은 것은 빗나감이 되고,
    // 피했어도 독이나 다른 적에게 깎이면 맞은 것이 된다. 그래서 해태가 준 피해가 도착했는지를 직접 듣는다.
    private CharacterHealth _watched;
    private GameObject _watchedAttacker;
    private bool _touched, _touchedBefore, _lastHitMine;

    private void BeginHitWatch(BaseEntity entity, CharacterHealth player)
    {
        EndHitWatch();
        if (player == null) return;
        _watched = player;
        _watchedAttacker = entity.gameObject;
        player.OnIncomingDamage += OnWatchedHit;
        player.TakeDamageEvent += OnWatchedResult;
    }

    /// <returns>지켜보는 동안 해태의 공격이 플레이어에게 닿았는가. 막은 것도 닿은 것이고, 회피(MISS)와 무적은 아니다.</returns>
    private bool EndHitWatch()
    {
        if (!ReferenceEquals(_watched, null))
        {
            _watched.OnIncomingDamage -= OnWatchedHit;
            _watched.TakeDamageEvent -= OnWatchedResult;
        }
        bool touched = _touched;
        _watched = null;
        _watchedAttacker = null;
        _touched = _touchedBefore = _lastHitMine = false;
        return touched;
    }

    // 회피 판정보다 먼저 불린다. 회피였으면 바로 뒤의 OnWatchedResult 가 되돌린다.
    private void OnWatchedHit(DamageInfo info)
    {
        _lastHitMine = info.attacker != null && info.attacker == _watchedAttacker && info.amount > 0f && !_watched.Invincible;
        if (!_lastHitMine) return;
        _touchedBefore = _touched;
        _touched = true;
    }

    private void OnWatchedResult(int amount, DamageType type, DamagePopupKind kind, bool critical)
    {
        if (_lastHitMine && kind == DamagePopupKind.Miss) _touched = _touchedBefore;
    }

    /// <summary>
    /// 이어 칠 공격. 없으면 -1. 첫 공격이 맞았거나(연달아 맞으면 너무 아프다) 기둥에 막혔거나(기둥을 쓴 보상) 핵심 패턴 차례면 잇지 않는다.
    /// 찍기·박치기 뒤에만 잇는다. 휩쓸기는 몸이 반대로 돌아간 그림으로 끝나 보이는 앞뒤가 flipX 와 어긋난다.
    /// </summary>
    private int PickFollowUp(BaseEntity entity, int attack, bool leaped, bool hitPlayer)
    {
        if (hitPlayer || !CanFollowUp(entity, attack)) return -1;
        if (WantsBackKick(entity, attack)) return BackKick;
        if (_justComboed || Random.value >= (_enraged ? enragedComboChance : comboChance)) return -1;

        float distance = Vector2.Distance(entity.transform.position, entity.Target.position);
        if (attack == Headbutt || leaped) return distance <= sweepRadius * 0.5f ? Sweep : -1;
        return distance <= normalChargeMaxDistance ? Headbutt : -1;
    }

    private bool CanFollowUp(BaseEntity entity, int attack)
        => (attack == Stab || attack == Headbutt) && !_swingBlocked
            && entity.Target != null && entity.Stats != null && !entity.Stats.IsDead
            && !_scheduler.ShouldTriggerSpecial(Time.time, PatternInterval);

    // 돌아보기 전에 물어야 한다. 돌아본 뒤에는 플레이어가 늘 앞에 있다.
    private bool WantsBackKick(BaseEntity entity, int attack)
        => useBackKick && CanFollowUp(entity, attack) && IsTargetBehind(entity);

    private IEnumerator BasicSwing(BaseEntity entity, int atkIndex, float leapDistance)
    {
        _swingBlocked = false;
        entity.HasFiredHitEvent = false;
        entity.HasFiredAttackEndEvent = false;

        // 예전엔 여기서 곧바로 Play("Attack") 을 불렀다. 이제 공격마다 전용 모션이 있으므로
        // '어떤 공격인지 정해진 뒤'에 재생해야 한다 — 그래서 스테이트 재생을 아래 분기로 내렸다.
        float windup = atkIndex == 0 ? stabWindup : atkIndex == 1 ? normalChargeWindup : atkIndex == 2 ? sweepWindup : backKickWindup;
        float radius = atkIndex == 0 ? stabRadius : atkIndex == 1 ? normalChargeHitRadius : sweepRadius;
        string labelText = atkIndex == 0 ? label_Stab : atkIndex == 1 ? label_NormalCharge : atkIndex == 2 ? label_Sweep : label_BackKick;

        ShowLabel(labelText);

        Vector2 dir = atkIndex == BackKick ? BackDir(entity) : GetAimDir(entity);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        // 기본 공격은 분기가 갈려도 전부 windup 끝에 판정이 난다(찍기=착지, 돌진=개시, 휩쓸기=히트박스 delay).
        // 그래서 분기 앞에서 한 번만 켜면 된다.
        BossAttackIndicator.Begin(entity, windup, dir);

        if (atkIndex == 0)
        {
            // ① 약한 돌진 (v1.2): 제자리 판정 대신 실제로 짧은 거리를 전진하며 찍습니다.
            // 도약(웅크림) → 착지 찍기가 windup 안에 다 들어가도록 클립을 windup 길이에 맞춰 늘립니다.
            PlayState(entity, animState_Stab, windup, matchAnimSpeedToWindup);
            yield return MiniChargeStabRoutine(entity, dir, radius, windup, leapDistance > 0f ? leapDistance : miniChargeDistance);
        }
        else if (atkIndex == 1)
        {
            // ② 일반 돌진: 일반 차저의 직선형 고속 돌진. 데미지가 낮고, 벽/플레이어에 닿거나
            // 정한 거리(normalChargeMinDistance~MaxDistance)를 다 가면 멈춥니다.
            yield return NormalChargeRoutine(entity, dir, windup);
        }
        else if (atkIndex == 3)
        {
            // ④ 뒷발차기: 돌아보지 않고 등 뒤 부채꼴을 찬다.
            yield return BackKickRoutine(entity, dir, windup);
        }
        else
        {
            // ③ 휩쓸기: 보스 자신을 중심으로 원형 범위
            PlayState(entity, animState_Sweep, windup, matchAnimSpeedToWindup);

            Vector2 spawnPos = entity.transform.position;

            GameObject hitboxObj = sweepHitboxPrefab != null
                ? TrackPatternObject(GameObject.Instantiate(sweepHitboxPrefab, spawnPos, Quaternion.Euler(0, 0, angle)))
                : CreateFallbackCircle(spawnPos, 0.5f, BossTelegraph.DangerFill(0.35f));

            hitboxObj.transform.localScale = Vector3.one * radius;

            BaseHitBox hb = EnsureHitBox(hitboxObj);

            DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, 1f);
            hb.Init(info, entity.opponentLayer, impactHitActiveDuration, windup, entity.team == Team.Ally);

            float t = 0f;
            bool soundStarted = false;
            while (t < windup)
            {
                t += Time.deltaTime;
                if (!soundStarted && t >= Mathf.Max(0f, windup - sweepSoundLead))
                {
                    PolishFeedback.PlaySound(FeedbackCue.EliteSweep, entity.transform.position);
                    soundStarted = true;
                }
                yield return null;
            }
            if (!soundStarted) PolishFeedback.PlaySound(FeedbackCue.EliteSweep, entity.transform.position);
        }

        BossAttackIndicator.Stop(entity);
        entity.HasFiredHitEvent = true;

        // [수정 26/08/01] 연출 정리를 후딜레이 '앞'으로 옮겼다.
        // 예전엔 후딜레이(1초)가 끝난 뒤에야 애니메이션과 패턴 라벨을 껐다. 그래서 돌진이 벽이나
        // 플레이어에 막혀 일찍 끝나면, 실제로는 멈춰 있는데도 그 1초 동안 공격 애니메이션이 계속
        // 재생되고 머리 위 라벨도 "돌진"인 채로 남아서 "벽에 머리 박고도 계속 밀고 나간다"로 보였다.
        // 특수 패턴(RunSpecialPattern)은 후딜레이가 없어 곧바로 정리되니 멀쩡해 보였던 것뿐이다.
        // 후딜레이 자체는 '연속 즉시 시전 방지'용이므로 IsAttacking 만 붙잡고 있으면 된다.
        if (entity.Animator != null) entity.Animator.speed = 1f;
        entity.ResetAnimationState();

        // ResetAnimationState 는 _lastState 만 비운다 — 실제 Play 는 UpdateAnimation 이 하는데
        // 그건 IsAttacking 동안 early-return 이고, 애초에 CanExecuteAI 가 막아서 호출조차 안 된다.
        // 즉 아래 후딜레이(1초) 내내 마지막 공격 클립이 그대로 남는다. 돌진 클립(Dash_Attack)은 '루프'라
        // 그동안 멈춰 선 채로 제자리 질주하는 그림이 된다. 그래서 여기서 직접 Idle 로 되돌린다.
        //
        // 단, 루프 클립일 때만 그렇게 한다. 배속 기준이 타격 프레임으로 바뀌면서 단발
        // 클립은 판정 순간에 아직 뒷부분(마무리 동작)이 남아 있는데, 여기서 Idle 을 강제하면 때린
        // 즉시 자세가 툭 끊긴다. 그냥 두면 후딜레이 동안 마무리가 재생되고, 후딜레이가 끝나면
        // UpdateAnimation 이 (ResetAnimationState 덕에) 알아서 Idle/Follow 로 되돌린다.
        if (entity.Animator != null && entity.Animator.GetCurrentAnimatorStateInfo(0).loop)
            PlayState(entity, "Idle");

        ClearLabel();
    }

    // ==============================================================
    // ④ 뒷발차기
    // ==============================================================
    private IEnumerator BackKickRoutine(BaseEntity entity, Vector2 dir, float windup)
    {
        PlayState(entity, animState_BackKick, windup, matchAnimSpeedToWindup);
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, half = backKickAngle * 0.5f;
        // 옅은 부채꼴이 범위 전체, 진한 부채꼴이 몸에서 바깥으로 차오르며 차는 순간을 알린다.
        GameObject zone = CreateCone(entity.transform.position, angle, half, BossTelegraph.DangerFill(0.15f), PixelVectorShape.Stroke.Highlight);
        GameObject fill = CreateCone(entity.transform.position, angle, half, BossTelegraph.DangerFill(0.4f), PixelVectorShape.Stroke.None);
        float inner = Mathf.Min(backKickInnerRadius, backKickLength);
        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        for (float t = 0f; t < windup;)
        {
            t += Time.deltaTime;
            float progress = Mathf.Clamp01(t / windup);
            dirIndicator?.SetAimOverride(dir);
            var cue = PixelVectorShape.ThreatCue(progress, windup);
            foreach (var mark in new[] { zone, fill })
            {
                if (mark == null) continue;
                mark.transform.position = entity.transform.position;
                float outer = Mathf.Max(0.01f, mark == zone ? backKickLength : Mathf.Lerp(inner, backKickLength, progress));
                mark.transform.localScale = Vector3.one * (outer * 2f);
                var paint = mark.GetComponent<SpriteRenderer>();
                PixelVectorShape.SetFan(paint, mark == zone ? PixelVectorShape.Stroke.Highlight : PixelVectorShape.Stroke.None, half, inner / outer);
                PixelVectorShape.SetThreatCue(paint, cue);
            }
            yield return null;
        }
        DestroyPatternObject(zone);
        DestroyPatternObject(fill);
        if (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead) yield break;

        // 예고한 부채꼴과 같은 크기로 한 번 때린다. 대시 중인 플레이어는 opponentLayer 에 없어 맞지 않는다.
        Vector2 origin = entity.transform.position;
        DealWhere(entity, origin, backKickLength, at => InBackKickFan(at - origin, dir),
            new DamageInfo(entity.Stats.ATK * backKickDamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
        PolishFeedback.Play(FeedbackCue.ChargeStart, origin + dir, dir);
        PolishFeedback.PlaySound(FeedbackCue.EliteSweep, origin);
    }

    // ==============================================================
    // ① 도약 찍기 (v2.0)
    // "제자리에서 웅크렸다가 짧게 돌진" 에서 "즉시 도약해서 오래 떠 있다가 착지" 로 바꿨다.
    // 예비동작 시간(stabWindup)이 통째로 체공 시간이 되고, 회피 정보는 착지 지점에 그리는 원이 준다.
    // ==============================================================
    /// <summary>
    /// 즉시 도약해서 <paramref name="airTime"/> 동안 날아간 뒤 착지하며 찍는다.
    ///
    /// 착지 예고는 두 겹이다 — <b>테두리 링</b>이 '어디에 (얼마만큼)', 그 안에서 <b>차오르는 원</b>이
    /// '언제' 를 알려준다. 둘 다 실제 히트박스와 <b>같은 스케일 값</b>을 쓴다(둘 다 지름 기준 유닛 스프라이트라,
    /// 히트박스 프리팹을 바꿔도 예고와 판정이 같이 움직인다).
    ///
    /// 몸이 쪼그라드는 연출(옛 ScaleCoroutine)은 뺐다. 해태 아트의 Jump_Attack 클립에 도약 웅크림이
    /// 이미 들어 있어 이중으로 적용됐고, 루트 스케일을 만지는 방식이라 콜라이더·그림자·HP바·인디케이터까지
    /// 같이 줄었다. 게다가 추적되지 않는 entity.StartCoroutine 이라 공격 취소·패턴 정리가 끊지 못해
    /// 쪼그라든 채로 남는 경로가 있었다.
    /// </summary>
    private IEnumerator MiniChargeStabRoutine(BaseEntity entity, Vector2 dir, float radius, float airTime, float distance)
    {
        Vector2 start = entity.transform.position;
        Vector2 land = ResolveLandingPoint(entity, start, dir, distance);
        // 멀리 뛸수록 크게 찍는다. radius 는 이름과 달리 지름이라 두 배로 더한다.
        radius += Mathf.Max(0f, Vector2.Distance(start, land) - miniChargeDistance) * stabRadiusPerDistance * 2f;
        HaetaePillar blocker = FindPillarOnPath(start, land, out float blockedAt);
        bool bumped = false;

        // 체공 중엔 Transform 이 몸을 옮긴다. 에이전트를 켜 둔 채 옮기면 착지 뒤 에이전트가 옛 자리 기준으로 몸을 되돌린다.
        // ②일반 돌진과 같은 규칙: 끄고 날아간 뒤 착지점에서 되살린다. 중간에 끊기면 BaseEntity.CancelAttack 이 켠다.
        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.enabled = false;
        }

        GameObject ringMark = CreateFallbackRing(BossTelegraph.DangerOutline(0.6f));
        ringMark.transform.position = land;
        ringMark.transform.localScale = Vector3.one * radius;

        GameObject fillMark = CreateFallbackCircle(land, 0f, BossTelegraph.DangerFill(0.35f));

        // 잔상은 체공 내내. (창은 자동 만료 — 슈퍼아머라 넉백 오발동 없음)
        if (entity.TryGetComponent(out DashAfterimage afterimage)) afterimage.BeginDash(airTime + 0.3f);

        try
        {
            float t = 0f;
            while (t < airTime)
            {
                t += Time.deltaTime;
                float f = Mathf.Clamp01(t / airTime);
                Vector2 at = Vector2.Lerp(start, land, SkillCombatUtil.EvaluateMotionProgress(miniChargeMovementCurve, f));
                if (blocker != null && !blocker.IsBroken && Vector2.Distance(start, at) >= blockedAt)
                {
                    bumped = true;
                    break;
                }
                entity.transform.position = at;
                var cue = PixelVectorShape.ThreatCue(f, airTime);
                if (ringMark != null) PixelVectorShape.SetThreatCue(ringMark.GetComponent<SpriteRenderer>(), cue);
                if (fillMark != null)
                {
                    fillMark.transform.localScale = Vector3.one * (radius * f);
                    PixelVectorShape.SetThreatCue(fillMark.GetComponent<SpriteRenderer>(), cue);
                }
                yield return null;
            }
            if (!bumped) entity.transform.position = land;
        }
        finally
        {
            // 강제 중단에서는 finally가 실행되지 않을 수 있으므로 취소 경로에서도 명시적으로 회수한다.
            DestroyPatternObject(ringMark);
            DestroyPatternObject(fillMark);
        }
        if (bumped)
        {
            // 날아가던 길에 기둥이 있었다: 기둥을 부수고 튕겨 나온다. 찍기는 취소되고 피해도 없다.
            BossAttackIndicator.Stop(entity);
            blocker.Break();
            PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
            _swingBlocked = true;
            yield return BumpOffPillar(entity, -dir, basicPillarRecoil, basicPillarShake, 0.06f, 0.35f);
            RestoreAgentAfterDash(entity, agent, wasAgentEnabled);
            PlayState(entity, "Idle");
            yield break;
        }
        RestoreAgentAfterDash(entity, agent, wasAgentEnabled);

        // 착지 타격은 예고한 그 자리 그대로다. 예전엔 진행 방향으로 0.6 밀어서 스폰했는데,
        // 그러면 "착지 지점에 원을 그린다" 는 약속이 깨진다.
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        GameObject hitboxObj = stabHitboxPrefab != null
            ? TrackPatternObject(GameObject.Instantiate(stabHitboxPrefab, land, Quaternion.Euler(0f, 0f, angle)))
            : CreateFallbackCircle(land, 0.5f, BossTelegraph.DangerFill(0.35f));
        hitboxObj.transform.localScale = Vector3.one * radius;

        BaseHitBox hb = EnsureHitBox(hitboxObj);

        DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, 1f, bypassGuard: true);
        hb.Init(info, entity.opponentLayer, impactHitActiveDuration, leapImpactDelay, entity.team == Team.Ally);

        yield return new WaitForSeconds(leapImpactDelay);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, entity.transform.position);
        PlayStabImpact(land, radius * 0.5f, Vector2.Distance(start, land));
        // 찍은 자리에 걸친 기둥은 함께 부서진다(찍기에는 영향이 없다).
        foreach (var hit in Physics2D.OverlapCircleAll(land, radius * 0.5f, Layers.ObjectMask)) HaetaePillar.TryBreak(hit);
    }

    /// <summary>start 에서 land 까지 날아가는 길을 막는 가장 가까운 기둥과, 부딪히기까지의 거리. 없으면 null.</summary>
    private HaetaePillar FindPillarOnPath(Vector2 start, Vector2 land, out float distance)
    {
        distance = 0f;
        Vector2 path = land - start;
        float length = path.magnitude;
        if (length < 0.01f) return null;
        foreach (var hit in Physics2D.CircleCastAll(start, miniChargeCheckRadius, path / length, length, Layers.ObjectMask))
        {
            if (!hit.collider.TryGetComponent(out HaetaePillar pillar) || pillar.IsBroken) continue;
            // 출발할 때 이미 붙어 있던 기둥은 앞에 있을 때만 막는다.
            if (hit.distance <= 0.001f && Vector2.Dot((Vector2)pillar.transform.position - start, path) <= 0f) continue;
            distance = hit.distance;
            return pillar;
        }
        return null;
    }

    /// <summary>
    /// 기둥에 부딪혀 뒤로 튕겨 나간다: 짧은 멈춤과 흔들림 → 부딪힌 자세 그대로 통통 튀며 밀려남.
    /// 튀는 것은 몸 그림뿐이고 판정은 바닥을 따라 움직인다.
    /// </summary>
    private IEnumerator BumpOffPillar(BaseEntity entity, Vector2 dir, float distance, float shake, float stop, float hop)
    {
        float duration = 0.18f + 0.08f * distance;
        if (entity.Animator != null) entity.Animator.speed = 0f;
        ShakeOnce(-dir, shake);
        if (HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(stop);
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.Hop(entity.SpriteRenderer, hop, duration);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, dir + Vector2.up, 8);
        yield return RecoilRoutine(entity, dir, distance, duration);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 5);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    private static void ShakeOnce(Vector2 direction, float strength)
    {
        if (strength > 0f && CameraManager.Instance != null) CameraManager.Instance.Request(ImpactKind.BossLanding, direction, strength: strength);
    }

    // 찍기 착지: 멀리 뛸수록 세게 흔들리고 흙먼지가 판정 둘레를 따라 넓게 인다.
    private void PlayStabImpact(Vector2 land, float radius, float traveled)
    {
        float far = Mathf.InverseLerp(miniChargeDistance, Mathf.Max(miniChargeDistance + 0.01f, leapMaxDistance), traveled);
        ShakeOnce(Vector2.up, Mathf.Lerp(stabCameraShake, leapCameraShake, far));
        if (far > 0.05f && HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(0.05f * far);
        int spots = Mathf.RoundToInt(radius * 4f);
        for (int i = 0; i < spots; i++)
        {
            float angle = i * Mathf.PI * 2f / spots;
            var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            WorldSparkField.Emit(WorldSparkField.Kind.Dust, land + outward * (radius * 0.8f), outward + Vector2.up * 0.5f, 2);
        }
    }

    /// <summary>
    /// 도약이 실제로 내려앉을 지점. 벽에 막히면 그 앞, 방 밖으로 나가면 경계 안으로 당긴다.
    /// <b>이동 전에</b> 확정해야 한다 — 착지 예고 원을 거기 그려야 하기 때문이다.
    /// </summary>
    private Vector2 ResolveLandingPoint(BaseEntity entity, Vector2 start, Vector2 dir, float distance)
    {
        // 항아리·소품(Object)도 도약을 막아야 한다. GetSafeDestination 은 벽만 보므로 거리부터 여기서 줄인다.
        // 기둥은 여기서 막지 않는다. 날아가다 부딪히는 처리는 FindPillarOnPath 가 맡는다.
        foreach (var obstacleHit in Physics2D.CircleCastAll(start, miniChargeCheckRadius, dir, distance, Layers.WallObjectMask))
        {
            if (obstacleHit.collider.TryGetComponent(out HaetaePillar _)) continue;
            distance = Mathf.Max(0.1f, obstacleHit.distance - 0.1f);
            break; // 가까운 순서로 온다
        }

        // 물·구덩이 위에는 내려앉지 않는다(플레이어 대시와 같은 착지 판정). 갈 땅이 없으면 제자리 찍기가 된다.
        Vector2 end = SkillCombatUtil.GetSafeDestination(start, dir, distance, miniChargeCheckRadius);

        // 방 경계 안전장치 (벽 콜라이더를 놓치고 통과해버리는 경우 대비)
        RoomMetrics room = GetRoomMetrics(entity);
        if (room.found)
        {
            end = new Vector2(
                Mathf.Clamp(end.x, room.bounds.min.x, room.bounds.max.x),
                Mathf.Clamp(end.y, room.bounds.min.y, room.bounds.max.y));
        }

        return end;
    }

    /// <summary>박치기로 나갈 거리: 플레이어를 조금 지나치게, 최소~최대 사이.</summary>
    private float HeadbuttDistance(BaseEntity entity)
    {
        if (entity.Target == null) return normalChargeMinDistance;
        float wanted = Vector2.Distance(entity.transform.position, entity.Target.position) + normalChargeOvershoot;
        return Mathf.Clamp(wanted, normalChargeMinDistance, Mathf.Max(normalChargeMinDistance, normalChargeMaxDistance));
    }

    /// <summary>
    /// ② 일반 돌진 (v1.35 신규): 일반 차저가 가진 직선형 고속 돌진입니다. 미니 돌진 찍기보다
    /// 빠르고 멀리 가지만, 패턴 1의 강한 돌진보다는 약하고 데미지도 낮습니다. 벽·장애물에 막히면
    /// 그 자리에서 멈춥니다.
    /// </summary>
    private IEnumerator NormalChargeRoutine(BaseEntity entity, Vector2 dir, float windup)
    {
        // 다른 기본 공격들과 통일된 예비동작: 짧은 직선 전조를 표시합니다.
        ClearChargeTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
        _chargeTelegraph = CreateFallbackRect(BossTelegraph.DangerOutline(0.2f));

        // 예비동작 = 웅크려 조준하는 1프레임 포즈. 정지 화면이라 배속은 건드리지 않는다
        // (예비동작 정보는 바닥 전조 게이지와 방향 인디케이터가 준다).
        PlayState(entity, animState_ChargeReady);

        // 웅크렸다 튀어나가는 스케일 연출(ScaleCoroutine)은 제거했다. 해태 아트에 예비동작이
        // 들어오면서 이중 적용이 됐고, 루트 스케일을 만지는 방식이라 콜라이더·그림자·HP바까지 같이 줄었다.
        // 판정은 몸 앞 반경까지 닿으므로 예고도 그만큼 길게 그린다.
        float travel = HeadbuttDistance(entity);


        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        var body = entity.GetComponent<Collider2D>(); // 예고 레인 캐스트용. 매 프레임 찾지 않는다
        float wt = 0f;
        bool aimLocked = false; // 조준 확정 신호는 추적이 끝나는 순간 한 번(CanTrackAim 은 순수 질의다).
        while (wt < windup)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                ClearChargeTelegraph();
                yield break;
            }

            wt += Time.deltaTime;
            if (CanTrackAim(wt, windup))
            {
                // 방향과 거리를 함께 쫓다가 함께 고정한다. 바닥 경고도 그 거리만큼만 그린다.
                if (entity.Target != null) { dir = GetAimDir(entity); travel = HeadbuttDistance(entity); }
            }
            else if (!aimLocked) { aimLocked = true; PlayAimLock(entity); }
            BossAttackIndicator.Aim(entity, dir);
            dirIndicator?.SetAimOverride(dir); // 충전 중 실시간 재조준을 인디케이터에도 반영 (돌진 개시 후 자동 만료 → 이동 방향 복귀)
            // 레인은 플레이어를 통과시키되, 벽/장애물에 막히는 지점까지만 그린다.
            // (아래 돌진 루프와 동일한 마스크·반지름이라 예고와 실제 정지 지점이 일치)
            float ncLength = travel + normalChargeHitRadius;
            if (TryGetChargeObstacle(body, dir, ncLength, Layers.WallObjectMask, out var ncBlock))
                ncLength = ChargeLaneEnd(entity, dir, ncBlock, normalChargeHitRadius, travel);

            UpdateChargeTelegraph(_chargeTelegraph, entity.transform.position, dir, ncLength, normalChargeHitRadius * 2f, windup > 0f ? wt / windup : 1f, windup);

            yield return null;
        }
        ClearChargeTelegraph();
        // 보스 규칙: 게이지는 판정(=돌진 개시) 직후에 끈다. 예전엔 돌진이 끝난 뒤 BasicAttackRoutine 에서야
        // 꺼져서 달리는 내내 가득 찬 게이지가 머리 위에 남아 있었다. (Stop 은 중복 호출해도 안전)
        BossAttackIndicator.Stop(entity);

        // [사망 체크] 조준 중 사망 시 질주 진입 차단
        if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
        {
            yield break;
        }

        // 방 경계 안전장치 (벽 충돌 감지를 놓치고 통과해버리는 경우 대비)
        RoomMetrics room = GetRoomMetrics(entity);
        // 벽에 닿으면 그냥 멈춘다(반동 0). 패턴 1과 달리 기절은 없다(기본 공격이라 리스크가 없어야 함).
        yield return RunCharge(entity, dir, new ChargeSpec
        {
            SpeedMultiplier = normalChargeSpeedMultiplier,
            MaxDuration = travel / Mathf.Max(0.01f, entity.Stats.MOVESPEED * normalChargeSpeedMultiplier),
            HitRadius = normalChargeHitRadius,
            DamageMultiplier = normalChargeDamageMultiplier,
            Lookahead = 0.15f,
            BoundsPushback = 0.3f,
            WallPushback = 0f,
            PlayerPushback = 0f,
            BoundsBeforeStall = true,
        }, room.found ? room.bounds : (Bounds?)null);
        if (_chargeHitPillar && _chargeEnd == ChargeEnd.Wall)
        {
            _swingBlocked = true;
            yield return BumpOffPillar(entity, -dir, basicPillarRecoil, basicPillarShake, 0.06f, 0.35f);
        }
    }

    /// <summary>돌진이 끝난 이유. 패턴 1은 Player 가 아니면(빗나감) 기절한다. Dead 는 루틴째 끝낸다.</summary>
    private enum ChargeEnd { Wall, OutOfBounds, Player, Stall, Timeout, Dead, Parried }

    /// <summary>
    /// ②일반 돌진과 패턴 1 강한 돌진이 서로 다른 값. 두 돌진의 정지 지점·반동은 손맛이라 한 값으로 합치지 않는다.
    /// </summary>
    private struct ChargeSpec
    {
        public float SpeedMultiplier;   // 보스 이동속도 대비
        public float MaxDuration;       // 일반 = 사거리, 강한 = 벽 콜라이더 누락 대비 안전장치
        public float HitRadius;         // 플레이어 판정 반경
        public float DamageMultiplier;  // ATK 대비 직격 피해
        public float Lookahead;         // 앞 판정 여유: 일반 0.15, 강한 0.2
        public float BoundsPushback;    // 방 경계를 벗어났을 때 뒤로 무르는 거리: 일반 0.3, 강한 0.15
        public float WallPushback;      // 벽 충돌 반동: 일반 0, 강한 0.15
        public float PlayerPushback;    // 플레이어 직격 반동: 일반 0, 강한 0.15
        public bool BoundsBeforeStall;  // 일반: 경계를 정지 감지보다 먼저, 벽 신호 없이 본다. 강한: 벽 충돌과 한 갈래(벽 신호 + 반동)
    }

    // 경계 밖에 있더라도 안쪽으로 달리는 중이면 막지 않는다. 벽보다 경계가 안쪽인 방에서는 앞 돌진이 경계를 살짝 넘어 끝나는데,
    // 위치만 보면 다음 돌진이 출발하자마자 끝난다.
    private static bool IsLeavingRoom(Bounds room, Vector2 at, Vector2 dir)
        => (at.x > room.max.x && dir.x >= 0f) || (at.x < room.min.x && dir.x <= 0f)
            || (at.y > room.max.y && dir.y >= 0f) || (at.y < room.min.y && dir.y <= 0f);

    private static Vector2 ClampToRoom(Bounds room, Vector2 at)
        => new Vector2(Mathf.Clamp(at.x, room.min.x, room.max.x), Mathf.Clamp(at.y, room.min.y, room.max.y));

    // 코루틴은 값을 돌려줄 수 없어 마지막 돌진의 끝난 이유를 여기 둔다(엔티티별 브레인 클론이라 섞이지 않는다).
    private ChargeEnd _chargeEnd;
    private bool _chargeHitPillar; // 마지막 돌진이 기둥을 부수고 멈췄는가
    private float _chargeRun;      // 마지막 돌진이 막히기까지 달린 거리(반동 전)

    private void ChargeInto(BaseEntity entity, Collider2D player, Vector2 dir, ChargeSpec spec, float pushback)
    {
        BossCombat.TryDamage(player, new DamageInfo(entity.Stats.ATK * spec.DamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
        _chargeEnd = ChargeEnd.Player;
        if (pushback > 0f) entity.transform.position = (Vector2)entity.transform.position - dir * pushback;
    }

    // 해태의 몸 충돌체는 발보다 위에 있어(중심 1, 반지름 1) 위쪽 벽에 발보다 2 먼저 걸린다. 그래서 바닥 경고 위에 서 있어도
    // 안 맞는 자리가 생긴다: 벽에 박아 플레이어 앞에서 멈추거나(Pinned), 벽을 따라 미끄러져 옆으로 지나친다(Grazed).
    private static bool IsTouchingWall(Collider2D body)
        => body != null && Physics2D.OverlapCircle(body.bounds.center, body.bounds.extents.x + 0.2f, Layers.WallMask) != null;

    /// <summary>벽을 따라 미끄러지느라 원래 길에서 벗어난 돌진이, 그 길 위에 서 있는 플레이어 옆을 지나는가.</summary>
    private bool TryGetGrazedPlayer(BaseEntity entity, Vector2 start, Vector2 dir, float radius, out Collider2D player)
    {
        player = null;
        if (wallHitReach <= 0f) return false;
        Vector2 at = entity.transform.position, moved = at - start;
        if (Mathf.Abs(moved.x * dir.y - moved.y * dir.x) < 0.15f) return false; // 길을 그대로 달리는 중이면 평소 판정이 맡는다
        var near = Physics2D.OverlapCircle(at, radius + 1f, Layers.PlayerMask);
        if (near == null) return false;
        Vector2 spot = near.bounds.center, offset = spot - start;
        if (Vector2.Dot(offset, dir) < 0f || Mathf.Abs(offset.x * dir.y - offset.y * dir.x) > radius) return false; // 빨간 길 밖
        if (Physics2D.Linecast(at, spot, Layers.WallObjectMask).collider != null) return false;
        player = near;
        return true;
    }

    /// <summary>벽에 박은 순간 돌진하던 길 바로 앞, 벽과의 사이에 서 있는 플레이어. 대시 중이면 피한 것이라 찾지 않는다.</summary>
    private bool TryGetPinnedPlayer(BaseEntity entity, Vector2 dir, float radius, out Collider2D player)
    {
        player = null;
        if (wallHitReach <= 0f) return false;
        Vector2 from = entity.transform.position;
        var hit = Physics2D.CircleCast(from, radius, dir, wallHitReach, Layers.PlayerMask);
        if (hit.collider == null) return false;
        if (Physics2D.Linecast(from, hit.collider.bounds.center, Layers.WallObjectMask).collider != null) return false; // 벽이나 기둥 너머
        player = hit.collider;
        return true;
    }

    /// <summary>
    /// 막히는 돌진의 바닥 경고 길이. 보통은 멈추는 곳까지, 벽이면 거기서 더 닿는 만큼(TryGetPinnedPlayer) 늘리되 바닥이 끝나는 곳을 넘지 않는다.
    /// travel 은 달리는 거리다. 벽에 닿기 전에 멈추는 박치기는 판정 반경까지만 그린다.
    /// </summary>
    private float ChargeLaneEnd(BaseEntity entity, Vector2 dir, RaycastHit2D block, float radius, float travel)
    {
        if (wallHitReach <= 0f || block.collider.gameObject.layer != Layers.Wall) return block.distance;
        float end = block.distance <= travel ? block.distance + radius + wallHitReach : travel + radius;
        var edge = Physics2D.Raycast(entity.transform.position, dir, end, Layers.WallObjectMask);
        return Mathf.Max(block.distance, edge.collider != null ? edge.distance : end);
    }

    /// <summary>
    /// 두 엘리트 돌진이 함께 쓰는 질주 루프: 에이전트 끄기·잔상·개시 신호 → 매 프레임 (사망·경계·정지 감지·벽(항아리 + 벽 신호)·플레이어)
    /// → 정지와 에이전트 복구. 끝난 이유는 _chargeEnd 에 남는다. 사망하면 에이전트를 되살리지 않고 곧바로 끝낸다(사망 처리가 맡는다).
    /// </summary>
    private IEnumerator RunCharge(BaseEntity entity, Vector2 dir, ChargeSpec spec, Bounds? roomBounds)
    {
        // 질주 개시. 루프 클립이라 돌진이 얼마나 길어지든 계속 굴러간다(두 돌진이 같은 '질주 중' 클립).
        PlayState(entity, animState_Charge);
        _chargeHitPillar = false;

        var agent = entity.GetComponent<NavMeshAgent>();
        bool wasAgentEnabled = agent != null && agent.enabled;
        if (wasAgentEnabled)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.enabled = false;
        }

        var rb = entity.GetComponent<Rigidbody2D>();
        var body = entity.GetComponent<Collider2D>();
        float chargeSpeed = entity.Stats.MOVESPEED * spec.SpeedMultiplier;

        // [잔상] 돌진 동안만 잔상 방출 윈도우 오픈 (창은 자동 만료)
        if (entity.TryGetComponent(out DashAfterimage afterimage)) afterimage.BeginDash(spec.MaxDuration + 0.5f);
        PolishFeedback.Play(FeedbackCue.ChargeStart, entity.transform.position, dir);

        LayerMask playerMask = Layers.PlayerAndDashMask; // 대시 중인 플레이어도 감지해야 관통(멈춤·피해 없음)으로 처리한다
        LayerMask wallMask = Layers.WallObjectMask;
        var stall = new ChargeStallDetector(entity.transform.position);
        Vector2 runStart = entity.transform.position;
        _chargeRun = 0f;
        float elapsed = 0f;
        _chargeEnd = ChargeEnd.Timeout;

        while (elapsed < spec.MaxDuration)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                if (rb != null) rb.linearVelocity = Vector2.zero;
                _chargeEnd = ChargeEnd.Dead;
                yield break;
            }

            // 고리가 닿은 직후의 여유 시간에 스왑으로 끊었다. 창은 강한 돌진만 열므로 박치기는 여기 걸리지 않는다.
            if (_parried) { _chargeEnd = ChargeEnd.Parried; break; }

            elapsed += Time.deltaTime;
            _chargeRun = Vector2.Dot((Vector2)entity.transform.position - runStart, dir);

            bool outOfBounds = roomBounds.HasValue && IsLeavingRoom(roomBounds.Value, entity.transform.position, dir);
            if (spec.BoundsBeforeStall && outOfBounds)
            {
                _chargeEnd = ChargeEnd.OutOfBounds;
                entity.transform.position = ClampToRoom(roomBounds.Value, (Vector2)entity.transform.position - dir * spec.BoundsPushback);
                break;
            }

            // [정지 감지] 아래 캐스트는 wallMask 에 잡히는 것만 본다. 그 밖의 무언가(구덩이 타일, 다른 레이어의 장애물 등)에
            // 물리적으로 막히면 캐스트는 아무것도 못 찾고 돌진이 시간 끝까지 벽에 갈린다. 그래서 '실제로 전진했는가'를 직접 본다.
            if (stall.IsStalled(entity.transform.position, chargeSpeed, Time.deltaTime))
            {
                _chargeEnd = ChargeEnd.Stall;
                // 구석에서는 벽 두 면에 끼어 벽 판정 없이 멈추기도 한다. 벽에 박은 것과 똑같이 본다.
                if (IsTouchingWall(body) && TryGetPinnedPlayer(entity, dir, spec.HitRadius, out var cornered)) ChargeInto(entity, cornered, dir, spec, spec.WallPushback);
                break;
            }

            if (rb != null) rb.linearVelocity = dir * chargeSpeed;

            float checkDist = chargeSpeed * Time.deltaTime + spec.Lookahead;
            // 벽/플레이어 우선순위 판정은 CheckChargeHit 하나(더 가까운 쪽 우선).
            var hitCheck = CheckChargeHit(entity, body, dir, spec.HitRadius, checkDist, wallMask, playerMask);

            if (hitCheck.WallBlocksFirst || outOfBounds)
            {
                // 몸이 벽에 먼저 걸려 벽에 붙은 플레이어 앞에서 멈췄다. 바로 앞에 있으면 맞은 것이다(가만히 서서 피하는 자리가 없게).
                if (hitCheck.WallBlocksFirst && hitCheck.Obstacle.gameObject.layer == Layers.Wall && TryGetPinnedPlayer(entity, dir, spec.HitRadius, out var pinned))
                {
                    PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
                    ChargeInto(entity, pinned, dir, spec, spec.WallPushback);
                    break;
                }
                // 판정이 앞을 미리 보고 멈추므로 벽까지 남은 틈도 달린 거리로 친다(프레임이 낮아도 같은 값).
                if (hitCheck.WallBlocksFirst && TryGetChargeObstacle(body, dir, checkDist, wallMask, out var gap)) _chargeRun += gap.distance;
                // 장애물이 폭탄 항아리면 터뜨린다(Object 레이어라 벽처럼 막는다).
                if (hitCheck.WallBlocksFirst) TrapBombBarrel.TryHit(hitCheck.Obstacle, new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject));
                if (hitCheck.WallBlocksFirst) _chargeHitPillar = HaetaePillar.TryBreak(hitCheck.Obstacle); // 박치기와 강한 돌진 모두 기둥을 부순다
                PolishFeedback.Play(FeedbackCue.ChargeWall, entity.transform.position, -dir);
                _chargeEnd = hitCheck.WallBlocksFirst ? ChargeEnd.Wall : ChargeEnd.OutOfBounds;
                float pushback = hitCheck.WallBlocksFirst ? spec.WallPushback : spec.BoundsPushback;
                if (pushback > 0f) entity.transform.position = (Vector2)entity.transform.position - dir * pushback;
                if (outOfBounds) entity.transform.position = ClampToRoom(roomBounds.Value, entity.transform.position);
                break;
            }

            // 대쉬(Player_Dash) 중인 플레이어는 관통(phase-through): 정지·반동·기절·피해 없이 돌진 지속.
            if (hitCheck.PlayerHittable)
            {
                ChargeInto(entity, hitCheck.PlayerHit.collider, dir, spec, spec.PlayerPushback);
                break;
            }
            if (TryGetGrazedPlayer(entity, runStart, dir, spec.HitRadius, out var grazed))
            {
                ChargeInto(entity, grazed, dir, spec, spec.PlayerPushback);
                break;
            }

            yield return null;
        }

        // 정지. 예전 강한 돌진은 반동 속도(-dir × 3)를 넣었지만 바로 여기서 0으로 덮여 효과가 없었다.
        if (rb != null) rb.linearVelocity = Vector2.zero;

        RestoreAgentAfterDash(entity, agent, wasAgentEnabled);
    }

    /// <summary>
    /// 돌진이 끝난 뒤 NavMeshAgent 를 되돌린다.
    ///
    /// [버그 수정 26/08/01] 예전엔 여기서 agent.isStopped = false 로 이동을 곧바로 재개했다.
    /// 그런데 돌진 코루틴이 끝나도 BasicAttackRoutine 은 후딜레이(basicAttackPostDelay, 1초) 동안
    /// IsAttacking = true 를 유지하고, 그동안 엔진이 브레인의 Execute() 를 아예 안 부른다.
    /// 그래서 그 1초 동안 '돌진 전에 잡아둔 낡은 목적지'로 에이전트가 계속 걸어갔고,
    /// 벽에 박고도 1초쯤 더 밀고 나가는 것처럼 보였다.
    ///
    /// 패턴 1(돌진 조준)이 멀쩡해 보였던 건 직후에 기절 1.5초가 붙어 어차피 못 움직였기 때문이다 —
    /// 같은 버그를 안고 있었을 뿐 증상이 가려져 있었다.
    ///
    /// 이동 재개는 다음 Execute() 의 Follow 분기가 알아서 한다(그때 목적지도 새로 잡는다).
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

    // 특수 패턴 무반복 풀은 BossActionScheduler.NextSpecial() 이 맡는다.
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
                    break;
                default:
                    yield return Pattern2_GroundPound(entity);
                    break;
            }
        }
        finally
        {
            CloseParryWindow();
            ClearLabel();
            ClearChargeTelegraph();
            // 배속은 전역 상태다. 특수 패턴에서 늘려둔 채로 나가면 이후 Idle/Move 까지 느려진다.
            if (entity != null && entity.Animator != null) entity.Animator.speed = 1f;
            if (entity != null)
            {
                entity.IsAttacking = false;
                entity.ResetAnimationState();
            }
            _specialPatternCoroutine = null;
            _isBusy = false;

            // 이제부터 다시 기본 공격 페이즈이므로, 8초 카운트를 여기서부터 새로 시작합니다.
            _scheduler.ResetBasicPhase(Time.time);
        }
    }

    // ==============================================================
    // 파훼 창 (청록 = 스왑, 주황 = 미니언 스킬). 누른 순간으로 시간을 재고, 실제로 맞았는지는 따로 본다.
    // ==============================================================
    private BaseEntity _parryTarget;
    private float _parryOpenUntil;
    private bool _parried;
    private bool _parryBySkill;     // true = 미니언 스킬, false = 스왑
    private float _parryHitBy;      // 스왑: 진입 일격이 나갈 시각(스킬은 쓰지 않는다)
    private bool _parryLanded;
    private CharacterHealth _parryHealth;

    private void OpenParryWindow(BaseEntity entity, float untilPattern, bool bySkill = false)
    {
        CloseParryWindow();
        _parryTarget = entity;
        _parryOpenUntil = Time.time + untilPattern + counterGrace;
        _parryBySkill = bySkill;
        if (bySkill) PlayerSkillController.SkillCast += OnPlayerSkill;
        else PlayerSkillController.Swapped += OnPlayerSwapped;
    }

    private void CloseParryWindow()
    {
        PlayerSkillController.Swapped -= OnPlayerSwapped;
        PlayerSkillController.SkillCast -= OnPlayerSkill;
        if (_parryHealth != null) _parryHealth.OnIncomingDamage -= OnParryDamage;
        _parryHealth = null;
        _parryTarget = null;
        _parried = false;
    }

    // 스킬 갈래이면서 시전한 소환수가 있는 피해 = 우클릭 스킬. 소환수의 평타(평타 갈래)와 대시 공격(대시 갈래)은 걸러진다.
    private void OnParryDamage(DamageInfo info)
    {
        if (_parryBySkill ? info.minionSource != null && info.category == DamageCategory.Skill : info.triggersReaction) _parryLanded = true;
    }

    // 교대는 대기가 끝나 있을 때만 일어나므로 여기서는 시간과 거리만 본다. 진입 일격(0.25초 뒤)이 아니라 누른 순간을 센다.
    // 거리는 스왑 공격이 나가는 거리와 같다: 그 밖에서는 소환수가 해태를 때리지도 않는다.
    private void OnPlayerSwapped(PlayerSkillController player)
    {
        if (player != null) AcceptParry(player, player.EntryStrikeWait);
    }

    // 스킬은 소환수마다 첫 타까지 0.2~1.2초로 크게 달라서 누른 순간을 센다. 해태는 멈추지 않고 패턴을 이어 가며,
    // 스킬이 맞는 순간 그때까지 남은 폭발이 취소된다. 빗나가면 아무 일도 없다.
    private void OnPlayerSkill(PlayerSkillController player)
    {
        if (player != null) AcceptParry(player, 0f);
    }

    private void AcceptParry(PlayerSkillController player, float hitWait)
    {
        if (_parryTarget == null || _parried || Time.time > _parryOpenUntil) return;
        if (Vector2.Distance(player.transform.position, _parryTarget.transform.position) > player.SwapAttackRange) return;
        _parried = true;
        _parryHitBy = Time.time + hitWait;
        _parryLanded = false;
        _parryHealth = _parryTarget.Stats != null ? _parryTarget.Stats.Health : null;
        if (_parryHealth != null) _parryHealth.OnIncomingDamage += OnParryDamage;
        if (_parryBySkill) CounterFlash.Confirm(_parryTarget);
        else CounterFlash.Freeze(_parryTarget);
    }

    /// <summary>
    /// 스왑 파훼 성공. 누른 순간 해태가 굳고, 들어온 소환수의 진입 일격이 해태를 때리는 순간 폭발·타임 스톱·밀려남·기절이 함께 온다.
    /// 진입 일격이 다른 적을 골랐거나 빗나가면 예정 시각에서 잠깐 뒤에 터뜨린다.
    /// </summary>
    private IEnumerator SwapParryRoutine(BaseEntity entity)
    {
        const float MissWait = 0.12f;
        ClearLabel();
        if (entity.Animator != null) entity.Animator.speed = 0f;
        Vector3 hold = entity.transform.position;
        var body = entity.GetComponent<Rigidbody2D>();
        float late = 0f;
        while (!_parryLanded && late < MissWait)
        {
            if (entity.Stats != null && entity.Stats.IsDead) { CloseParryWindow(); yield break; }
            if (body != null) body.linearVelocity = Vector2.zero;
            Warp(entity, hold);
            // 때리는 순간의 짧은 멈춤에도 흐르도록 실제 시간으로 잰다.
            if (Time.time >= _parryHitBy && !HitStopManager.IsPaused) late += Time.unscaledDeltaTime;
            yield return null;
        }
        CloseParryWindow();
        if (entity.Animator != null) entity.Animator.speed = 1f;
        if (entity.Stats != null && entity.Stats.IsDead) yield break;

        CounterFlash.PlaySuccess(entity, CounterCue.SummonSwap, hornFlashOffset);
        if (swapParryRecoil > 0f) entity.StartCoroutine(RecoilRoutine(entity, -GetAimDir(entity), swapParryRecoil, 0.12f));
        if (entity.Stats != null && entity.Stats.Status != null) entity.Stats.Status.ApplyFixedStun(swapParryStunDuration);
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

    // --- 패턴 1: 심판의 돌진 (조준 → 강한 돌진. 스왑으로 끊거나 빗나가면 해태가 기절) ---
    // 광폭화하면 이어서 한 번 더 달린다. 이어지는 것은 빗나갔을 때뿐이다: 파훼·기둥 충돌은 잘 대응한 보상, 명중은 연달아 맞지 않게.
    // 연속 돌진에서 스왑으로 끊을 수 있는 것은 한 번뿐이다: 붉은색으로 시작하면 마지막, 청록으로 시작하면 처음.
    // 분노는 섬광 색과 상관없이 벽에 박힐 때마다 쌓인다. 붉은 돌진은 기둥으로 막아야 한다.
    private IEnumerator Pattern1_JudgementCharge(BaseEntity entity)
    {
        int count = _enraged ? Mathf.Max(1, enragedChargeCount) : 1;
        int swapAt = Random.value < enragedRedFirstChance ? count - 1 : 0;
        for (int i = 0; i < count; i++)
        {
            yield return BackOffFromWall(entity);
            if (entity.Stats != null && entity.Stats.IsDead) yield break;
            yield return AimedCharge(entity, i == 0 ? chargeWindup : enragedChargeWindup, i == count - 1, i == swapAt);
            if (_furyNow)
            {
                yield return FuryRoutine(entity);
                yield break;
            }
            if (!_chargeAgain) yield break;
        }
    }

    private static readonly float[] BackoffAngles = { 0f, 35f, -35f, 70f, -70f };

    /// <summary>
    /// 플레이어 쪽 벽이 너무 가까우면 돌진하기 전에 뒤로 뛰어 달릴 거리를 만든다. 피해도 기둥 파괴도 없다.
    /// 바로 뒤가 막혔으면 비스듬히라도 가장 넓은 쪽으로 간다. 앞이 기둥이면 원래 돌진이 막힐 자리라 물러나지 않는다.
    /// </summary>
    private IEnumerator BackOffFromWall(BaseEntity entity)
    {
        var body = entity.GetComponent<Collider2D>();
        Vector2 aim = GetAimDir(entity);
        if (chargeRunway <= 0f || chargeBackoffMax <= 0f) yield break;
        if (!TryGetChargeObstacle(body, aim, chargeRunway, Layers.WallObjectMask, out var front)) yield break;
        if (front.collider.TryGetComponent(out HaetaePillar _)) yield break;

        float need = Mathf.Min(chargeRunway - front.distance, chargeBackoffMax);
        Vector2 from = entity.transform.position, away = -aim;
        float best = 0f;
        foreach (float angle in BackoffAngles)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, angle) * -aim;
            float free = BackoffRoom(entity, body, from, dir, need);
            if (free <= best + 0.1f) continue;
            best = free;
            away = dir;
            if (best >= need - 0.05f) break;
        }
        if (best < 0.3f) yield break;

        ShowLabel(label_Pattern1Windup);
        PlayState(entity, animState_ChargeReady);
        if (entity.Target != null) entity.LookAtTarget(entity.Target);
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.Hop(entity.SpriteRenderer, 0.7f, chargeBackoffTime);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, from, aim + Vector2.up, 6);
        yield return SlideRoutine(entity, from, from + away * best, chargeBackoffTime);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 5);
    }

    // 몸이 벽·기둥에 닿지 않고 걸을 수 있는 땅에 설 수 있는 거리. 이미 닿아 있던 반대쪽 벽은 막지 않는다.
    private static float BackoffRoom(BaseEntity entity, Collider2D body, Vector2 from, Vector2 dir, float distance)
    {
        if (TryGetChargeObstacle(body, dir, distance + 0.1f, Layers.WallObjectMask, out var behind)) distance = Mathf.Min(distance, behind.distance - 0.1f);
        for (; distance > 0f; distance -= 0.25f)
            if (NavMesh.SamplePosition(from + dir * distance, out _, 0.3f, entity.WalkableAreas)) return distance;
        return 0f;
    }

    /// <param name="swappable">청록 섬광이 뜨고 스왑으로 끊을 수 있는 돌진인가. 아니면 붉은 섬광이 뜨고 피하거나 기둥으로 막아야 한다</param>
    private IEnumerator AimedCharge(BaseEntity entity, float windup, bool last, bool swappable)
    {
        _chargeAgain = false;
        _furyNow = false;
        ShowLabel(label_Pattern1Windup);

        // 3초 조준 내내 웅크린 포즈로 홀드한다. 1프레임이라 정지 화면이지만,
        // 방향 인디케이터 + 바닥 전조 게이지가 "언제/어디로"를 알려주므로 정보는 충분하다.
        PlayState(entity, animState_ChargeReady);

        RoomMetrics room = GetRoomMetrics(entity);

        float t = 0f;
        Vector2 chargeDir = GetAimDir(entity);
        // 스턴 등으로 코루틴이 끊겨도 OnAttackCancelled 에서 치울 수 있도록 인스턴스 필드에 보관.
        ClearChargeTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
        float scaledChargeWindup = windup;
        BossAttackIndicator.Begin(entity, scaledChargeWindup, chargeDir);
        bool counterFlashed = false;

        var dirIndicator = entity.GetComponentInChildren<EntityDirectionIndicator>();
        var body = entity.GetComponent<Collider2D>(); // 예고 레인 캐스트용. 매 프레임 찾지 않는다

        // 조준은 마지막 aimLockLeadTime 전에 고정한다. 바닥/방향/머리 위 게이지 모두 같은 chargeDir을 쓴다.
        bool aimLocked = false; // 조준 확정 신호는 추적이 끝나는 순간 한 번(CanTrackAim 은 순수 질의다).
        Vector3 hold = entity.transform.position; // 조준하는 동안 부딪혀 밀려도 이 자리를 지킨다
        var holdBody = entity.GetComponent<Rigidbody2D>();
        while (t < scaledChargeWindup)
        {
            if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
            {
                ClearChargeTelegraph();
                yield break;
            }

            t += Time.deltaTime;
            if (holdBody != null) holdBody.linearVelocity = Vector2.zero;
            Warp(entity, hold);
            if (CanTrackAim(t, scaledChargeWindup))
            {
                if (entity.Target != null)
                {
                    chargeDir = GetAimDir(entity);
                    entity.LookAtTarget(entity.Target);
                }
            }
            else if (!aimLocked) { aimLocked = true; PlayAimLock(entity); }

            // 레인은 플레이어에서 끊지 않고 통과시킨다. 어디까지 위험한지 다 보여야
            // 어느 쪽으로 피할지 판단이 된다. 대신 돌진 루프와 동일한 마스크·반지름으로
            // CircleCast 해서 실제로 막히는 지점까지만 그린다.
            float length = chargeTelegraphLength;
            if (room.found)
            {
                float exitDist = GetBoundsExitDistance(room.bounds, entity.transform.position, chargeDir);
                if (exitDist > 0f) length = Mathf.Min(length, exitDist);
            }

            if (TryGetChargeObstacle(body, chargeDir, length, Layers.WallObjectMask, out var laneBlock))
                length = ChargeLaneEnd(entity, chargeDir, laneBlock, chargeHitRadius, length);

            if (_chargeTelegraph == null)
            {
                _chargeTelegraph = CreateFallbackRect(BossTelegraph.DangerOutline(0.2f));
            }
            UpdateChargeTelegraph(_chargeTelegraph, entity.transform.position, chargeDir, length, chargeHitRadius * 2f, scaledChargeWindup > 0f ? t / scaledChargeWindup : 1f, scaledChargeWindup);
            dirIndicator?.SetAimOverride(chargeDir); // 충전 중 실시간 재조준을 인디케이터에도 반영 (돌진 개시 후 자동 만료 → 이동 방향 복귀)
            BossAttackIndicator.Aim(entity, chargeDir); // 예고 게이지도 같이 돌려준다 — 안 그러면 3초 내내 처음 방향만 가리킨다.

            // 대응 신호: 돌진 직전 뿔이 번쩍인다. 청록이면 스왑으로 끊을 수 있고, 빨강이면 피해야 한다.
            // 남은 시간을 그대로 넘겨 고리가 가운데에 닿는 순간과 돌진 개시가 같다.
            if (!counterFlashed && scaledChargeWindup - t <= counterWindow)
            {
                counterFlashed = true;
                float untilCharge = Mathf.Max(0f, scaledChargeWindup - t);
                CounterFlash.Show(entity, swappable ? CounterCue.SummonSwap : CounterCue.DodgeOnly, hornFlashOffset, untilCharge);
                if (swappable) OpenParryWindow(entity, untilCharge);
            }

            yield return null;
            if (_parried) break;
        }

        BossAttackIndicator.Stop(entity);
        ClearChargeTelegraph();

        // [사망 체크] 조준 중 사망 시 강한 돌진 진입 차단
        if (entity == null || (entity.Stats != null && entity.Stats.Health != null && entity.Stats.Health.IsDead))
        {
            yield break;
        }

        if (_parried)
        {
            yield return SwapParryRoutine(entity);
            yield break;
        }

        ShowLabel(label_Pattern1);

        // 강한 돌진. 이 패턴엔 '사거리'가 따로 없다. 방이 벽으로 둘러싸여 있으니 플레이어를 못 맞히면 결국 벽에 박는다.
        // MaxDuration 은 그게 어떤 이유로든(벽 콜라이더 누락 등) 안 일어났을 때 무한 돌진을 막는 안전장치일 뿐.
        // 방 경계는 조준 시작 때 잡은 room 이다 — 벽 콜라이더가 없거나 누락돼도 방 범위 안에서 멈춘다.
        yield return RunCharge(entity, chargeDir, new ChargeSpec
        {
            SpeedMultiplier = chargeSpeedMultiplier,
            MaxDuration = Mathf.Max(0.01f, wallChargeMaxDuration),
            HitRadius = chargeHitRadius,
            DamageMultiplier = 1f,
            Lookahead = 0.2f,
            BoundsPushback = 0.15f,
            WallPushback = 0.15f,
            PlayerPushback = 0.15f,
            BoundsBeforeStall = false,
        }, room.found ? room.bounds : (Bounds?)null);
        if (_chargeEnd == ChargeEnd.Dead) yield break;
        // 여유 시간 안에 끊었다. 먼저 플레이어나 벽에 부딪혔으면 Parried 가 아니라 그 결과를 따른다.
        if (_chargeEnd == ChargeEnd.Parried)
        {
            yield return SwapParryRoutine(entity);
            yield break;
        }
        CloseParryWindow();
        CounterFlash.Stop(entity);

        // [v1.5] 회피 성공 = 플레이어를 못 맞힌 것. 벽·경계에 박았든, 정지 감지로 끝났든, 안전장치 시간이 다 됐든
        // 빗나갔으면 무조건 기절을 준다. 방 구조나 방향 운 때문에 회피 보상을 못 받는 일이 없어야 한다.
        if (_chargeEnd != ChargeEnd.Player && entity.Stats != null && entity.Stats.Status != null)
        {
            // 기둥이 아닌 것에 박혔다. 다 쌓이면 기절도 남은 돌진도 없이 바로 분노한다. 제자리에서 막힌 돌진은 세지 않는다.
            if (!_chargeHitPillar && furyWallHits > 0 && _chargeRun >= furyMinRun)
            {
                _furyCount++;
                _furyGauge?.Set(_furyCount);
                if (_furyCount >= furyWallHits)
                {
                    _furyCount = 0;
                    _furyNow = true;
                    yield break;
                }
            }
            // 아직 돌진이 남았고 기둥에 막힌 것이 아니면 기절 없이 다시 조준한다.
            if (!last && !_chargeHitPillar)
            {
                _chargeAgain = true;
                yield break;
            }
            // 기둥에 막히면 부딪힌 반대쪽으로 크게 튕겨 나간 뒤 기절한다.
            if (_chargeHitPillar) yield return BumpOffPillar(entity, -chargeDir, pillarChargeRecoil, pillarChargeShake, 0.12f, 0.7f);
            if (entity.Stats.IsDead) yield break;
            // 고정 스턴이어야 한다. 일반 ApplyStatus 로 걸면 자기 슈퍼아머(999999)가 씹어버려서
            // 회피 보상이 아예 발생하지 않는다 — 이 패턴의 존재 이유가 사라진다.
            entity.Stats.Status.ApplyFixedStun(_chargeHitPillar ? pillarStunDuration : wallChargeStunDuration);
        }
    }

    /// <summary>
    /// 돌진 경로를 나타내는 빨간 직사각형 전조를 생성/갱신합니다. (보스 위치 기준 전방으로 length만큼)
    /// </summary>
    private void UpdateChargeTelegraph(GameObject telegraph, Vector2 origin, Vector2 direction, float length, float width, float progress, float windup)
        => BossTelegraph.UpdateRectWithFill(telegraph, origin, direction, length, width, progress, BossTelegraph.DangerFill(0.75f), windup);

    private GameObject _chargeTelegraph;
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

    // 피격/스턴/사망으로 공격이 끊길 때.
    public override void OnAttackCancelled(BaseEntity entity)
    {
        base.OnAttackCancelled(entity);
        EndAirborne();
        CloseParryWindow();
        EndHitWatch();
        if (entity != null && entity.Animator != null) entity.Animator.speed = 1f; // 파훼 대기 중 멈춘 배속이 남지 않게
        CounterFlash.Stop(entity);
        BossAttackIndicator.Stop(entity); // 코루틴이 끊기면 Stop 줄까지 못 가서 게이지가 반쯤 찬 채로 얼어붙는다.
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
                // 끊긴 RunSpecialPattern 의 finally 가 하던 일: 기본 공격 페이즈(특수 간격)를 지금부터 다시 센다.
                _scheduler?.ResetBasicPhase(Time.time);
            }

            var rb = entity.GetComponent<Rigidbody2D>();
            if (rb != null) rb.linearVelocity = Vector2.zero;
        }

        _isBusy = false;
    }


    // ==============================================================
    // 기둥 자리
    // ==============================================================
    private Vector2 PillarSpot(BaseEntity entity, int slot)
    {
        RoomInstance room = GetCurrentRoom(entity);
        Vector2 center = room != null ? room.WorldCenter : _arenaCenter;
        float angle = (90f - 360f / PillarSlots * slot) * Mathf.Deg2Rad;
        return center + new Vector2(Mathf.Cos(angle) * pillarRing.x, Mathf.Sin(angle) * pillarRing.y);
    }

    private bool IsStanding(int slot) => _pillars[slot] != null && !_pillars[slot].IsBroken;

    /// <summary>지금 비어 있고, 양 옆자리에도 기둥(또는 이번에 고른 자리)이 없고, 벽·장애물에 겹치지 않는 자리인가.</summary>
    private bool CanStand(BaseEntity entity, int slot, List<int> chosen)
    {
        for (int step = -1; step <= 1; step++)
        {
            int near = (slot + step + PillarSlots) % PillarSlots;
            if (IsStanding(near) || chosen.Contains(near)) return false;
        }
        return Physics2D.OverlapCircle(PillarSpot(entity, slot), pillarSpotRadius, Layers.WallObjectMask | Layers.UnsteppableMask) == null;
    }

    /// <summary>부족한 만큼만(최대 2개까지) 새 자리를 고른다. 알맞은 자리가 없으면 덜 고른다.</summary>
    private List<int> PickPillarSlots(BaseEntity entity)
    {
        var chosen = new List<int>();
        if (pillarPrefab == null) return chosen;
        int missing = MaxPillars;
        for (int i = 0; i < PillarSlots; i++) if (IsStanding(i)) missing--;
        var open = new List<int>();
        while (missing-- > 0)
        {
            open.Clear();
            for (int i = 0; i < PillarSlots; i++) if (CanStand(entity, i, chosen)) open.Add(i);
            if (open.Count == 0) break;
            chosen.Add(open[Random.Range(0, open.Count)]);
        }
        return chosen;
    }

    // 붉은 원 위에서도 보이도록 한 단계 앞에 분홍 원(테두리 + 채움)을 그린다.
    private void MarkPillarSpots(BaseEntity entity, List<int> slots, List<GameObject> marks)
    {
        foreach (int slot in slots)
        {
            Vector2 spot = PillarSpot(entity, slot);
            float diameter = pillarSpotRadius * 2f;
            marks.Add(TrackPatternObject(BossTelegraph.SpawnCircle(spot, diameter, BossTelegraph.DangerOutline(0.6f), 14, "Elite_Telegraph_Pillar")));
            marks.Add(TrackPatternObject(BossTelegraph.SpawnRing(spot, diameter, BossTelegraph.DangerOutline(1f), 15, "Elite_Telegraph_Pillar", boundaryOnly: true)));
        }
    }

    private void DustAtSpots(BaseEntity entity, List<int> slots)
    {
        foreach (int slot in slots) WorldSparkField.Emit(WorldSparkField.Kind.Dust, PillarSpot(entity, slot), Vector2.up, 3);
    }

    /// <summary>고른 자리에 기둥을 세운다. 그 자리에 있던 플레이어는 밀려나고, harmful 이면 플레이어와 해태가 10을 받는다.</summary>
    /// <returns>플레이어가 기둥 자리에 있었는가(내려찍기 피해 대신 기둥 피해만 받는다).</returns>
    private bool RaisePillars(BaseEntity entity, List<int> slots, bool harmful)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        bool caught = false;
        foreach (int slot in slots)
        {
            Vector2 spot = PillarSpot(entity, slot);
            bool onSpot = !caught && player != null && Vector2.Distance(player.transform.position, spot) <= pillarSpotRadius;
            var pillar = Instantiate(pillarPrefab, spot, Quaternion.identity);
            _pillars[slot] = pillar;
            if (onSpot)
            {
                caught = true;
                if (harmful && player.TryGetComponent(out Collider2D playerBody))
                    BossCombat.TryDamage(playerBody, new DamageInfo(pillarRiseDamage, DamageType.Fixed, entity.gameObject, bypassGuard: true));
            }
            pillar.Rise(entity, onSpot ? player : null);

            if (harmful && Vector2.Distance(entity.transform.position, spot) <= pillarSpotRadius && entity.Stats != null && entity.Stats.Health != null)
                entity.Stats.Health.TakeDamage(new DamageInfo(pillarRiseDamage, DamageType.Fixed, pillar.gameObject));
        }
        return caught;
    }

    // --- 개전 연출: 내려찍어 3시·9시에 기둥을 세운다. 피해는 없다 ---
    private IEnumerator OpeningRoutine(BaseEntity entity)
    {
        ShowLabel(label_Opening);
        StopNavAgent(entity);
        var slots = new List<int>();
        foreach (int slot in new[] { 2, 6 }) if (CanStand(entity, slot, slots)) slots.Add(slot);
        yield return RaisePillarsHarmlessly(entity, slots, openingWindup);
    }

    // --- 광폭화 전환: 내려찍어 부족한 기둥을 채운다. 피해는 없다 ---
    private IEnumerator EnrageRoutine(BaseEntity entity)
    {
        ShowLabel(label_Enrage);
        StopNavAgent(entity);
        yield return RaisePillarsHarmlessly(entity, PickPillarSlots(entity), enrageWindup);
    }

    private IEnumerator RaisePillarsHarmlessly(BaseEntity entity, List<int> slots, float windup)
    {
        PlayState(entity, animState_Slam, windup, matchAnimSpeedToWindup);
        var marks = new List<GameObject>();
        MarkPillarSpots(entity, slots, marks);
        float nextDust = 0f;
        for (float t = 0f; t < windup; t += Time.deltaTime)
        {
            if (t >= nextDust) { nextDust += .25f; DustAtSpots(entity, slots); }
            yield return null;
        }
        foreach (var mark in marks) DestroyPatternObject(mark);
        if (entity.Stats != null && entity.Stats.IsDead) yield break;
        PlayPoundImpact(entity, poundCameraShake);
        RaisePillars(entity, slots, false);
        yield return new WaitForSeconds(poundRecovery);
    }

    // ==============================================================
    // 기둥 뒤 그늘: 해태에게서 본 각도로 정한다. 붉은 바닥(BuildPoundSectors)과 판정(BlockingPillar)이 같은 목록을 쓴다.
    // 해태는 예고 동안 움직이지 않고 기둥도 그대로라 시작할 때 한 번만 잰다.
    // ==============================================================
    private struct Shelter { public HaetaePillar Pillar; public float Angle, Half, Distance; }

    private struct PoundSector { public GameObject Mark; public float Reach; }

    private List<Shelter> FindShelters(Vector2 center)
    {
        var shelters = new List<Shelter>();
        if (!pillarsShelter) return shelters;
        foreach (var pillar in _pillars)
        {
            if (pillar == null || pillar.IsBroken) continue;
            Vector2 offset = (Vector2)pillar.transform.position + Vector2.up * 0.3f - center; // 받침의 가운데
            float distance = offset.magnitude;
            if (distance < 0.5f) continue; // 해태와 겹친 기둥은 막아 주지 못한다
            shelters.Add(new Shelter
            {
                Pillar = pillar,
                Distance = distance,
                Angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg,
                Half = Mathf.Min(shelterMaxAngle, Mathf.Asin(Mathf.Clamp01(shelterHalfWidth / distance)) * Mathf.Rad2Deg),
            });
        }
        return shelters;
    }

    /// <summary>point 를 막아 주는 기둥. 둘이 겹쳐 막으면 해태에게 가까운(먼저 맞는) 쪽. 없으면 null.</summary>
    private static HaetaePillar BlockingPillar(List<Shelter> shelters, Vector2 center, Vector2 point, float margin)
    {
        Vector2 offset = point - center;
        float distance = offset.magnitude;
        if (distance < 0.01f) return null;
        float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
        float slack = Mathf.Asin(Mathf.Clamp01(margin / distance)) * Mathf.Rad2Deg;
        HaetaePillar best = null;
        float bestDistance = float.MaxValue;
        foreach (var shelter in shelters)
        {
            if (shelter.Pillar == null || shelter.Pillar.IsBroken || distance <= shelter.Distance || shelter.Distance >= bestDistance) continue;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, shelter.Angle)) > shelter.Half + slack) continue;
            best = shelter.Pillar;
            bestDistance = shelter.Distance;
        }
        return best;
    }

    /// <summary>각도를 그늘의 경계로 나눈 조각들(가운데 각도, 절반 각도, 닿는 거리). 그늘 쪽 조각은 기둥까지만 닿는다.</summary>
    private static List<Vector3> SplitAroundShelters(List<Shelter> shelters, float reach)
    {
        var edges = new List<float>();
        foreach (var shelter in shelters)
        {
            edges.Add(Mathf.Repeat(shelter.Angle - shelter.Half, 360f));
            edges.Add(Mathf.Repeat(shelter.Angle + shelter.Half, 360f));
        }
        edges.Sort();
        var parts = new List<Vector3>();
        for (int i = 0; i < edges.Count; i++)
        {
            float width = i + 1 < edges.Count ? edges[i + 1] - edges[i] : edges[0] + 360f - edges[i];
            if (width < 0.05f) continue;
            float middle = edges[i] + width * 0.5f;
            float limit = reach;
            foreach (var shelter in shelters)
                if (Mathf.Abs(Mathf.DeltaAngle(middle, shelter.Angle)) <= shelter.Half) limit = Mathf.Min(limit, shelter.Distance);
            parts.Add(new Vector3(middle, width * 0.5f, limit));
        }
        return parts;
    }

    private List<PoundSector> BuildPoundSectors(Vector2 center, List<Shelter> shelters, float reach)
    {
        var sectors = new List<PoundSector>();
        Color fill = BossTelegraph.DangerFill(0.3f);
        if (shelters.Count == 0)
        {
            sectors.Add(new PoundSector { Mark = CreateFallbackCircle(center, 0f, fill), Reach = reach });
            return sectors;
        }
        foreach (var part in SplitAroundShelters(shelters, reach))
        {
            // 조각마다 테두리가 생기면 해태에게서 뻗는 선이 어지럽다. 칠만 하고 선은 긋지 않아 기둥 뒤의 빈 곳만 도드라지게 한다.
            sectors.Add(new PoundSector { Mark = CreateCone(center, part.x, part.y, fill, PixelVectorShape.Stroke.None), Reach = part.z });
        }
        return sectors;
    }

    // --- 패턴 2: 바닥 내려찍기 ---
    private IEnumerator Pattern2_GroundPound(BaseEntity entity)
    {
        ShowLabel(label_Pound);
        StopNavAgent(entity);
        PlayState(entity, animState_Slam, poundWindup, matchAnimSpeedToWindup);

        Vector2 center = entity.transform.position;
        RoomMetrics room = GetRoomMetrics(entity);
        float reach = room.found ? SlamReach(room.bounds, center, 0f) : poundFallbackReach;

        // 붉은 원이 해태에게서 시작해 맵 끝까지 차오른다. 서 있는 기둥의 뒤는 비워 둔다(숨을 수 있는 자리).
        var shelters = FindShelters(center);
        var slots = PickPillarSlots(entity);
        var marks = new List<GameObject>();
        MarkPillarSpots(entity, slots, marks);
        float nextDust = 0f;
        yield return PoundWarning(entity, center, reach, shelters, poundWindup, t =>
        {
            if (t < nextDust) return;
            nextDust += .3f;
            DustAtSpots(entity, slots);
        });
        foreach (var mark in marks) DestroyPatternObject(mark);
        if (entity.Stats == null || entity.Stats.IsDead) yield break;

        PlayPoundImpact(entity, poundCameraShake);
        // 기둥 자리에 있던 플레이어는 튕겨 나가 내려찍기를 피한 것으로 친다(기둥 피해 10만).
        bool playerOnPillar = RaisePillars(entity, slots, true);
        DealRoomDamage(entity, room, center, reach, playerOnPillar, shelters, poundDamageMultiplier);
        yield return new WaitForSeconds(poundRecovery);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    /// <summary>
    /// 붉은 바닥이 center 에서 맵 끝까지 차오르는 예고. 기둥 뒤는 비워 두고, 끝나기 직전에 붉은 섬광(회피만 가능)이 뜬다.
    /// 해태는 그동안 center 를 지킨다. 바닥 내려찍기와 해태의 분노가 함께 쓴다.
    /// </summary>
    private IEnumerator PoundWarning(BaseEntity entity, Vector2 center, float reach, List<Shelter> shelters, float windup, System.Action<float> onTick)
    {
        var sectors = BuildPoundSectors(center, shelters, reach);
        var holdBody = entity.GetComponent<Rigidbody2D>();
        GameObject rim = null; // 퍼지는 분홍 테두리. 숨을 곳이 있을 때는 그 빈 곳을 가로지르므로 그리지 않는다
        if (shelters.Count == 0)
        {
            rim = CreateFallbackRing(BossTelegraph.DangerOutline(0.7f));
            rim.transform.position = center;
            rim.transform.localScale = Vector3.zero;
        }

        BossAttackIndicator.Begin(entity, windup); // 사방 — 방향 없음
        bool dodgeFlashed = false;
        for (float t = 0f; t < windup;)
        {
            t += Time.deltaTime;
            float progress = Mathf.Clamp01(t / windup);
            var size = Vector3.one * (reach * 2f * progress);
            var cue = PixelVectorShape.ThreatCue(progress, windup);
            HoldAt(entity, holdBody, center); // 밀리면 그늘과 몸이 어긋난다
            foreach (var sector in sectors)
            {
                if (sector.Mark == null) continue;
                sector.Mark.transform.localScale = Vector3.one * (Mathf.Min(reach * progress, sector.Reach) * 2f);
                PixelVectorShape.SetThreatCue(sector.Mark.GetComponent<SpriteRenderer>(), cue);
            }
            if (rim != null) { rim.transform.localScale = size; PixelVectorShape.SetThreatCue(rim.GetComponent<SpriteRenderer>(), cue); }
            onTick?.Invoke(t);
            // 회피 신호: 고리는 내려찍는 순간에 맞춰 닫힌다.
            if (!dodgeFlashed && windup - t <= dodgeFlashLead)
            {
                dodgeFlashed = true;
                CounterFlash.Show(entity, CounterCue.DodgeOnly, bellFlashOffset, windup - t);
            }
            yield return null;
        }
        BossAttackIndicator.Stop(entity); // 섬광은 고리가 닿은 반짝임까지 보이고 스스로 꺼진다
        foreach (var sector in sectors) DestroyPatternObject(sector.Mark);
        DestroyPatternObject(rim);
    }

    // ==============================================================
    // 해태의 분노: 돌진을 기둥으로 막지 못한 벌. 도약 → 사라짐 → 맵 중앙에 내려찍기가 한 호흡에 이어진다.
    // ==============================================================
    private IEnumerator FuryRoutine(BaseEntity entity)
    {
        const float SkyHeight = 14f, FallTime = 0.12f;
        _furyNow = false;
        _pillarsOwed = true;
        _chargeTurn = false;
        ShowLabel(label_Fury);
        StopNavAgent(entity);

        // 도약: 박힌 자리에서 그대로 솟구친다.
        BeginAirborne(entity);
        PlayState(entity, animState_Stab, furyLeapTime * 3f, matchAnimSpeedToWindup);
        PolishFeedback.Play(FeedbackCue.ChargeStart, entity.transform.position, Vector2.up);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 16);
        ShakeOnce(Vector2.up, 1f);
        BeginFuryCamera();
        entity.TryGetComponent(out PixelActorMotion picture);
        Vector2 from = entity.transform.position;
        var body = entity.GetComponent<Rigidbody2D>();
        for (float t = 0f; t < furyLeapTime;)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / furyLeapTime);
            HoldAt(entity, body, from);
            if (picture != null) picture.SetLift(entity.SpriteRenderer, SkyHeight * p * p);
            yield return null;
        }

        // 사라짐: 하늘에 있는 동안 맵 중앙으로 옮긴다.
        HideInSky(entity);
        RoomMetrics room = GetRoomMetrics(entity);
        Vector2 center = room.found ? (Vector2)room.bounds.center : _arenaCenter;
        for (float t = 0f; t < furyHangTime; t += Time.deltaTime)
        {
            HoldAt(entity, body, center);
            yield return null;
        }
        HoldAt(entity, body, center);

        // 내려찍기: 붉은 원이 다 차기 직전에 하늘에서 떨어진다.
        float reach = room.found ? SlamReach(room.bounds, center, 0f) : poundFallbackReach;
        var shelters = FindShelters(center);
        bool falling = false;
        yield return PoundWarning(entity, center, reach, shelters, furyWindup, t =>
        {
            float left = furyWindup - t;
            if (left > FallTime) return;
            if (!falling)
            {
                falling = true;
                ShowFromSky();
                PlayState(entity, animState_Stab, FallTime, matchAnimSpeedToWindup);
            }
            float p = Mathf.Clamp01(1f - left / FallTime);
            if (picture != null) picture.SetLift(entity.SpriteRenderer, SkyHeight * (1f - p));
        });
        EndAirborne();
        if (entity.Animator != null) entity.Animator.speed = 1f;
        if (entity.Stats == null || entity.Stats.IsDead) yield break;

        PlayPoundImpact(entity, furyCameraShake);
        if (HitStopManager.Instance != null) HitStopManager.Instance.DoHitStop(0.12f);
        for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i < 10; i++)
            {
                float angle = (i + ring * 0.5f) * Mathf.PI * 0.2f;
                var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                WorldSparkField.Emit(WorldSparkField.Kind.Dust, center + outward * (ring * 1.8f), outward + Vector2.up * 0.5f, 3);
            }
        DealRoomDamage(entity, room, center, reach, false, shelters, furyDamageMultiplier);
        foreach (var pillar in _pillars) if (pillar != null) pillar.Break(); // 막아 준 뒤에 모두 부서진다
        _furyGauge?.Set(0);
        ClearLabel();
        yield return new WaitForSeconds(furyRecovery);
    }

    // 하늘에 있는 동안: 피해·충돌·길찾기를 끈다. 코루틴이 끊겨도 EndAirborne 이 모두 되돌린다(OnAttackCancelled·OnDestroy).
    private BaseEntity _airborne;
    private readonly object _airborneInvulnerable = new object();
    private readonly List<SpriteRenderer> _hiddenSprites = new List<SpriteRenderer>();
    private Collider2D _airborneBody;
    private Canvas _airborneCanvas;
    private bool _airborneAgent;
    private HaetaeFuryCamera _furyCamera;

    // 하늘에 있는 동안만 넓게 본다. 돌려놓는 것은 EndAirborne 이 맡으므로 내려찍는 순간이든 끊긴 순간이든 똑같이 돌아온다.
    private void BeginFuryCamera()
    {
        if (!furyCameraZoom) return;
        float airTime = furyLeapTime + furyHangTime + furyWindup;
        _furyCamera = HaetaeFuryCamera.Play(furyCameraMaxSize, furyCameraOut, furyCameraReturn, Mathf.Max(3f, airTime + 1f));
    }

    private void BeginAirborne(BaseEntity entity)
    {
        EndAirborne();
        _airborne = entity;
        if (entity.Stats != null && entity.Stats.Health != null) entity.Stats.Health.AddInvulnerable(_airborneInvulnerable);
        _airborneBody = entity.GetComponent<Collider2D>();
        if (_airborneBody != null) _airborneBody.enabled = false;
        var agent = entity.GetComponent<NavMeshAgent>();
        _airborneAgent = agent != null && agent.enabled;
        if (_airborneAgent) agent.enabled = false;
    }

    private void HideInSky(BaseEntity entity)
    {
        // 체력바와 분노 표시는 솟구치는 동안 남겨, 다 찬 표시가 번쩍이는 것이 보이게 한다.
        _airborneCanvas = entity.GetComponentInChildren<Canvas>();
        if (_airborneCanvas != null) _airborneCanvas.enabled = false;
        _furyGauge?.SetVisible(false);
        foreach (var sprite in entity.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sprite.enabled) continue;
            sprite.enabled = false;
            _hiddenSprites.Add(sprite);
        }
    }

    private void ShowFromSky()
    {
        foreach (var sprite in _hiddenSprites) if (sprite != null) sprite.enabled = true;
        _hiddenSprites.Clear();
    }

    private void EndAirborne()
    {
        if (ReferenceEquals(_airborne, null)) return;
        var entity = _airborne;
        _airborne = null;
        if (_furyCamera != null) _furyCamera.Return();
        _furyCamera = null;
        ShowFromSky();
        if (entity == null) return;
        if (entity.TryGetComponent(out PixelActorMotion picture)) picture.SetLift(entity.SpriteRenderer, 0f);
        if (entity.Stats != null && entity.Stats.Health != null) entity.Stats.Health.RemoveInvulnerable(_airborneInvulnerable);
        if (_airborneBody != null) _airborneBody.enabled = true;
        if (_airborneCanvas != null) _airborneCanvas.enabled = true;
        _furyGauge?.SetVisible(true);
        RestoreAgentAfterDash(entity, entity.GetComponent<NavMeshAgent>(), _airborneAgent);
    }

    private void PlayPoundImpact(BaseEntity entity, float shake)
    {
        PolishFeedback.PlaySound(FeedbackCue.ChargeShockwave, entity.transform.position);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, entity.transform.position);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, entity.transform.position, Vector2.up, 14);
        if (shake > 0f) entity.StartCoroutine(PoundShakeRoutine(shake));
    }

    // 쾅(위아래) → 옆으로 되튐 → 잔진동. 한 번의 흔들림은 짧은 왕복 하나라, 이어 붙여야 땅이 울리는 느낌이 난다.
    private static IEnumerator PoundShakeRoutine(float strength)
    {
        ShakeOnce(Vector2.up, strength);
        yield return new WaitForSeconds(.12f);
        ShakeOnce(new Vector2(1f, .4f), strength * .6f);
        yield return new WaitForSeconds(.12f);
        ShakeOnce(new Vector2(-.5f, 1f), strength * .3f);
    }

    /// <summary>
    /// 방 안의 모든 대상에게 한 번씩. 대시 중(Player_Dash)인 플레이어는 opponentLayer 에 없어 맞지 않는다.
    /// 기둥 뒤에 있으면 맞지 않고, 플레이어를 막아 준 기둥은 부서진다(대시로 피했거나 소환수만 숨었으면 그대로다).
    /// </summary>
    private void DealRoomDamage(BaseEntity entity, RoomMetrics room, Vector2 center, float reach, bool sparePlayer, List<Shelter> shelters, float multiplier)
    {
        Vector2 boxCenter = room.found ? (Vector2)room.bounds.center : center;
        Vector2 boxSize = room.found ? (Vector2)room.bounds.size : Vector2.one * (reach * 2f);
        var info = new DamageInfo(entity.Stats.ATK * multiplier, DamageType.Physical, entity.gameObject, bypassGuard: true);
        var done = new HashSet<CharacterHealth>();
        const float ShelterMargin = 0.15f; // 경계에 걸친 플레이어는 숨은 것으로 봐 준다
        HaetaePillar spent = null;
        foreach (var hit in Physics2D.OverlapBoxAll(boxCenter, boxSize, 0f, entity.opponentLayer))
        {
            bool isPlayer = hit.gameObject.layer == Layers.Player;
            if (sparePlayer && isPlayer) continue;
            Vector2 at = hit.attachedRigidbody != null ? hit.attachedRigidbody.position : (Vector2)hit.transform.position;
            var blocker = BlockingPillar(shelters, center, at, ShelterMargin);
            if (blocker != null)
            {
                if (isPlayer) spent = blocker;
                continue;
            }
            var health = SkillCombatUtil.Find<CharacterHealth>(hit);
            if (health == null || !done.Add(health)) continue;
            BossCombat.TryDamage(hit, info);
        }
        if (spent != null) spent.Break();
    }

    // ==============================================================
    // 패턴 3: 도넛 폭발. 해태에게서 바깥으로 한 칸씩 펑, 펑, 펑, 펑. 칸끼리 겹치지 않아 방금 터진 안쪽 칸이 안전하다.
    // 기둥은 막아 주지도, 부서지지도 않는다(숨기와 돌진 유도에 쓸 기둥을 남겨 둔다).
    // ==============================================================
    // 광폭화하면 바깥까지 다 터진 뒤 방향을 바꿔 안쪽으로 더 빠르게 되돌아온다(가장 바깥 칸은 다시 터지지 않는다).
    // 되돌아올 때도 '방금 터진 칸'이 안전하므로 이번에는 바깥으로 한 칸 나가면 산다.
    private int DonutSteps => _enraged ? Mathf.Max(1, donutCount) * 2 - 1 : Mathf.Max(1, donutCount);
    private int DonutRingOf(int step) => step < donutCount ? step : donutCount * 2 - 2 - step;
    private float DonutGapBefore(int step) => step < donutCount ? donutInterval : step == donutCount ? donutTurnPause : donutReturnInterval;
    private float DonutBlastAt(int step)
    {
        float at = donutWindup;
        for (int i = 1; i <= step; i++) at += DonutGapBefore(i);
        return at;
    }

    // 둘째 폭발부터의 예고 시간. 되돌아올 때도 두 칸씩만 보이게 간격에 맞춰 줄인다.
    private float DonutLead(int step) => step == 0 ? donutWindup : step <= donutCount ? donutWarnLead : Mathf.Min(donutWarnLead, donutReturnInterval * 2f);

    private IEnumerator Pattern3_DonutBlast(BaseEntity entity)
    {
        ShowLabel(label_Donut);
        StopNavAgent(entity);
        PlayState(entity, animState_Slam, donutWindup, matchAnimSpeedToWindup);

        Vector2 center = entity.transform.position;
        var holdBody = entity.GetComponent<Rigidbody2D>();
        int count = DonutSteps;
        var zones = new GameObject[count]; // 터질 칸 전체(옅게)
        var fills = new GameObject[count]; // 안쪽에서 차오르는 채움. 다 차는 순간 터진다
        int next = 0;
        bool flashed = false;

        BossAttackIndicator.Begin(entity, donutWindup); // 사방 — 방향 없음
        for (float t = 0f; next < count;)
        {
            t += Time.deltaTime;
            HoldAt(entity, holdBody, center);
            DrawDonutWarnings(zones, fills, center, next, t);

            // 파훼 신호: 첫 폭발 직전 방울이 주황으로 번쩍인다. 고리가 가운데에 닿는 순간 첫 칸이 터진다.
            if (!flashed && donutWindup - t <= counterWindow)
            {
                flashed = true;
                float untilBlast = Mathf.Max(0f, donutWindup - t);
                CounterFlash.Show(entity, CounterCue.SummonSkill, bellFlashOffset, untilBlast);
                OpenParryWindow(entity, untilBlast, bySkill: true);
            }

            if (t >= DonutBlastAt(next))
            {
                if (entity.Stats == null || entity.Stats.IsDead) yield break;
                if (next == 0) BossAttackIndicator.Stop(entity);
                DestroyPatternObject(zones[next]);
                DestroyPatternObject(fills[next]);
                BlastDonut(entity, center, DonutRingOf(next));
                next++;
                if (next < count) PlayState(entity, animState_Slam, DonutGapBefore(next), matchAnimSpeedToWindup); // 폭발마다 다시 내려찍는다
            }

            yield return null;
            if (!_parried || !_parryLanded) continue;

            // 섬광 때 누른 스킬이 맞았다: 남은 폭발을 모두 취소하고 기절한다.
            if (entity.Stats == null || entity.Stats.IsDead) yield break;
            CloseParryWindow();
            BossAttackIndicator.Stop(entity);
            foreach (var zone in zones) DestroyPatternObject(zone);
            foreach (var fill in fills) DestroyPatternObject(fill);
            ClearLabel();
            if (entity.Animator != null) entity.Animator.speed = 1f;
            CounterFlash.PlaySuccess(entity, CounterCue.SummonSkill, bellFlashOffset);
            if (entity.Stats.Status != null) entity.Stats.Status.ApplyFixedStun(skillParryStunDuration);
            yield break;
        }

        yield return new WaitForSeconds(poundRecovery);
        if (entity.Animator != null) entity.Animator.speed = 1f;
    }

    // 아직 안 터진 칸의 경고를 시각 t 에 맞춘다.
    private void DrawDonutWarnings(GameObject[] zones, GameObject[] fills, Vector2 center, int next, float t)
    {
        for (int step = next; step < zones.Length; step++)
        {
            float lead = DonutLead(step);
            float left = DonutBlastAt(step) - t;
            if (left > lead) break;
            UpdateDonutWarning(ref zones[step], ref fills[step], center, DonutRingOf(step), Mathf.Clamp01(1f - left / lead), lead);
        }
    }

    private void HoldAt(BaseEntity entity, Rigidbody2D body, Vector2 position)
    {
        if (body != null) body.linearVelocity = Vector2.zero;
        Warp(entity, position);
    }

    private void UpdateDonutWarning(ref GameObject zone, ref GameObject fill, Vector2 center, int ring, float progress, float windup)
    {
        float inner = donutRingWidth * ring, outer = inner + donutRingWidth;
        if (zone == null)
        {
            zone = CreateFallbackCircle(center, 0f, BossTelegraph.DangerFill(0.12f));
            ShapeBand(zone, inner, outer);
            fill = CreateFallbackCircle(center, 0f, BossTelegraph.DangerFill(0.12f));
        }
        if (fill == null) return;
        var cue = PixelVectorShape.ThreatCue(progress, windup);
        var filling = fill.GetComponent<SpriteRenderer>();
        ShapeBand(fill, inner, Mathf.Lerp(inner, outer, progress), PixelVectorShape.Stroke.None); // 테두리는 칸 표시(zone) 하나만
        filling.color = BossTelegraph.DangerFill(Mathf.Lerp(0.12f, 0.4f, progress)); // 먼저 터질 칸일수록 진하다
        PixelVectorShape.SetThreatCue(filling, cue);
        PixelVectorShape.SetThreatCue(zone.GetComponent<SpriteRenderer>(), cue);
    }

    /// <summary>원 표시를 안쪽 반지름 inner, 바깥 반지름 outer 인 도넛으로 바꾼다. inner 가 0이면 꽉 찬 원.</summary>
    private static void ShapeBand(GameObject mark, float inner, float outer, PixelVectorShape.Stroke stroke = PixelVectorShape.Stroke.Highlight)
    {
        outer = Mathf.Max(outer, 0.01f);
        mark.transform.localScale = new Vector3(outer * 2f, outer * 2f, 1f);
        PixelVectorShape.SetGeometry(mark.GetComponent<SpriteRenderer>(),
            inner > 0.01f ? PixelVectorShape.Kind.Ring : PixelVectorShape.Kind.Ellipse, stroke, inner / outer);
    }

    private void BlastDonut(BaseEntity entity, Vector2 center, int ring)
    {
        float inner = donutRingWidth * ring, outer = inner + donutRingWidth;
        PolishFeedback.PlaySound(FeedbackCue.ChargeShockwave, center);
        PolishFeedback.PlaySound(FeedbackCue.EliteJumpLand, center);
        ShakeOnce(ring % 2 == 0 ? Vector2.up : Vector2.down, donutCameraShake);

        // 칸을 따라 빙 둘러 흙이 튄다.
        float middle = (inner + outer) * 0.5f;
        int spots = Mathf.Clamp(Mathf.RoundToInt(middle * 2.5f), 6, 24);
        for (int i = 0; i < spots; i++)
        {
            float angle = (i + ring * 0.5f) * Mathf.PI * 2f / spots;
            var outward = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            WorldSparkField.Emit(WorldSparkField.Kind.Dust, center + outward * middle, outward + Vector2.up, 3);
        }
        entity.StartCoroutine(DonutFlashRoutine(center, inner, outer));
        DealDonutDamage(entity, center, inner, outer);
    }

    // 터진 칸이 하얗게 번쩍인 뒤 바깥으로 밀려나며 사라진다.
    private IEnumerator DonutFlashRoutine(Vector2 center, float inner, float outer)
    {
        const float Duration = 0.24f;
        GameObject flash = CreateFallbackCircle(center, 0f, Color.white);
        var paint = flash.GetComponent<SpriteRenderer>();
        for (float t = 0f; t < Duration && flash != null; t += Time.deltaTime)
        {
            float p = t / Duration;
            ShapeBand(flash, Mathf.Lerp(inner, outer, p * p), outer + 0.25f * p, PixelVectorShape.Stroke.None);
            Color color = Color.Lerp(new Color(1f, 0.95f, 0.9f), BossTelegraph.DangerFill(1f), p);
            color.a = 0.85f * (1f - p);
            paint.color = color;
            yield return null;
        }
        DestroyPatternObject(flash);
    }

    /// <summary>
    /// 안쪽 반지름 inner ~ 바깥 반지름 outer 칸에 발을 딛고 있는 대상에게 한 번씩. 대시 중(Player_Dash)인 플레이어는
    /// opponentLayer 에 없어 맞지 않는다. 칸 안의 폭탄 항아리는 터진다.
    /// </summary>
    private void DealDonutDamage(BaseEntity entity, Vector2 center, float inner, float outer)
    {
        const float EdgeMargin = 0.1f; // 경계에 걸친 플레이어는 피한 것으로 봐 준다
        DealWhere(entity, center, outer, at =>
        {
            float distance = Vector2.Distance(center, at);
            return (inner <= 0f || distance >= inner + EdgeMargin) && distance <= outer - EdgeMargin;
        }, new DamageInfo(entity.Stats.ATK * donutDamageMultiplier, DamageType.Physical, entity.gameObject, bypassGuard: true));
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

    /// <summary>
    /// 방 어디에도 안전지대를 남기지 않는 반경: 해태 위치에서 방 경계 네 모서리 중 가장 먼 곳 + 여유(thickness).
    /// </summary>
    internal static float SlamReach(Bounds room, Vector2 center, float thickness)
    {
        float dx = Mathf.Max(center.x - room.min.x, room.max.x - center.x);
        float dy = Mathf.Max(center.y - room.min.y, room.max.y - center.y);
        return new Vector2(dx, dy).magnitude + thickness;
    }

    // ==============================================================
    // 유틸리티: 장판/히트박스 생성 (프리팹이 없을 때 대체용)
    // ==============================================================
    /// <summary>
    /// 판정 오브젝트에 BaseHitBox 를 보장한다. 대체 원(BossTelegraph 원)은 그림뿐이라 콜라이더가 없어 피해가 0 이었다.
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
