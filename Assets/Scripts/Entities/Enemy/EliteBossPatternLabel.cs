using UnityEngine;
using TMPro;

/// <summary>
/// 엘리트·보스 머리 위에 현재 사용 중인 공격/패턴 이름을 한글로 표시하는 라벨입니다.
/// 프리팹에 두지 않고 코드에서만 만든다(Create). EliteChargerAIPatternSO와 BoneMasterController가
/// 각 행동을 시작/종료할 때 SetText()/Clear()를 호출해 갱신합니다.
/// </summary>
public class EliteBossPatternLabel : MonoBehaviour
{
    private TextMeshPro _text;

    /// <summary>
    /// parent 아래 offset(로컬) 자리에 라벨을 만든다. 부모 스케일을 상쇄해 글자 크기가 몸 크기와 무관하게 같다.
    /// </summary>
    public static EliteBossPatternLabel Create(Transform parent, Vector3 offset)
    {
        var labelObj = new GameObject("PatternLabel");
        labelObj.transform.SetParent(parent, false);
        labelObj.transform.localPosition = offset;

        Vector3 lossy = parent.lossyScale;
        float invX = lossy.x != 0f ? 1f / lossy.x : 1f;
        float invY = lossy.y != 0f ? 1f / lossy.y : 1f;
        labelObj.transform.localScale = new Vector3(invX, invY, 1f);

        return labelObj.AddComponent<EliteBossPatternLabel>();
    }

    private void Awake()
    {
        _text = GetComponent<TextMeshPro>();
        if (_text == null) _text = gameObject.AddComponent<TextMeshPro>();

        _text.alignment = TextAlignmentOptions.Center;
        PixelText.Configure(_text, 12, bold: true);
        _text.color = Color.white;
        _text.sortingOrder = 200;
        _text.text = string.Empty;
    }

    /// <summary>텍스트와 색상을 함께 갱신한다. color가 null이면 색은 바꾸지 않는다.</summary>
    public void SetText(string koreanLabel, Color? color = null)
    {
        if (_text == null) return;
        _text.text = koreanLabel;
        if (color.HasValue) _text.color = color.Value;
    }

    public void Clear()
    {
        if (_text == null) return;
        _text.text = string.Empty;
    }
}
