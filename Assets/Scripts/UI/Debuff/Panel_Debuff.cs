using System.Collections.Generic;
using UnityEngine;

public class Panel_Debuff : MonoBehaviour
{
    // 현재 이 유닛에게 떠 있는 아이콘들 (중복 방지용)
    private Dictionary<StatusType, DebuffIcon> activeIcons = new Dictionary<StatusType, DebuffIcon>();
    private readonly Dictionary<StatusType, int> stacks = new Dictionary<StatusType, int>();

    // 반응형(출혈·취약)이 상한 스택이면 금색 외곽선(26/12/04 회의 '10이면 빛남'). 교대 예고는 적 아이콘이 아니라 스왑 게이지 테두리가 맡는다.
    private void RefreshEmphasis(StatusType type, DebuffIcon icon)
    {
        if (icon == null) return;
        int count = stacks.TryGetValue(type, out var n) ? n : 0;
        icon.SetStackMax(StatusRules.IsReactive(type) && count >= StatusRules.REACTIVE_STACK_CAP);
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
            icon.SetStackMax(false);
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
