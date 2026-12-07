using UnityEngine;

/// <summary>
/// 옛 세이브에만 남은 보물 데이터. 능력치에 영향이 없고 세이브 무손실 왕복을 위해 남긴다(사용자 결정 2026-12-07, 감사 6.3 #2).
/// </summary>
[CreateAssetMenu(fileName = "NewTreasure", menuName = "Necromancer/Growth/Treasure")]
public class TreasureSO : GrowthItemSO
{
    public TreasureEffectType effectType;
    public float valuePerStack;
}

public enum TreasureEffectType
{
    [UnityEngine.InspectorName("전체 소환수 능력치")] GlobalMinionStats, // 옛 효과 종류. 2026-12-07부터 게임 코드가 읽지 않고 에셋 직렬화 때문에 남긴다
    // GlobalThrowEffect 는 투척 철거와 함께 삭제됨
}
