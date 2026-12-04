using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DebuffIcon : MonoBehaviour
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0.01f), Tooltip("상태이상 아이콘을 표시할 때 적용하는 크기 배율입니다.")]
    private float triggeredScale = 1.2f;
    [SerializeField, Tooltip("아이콘의 빨간 외곽선 두께입니다. X와 Y는 UI 픽셀 단위입니다.")]
    private Vector2 triggeredOutlineDistance = new Vector2(4f, -4f);
    [SerializeField, ColorUsage(true), Tooltip("상태이상이 활성화되었을 때 아이콘에 표시할 외곽선 색입니다.")]
    private Color triggeredOutlineColor = Color.red;

    [Header("반응형 강조 (26/12/04)")]
    [SerializeField, ColorUsage(true), Tooltip("반응형 상태이상(출혈·취약)이 스택 상한에 닿았을 때 외곽선 색입니다.")]
    private Color stackMaxOutlineColor = new Color(1f, 0.85f, 0.2f, 1f);
    [SerializeField, ColorUsage(true), Tooltip("교대 준비 중 들어올 소환수가 이 상태이상을 터뜨릴 수 있을 때 깜빡이는 외곽선 색입니다.")]
    private Color burstTargetOutlineColor = Color.white;
    [SerializeField, Min(0f), Tooltip("교대 예고 깜빡임 속도(초당 횟수)입니다.")]
    private float burstPulseRate = 3f;
    [SerializeField, Min(0f), Tooltip("교대 예고 깜빡임의 크기 변화(배율)입니다. 0.15면 ±15%입니다.")]
    private float burstPulseScale = 0.15f;

    [SerializeField] Image iconImage;
    [SerializeField] TextMeshProUGUI stackText;

    public void Initialize(Sprite sprite, int initialStack)
    {
        iconImage.sprite = sprite;
        _stackMax = _burstTarget = false;
        UpdateStack(initialStack);
        // 상태이상 효과는 적용 즉시 시작되므로 풀에서 꺼낸 아이콘도 발동 상태로 표시한다.
        SetTriggeredState(true);
    }

    // 숫자(스택)만 갱신할 때 호출
    public void UpdateStack(int amount)
    {
        if (amount > 1)
        {
            stackText.gameObject.SetActive(true);
            stackText.text = amount.ToString();
        }
        else
        {
            stackText.gameObject.SetActive(false);
        }
    }

    private bool _stackMax, _burstTarget;

    /// <summary>반응형 강조. stackMax = 상한 스택(빛남), burstTarget = 교대하면 터짐(깜빡임). 둘 다 false 면 기본 발동 표시로 돌아간다.</summary>
    public void SetEmphasis(bool stackMax, bool burstTarget)
    {
        if (_stackMax == stackMax && _burstTarget == burstTarget) return;
        _stackMax = stackMax; _burstTarget = burstTarget;
        SetTriggeredState(true);
        if (!stackMax && !burstTarget) return;
        var outline = GetComponent<Outline>();
        outline.effectColor = burstTarget ? burstTargetOutlineColor : stackMaxOutlineColor;
    }

    private void Update()
    {
        if (!_burstTarget) return;
        float s = triggeredScale * (1f + burstPulseScale * Mathf.Sin(Time.unscaledTime * burstPulseRate * Mathf.PI * 2f));
        transform.localScale = Vector3.one * s;
    }

    public void SetTriggeredState(bool isTriggered)
    {
        var outline = GetComponent<Outline>();
        if (outline == null)
        {
            outline = gameObject.AddComponent<Outline>();
        }
        
        if (isTriggered)
        {
            outline.enabled = true;
            outline.effectColor = triggeredOutlineColor;
            outline.effectDistance = triggeredOutlineDistance; // 두꺼운 빨간 테두리
            
            // 발동된 디버프는 크기도 20% 키워서 강조
            transform.localScale = Vector3.one * triggeredScale;
            
            // 색상을 약간 더 눈에 띄게 (필요시)
            iconImage.color = Color.white;
        }
        else
        {
            outline.enabled = true;
            outline.effectColor = Color.black; // 스택 중일 때는 얇은 검은 테두리
            outline.effectDistance = new Vector2(1, -1);
            
            // 원래 크기 유지
            transform.localScale = Vector3.one;
            
            // 스택 중일 때는 사아아알짝 어둡게 (발동 전 상태 강조)
            iconImage.color = new Color(0.8f, 0.8f, 0.8f, 1f);
        }
    }
}
