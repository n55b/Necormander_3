using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System.Collections.Generic;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;

/// <summary>
/// 툴팁에 표시될 공통 데이터 구조입니다.
/// </summary>
public struct TooltipData
{
    public string title;
    public string type;
    public string description;
    public List<string> effects;
    public string footer;
    public Color titleColor;

    public LocalizedString localizedTitle;
    public LocalizedString localizedDescription;

    public TooltipData(string title, string description)
    {
        this.title = title;
        this.description = description;
        this.type = "";
        this.effects = new List<string>();
        this.footer = "";
        this.titleColor = Color.white;
        this.localizedTitle = null;
        this.localizedDescription = null;
    }
}

/// <summary>
/// 미니언, 능력, 보석 등 모든 게임 요소를 위한 범용 툴팁 UI입니다.
/// </summary>
public class CommonTooltipUI : Singleton<CommonTooltipUI>
{

    [Header("UI 연결")]
    [SerializeField] private RectTransform tooltipPanel;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI typeText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private TextMeshProUGUI effectsText;
    [SerializeField] private TextMeshProUGUI footerText;

    [Header("키워드 하위 설명")]
    [SerializeField] private AstroNuts.Localization.KeywordDictionary keywordDictionary; // 사전 연결

    [Header("설정")]
    [SerializeField] private Vector2 offset = new Vector2(15, -15);

    private Canvas _canvas;
    // 지금 툴팁을 띄운 호출자(X24-16). 다른 아이콘이 꺼지거나 포인터가 나가도 남의 툴팁은 닫지 않는다.
    private Object _owner;
    // 마지막으로 배치한 마우스(실제 화면 좌표)와 패널 크기(X24-17). 둘 다 그대로면 다시 계산하지 않는다.
    private Vector2 _placedMouse;
    private Vector2 _placedSize;
    private bool _placed;

    protected override void OnAwake()
    {
        var canvas = GetComponentInParent<Canvas>();
        _canvas = canvas != null ? canvas.rootCanvas : null;

        var canvasGroup = tooltipPanel.GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = tooltipPanel.gameObject.AddComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        tooltipPanel.pivot = new Vector2(0, 1);

        tooltipPanel.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (tooltipPanel.gameObject.activeSelf)
        {
            UpdatePosition();
        }
    }

    /// <param name="owner">띄운 쪽. Hide(owner)는 이 호출자일 때만 닫는다. 비우면 누구의 Hide(owner)로도 닫히지 않는다.</param>
    public void Show(TooltipData data, Object owner = null)
    {
        _owner = owner;
        _placed = false;
        // 다른 UI(보상 카드 등)가 나중에 활성화되면서 툴팁보다 앞쪽 sibling으로 그려져
        // 툴팁이 그 뒤에 가려지는 문제를 방지하기 위해, 표시할 때마다 항상 맨 앞으로 올립니다.
        transform.SetAsLastSibling();

        if (titleText != null)
        {
            if (data.localizedTitle != null && !data.localizedTitle.IsEmpty)
            {
                var locEvent = titleText.GetComponent<LocalizeStringEvent>();
                if (locEvent == null)
                {
                    locEvent = titleText.gameObject.AddComponent<LocalizeStringEvent>();
                    locEvent.OnUpdateString.AddListener((s) => titleText.text = s);
                }
                locEvent.StringReference = data.localizedTitle;
            }
            else
            {
                var locEvent = titleText.GetComponent<LocalizeStringEvent>();
                if (locEvent != null) locEvent.StringReference = null;
                titleText.text = data.title;
            }
            // titleColor의 알파값이 0으로 넘어오는 경우(데이터 실수 등)에도 타이틀이
            // 항상 보이도록 알파를 강제로 1로 고정합니다.
            Color safeTitleColor = data.titleColor;
            safeTitleColor.a = 1f;
            titleText.color = safeTitleColor;
        }

        if (typeText != null)
        {
            typeText.text = data.type;
            typeText.gameObject.SetActive(!string.IsNullOrEmpty(data.type));
        }

        if (descriptionText != null)
        {
            if (data.localizedDescription != null && !data.localizedDescription.IsEmpty)
            {
                var locEvent = descriptionText.GetComponent<LocalizeStringEvent>();
                if (locEvent == null)
                {
                    locEvent = descriptionText.gameObject.AddComponent<LocalizeStringEvent>();
                    locEvent.OnUpdateString.AddListener((s) => descriptionText.text = s);
                }
                locEvent.StringReference = data.localizedDescription;
            }
            else
            {
                var locEvent = descriptionText.GetComponent<LocalizeStringEvent>();
                if (locEvent != null) locEvent.StringReference = null;
                descriptionText.text = data.description;
                // 평문 설명(스킬 아이콘 등) 아래에 처음 나오는 키워드 하나의 설명을 붙인다(X24 D2).
                // 하이라이터와 같은 단어 경계 규칙과 사전 색을 쓴다. 지역화 경로는 키워드 툴팁 자신이라 붙이지 않는다.
                var entry = AstroNuts.Localization.KeywordHighlighter.FirstKeyword(data.description, keywordDictionary);
                if (entry != null)
                    descriptionText.text += $"\n\n<color=#{ColorUtility.ToHtmlStringRGB(entry.badgeColor)}>[{entry.displayName.GetLocalizedString()}]</color>\n{entry.description.GetLocalizedString()}";
            }
        }

        if (data.effects != null && data.effects.Count > 0)
        {
            effectsText.text = string.Join("\n", data.effects);
            effectsText.gameObject.SetActive(true);
        }
        else
        {
            effectsText.gameObject.SetActive(false);
        }

        if (!string.IsNullOrEmpty(data.footer))
        {
            footerText.text = data.footer;
            footerText.gameObject.SetActive(true);
        }
        else
        {
            footerText.gameObject.SetActive(false);
        }

        UIOpenMotion.SetVisible(tooltipPanel.gameObject, true);
        LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipPanel);
        UpdatePosition();
    }

    /// <summary>누가 띄웠든 닫는다. 창 전환(주머니·능력치·소환수 선택)이 일부러 쓴다.</summary>
    public void Hide()
    {
        _owner = null;
        if (tooltipPanel != null)
            UIOpenMotion.SetVisible(tooltipPanel.gameObject, false);
    }

    /// <summary>owner가 띄운 툴팁일 때만 닫는다. 아이콘·키워드의 포인터 나감과 비활성화가 쓴다.</summary>
    public void Hide(Object owner)
    {
        if (owner != null && owner == _owner) Hide();
    }

    internal bool IsShownBy(Object owner) =>
        owner != null && owner == _owner && tooltipPanel != null && UIOpenMotion.IsShown(tooltipPanel.gameObject);

    private void UpdatePosition()
    {
        if (_canvas == null || tooltipPanel == null) return;
        // 마우스가 없으면(배치·패드만) 마지막 자리에 둔다. 가상 장치도 Input System 마우스로 들어온다(X04-3).
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return;
        Vector2 screen = mouse.position.ReadValue();
        Vector2 size = tooltipPanel.rect.size;
        // ponytail: 마우스가 멈춘 채 창 크기만 바뀌면 마우스가 움직일 때까지 옛 자리에 있다. 보이면 Screen 크기를 키에 더한다.
        if (_placed && screen == _placedMouse && size == _placedSize) return;
        _placed = true;
        _placedMouse = screen;
        _placedSize = size;
        var canvasRect = (RectTransform)_canvas.rootCanvas.transform;
        var mousePos = PixelViewport.ScreenToGamePoint(screen);
        if (!PixelViewport.TryGamePointToCanvas(mousePos, _canvas, canvasRect, out var localPos)) return;

        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(canvasRect, tooltipPanel);
        var currentPivot = canvasRect.InverseTransformPoint(tooltipPanel.position);
        Vector2 min = bounds.min - currentPivot;
        Vector2 max = bounds.max - currentPivot;
        var viewport = canvasRect.rect;
        Vector2 finalPos = localPos + offset;
        if (finalPos.x + max.x > viewport.xMax) finalPos.x = localPos.x - offset.x - max.x;
        if (finalPos.y + min.y < viewport.yMin) finalPos.y = localPos.y + Mathf.Abs(offset.y) - min.y;
        finalPos.x = Mathf.Max(viewport.xMin - min.x, Mathf.Min(finalPos.x, viewport.xMax - max.x));
        finalPos.y = Mathf.Max(viewport.yMin - min.y, Mathf.Min(finalPos.y, viewport.yMax - max.y));
        tooltipPanel.position = canvasRect.TransformPoint(new Vector3(finalPos.x, finalPos.y, currentPivot.z));
    }
}
