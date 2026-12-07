using UnityEngine;

/// <summary>유닛 머리 위 상태이상 아이콘 표시. CharacterStatus 가 직접 부른다(플레이어용 빈 터미널과 추상 바탕은 C-051로 퇴역).</summary>
public class EnemyDebuffTerminal : MonoBehaviour
{
    [SerializeField] DebuffDataSO debuffData; // 도감 하나 등록
    [SerializeField] Panel_Debuff debuffUI;

    // 표시만 숨긴다. 은신 중에도 상태이상 만료/스택 갱신은 계속 반영한다.
    public void SetVisible(bool visible)
    {
        if (debuffUI != null) debuffUI.gameObject.SetActive(visible);
    }

    public void UpdateUI(StatusType type, float value)
    {
        // 도감에서 이미지 찾아서 UI에 넘겨줌
        Sprite _sprite = debuffData.GetSprite(type);
        debuffUI.AddDebuff(type, _sprite, (int)value);
    }

    public void RemoveIcon(StatusType type)
    {
        debuffUI.RemoveDebuff(type);
    }

    public void RemoveAll()
    {
        debuffUI.ClearAllDebuffs();
    }
}
