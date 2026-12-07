using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>상점 창의 상품 카드 한 장.</summary>
public class ShopPopupSlot : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descText;
    [SerializeField] private ScrollRect descriptionScroll;
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private Button buyButton;
    [SerializeField] private TextMeshProUGUI buyLabel;
    [SerializeField] private CanvasGroup canvasGroup;

    private ShopOffer _offer;
    private ShopPopupUI _owner;
    private Coroutine _shake;

    // ─── 공개 API ────────────────────────────────────────────────────
    /// <summary>카드에 상품 정보를 채우고 구매 버튼을 연결한다.</summary>
    public void Setup(ShopOffer offer, ShopPopupUI owner)
    {
        _offer = offer;
        _owner = owner;

        if (icon != null)
        {
            icon.sprite = offer.Icon;
            icon.enabled = icon.sprite != null;
        }
        LiftForMissingIcon(icon == null || !icon.enabled);
        if (nameText != null) nameText.text = offer.GetTitle();
        if (descText != null) descText.text = offer.GetDescription();
        SmoothWheelScroll.Attach(descriptionScroll);
        if (descriptionScroll != null) descriptionScroll.verticalNormalizedPosition = 1f;
        if (priceText != null) priceText.text = offer.priceText ?? $"{offer.Price:N0} G";

        if (buyButton != null)
        {
            buyButton.onClick.RemoveAllListeners();
            buyButton.onClick.AddListener(() => _owner.Purchase(this, _offer));
        }
    }

    /// <summary>판매 완료 / 구매 가능 / 골드 부족 상태를 표시한다.</summary>
    public void Refresh(int gold)
    {
        if (_offer == null) return;

        if (_offer.Purchased || _offer.locked)
        {
            if (priceText != null) priceText.color = ShopPopupUI.SoldColor;
            if (buyButton != null) buyButton.interactable = false;
            if (buyLabel != null) buyLabel.text = _offer.locked ? _offer.lockedText ?? "선택 불가" : "판매 완료";
            if (canvasGroup != null) canvasGroup.alpha = 0.5f;
            return;
        }

        bool affordable = gold >= _offer.Price;
        if (priceText != null) priceText.color = affordable ? ShopPopupUI.GoldColor : ShopPopupUI.PoorColor;
        // 골드가 모자라도 버튼은 눌리게 둔다 — 눌렀을 때 '구매 실패' 소리와 흔들림으로 알려준다.
        if (buyButton != null) buyButton.interactable = true;
        if (buyLabel != null) buyLabel.text = affordable ? _offer.buyText ?? "구매" : _offer.poorText ?? "골드 부족";
        if (canvasGroup != null) canvasGroup.alpha = 1f;
    }

    /// <summary>구매 실패 시 카드 내용을 살짝 흔든다.</summary>
    public void PlayFail()
    {
        if (!isActiveAndEnabled || canvasGroup == null) return;
        if (_shake != null) StopCoroutine(_shake);
        _shake = StartCoroutine(Shake((RectTransform)canvasGroup.transform));
    }

    // 흔들리는 중에 상점이 닫히면 Unity가 코루틴만 멈추고 내용은 최대 8px 비켜 선 채 남는다. 다음에 열 때 제자리에서 보이게 되돌린다.
    private void OnDisable()
    {
        if (_shake == null) return;
        _shake = null;
        ((RectTransform)canvasGroup.transform).anchoredPosition = Vector2.zero;
    }

    /// <summary>
    /// 카드 폭을 정하고 안쪽 글 상자를 짝수 여백으로 맞춘다(홀수 여백이면 가운데 정렬 글자가 반 픽셀에 걸린다).
    /// 넓은 카드는 설명 8px(Galmuri7) → 10px(Galmuri9), 이름 10px → 12px(Galmuri11). 한글은 7px 격자에서 받침·모음이 뭉개진다.
    /// </summary>
    internal void ApplyWidth(int width)
    {
        CacheLayout();
        var rt = (RectTransform)transform;
        rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
        float inner = width - 8;
        if (nameText != null) SetWidth(nameText.rectTransform, inner);
        if (priceText != null) SetWidth(priceText.rectTransform, inner);
        if (descriptionScroll != null) SetWidth((RectTransform)descriptionScroll.transform, inner);
        if (buyButton != null) SetWidth((RectTransform)buyButton.transform, Mathf.Min(inner - 10, 96));

        bool wide = width >= WideCardWidth;
        if (nameText != null) PixelText.Configure(nameText, wide ? 12 : 10);
        if (descText != null) PixelText.Configure(descText, wide ? 10 : 8);
    }

    // ─── 내부 전용 ───────────────────────────────────────────────────
    private const int WideCardWidth = 120;
    private bool _layoutCached;
    private float _nameY, _descY, _descHeight, _iconSpace;

    // 프리팹 배치를 한 번 기억해 둔다(아이콘 유무에 따라 되돌리기 위해).
    private void CacheLayout()
    {
        if (_layoutCached) return;
        _layoutCached = true;
        if (nameText != null) _nameY = nameText.rectTransform.anchoredPosition.y;
        if (descriptionScroll != null)
        {
            var d = (RectTransform)descriptionScroll.transform;
            _descY = d.anchoredPosition.y;
            _descHeight = d.sizeDelta.y;
        }
        // 아이콘 자리 = 아이콘 위 여백 + 높이 + 이름까지 틈. 이름을 아이콘 위 여백 자리로 올린다.
        if (icon != null) _iconSpace = Mathf.Max(0f, -_nameY + icon.rectTransform.anchoredPosition.y);
    }

    // 아이콘이 없는 카드(요리사 메뉴 등)는 빈 아이콘 자리만큼 이름·설명을 올리고 설명 칸을 늘린다.
    private void LiftForMissingIcon(bool missing)
    {
        CacheLayout();
        float lift = missing ? _iconSpace : 0f;
        if (nameText != null) { var n = nameText.rectTransform; n.anchoredPosition = new Vector2(n.anchoredPosition.x, _nameY + lift); }
        if (descriptionScroll != null)
        {
            var d = (RectTransform)descriptionScroll.transform;
            d.anchoredPosition = new Vector2(d.anchoredPosition.x, _descY + lift);
            d.sizeDelta = new Vector2(d.sizeDelta.x, _descHeight + lift);
        }
    }

    private static void SetWidth(RectTransform rt, float width) => rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);

    // 레이아웃 그룹이 카드 위치를 잡으므로 카드 자체 대신 안쪽 Content 를 흔든다.
    private IEnumerator Shake(RectTransform rt)
    {
        float t = 0f;
        while (t < 0.25f)
        {
            t += Time.unscaledDeltaTime;
            rt.anchoredPosition = new Vector2(Mathf.Sin(t * 80f) * 8f * (1f - t / 0.25f), 0f);
            yield return null;
        }
        rt.anchoredPosition = Vector2.zero;
        _shake = null;
    }
}
