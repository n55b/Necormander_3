using UnityEngine;

/// <summary>
/// 인스펙터에 한글 이름으로 보이게 하는 표시용 속성.
/// min/max 를 넣으면 슬라이더로 그려진다(float/int). 제작실 칸도 같은 범위를 쓴다(ProjectParameters.Range).
/// 실제 그리기는 Editor/KoLabelDrawer.cs 가 한다.
/// </summary>
public class KoLabelAttribute : PropertyAttribute
{
    public readonly string label;
    public readonly float min, max;
    public readonly bool hasMax;

    public KoLabelAttribute(string label) { this.label = label; }

    public KoLabelAttribute(string label, float min, float max)
    {
        this.label = label; this.min = min; this.max = max; hasMax = true;
    }
}
