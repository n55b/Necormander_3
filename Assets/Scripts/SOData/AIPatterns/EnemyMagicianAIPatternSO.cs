using UnityEngine;

/// <summary>
/// 플레이어를 최우선으로 사냥하며, 원거리 장판 폭발 공격을 수행하는 적군 마법사 전용 패턴입니다.
/// </summary>
[CreateAssetMenu(fileName = "EnemyMagicianAIPattern", menuName = "Necromancer/AI/EnemyMagicianPattern")]
public class EnemyMagicianAIPatternSO : BaseAIPatternSO
{
    [Header("마법사 전용 설정")]
    [SerializeField] private GameObject magicCirclePrefab;
    // 이 값은 반지름 0.5 장판 프리팹의 localScale 로 들어간다. 그래서 실제 판정 반경은 값의 절반이다(A-105, 값은 그대로 두고 이름만 바로잡음).
    [SerializeField, KoLabel("지름 (판정 반경은 절반)")]
    [Tooltip("마법진 장판의 지름(월드 단위)입니다. 실제 피해 판정 반경은 이 값의 절반입니다. 2 = 반경 1.")]
    private float explosionRadius = 2.0f;
    [SerializeField] private float waitTime = 2.0f;
    [SerializeField, KoLabel("시전음"), Tooltip("예고가 끝나 장판 판정이 켜지는 순간 한 번 나는 연출 효과음입니다.")]
    private FeedbackCue castSound = FeedbackCue.MagicCast;
    [SerializeField, Min(.01f), Tooltip("예고가 끝난 뒤 장판의 실제 피해 판정이 남아 있는 시간(초). 준비 시간은 대기 시간에서 조절합니다.")]
    private float hitActiveDuration = .2f;

    protected override void UpdateTargeting(BaseEntity entity)
    {
        // [최우선] 플레이어 (사거리 무한 설정을 전제로 항상 타겟팅). 매 프레임 태그 검색 대신 GameManager 가 쥔 플레이어를 읽는다.
        Transform player = PlayerTarget();
        if (player != null)
        {
            entity.Target = player;
        }
        else
        {
            // 플레이어가 없으면 가장 가까운 아군 미니언
            base.UpdateTargeting(entity);
        }
    }

    protected override void ExecuteBasicAttack(BaseEntity entity)
    {
        if (magicCirclePrefab == null || entity.Target == null) return;

        // 플레이어의 현재 위치(발밑)에 장판 소환
        Vector3 spawnPos = entity.Target.position;
        GameObject circleObj = Instantiate(magicCirclePrefab, spawnPos, Quaternion.identity);

        // 장판 초기화 (범용 BaseHitBox 사용)
        BaseHitBox magicCircle = circleObj.GetComponent<BaseHitBox>();
        if (magicCircle != null)
        {
            // 크기 적용
            circleObj.transform.localScale = new Vector3(explosionRadius, explosionRadius, 1f);

            // 단발 폭발도 장판 피해다. 원거리 여부와 별개로 가드 스캔/직접 피격 모두 방어 불가.
            DamageInfo info = new DamageInfo(entity.Stats.ATK, DamageRules.FromAttackType(entity.Stats.ATTACK_TYPE), entity.gameObject, 1f, "", false, false, 0f, isRanged: true, bypassGuard: true);
            
            // 시전음은 이 패턴이 정한다(X16-6b). 상자가 판정이 켜질 때 한 번 낸다.
            magicCircle.ActivateCue = castSound;
            // 예고 시간과 실제 판정 유지 시간을 별도로 조절한다.
            magicCircle.Init(info, entity.opponentLayer, hitActiveDuration, waitTime);
        }

        Debug.Log($"<color=magenta>[Magician Pattern]</color> {entity.name}가 포격 실행");
    }

    protected override void OnWindupStart(BaseEntity entity, float windupTime)
    {
        // 마법사 전용 장판은 ExecuteBasicAttack 시점에 생성되므로 선딜레이 장판 생성은 불필요
    }
}
