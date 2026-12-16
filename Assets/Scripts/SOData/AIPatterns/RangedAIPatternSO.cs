using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 투사체를 발사하는 원거리 유닛용 AI 패턴입니다.
/// </summary>
[CreateAssetMenu(fileName = "RangedAIPattern", menuName = "Necromancer/AI/RangedPattern")]
public class RangedAIPatternSO : BaseAIPatternSO
{
    [Header("원거리 공격 설정")]
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private float projectileSpeed = 15f;
    [SerializeField] private float lifeTime = 3f;
    [SerializeField] private float launchOffset = 0.5f;

    // 윈드업 동안 갱신되는 록온 방향. 발사는 타깃의 현재 위치가 아니라 이 방향으로 나간다.
    // 꺼져 있던 조준선(0 피해 더미 히트박스)은 예고 레인이 대신해 퇴역했다(A12, Legacy/Runtime/SOData/AIPatterns/ChargerAimLane.cs.txt).
    private Vector2 _aimDir = Vector2.right;

    [Header("발사 예고 레인")]
    [Tooltip("발사 경로를 바닥에 깔고, 두께가 차오르며 발사 타이밍을 알린다. 꺼도 발사 방향(윈드업 록온)은 그대로다.")]
    [SerializeField] private bool showShotTelegraph = true;
    [Tooltip("배경 레인 색. '어디로 올지'를 알린다.")]
    [SerializeField] private Color shotTelegraphColor = new Color(1f, 0.85f, 0.2f, 0.18f);
    [Tooltip("두께로 차오르는 게이지 색. '언제 올지'를 알린다. 배경보다 진해야 읽힌다.")]
    [SerializeField] private Color shotTelegraphFillColor = new Color(1f, 0.6f, 0.1f, 0.65f);
    [Tooltip("레인 두께(월드 단위). 투사체 히트 판정 폭에 맞추면 예고가 정직해진다.")]
    [SerializeField] private float shotTelegraphWidth = 0.35f;

    // 엔티티별 클론(BaseEntity._runtimeBrain)이라 인스턴스 상태를 둬도 안전하다.
    private GameObject _shotTelegraph;
    // 윈드업 동안 매 프레임 레인을 쏘므로 결과 배열을 새로 받지 않고 모든 원거리 적이 이 목록을 다시 쓴다(X27A-4).
    // 순회는 레이어·항아리 사전만 읽어 그 사이 다른 적의 OnWindupUpdate가 끼어들 수 없다(메인 스레드 한 호출 안).
    private static readonly List<RaycastHit2D> laneHits = new List<RaycastHit2D>();
    private float _windupDuration;
    private float _windupStartTime;

    // 근접용 선딜 장판(spawnTelegraph)은 읽지 않는다: 아래 OnWindupStart가 기반 구현을 덮어쓴다. 예전 OnEnable의
    // spawnTelegraph = false 는 에디터에서 에셋을 고쳐 쓰기만 해서 지웠고, 제작실은 그 칸을 숨긴다(ProjectParameters.HiddenFor).
protected override void OnWindupStart(BaseEntity entity, float windupTime)
    {
        // 예고 레인 진행도 계산용. OnWindupUpdate 에는 진행도가 넘어오지 않는다.
        _windupDuration = windupTime;
        _windupStartTime = Time.time;
        ClearShotTelegraph(); // 이전 시도가 남긴 게 있으면 먼저 정리
    }

protected override void OnWindupUpdate(BaseEntity entity)
    {
        base.OnWindupUpdate(entity);

        if (entity.Target == null)
        {
            ClearShotTelegraph();
            return;
        }

        // ExecuteBasicAttack 의 spawnPos 와 같은 식이라 예고와 실제 발사가 어긋나지 않는다.
        Vector2 spawnPos = (Vector2)entity.transform.position + (Vector2.up * launchOffset);
        _aimDir = ((Vector2)entity.Target.position - spawnPos).normalized;

        if (showShotTelegraph)
        {
            if (_shotTelegraph == null)
                _shotTelegraph = BossTelegraph.SpawnRect(shotTelegraphColor);

            // 플레이어는 투사체를 막지 않으므로 레인도 플레이어에서 끊지 않는다.
            // 투사체는 Layers.WallMask 나 아직 맞지 않은 폭탄 항아리에 닿으면 소멸하므로(Projectile.OnTriggerEnter2D) 거기까지만 그린다.
            // List 결과의 정렬에 기대지 않고 막는 충돌체 중 가장 가까운 거리를 쓴다(옛 RaycastAll은 거리순이라 첫 막힘 = 최소 거리).
            float laneLength = projectileSpeed * lifeTime;
            Physics2D.Raycast(spawnPos, _aimDir, SkillCombatUtil.QueryFilter(Layers.WallMask | Layers.ObjectMask), laneHits, laneLength);
            foreach (var laneBlock in laneHits)
            {
                if (laneBlock.collider.gameObject.layer != Layers.Wall && !TrapBombBarrel.IsLivePot(laneBlock.collider)) continue;
                laneLength = Mathf.Min(laneLength, laneBlock.distance);
            }

            float progress = _windupDuration > 0f
                ? Mathf.Clamp01((Time.time - _windupStartTime) / _windupDuration)
                : 1f;

            BossTelegraph.UpdateRectWithFill(_shotTelegraph, spawnPos, _aimDir, laneLength, shotTelegraphWidth, progress, shotTelegraphFillColor, _windupDuration);
        }
        else
        {
            ClearShotTelegraph();
        }
    }

protected override void ExecuteBasicAttack(BaseEntity entity)
    {
        ClearShotTelegraph();

        if (projectilePrefab == null || entity.Target == null) return;

        Vector2 spawnPos = (Vector2)entity.transform.position + (Vector2.up * launchOffset);

        // 타겟의 '현재' 위치가 아니라 윈드업 동안 록온된 방향으로 쏜다(예고 레인과 동일한 방향).
        Vector2 shootDir = _aimDir.sqrMagnitude > 0.0001f
            ? _aimDir
            : ((Vector2)entity.Target.position - spawnPos).normalized;

        float maxTravelDistance = projectileSpeed * lifeTime;
        Vector3 shootTargetPos = spawnPos + shootDir * maxTravelDistance;

        GameObject projectileObj = Instantiate(projectilePrefab, spawnPos, Quaternion.identity);

        Projectile projectile = projectileObj.GetComponent<Projectile>();
        if (projectile != null)
        {
            projectile.Init(shootTargetPos, entity.Stats.ATK, entity.opponentLayer, entity.gameObject, projectileSpeed, lifeTime);
        }
    }

// 스턴/사망 등으로 윈드업이 끊겨도 레인이 화면에 남지 않도록 정리.
/// <summary>발사 예고 레인 제거. 정상 발사/취소/파괴 모두에서 호출된다.</summary>
    private void ClearShotTelegraph()
    {
        if (_shotTelegraph != null)
        {
            Destroy(_shotTelegraph);
            _shotTelegraph = null;
        }
    }

    // 피격/스턴으로 공격이 끊길 때. StopCoroutine 은 루틴 뒷정리를 실행하지 않는다.
    public override void OnAttackCancelled(BaseEntity entity)
    {
        base.OnAttackCancelled(entity);
        ClearShotTelegraph();
    }

    // 엔티티 사망/씬 언로드로 브레인 클론이 파괴될 때.
    private void OnDisable()
    {
        ClearShotTelegraph();
    }

}
