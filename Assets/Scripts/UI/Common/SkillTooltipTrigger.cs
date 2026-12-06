using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Generic hover tooltip trigger for UI icons (skill slots, minion slots, etc).
/// Prefab-authored title/description or SetData() can provide the content.
/// Shows CommonTooltipUI.Instance on hover, hides on exit.
/// </summary>
public class SkillTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private string title;
    [SerializeField, TextArea] private string description;

    /// <summary>Call whenever the skill/minion bound to this icon changes.</summary>
    public void SetData(string title, string description)
    {
        this.title = title;
        this.description = description;
    }

    public void Clear()
    {
        title = null;
        description = null;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if ((string.IsNullOrEmpty(title) && string.IsNullOrEmpty(description)) || CommonTooltipUI.Instance == null) return;
        CommonTooltipUI.Instance.Show(new TooltipData(title, description), this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (CommonTooltipUI.Instance != null)
            CommonTooltipUI.Instance.Hide(this);
    }

    private void OnDisable()
    {
        // 이 아이콘이 띄운 툴팁만 닫는다. 꺼지는 다른 아이콘이 키워드 툴팁을 닫지 않게 한다(X24-16).
        if (CommonTooltipUI.Instance != null)
            CommonTooltipUI.Instance.Hide(this);
    }
}
