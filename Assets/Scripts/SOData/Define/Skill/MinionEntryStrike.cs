using UnityEngine;

/// <summary>
/// 교대 진입 일격(26/12/04 회의). Space 교대 때 <b>들어오는</b> 소환수가 내는 일격이다.
///
/// 들어오는 소환수는 스왑 탐지 범위(PlayerSkillController.swapAttackRange) 안에서 '터뜨릴 수 있는 적'(이 소환수와 다른
/// 반응형 상태이상이 걸린 적) 중 가장 가까운 적 옆에 나타나고, 없으면 가장 가까운 적 옆에 나타나 원형 판정으로 친다.
/// 맞은 적은 피해 → 다른 반응형 전부 터짐 → 이 소환수의 상태이상 부여 순서로 처리된다(CharacterHealth).
/// 이 소환수의 상태이상은 따로 두지 않고 소환수 단위 상태이상(MainMinionDataSO.ReactionStatus)을 쓴다.
/// </summary>
[System.Serializable]
public class MinionEntryStrike
{
    [Tooltip("진입 일격 피해 = 플레이어 공격력 x 이 값. 0 이면 진입 일격을 내지 않는다(터짐·부여도 없음).")]
    [Min(0f)] public float damageMultiplier = 1f;

    [Tooltip("진입 일격 원형 판정의 반지름(유닛). 들어오는 소환수가 고른 적을 중심으로 친다.")]
    [Min(0.1f)] public float radius = 2.5f;

    [Tooltip("맞은 적을 잠깐 멈추게 할지(경직).")]
    public bool causesHitstun = true;

    [Tooltip("진입 일격 전용 히트박스 프리팹(원형 전제). 비우면 Player Melee.prefab 의 MeleeDodgeController 'Origin Hit Box Prefab'을 쓴다.")]
    public BaseHitBox hitBoxPrefab;

    /// <summary>진입 일격을 내는가.</summary>
    public bool DealsDamage => damageMultiplier > 0f && radius > 0f;
}
