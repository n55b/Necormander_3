using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 본 마스터 1·2페이즈 브레인의 공통 기반(X21 T22). 두 페이즈가 똑같이 쓰던 칸 39개와
/// 거리별 패턴 선택·카운터 전조·도약·패턴 종료를 한 벌로 둔다. 페이즈마다 다른 것은
/// 상태 전환(UpdateStateTransitions)과 근거리 두 패턴(<see cref="BasicAttack_Sweep"/>·<see cref="BasicAttack_Thrust"/>)뿐이다.
///
/// 칸은 이름 그대로 여기로 옮겼다. 직렬화는 이름으로 묶이므로 두 패턴 에셋의 값과 DATA 키(필드 경로 = 이름)가 그대로 남고
/// FormerlySerializedAs가 필요 없다. 코드 기본값은 1페이즈 값이다 — 두 에셋이 39칸을 모두 직렬화하므로 실제 값은 에셋이 정한다.
/// 라벨 키(DesignerInspectorLabels)는 선언 타입 기준이라 공통 칸은 `BoneMasterBrainBase.<칸>` 한 줄이다.
///
/// [핵심 버그 수정 1] NavMeshAgent가 붙어있는 상태에서 entity.transform.position을 직접 대입하면
/// 에이전트 내부 상태와 어긋나 나중에 "튕기는" 버그가 생긴다. Warp/WarpTo로 통일했다.
/// </summary>
public abstract class BoneMasterBrainBase : BossAIPatternSO
{
    // ==============================================================
    // ★ 거리 구간 — "어느 패턴이 나오는가"는 전부 이 세 값이 정한다
    // ==============================================================
    // 보스와 플레이어 사이 거리를 재서 아래 구간에 떨어뜨리고, 그 구간의 후보 중 하나를 고른다.
    // (PickMove 참조)
    //
    //   dist <= closeRange     근거리 → 휩쓸기 / 찌르기
    //   dist <= midRange       중거리 → 찌르기 / 도약
    //   dist <= engageRange    원거리 → 도약 (여기만 연속 사용 허용)
    //   dist >  engageRange    추격. 1페이즈는 chaseTimeLimit 을 넘기면 그대로 도약으로 강행한다.
    //
    // 값을 바꿀 땐 사거리(sweepRadius / basicThrustLength)와 같이 봐라 — 구간이 사거리보다
    // 넓으면 그 구간에서 뽑힌 패턴이 닿지 않는 헛방이 된다.
    [Header("★ 거리 구간 (패턴 선택)")]
    [Tooltip("이 거리 안이면 근거리 — 휩쓸기 / 찌르기 중에서 고른다.")]
    public float closeRange = 3.5f;
    [Tooltip("이 거리 안이면 중거리 — 찌르기 / 도약 중에서 고른다.")]
    public float midRange = 6.5f;
    [Tooltip("이 거리 안이면 원거리 — 도약. 이 밖이면 추격한다(1페이즈는 chaseTimeLimit 까지).")]
    public float engageRange = 9f;

    [Header("★ 패턴 간격 / 추격")]
    [Tooltip("패턴이 정상적으로 끝난 뒤 다음 패턴까지의 최소 간격(초).\n\n" +
             "★ 이 값이 곧 '패턴 사이에 보스가 쫓아오는 시간'이다. 예전엔 이 값이 아예 없어서 " +
             "공속(1/ATKSPD = 1초)이 그대로 추격 시간이 됐고, 그 1초 동안 보스가 플레이어에게 " +
             "완전히 달라붙어 항상 근거리 판정 -> 휩쓸기만 나왔다.")]
    public float attackGap = 1f;

    [Header("패턴 사거리 / 예비동작")]
    [Tooltip("휩쓸기 반원의 반지름(유닛).")]
    public float sweepRadius = 4.16f;
    [Tooltip("휩쓸기 반원의 반각(도). 90 이면 정확히 반원(180도).")]
    public float sweepHalfAngle = 90f;
    [Tooltip("휩쓸기 예고 중 플레이어를 따라 도는 최대 회전 속도(도/초). " +
             "0 이면 무제한(=완전 추적)이라 붙어서 도는 플레이어를 100% 따라가 걸어서는 못 피한다. " +
             "값을 두면 크게 돌아서 빠져나갈 여지가 남는다.")]
    public float sweepTurnSpeed = 0f;
    [Tooltip("찌르기 판정 직사각형의 길이(유닛).")]
    public float basicThrustLength = 6.75f;
    [Tooltip("찌르기 판정 직사각형의 폭(유닛).")]
    public float basicThrustWidth = 1.4f;
    [Tooltip("착지 판정 타원의 가로/세로 반지름.")]
    public float leapSlamRadiusX = 2.2f;
    public float leapSlamRadiusY = 1.6f;
    [Tooltip("도약 착지점이 플레이어를 따라다니는 시간(초). 이 시간이 지나면 착지점이 확정된다.")]
    public float leapWindup = 0.4f;
    [Tooltip("착지점이 확정된 뒤 실제로 뛰어오르기까지 기다리는 시간(초). " +
             "플레이어가 빠져나갈 수 있는 실질 회피 시간 = 이 값 + leapDuration. " +
             "0으로 두면 예전처럼 '따라오다 바로 착지'가 되어 사실상 회피가 불가능해진다.")]
    public float leapSlamLockTime = 0.65f;
    [Tooltip("실제 체공 시간(초).")]
    public float leapDuration = 0.35f;
    [Min(0f), Tooltip("공격 시작부터 타격까지의 예고 시간(초). 경고 자세와 인디케이터가 즉시 함께 시작하고 후속 모션은 원속.")]
    public float basicAttackWindup = 0.85f;
    public float basicAttackRecovery = 0.4f;
    [Tooltip("도약 & 내려찍기의 피해 배율(ATK 대비).")]
    public float leapSlamDamageMultiplier = 1.2f;

    [Tooltip("휩쓸기를 시전하며 앞으로 미끄러지는 거리(유닛). " +
             "★ 판정 반원도 바닥 부채꼴도 '전진이 끝난 위치'가 중심이다. 즉 0 이 아니면 예고가 " +
             "보스보다 그만큼 앞에 그려진다 — 그림이 틀린 게 아니라 실제로 거기를 때린다. " +
             "부채꼴을 보스 한가운데에 놓으려면 0 으로 둬라(현재값).")]
    public float sweepStepDistance = 0f;
    [Tooltip("위 거리를 미끄러지는 데 걸리는 시간(초). 예고가 끝나는 순간부터 이만큼 나아간 뒤 판정이 난다.")]
    public float sweepStepDuration = 0.12f;

    [Header("찌르기: 미끄러지며 돌진")]
    [Tooltip("조준이 끝난 뒤 창을 내밀며 미끄러져 나아가는 거리(유닛). 항상 이 거리만큼 이동한다 " +
             "— 벽이 가까우면 벽 직전에서 멈춘다.")]
    public float thrustDashDistance = 3f;
    [Tooltip("위 거리를 이동하는 데 걸리는 시간(초). 예고가 끝나는 순간부터 이만큼 미끄러진다.")]
    public float thrustDashDuration = 0.15f;
    [Header("이동 그래프 (X: 시간 0~1 / Y: 거리 0~1)")]
    [Tooltip("휩쓸기 전진의 가속/감속. 전진 거리 0이면 사용하지 않는다.")]
    public AnimationCurve sweepStepCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    [Tooltip("찌르기 이동의 가속/감속. 예고와 타격 시점, 전체 이동 시간은 유지한다.")]
    public AnimationCurve thrustMovementCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    [Tooltip("도약 중 착지점까지의 이동. 착지 시점과 예고 시간은 유지한다.")]
    public AnimationCurve leapMovementCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("패턴 간격 (숨 돌릴 틈 / 파훼 보상 딜타임)")]
    [Tooltip("카운터 파훼로 패턴이 취소된 뒤 보스가 다음 행동을 못 하는 시간(초).\n\n" +
             "★ 패턴이 통합된 뒤로 이 잠금은 기본 공격까지 막는다 — 보스의 공격 경로가 이것 하나뿐이다. " +
             "그래서 실제 딜타임 = 그로기(counterSuccessGroggyDuration) + 이 값 이고, 그동안 보스는 추격만 한다. " +
             "늘리면 그만큼 통째로 무행동이니 신중하게 만져라.")]
    public float postPatternRecovery = 1f;

    [Header("텔레그래프(피해범위 인디케이터)")]
    [Tooltip("직선(레인) 전조 프리팹. Assets/Prefabs/Effect/Combat/Skills/Telegraph Line Hitbox Prefab. " +
             "시각 전용으로만 쓰며 피해는 BossCombat 이 준다(콜라이더가 없는 프리팹).")]
    public BaseHitBox laneTelegraphPrefab;
    [Tooltip("원/타원 전조 프리팹. Assets/Prefabs/Effect/Combat/Skills/Center Skill Hitbox Circle Prefab.")]
    public BaseHitBox circleTelegraphPrefab;

    [Header("카운터 전조 (모든 패턴 공용)")]
    [Range(0f, 1f)]
    [Tooltip("노랑(카운터) 확률. 기본 0.3. 노랑·빨강을 제외한 나머지는 회색 일반 패턴이다.")]
    public float realCounterChance = 0.3f;
    [Range(0f, 1f)]
    [Tooltip("빨강(피격 시 회복) 확률. 기본 0.2. 매 전조마다 노랑:빨강:회색 = 30:20:50 독립 추첨.")]
    public float fakeCounterChance = 0.2f;
    [Min(0f)]
    [Tooltip("빨강 전조 중 플레이어/미니언의 직접 타격마다 회복할 HP. 공격 시전 시간은 바뀌지 않는다.")]
    public float fakeCounterHealPerHit = 5f;
    [Tooltip("노랑 창을 파훼하는 데 필요한 총 피해량. 1이면 사실상 아무 공격이나 한 대면 성공한다.")]
    public float counterGaugeAmount = 1f;
    [Tooltip("노랑(진짜 카운터) 전조 색. 인디케이터가 이 색으로 찬다.\n" +
             "몸통 아웃라인이 아니라 인디케이터에만 쓴다 — 아웃라인은 부위 파괴 단계 색(노랑~빨강)과 겹친다.")]
    public Color counterRealColor = new Color(1f, 0.9f, 0.2f);
    [Tooltip("빨강 전조 색. 타격마다 체력을 회복하지만 시전은 앞당겨지지 않는다.")]
    public Color counterFakeColor = new Color(1f, 0.15f, 0.15f);
    [Tooltip("회색 일반 전조. 카운터/회복 없이 원래 시간대로 공격한다. 도약과 후속타에도 사용.")]
    public Color counterNoneColor = new Color(0.75f, 0.75f, 0.78f);
    [Tooltip("노랑 카운터에 성공했을 때 보스가 먹는 경직 시간(초). 이 동안 패턴이 취소된다.")]
    public float counterSuccessGroggyDuration = 0.5f;


    // ==============================================================
    // 애니메이션 스테이트 이름
    // ==============================================================
    // AnimController_BoneMaster 의 스테이트 이름을 그대로 적는다(= aseprite 태그 이름). 두 페이즈가 프리팹/애니메이터를 공유한다.
    // 비워두면 공용 "Attack" 으로 폴백하므로, 아트가 빠져도 보스는 그대로 굴러간다.
    [Header("애니메이션 스테이트 이름 (비우면 공용 Attack 으로 폴백)")]
    [Tooltip("기본공격: 창 찌르기.")]
    public string animState_Thrust = "Attack_Prod";
    [Tooltip("기본공격: 창 휩쓸기.")]
    public string animState_Sweep = "Attack_Sweep";
    [Tooltip("기본공격 도약의 준비~체공. 1회 클립이라 마지막 프레임(점프 자세)에서 저절로 홀드된다.")]
    public string animState_Jump = "Jump";
    [Tooltip("기본공격 도약의 낙하~내려찍기. 2프레임에 타격이 박혀 있어서 착지 순간과 겹치게 늦게 튼다.")]
    public string animState_JumpFall = "Jump_Attack";


    /// <summary>보스 패턴 3종. 같은 패턴을 두 번 연속으로 쓰지 않기 위해 직전 것을 기억한다.</summary>
    protected enum Move { [UnityEngine.InspectorName("없음")] None, [UnityEngine.InspectorName("휩쓸기")] Sweep, [UnityEngine.InspectorName("찌르기")] Thrust, [UnityEngine.InspectorName("도약")] Leap }
    protected Move _lastMove = Move.None;

    // Init 이 채운다. 그 뒤로는 null 이 아니다(없으면 Init 이 던진다). 검사(EnemyAIDecisionCheck·BoneMasterCombatCheck)가
    // 파생 타입의 GetField(NonPublic)로 찾으므로 private 가 아니라 protected 다 — 기반의 private 는 파생 타입 리플렉션에 안 잡힌다.
    protected BoneMasterController _controller;
    // 이 시각 전에는 어떤 패턴도 안 뽑는다(추격은 계속한다). ArmNextAttack·EndPattern 이 갱신.
    protected float _specialLockUntil = -100f;

    /// <summary>
    /// 컨트롤러를 잡고 상태를 비운다. 본 마스터 브레인은 BoneMasterController 의 RunPattern·PrepareAttack·카운터 게이지 없이
    /// 돌 수 없으므로, 다른 엔티티에 붙으면 여기서 멈춘다(예전엔 LogError 뒤 `_controller?.` 수십 곳이 조용히 건너뛰다
    /// `_controller.PrepareAttack` 에서 NRE 가 났다). LogError 는 엔티티를 문맥으로 넘겨 콘솔에서 바로 짚게 한다.
    /// </summary>
    public override void Init(BaseEntity entity)
    {
        _controller = entity as BoneMasterController;
        if (_controller == null)
        {
            string who = entity != null ? entity.name : "null";
            Debug.LogError($"[BoneMaster] Init: {name} 은(는) BoneMasterController 전용인데 {who} 에 붙었습니다.", entity);
            throw new InvalidOperationException($"{GetType().Name} needs a BoneMasterController (got {who}).");
        }
        base.Init(entity);
        _specialLockUntil = -100f;
        _lastMove = Move.None;
    }

    // 보스는 늘 플레이어만 노린다. 타깃 규칙은 AIPatternSO.PlayerTarget 한 곳(SafeDirTo·Warp 는 BossAIPatternSO).
    protected override void UpdateTargeting(BaseEntity entity) => entity.Target = PlayerTarget();

    /// <summary>
    /// 이번에 쓸 패턴. 거리로 후보를 좁히고, 그 안에서 <b>직전과 같은 것은 피한다</b>.
    ///
    /// 원거리는 후보가 도약뿐이라 연속 사용을 허용한다(0830 확정 — 계속 멀리 도망다니는
    /// 플레이어에게 보스가 쓸 수 있는 수단이 그것 하나뿐이라서). 두 페이즈가 같은 규칙이다.
    /// </summary>
    private Move PickMove(float dist)
    {
        if (dist > midRange) return Move.Leap;

        Move a, b;
        if (dist <= closeRange) { a = Move.Sweep; b = Move.Thrust; }
        else { a = Move.Thrust; b = Move.Leap; }

        // 후보가 둘뿐이라 '직전 것이 아닌 쪽'이 곧 답이다.
        // 직전 것이 이 구간의 후보가 아니면(구간을 갓 넘어왔다) 둘 중 아무거나.
        if (_lastMove == a) return b;
        if (_lastMove == b) return a;
        return UnityEngine.Random.value < 0.5f ? a : b;
    }

    /// <summary>다음 패턴까지의 최소 간격을 건다. 카운터 파훼 딜타임(EndPattern)이 이미 더 길게 걸려 있으면 그쪽을 존중한다.</summary>
    protected virtual void ArmNextAttack()
    {
        _specialLockUntil = Mathf.Max(_specialLockUntil, Time.time + Mathf.Max(0f, attackGap));
    }

    /// <summary>
    /// 예고 중 조준을 플레이어 쪽으로 한 프레임만큼 돌린다.
    /// turnSpeed(도/초) 상한이 있어서 붙어서 도는 플레이어를 완전히 따라가지는 못한다 —
    /// 크게 돌면 빠져나갈 여지를 남기는 것이 목적이다(0 이면 무제한).
    /// </summary>
    protected static Vector2 AimToward(BaseEntity entity, Vector2 dir, Vector2 origin, float turnSpeed)
    {
        if (entity == null || entity.Target == null) return dir;
        Vector2 want = (Vector2)entity.Target.position - origin;
        if (want.sqrMagnitude < 0.0001f) return dir;

        float tgt = Mathf.Atan2(want.y, want.x) * Mathf.Rad2Deg;
        float next = turnSpeed <= 0f
            ? tgt
            : Mathf.MoveTowardsAngle(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, tgt, turnSpeed * Time.deltaTime);

        float r = next * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
    }

    /// <summary>
    /// 특수 패턴 코루틴은 반드시 컨트롤러를 거쳐 돌린다 — 컨트롤러가 핸들을 잡고 있어야
    /// 사망/부위파괴/페이즈 전환 때 확실히 끊을 수 있다(BoneMasterController.RunPattern 주석 참조).
    /// </summary>
    protected void StartPattern(IEnumerator routine) => _controller.RunPattern(routine);

    /// <summary>
    /// 미끄러질 때만 쓰는 벽 탐지 반지름. 몸 두께(0.85)로 잡으면 안 된다 —
    /// NavMesh 베이크 agentRadius 가 0.5 라 보스가 벽에 0.5 까지 붙을 수 있는데, 그러면
    /// CircleCast 시작 원이 벽과 겹쳐(Physics2D 의 QueriesStartInColliders 가 켜져 있다)
    /// 거리 0 이 나온다. 0.5 보다 작게 잡아야 '벽에 붙었다'와 '앞이 막혔다'가 구분된다.
    /// </summary>
    private const float SlideProbeRadius = 0.3f;

    /// <summary>
    /// 앞으로 미끄러질 실제 거리. 원하는 거리를 그대로 주되, 벽/장애물이 더 가까우면 그 직전에서 끊는다.
    /// 이 보스는 Warp(순간이동)로 움직여서 콜라이더가 몸을 안 막아주므로 여기서 미리 재야 한다.
    /// BoneMasterCombatCheck 가 리플렉션(typeof(BoneMasterBrainBase))으로 0·음수 → 0 을 본다.
    /// </summary>
    protected float SlideDistance(Vector2 origin, Vector2 dir, float wanted)
    {
        // 0 이하면 벽 캐스트 없이 0(음수가 뒤로 미끄러지지도 않는다). 휩쓸기 전진 0(현재값)이 매 예고 프레임 CircleCast 를 돌리던 것도 이걸로 빠진다.
        if (wanted <= 0f) return 0f;

        // [버그 수정 — 벽을 뚫고 미끄러지던 문제] 예전엔 0 을 '제한 없음'으로 해석해서,
        // 벽에 붙어 있을 때 오히려 벽 체크가 통째로 꺼지고 원하는 거리를 그대로 나아갔다.
        // 0 은 '한 칸도 못 간다'가 맞다.
        float toWall = _controller.GetChargeDistance(origin, dir, SlideProbeRadius);
        return Mathf.Clamp(toWall, 0f, wanted);
    }

    /// <summary>
    /// 노랑 카운터를 파훼당했다. 패턴을 취소하고 경직 + 딜타임까지 건다.
    /// (0830 수정안: 카운터 보상은 '패턴 취소 + 경직'이고, 경직 길이는 counterSuccessGroggyDuration.)
    /// </summary>
    protected void CancelByCounter(BaseEntity entity)
    {
        _controller.SetStateText("카운터 성공! 패턴 취소!", Color.cyan);
        _controller.ApplyGroggy(counterSuccessGroggyDuration);

        // [버그 수정 — 카운터 성공이 3.5초 정지가 되던 문제] 예전엔 EndPatternAfterGroggy 를 불러서
        // postPatternRecovery(1.5) + 그로기(0.5) + 추가 대기(1.5) = 3.5초를 잠갔다.
        // 특수 패턴과 기본 공격이 분리돼 있던 시절엔 그 3초에도 기본 공격이 나갔지만, 통합 이후엔
        // 기본 공격이 보스의 유일한 공격 경로라 그대로 무행동이 된다. 스펙의 보상은 '패턴 취소 +
        // 0.5초 경직'이므로 딜타임은 postPatternRecovery 하나만 얹는다(그로기 포함 총 2초).
        EndPattern(entity, counterSuccessGroggyDuration);
        FinishBasicAttack(entity);
    }

    /// <summary>이번 예고의 성질과 색을 한 번에 뽑는다.</summary>
    protected BossCounterTelegraph.Kind RollTelegraph(bool counterable, out Color color)
    {
        var kind = BossCounterTelegraph.Roll(counterable, realCounterChance, fakeCounterChance);
        color = BossCounterTelegraph.ColorOf(kind, counterRealColor, counterFakeColor, counterNoneColor);
        return kind;
    }

    // ── 보스 패턴 3종: 거리로 고른다 ────────────────────────────────
    protected override void OnAttack(BaseEntity entity)
    {
        StopNavAgent(entity);
        if (entity.IsAttacking) return;

        entity.AtkTimer = 0f;
        entity.IsAttacking = true;

        float dist = entity.Target != null ? Vector2.Distance(entity.transform.position, entity.Target.position) : 0f;
        Move move = PickMove(dist);
        _lastMove = move;

        IEnumerator routine = move == Move.Sweep ? BasicAttack_Sweep(entity)
                            : move == Move.Thrust ? BasicAttack_Thrust(entity)
                            : BasicAttack_LeapSlam(entity);

        entity.ActiveAttackCoroutine = entity.StartCoroutine(routine);
    }

    /// <summary>근거리 휩쓸기. 1페이즈는 휩쓸기 한 번, 2페이즈는 휩쓸고 내려찍기.</summary>
    protected abstract IEnumerator BasicAttack_Sweep(BaseEntity entity);
    /// <summary>찌르기. 1페이즈는 한 번, 2페이즈는 견갑 찌르기 연타(마지막 타만 카운터).</summary>
    protected abstract IEnumerator BasicAttack_Thrust(BaseEntity entity);

    protected void FinishBasicAttack(BaseEntity entity)
    {
        // 배속은 Animator 전역 상태라 여기서 반드시 1 로 되돌린다 — 안 되돌리면 다음 모션까지 느려진다.
        if (entity != null && entity.Animator != null) entity.Animator.speed = 1f;
        entity.IsAttacking = false;
        entity.ActiveAttackCoroutine = null;
        entity.ResetAnimationState();
        ArmNextAttack();
    }

    /// <summary>도약 &amp; 내려찍기 (카운터 없음). 착지 지점 타원 예고, 원거리 후보는 이것뿐이다.</summary>
    private IEnumerator BasicAttack_LeapSlam(BaseEntity entity)
    {
        StopNavAgent(entity);
        _controller.SetStateText("도약 & 내려찍기", counterNoneColor);
        float radiusX = leapSlamRadiusX;
        float radiusY = leapSlamRadiusY;

        Vector2 landPos = entity.Target != null ? (Vector2)entity.Target.position : (Vector2)entity.transform.position;

        // [버그 수정 — 도약이 사실상 회피 불가였던 문제]
        // 예전엔 예고 시간 전체(leapWindup + basicAttackWindup*0.3 = 0.655초) 동안 착지점이 매 프레임
        // 플레이어를 따라다녔다. 즉 "어디로 떨어지는지"가 예고가 끝나는 순간에야 확정되고, 그 뒤
        // 도약 시간(0.35초)만이 실제 회피 시간이었다. 이동속도 5 기준 0.35초에 1.75유닛인데,
        // 당시엔 투구 파괴가 타원을 키워(최소축 1.6 × 1.15 = 1.84유닛) **어느 방향으로도 걸어서 못 나갔다.** 그 보너스는 0830에 은퇴했다.
        // 앞 구간에서만 추적하고 뒤 구간은 위치를 굳혀서, 확정 후 회피 시간을 확보한다.
        float trackTime = leapWindup;                           // 이 동안만 착지점이 따라온다
        float lockTime = Mathf.Max(0f, leapSlamLockTime);        // 위치를 굳히고 기다리는 시간

        PlayState(entity, animState_Jump);
        yield return new WaitForSeconds(StateClipLength(entity.Animator, animState_Jump));
        var prep = new BossCounterTelegraph.Result();
        _controller.PrepareAttack(animState_JumpFall, prep, landing: true);
        if (prep.Hijacked) { FinishBasicAttack(entity); yield break; }

        // life 가 도약 시간까지 덮어야 한다 — 예고가 끝나도 착지(:Destroy)까지는 장판이 떠 있어야 하니까.
        // windup 은 '실제 착지 순간'까지로 잡는다 — 프리팹의 차오름 게이지가 가득 차는 시점과
        // 피해가 들어오는 시점이 일치해야 게이지가 거짓말을 하지 않는다.
        GameObject telegraph = BoneMasterTelegraphUtil.SpawnEllipse(
            entity, landPos, radiusX, radiusY, counterNoneColor, circleTelegraphPrefab,
            trackTime + lockTime + leapDuration, leapDuration + 0.2f);
        // 도약은 카운터 대상이 아니다(0830 확정). 무채색 = '쳐도 소용없다'는 신호.
        BossAttackIndicator.Begin(entity, trackTime + lockTime + leapDuration, default, counterNoneColor);

        // 착지점 추적은 trackTime(leapWindup) 하나가 정한다. 예전엔 전체 예고 기준 CanTrackAim 을 같이 물어,
        // lockAt(전체 - aimLockLeadTime)이 늘 trackTime 뒤라 조준 확정 신호가 한 번도 울리지 않았다.
        float t = 0f;
        while (t < trackTime)
        {
            t += Time.deltaTime;
            if (entity.Target != null)
            {
                landPos = entity.Target.position;
                BoneMasterTelegraphUtil.UpdatePosition(telegraph, landPos);
            }
            yield return null;
        }

        // 착지점 확정 — 여기서부터는 절대 안 따라간다. 플레이어가 빠져나갈 수 있는 구간.
        PlayAimLock(entity);
        _controller.SetStateText("기본 공격: 도약 지점 확정!", Color.yellow);
        BoneMasterTelegraphUtil.UpdatePosition(telegraph, landPos);

        float lockT = 0f;
        while (lockT < lockTime)
        {
            lockT += Time.deltaTime;
            yield return null;
        }

        _controller.SetStateText("기본 공격: 도약 & 내려찍기", Color.white);
        Vector3 startPos = entity.transform.position;

        float elapsed = 0f;
        while (elapsed < leapDuration)
        {
            elapsed += Time.deltaTime;
            Warp(entity, Vector3.Lerp(startPos, (Vector3)landPos, SkillCombatUtil.EvaluateMotionProgress(leapMovementCurve, elapsed / leapDuration)));
            yield return null;
        }
        Warp(entity, landPos);
        _controller.HardStopMovement();

        BossAttackIndicator.Stop(entity);
        if (telegraph != null) Object.Destroy(telegraph);

        float tail = _controller.ReleaseAttack();
        var info = new DamageInfo(entity.Stats.ATK * leapSlamDamageMultiplier, DamageType.Physical, entity.gameObject, category: DamageCategory.EnemyBoss, causesHitstun: true, bypassGuard: true);
        BossCombat.DealEllipse(landPos, radiusX, radiusY, entity.opponentLayer, info);

        yield return new WaitForSeconds(Mathf.Max(basicAttackRecovery, tail));
        FinishBasicAttack(entity);
    }

    // 취소된 공격의 전조 정리: OnAttackCancelled 를 덮어쓰지 않는다. 이 브레인은 BoneMasterController 전용이고(Init),
    // 그 CancelAttack 이 base.CancelAttack 바로 뒤에 CounterGauge 닫기와 CleanupDanglingTelegraphs 를 부른다.
    // 예전 1페이즈의 OnAttackCancelled 는 같은 정리를 한 번 더 부르던 중복이었다.

    /// <summary>
    /// 특수 패턴 종료. CurrentState 를 풀어 주는 동시에 다음 특수 패턴까지의 최소 간격을 건다.
    /// 배속은 Animator 전역 상태라 여기서 반드시 1 로 되돌린다.
    /// </summary>
    /// <param name="extraLock">
    /// postPatternRecovery 위에 더 얹을 시간. 파훼로 끝난 경우 그로기 시간을 넘긴다.
    /// </param>
    protected void EndPattern(BaseEntity entity, float extraLock = 0f)
    {
        // 배속은 Animator 전역 상태다. 여기서 1 로 안 되돌리면 패턴이 늘려놓은 배속이
        // 다음 추격/기본공격 모션까지 그대로 따라간다.
        if (entity != null && entity.Animator != null) entity.Animator.speed = 1f;
        entity.CurrentState = AIState.Follow;
        _specialLockUntil = Time.time + Mathf.Max(0f, postPatternRecovery) + Mathf.Max(0f, extraLock);
    }

    // 벽 판정은 SlideDistance → BoneMasterController.GetChargeDistance(Layers.WallObjectMask) 한 곳이다.
    // 박치기 돌격 시절의 IsTouchingWall/IsTouchingWallSwept(호출부 없음)와 늦은 마스크 캐시는 지웠다.
}
