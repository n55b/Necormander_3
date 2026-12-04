using System.Collections.Generic;
using UnityEngine;

public class Panel_Debuff : MonoBehaviour
{
    // 현재 이 유닛에게 떠 있는 아이콘들 (중복 방지용)
    private Dictionary<StatusType, DebuffIcon> activeIcons = new Dictionary<StatusType, DebuffIcon>();
    private readonly Dictionary<StatusType, int> stacks = new Dictionary<StatusType, int>();
    // 교대 진입 일격 예고: 켜져 있으면 burstIncoming 과 다른 반응형 아이콘을 강조한다.
    private bool burstHighlight;
    private StatusType burstIncoming = StatusType.None;

    /// <summary>교대 준비 + 반경 안일 때 들어올 소환수가 터뜨릴 반응형 아이콘을 강조한다(PlayerStateUI 가 켜고 끈다).</summary>
    public void SetBurstHighlight(StatusType incoming, bool on)
    {
        if (burstHighlight == on && burstIncoming == incoming) return;
        burstHighlight = on; burstIncoming = incoming;
        foreach (var pair in activeIcons) RefreshEmphasis(pair.Key, pair.Value);
    }

    // 반응형: 상한 스택이면 빛남, 교대 예고 대상이면 깜빡임.
    private void RefreshEmphasis(StatusType type, DebuffIcon icon)
    {
        if (icon == null) return;
        bool reactive = StatusRules.IsReactive(type);
        int count = stacks.TryGetValue(type, out var n) ? n : 0;
        icon.SetEmphasis(reactive && count >= StatusRules.REACTIVE_STACK_CAP,
            reactive && burstHighlight && burstIncoming != StatusType.None && type != burstIncoming);
    }

    /// <summary>
    /// stack 이 1 이하면 숫자를 안 띄운다(DebuffIcon.UpdateStack 참조).
    /// 스택 개념이 없는 상태이상은 0 을 넘기면 아이콘만 뜬다.
    /// </summary>
    public void AddDebuff(StatusType type, Sprite sprite, int stack)
    {
        // 평타 경직은 효과를 유지하되 머리 위 아이콘만 생략한다.
        if (type == StatusType.Hitstun) return;

        stacks[type] = stack;
        if (activeIcons.TryGetValue(type, out DebuffIcon existingIcon))
        {
            existingIcon.UpdateStack(stack);
        }
        else
        {
            DebuffIcon newIcon = DebuffPool.Instance.Pop();
            newIcon.transform.SetParent(this.transform, false);
            newIcon.Initialize(sprite, stack);
            activeIcons.Add(type, newIcon);
            existingIcon = newIcon;
        }
        RefreshEmphasis(type, existingIcon);
    }

    // 디버프가 해제될 때 호출
    public void RemoveDebuff(StatusType type)
    {
        if (activeIcons.TryGetValue(type, out DebuffIcon icon))
        {
            icon.SetEmphasis(false, false);
            DebuffPool.Instance.Push(icon); // 풀로 반납
            activeIcons.Remove(type);
            stacks.Remove(type);
        }
    }

    public void ClearAllDebuffs()
    {
        List<StatusType> keys = new List<StatusType>(activeIcons.Keys);
        foreach (var type in keys) RemoveDebuff(type);
        activeIcons.Clear();
    }
}
