using System.Collections.Generic;
using UnityEngine;

/// <summary>소환수 형태별 선호 음식(회의록 결정 8). 지금은 해골 전사 계열만 정의한다(다른 계열은 확정 후).</summary>
[CreateAssetMenu(fileName = "MinionFoodPreferences", menuName = "Necromancer/식당/선호 음식")]
public sealed class MinionFoodPreferenceSO : ScriptableObject
{
    [Tooltip("형태 하나 = 한 줄. 같은 형태를 두 번 넣으면 첫 줄만 쓴다.")]
    public List<MinionFoodPreference> preferences = new List<MinionFoodPreference>();

    public MinionFoodPreference Find(MainMinionDataSO minion)
    {
        if (minion == null || preferences == null) return null;
        foreach (var p in preferences) if (p != null && p.minion == minion) return p;
        return null;
    }

    private void OnValidate() => ProjectParameters.IssueKeys(this, preferences);
}
