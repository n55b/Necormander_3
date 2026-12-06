using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using System.Collections;

[CreateAssetMenu(fileName = "ArcherBossPattern", menuName = "Necromancer/AI/ArcherBossPattern")]
public class ArcherBossAIPatternSO : BossAIPatternSO
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0f), Tooltip("2페이즈 전용 데이터가 없을 때만 사용하는 기본 이동속도입니다. 데이터가 연결되어 있으면 그 스탯을 따릅니다.")]
    private float phaseTwoMoveSpeed = 5f;
    [SerializeField, Min(0f), Tooltip("방 중앙으로 복귀할 때 기본 이동속도에 곱하는 배율입니다.")]
    private float centerReturnSpeedMultiplier = 1.5f;
    [SerializeField, Min(0.01f), Tooltip("보스가 발사하는 화살이 명중하지 않았을 때 유지되는 최대 시간입니다.")]
    private float arrowLifetime = 7f;

    public enum ArcherState 
    { 
        [UnityEngine.InspectorName("P 1 반복")] P1_Loop, [UnityEngine.InspectorName("P 1 패턴 1")] P1_Pattern1, [UnityEngine.InspectorName("P 1 패턴 2")] P1_Pattern2, [UnityEngine.InspectorName("기절")] Stunned,
        [UnityEngine.InspectorName("P 2 반복")] P2_Loop, [UnityEngine.InspectorName("P 2 패턴 1")] P2_Pattern1, [UnityEngine.InspectorName("P 2 패턴 2")] P2_Pattern2,
        [UnityEngine.InspectorName("전환 중")] Transitioning
    }

    [Header("페이즈 설정")]
    public EnemyMinionDataSO phase2Data; // 2페이즈 전용 스탯 데이터 (이 값이 있으면 체력 0 도달 시 부활하며 전환)
    [SerializeField, WorkshopReadOnly] private bool isPhase2 = false;

    [Header("평타 반복")]
    public float baseAttackInterval = 1.0f;
    public float maxAttackSpeedMultiplier = 1.4f;
    public float attackSpeedRampTime = 5.0f; // 8초에서 5초로 단축하여 패턴을 더 자주 보게 함
    public GameObject normalArrowPrefab;
    public float projectileSpeed = 10f;

    [Header("패턴 1: 폭격")]
    public GameObject bombardmentIndicatorPrefab; // 경고용 프리팹 (옵션)
    public float bombardmentDuration = 6.0f;
    public float bombardmentInterval = 0.5f;
    [Min(.01f), Tooltip("각 포격 지점에 예고가 나타난 뒤 폭발하기까지의 시간(초).")]
    public float bombardmentLeadTime = .5f;
    [Min(.01f), Tooltip("각 포격의 반경(월드 유닛). 지름은 이 값의 두 배입니다.")]
    public float bombardmentRadius = 1.5f;
    [Min(.01f), Tooltip("포격 폭발 판정 유지 시간(초). 포격 프리팹의 BaseHitBox에 전달합니다.")]
    public float bombardmentHitDuration = .1f;

    [Header("패턴 2: 부채꼴 발사")]
    public float fanWarningTime = 2.0f;
    public float spreadAngle = 15f;

    [Header("기절과 드롭")]
    public float stunDuration = 3.0f;

    [Header("실행 중 상태")]
    [SerializeField, WorkshopReadOnly] private ArcherState archerCurrentState = ArcherState.P1_Loop;
    [SerializeField, WorkshopReadOnly] private float stateTimer = 0f;
    [SerializeField, WorkshopReadOnly] private float attackTimer = 0f;
    [SerializeField, WorkshopReadOnly] private float loopDuration = 0f;
    
    // Pattern 2 internal states
    private int p2SubState = 0; 
    private float p2SubTimer = 0f;

    // P2 Pattern 1 internal timer
    // (Removed unused p2BombardmentTimer)
    
    private Coroutine bombardmentCoroutine;
    [System.NonSerialized] private BaseEntity _cachedEntity;

    public override void Init(BaseEntity entity)
    {
        base.Init(entity);
        _cachedEntity = entity;
        isPhase2 = false;
        archerCurrentState = ArcherState.P1_Loop;
        loopDuration = 0f;
        attackTimer = baseAttackInterval;

        // Phase 1 MoveSpeed is 0
        entity.Stats.SetBaseMoveSpeed(0f);


        entity.Stats.Health.OnBeforeDeath -= HandleBeforeDeath;
        entity.Stats.Health.OnBeforeDeath += HandleBeforeDeath;

        // 보스가 처음 등장할 때 무조건 방 중앙으로 강제 텔레포트
        RoomInstance room = GetCurrentRoom(entity);
        if (room != null)
        {
            Vector2 center = room.WorldCenter;
            var agent = entity.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null && agent.isActiveAndEnabled)
            {
                agent.Warp(center);
            }
            else
            {
                entity.transform.position = center;
            }
            Debug.Log($"<color=green>[ArcherBoss]</color> Warped to Center: {center}");
        }

        Debug.Log("<color=green>[ArcherBoss]</color> Phase 1 Started.");
    }

    private bool HandleBeforeDeath(CharacterHealth health)
    {
        // 2페이즈 데이터가 설정되어 있고, 1페이즈에서 죽었다면 -> 사망을 취소하고 2페이즈 시작
        if (!isPhase2 && phase2Data != null)
        {
            var entity = health.GetComponentInParent<BaseEntity>();
            if (entity != null)
            {
                EnterPhase2(entity);
                return true; // true를 반환하면 Die()를 건너뛰고 부활함
            }
        }
        return false;
    }

    public override void Execute(BaseEntity entity)
    {
        if (this.archerCurrentState == ArcherState.Transitioning) return;

        if (entity.Target == null)
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) entity.Target = player.transform;
            if (entity.Target == null) return;
        }

        // 보스가 항상 플레이어를 바라보도록 회전
        entity.LookAtTarget(entity.Target);

        // Phase Transition Check (phase2Data가 없다면 체력 절반 시 강제 전환)
        if (!isPhase2 && phase2Data == null && entity.Stats.Health.CurHP <= entity.Stats.Health.MaxHP * 0.5f)
        {
            EnterPhase2(entity);
            return;
        }

        switch (archerCurrentState)
        {
            case ArcherState.P1_Loop:
                HandleP1Loop(entity);
                break;
            case ArcherState.P1_Pattern1:
                HandlePattern1(entity);
                break;
            case ArcherState.P1_Pattern2:
                HandlePattern2(entity);
                break;
            case ArcherState.Stunned:
                HandleStunned(entity);
                break;
            
            case ArcherState.P2_Loop:
                HandleP2Loop(entity);
                break;
            case ArcherState.P2_Pattern1:
                HandleP2Pattern1(entity);
                break;
            case ArcherState.P2_Pattern2:
                HandleP2Pattern2(entity);
                break;
        }
    }

    private void EnterPhase2(BaseEntity entity)
    {
        isPhase2 = true;

        if (phase2Data != null)
        {
            // 2페이즈 데이터가 있다면 스탯(체력 등)을 완전히 덮어씌움 (내부적으로 ResetHP 호출되어 만피 됨)
            entity.Stats.InitializeStats(phase2Data);
        }
        else
        {
            // 데이터가 없다면 임시로 이속만 5로 변경
            entity.Stats.SetBaseMoveSpeed(phaseTwoMoveSpeed);
        }
        loopDuration = 0f;
        archerCurrentState = ArcherState.P2_Loop;
        if (bombardmentCoroutine != null) entity.StopCoroutine(bombardmentCoroutine);
        
        Debug.Log("<color=red>[ArcherBoss]</color> Phase 2 Started!");
    }

    // ==========================================
    // Phase 1 Logic
    // ==========================================
    private void HandleP1Loop(BaseEntity entity)
    {
        loopDuration += Time.deltaTime;
        
        // 공속 계산 (최대 1.4까지 서서히 증가)
        float speedMult = 1.0f + Mathf.Min(loopDuration, attackSpeedRampTime) / attackSpeedRampTime * (maxAttackSpeedMultiplier - 1.0f);
        attackTimer -= Time.deltaTime * speedMult;

        if (attackTimer <= 0f)
        {
            ShootNormalArrow(entity, entity.Target.position);
            attackTimer = baseAttackInterval;
        }

        // 패턴 전환 조건 검사
        // 투척 히트 카운트 조건 삭제 — 플레이어가 상자를 던질 수 없게 됐다.
        if (loopDuration >= attackSpeedRampTime)
        {
            if (Random.value < 0.5f) EnterP1Pattern1(entity);
            else EnterP1Pattern2(entity);
        }
    }

    private void EnterP1Pattern1(BaseEntity entity)
    {
        archerCurrentState = ArcherState.P1_Pattern1;
        stateTimer = bombardmentDuration;
        bombardmentCoroutine = entity.StartCoroutine(BombardmentRoutine(entity));
        Debug.Log("<color=green>[ArcherBoss]</color> Phase 1 Pattern 1: Bombardment!");
    }

    private void HandlePattern1(BaseEntity entity)
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            EnterStunned(entity, true); // 패턴 1 종료 후 상자 드랍 기절
        }
    }

    private void EnterP1Pattern2(BaseEntity entity)
    {
        archerCurrentState = ArcherState.P1_Pattern2;
        p2SubState = 0; // 0: 십자경고1, 1: 대각경고, 2: 십자경고2
        p2SubTimer = fanWarningTime;
        Debug.Log("<color=green>[ArcherBoss]</color> Phase 1 Pattern 2: Cross/Diag/Cross!");
    }

    private void HandlePattern2(BaseEntity entity)
    {
        p2SubTimer -= Time.deltaTime;
        if (p2SubTimer <= 0f)
        {
            if (p2SubState == 0)
            {
                ShootFan(entity, 0f); // 십자 (+형태)
                p2SubState = 1;
                p2SubTimer = fanWarningTime;
            }
            else if (p2SubState == 1)
            {
                ShootFan(entity, 45f); // 대각선 (X형태)
                p2SubState = 2;
                p2SubTimer = fanWarningTime;
            }
            else if (p2SubState == 2)
            {
                ShootFan(entity, 0f); // 십자 (+형태)
                EnterStunned(entity, true);
            }
        }
    }

    private void EnterStunned(BaseEntity entity, bool dropBox)
    {
        archerCurrentState = ArcherState.Stunned;
        stateTimer = stunDuration;

        if (entity.Stats != null && entity.Stats.Status != null)
        {
            entity.Stats.Status.ApplyStatus(StatusType.Stun, stunDuration);
        }

        if (bombardmentCoroutine != null)
        {
            entity.StopCoroutine(bombardmentCoroutine);
            bombardmentCoroutine = null;
        }
        
        Debug.Log($"<color=green>[ArcherBoss]</color> Stunned for {stunDuration}s. DropBox: {dropBox}");
    }

    private void HandleStunned(BaseEntity entity)
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            // 초기화 후 루프 복귀
            loopDuration = 0f;
            attackTimer = baseAttackInterval;
            archerCurrentState = isPhase2 ? ArcherState.P2_Loop : ArcherState.P1_Loop;
        }
    }

    // ==========================================
    // Phase 2 Logic
    // ==========================================
    private void HandleP2Loop(BaseEntity entity)
    {
        loopDuration += Time.deltaTime;
        
        float speedMult = 1.0f + Mathf.Min(loopDuration, attackSpeedRampTime) / attackSpeedRampTime * (maxAttackSpeedMultiplier - 1.0f);
        attackTimer -= Time.deltaTime * speedMult;

        if (attackTimer <= 0f)
        {
            ShootNormalArrow(entity, entity.Target.position);
            attackTimer = baseAttackInterval;
        }

        // 거리 유지 (카이팅)
        KitePlayer(entity);

        // 투척 히트 카운트 조건 삭제 — 플레이어가 상자를 던질 수 없게 됐다.
        if (loopDuration >= attackSpeedRampTime)
        {
            StopNavAgent(entity);
            if (Random.value < 0.5f) EnterP2Pattern1(entity);
            else EnterP2Pattern2(entity);
        }
    }

    private void EnterP2Pattern1(BaseEntity entity)
    {
        archerCurrentState = ArcherState.P2_Pattern1;
        stateTimer = bombardmentDuration;
        bombardmentCoroutine = entity.StartCoroutine(BombardmentRoutine(entity));
        attackTimer = baseAttackInterval; // 공속 1.0 고정
        Debug.Log("<color=red>[ArcherBoss]</color> Phase 2 Pattern 1: Parallel Bombardment + Kiting!");
    }

    private void HandleP2Pattern1(BaseEntity entity)
    {
        stateTimer -= Time.deltaTime;
        
        // 거리 유지 기본 사격 (공속 1.0 고정)
        attackTimer -= Time.deltaTime * 1.0f;
        if (attackTimer <= 0f)
        {
            ShootNormalArrow(entity, entity.Target.position);
            attackTimer = baseAttackInterval;
        }
        KitePlayer(entity);

        if (stateTimer <= 0f)
        {
            StopNavAgent(entity);
            EnterStunned(entity, false); // 상자 드롭 없이 기절
        }
    }

    private void EnterP2Pattern2(BaseEntity entity)
    {
        archerCurrentState = ArcherState.P2_Pattern2;
        p2SubState = -1; // -1: 중앙 이동 중
        
        RoomInstance room = GetCurrentRoom(entity);
        if (room != null)
        {
            Vector2 center = room.WorldCenter;
            var agent = entity.NavAgent;
            if (agent != null)
            {
                agent.isStopped = false;
                agent.speed = entity.Stats.MOVESPEED * centerReturnSpeedMultiplier; // 중앙으로 빠르게 이동
                agent.SetDestination(center);
            }
        }
        else
        {
            p2SubState = 0; // 방을 못 찾으면 즉시 시작
            p2SubTimer = fanWarningTime;
        }
        Debug.Log("<color=red>[ArcherBoss]</color> Phase 2 Pattern 2: Move to Center -> Cross/Diag/Cross!");
    }

    private void HandleP2Pattern2(BaseEntity entity)
    {
        if (p2SubState == -1)
        {
            RoomInstance room = GetCurrentRoom(entity);
            Vector2 center = room != null ? room.WorldCenter : (Vector2)entity.transform.position;
            
            if (Vector2.Distance(entity.transform.position, center) < 1.0f)
            {
                StopNavAgent(entity);
                p2SubState = 0;
                p2SubTimer = fanWarningTime;
            }
            return;
        }

        p2SubTimer -= Time.deltaTime;
        if (p2SubTimer <= 0f)
        {
            if (p2SubState == 0)
            {
                ShootFan(entity, 0f);
                p2SubState = 1;
                p2SubTimer = fanWarningTime;
            }
            else if (p2SubState == 1)
            {
                ShootFan(entity, 45f);
                p2SubState = 2;
                p2SubTimer = fanWarningTime;
            }
            else if (p2SubState == 2)
            {
                ShootFan(entity, 0f);
                EnterStunned(entity, false); // 2페이즈는 상자 없음
            }
        }
    }

    // ==========================================
    // Helper Methods
    // ==========================================

    private void KitePlayer(BaseEntity entity)
    {
        float dist = Vector2.Distance(entity.transform.position, entity.Target.position);
        var agent = entity.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent == null || !agent.isActiveAndEnabled) return;

        if (dist < 12f) // 거리가 가까우면 전술적 이동 (방 안의 안전한 곳으로)
        {
            agent.isStopped = false;
            agent.speed = entity.Stats.MOVESPEED;

            // 이미 이동 중(목표지가 설정됨)이고 목표에 도달하지 않았다면 계속 이동
            if (agent.hasPath && agent.remainingDistance > 0.5f)
            {
                return;
            }

            // 새로운 전술적 위치 탐색 후 이동
            Vector2 tacticalPos = GetTacticalPosition(entity, entity.Target);
            agent.SetDestination(tacticalPos);
        }
        else
        {
            StopNavAgent(entity);
        }
    }

    // 방 안에서 플레이어와 가장 먼 지점(무작위 5곳 중). 궁수만 쓰므로 BossAIPatternSO 에서 이리 내렸다.
    private Vector2 GetTacticalPosition(BaseEntity entity, Transform target)
    {
        RoomInstance room = GetCurrentRoom(entity);
        if (room == null) return entity.transform.position;

        Vector2 roomCenter = room.WorldCenter;
        Vector2 extents = new Vector2(Mathf.Max(0, room.WorldSize.x / 2f - 2f), Mathf.Max(0, room.WorldSize.y / 2f - 2f)); // 벽에서 2만큼 띄움(월드 단위)

        Vector2 bestPos = entity.transform.position;
        float maxDist = -1f;

        // 방 안의 랜덤한 위치 5개를 뽑아서 그 중 플레이어와 가장 먼 위치를 선택
        for (int i = 0; i < 5; i++)
        {
            float randX = Random.Range(-extents.x, extents.x);
            float randY = Random.Range(-extents.y, extents.y);
            Vector2 candidate = roomCenter + new Vector2(randX, randY);

            float distToPlayer = Vector2.Distance(candidate, entity.Target.position);
            if (distToPlayer > maxDist)
            {
                maxDist = distToPlayer;
                bestPos = candidate;
            }
        }
        
        // 갈 수 있는 경로인지 확인(NavMesh)
        UnityEngine.AI.NavMeshHit hit;
        if (UnityEngine.AI.NavMesh.SamplePosition(bestPos, out hit, 2f, entity.WalkableAreas))
        {
            return hit.position;
        }

        return bestPos;
    }

    private void ShootNormalArrow(BaseEntity entity, Vector2 targetPos)
    {
        if (normalArrowPrefab == null) return;
        GameObject arrow = Instantiate(normalArrowPrefab, entity.transform.position, Quaternion.identity);
        var proj = arrow.GetComponentInChildren<Projectile>();
        if (proj != null)
        {
            proj.Init(targetPos, entity.Stats.ATK, entity.opponentLayer, entity.gameObject, projectileSpeed, arrowLifetime);
        }
    }

    private void ShootFan(BaseEntity entity, float baseAngleOffset)
    {
        if (normalArrowPrefab == null) return;
        
        float[] directions = { 0f, 90f, 180f, 270f };
        
        foreach (float dir in directions)
        {
            float centerAngle = dir + baseAngleOffset;
            float[] angles = { centerAngle - spreadAngle, centerAngle, centerAngle + spreadAngle };
            
            foreach (float ang in angles)
            {
                Vector2 fireDir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                GameObject arrow = Instantiate(normalArrowPrefab, entity.transform.position, Quaternion.identity);
                var proj = arrow.GetComponentInChildren<Projectile>();
                if (proj != null)
                {
                    proj.Init((Vector2)entity.transform.position + fireDir, entity.Stats.ATK, entity.opponentLayer, entity.gameObject, projectileSpeed, arrowLifetime);
                }
            }
        }
    }

    private IEnumerator BombardmentRoutine(BaseEntity entity)
    {
        RoomInstance room = GetCurrentRoom(entity);
        Vector2 center = room != null ? room.WorldCenter : (Vector2)entity.transform.position;
        float halfWidth = room != null ? room.WorldSize.x / 2f - 1f : 5f; // 월드 단위(roomSize 는 타일맵 셀이라 2배)
        float halfHeight = room != null ? room.WorldSize.y / 2f - 1f : 5f;

        while (true)
        {
            Vector2 randomPos = center + new Vector2(Random.Range(-halfWidth, halfWidth), Random.Range(-halfHeight, halfHeight));
            
            // 경고 이펙트와 실제 폭발 피해는 포격 프리팹의 BaseHitBox가 맡는다.
            if (bombardmentIndicatorPrefab != null)
            {
                GameObject indicator = Instantiate(bombardmentIndicatorPrefab, randomPos, Quaternion.identity);
                var baseHitBox = indicator.GetComponent<BaseHitBox>();
                if (baseHitBox != null)
                {
                    DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageType.Physical, entity.gameObject, 1f, "Archer Bombardment", bypassGuard: true);
                    indicator.transform.localScale = new Vector3(bombardmentRadius * 2f, bombardmentRadius * 2f, 1f);
                    baseHitBox.Init(info, entity.opponentLayer, bombardmentHitDuration, bombardmentLeadTime, false, null);
                }
                
                // 폭격 주기만큼 대기 후 다음 폭격
                yield return new WaitForSeconds(bombardmentInterval);
            }
            else
            {
                yield return new WaitForSeconds(bombardmentInterval);
                // 폭격 데미지 임시 땜빵용 (프리팹 없을 때만)
                ShootNormalArrow(entity, randomPos); 
            }
        }
    }

}
