using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 등급별 목록. 소환수 목록은 GrowthRegistrySO.minionDatas가 맡는다.
/// </summary>
[CreateAssetMenu(fileName = "MinionRegistry", menuName = "Necromancer/Registry/MinionRegistry")]
public class MinionRegistrySO : ScriptableObject
{
    [Header("일반 적 목록")]
    public List<EnemyMinionDataSO> enemyMinionData;

    [Header("엘리트 목록")]
    public List<EnemyMinionDataSO> eliteMinionData; // 엘리트 전용 데이터 목록

    [Header("보스 목록")]
    public List<EnemyMinionDataSO> bossMinionData; // 보스 전용 데이터 목록
}
