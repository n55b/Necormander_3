using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Localization;

/// <summary>
/// 개별 보상 카드를 관리하는 클래스입니다.
/// 보상 후보의 아이콘, 이름, 설명을 표시하고 클릭 시 부모 UI에 알립니다.
/// </summary>
public class RewardCard : MonoBehaviour
{
    [Header("UI 연결")]
    [SerializeField] private Image iconImage;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descText;
    [Tooltip("긴 설명을 스크롤하는 카드에서만 연결. 비어 있으면 기존 고정 설명을 사용합니다.")]
    [SerializeField] private ScrollRect descriptionScroll;

    [Header("키워드 하위 설명")]
    [Tooltip("설명에 포함된 키워드(예: 취약)에 밑줄 링크를 겁니다. 호버 툴팁은 설명 글자의 KeywordTooltipController가 띄웁니다. 같은 사전을 연결하세요.")]
    [SerializeField] private AstroNuts.Localization.KeywordDictionary keywordDictionary;
    
    // 카드 자체에 Button 컴포넌트가 있는 경우를 위해 캐싱
    private Button _cardButton;
    private UISparkBurst revealSparks;
    private int _myIndex;
    private RewardSelectionUI _parentUI;
    private LocalizedString boundName, boundDescription;
    private readonly LocalizedString equippedLabel = new("UI Text Table", "Choice_Equipped");
    private string title, equipped;
    private bool markEquipped;

    private void Awake()
    {
        _parentUI = GetComponentInParent<RewardSelectionUI>();
        SmoothWheelScroll.Attach(descriptionScroll);
        EnsureButtonLink();
    }

    private void EnsureButtonLink()
    {
        if (_cardButton == null) _cardButton = GetComponent<Button>();
        
        if (_cardButton != null)
        {
            _cardButton.onClick.RemoveListener(Pick);
            _cardButton.onClick.AddListener(Pick);
        }
        else
        {
            Debug.LogError($"[RewardCard] {gameObject.name}: Button 컴포넌트가 오브젝트에 없습니다!");
        }
    }
    private void Pick() { if (_parentUI != null) _parentUI.OnCardClicked(_myIndex); }

    /// <summary>
    /// 전달받은 보상 데이터를 기반으로 카드의 내용을 갱신합니다.
    /// </summary>
    public void Setup(RewardCandidate candidate, int index)
    {
        _myIndex = index;
        if (iconImage != null) UISparkBurst.Play(ref revealSparks, iconImage.rectTransform);
        EnsureButtonLink();
        
        UnbindStrings();
        equipped = null;
        SetName(candidate.displayData.itemName);
        SetDescription(candidate.displayData.description);
        boundName = candidate.displayData.localizedItemName;
        boundDescription = candidate.displayData.localizedDescription;
        markEquipped = candidate.equipped;
        if (isActiveAndEnabled) BindStrings();
        
        if (iconImage != null)
        {
            iconImage.sprite = candidate.displayData.icon;
            iconImage.gameObject.SetActive(candidate.displayData.icon != null);
        }

        if (_cardButton != null)
        {
            // 데이터가 없는 선택 카드도 클릭할 수 있게 유지한다.
            // '없음'을 클릭했을 때 다음 보상으로 넘어가거나 UI가 닫힐 수 있도록 합니다.
            _cardButton.interactable = true;
        }
    }

    private void SetName(string value)
    {
        title = value;
        if (nameText != null) nameText.text = string.IsNullOrEmpty(equipped) ? title : $"{title} · {equipped}";
    }

    private void SetEquipped(string value) { equipped = value; SetName(title); }

    private void OnEnable() => BindStrings();
    private void BindStrings()
    {
        if (boundName != null && !boundName.IsEmpty) boundName.StringChanged += SetName;
        if (boundDescription != null && !boundDescription.IsEmpty) boundDescription.StringChanged += SetDescription;
        if (markEquipped) equippedLabel.StringChanged += SetEquipped;
    }

    private void UnbindStrings()
    {
        if (boundName != null) boundName.StringChanged -= SetName;
        if (boundDescription != null) boundDescription.StringChanged -= SetDescription;
        equippedLabel.StringChanged -= SetEquipped;
    }

    private void SetDescription(string text)
    {
        if (descText == null) return;
        descText.text = ApplyKeywordHighlighting(text);
        if (descriptionScroll == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(descriptionScroll.content);
        descriptionScroll.StopMovement();
        descriptionScroll.verticalNormalizedPosition = 1f;
    }

    /// <summary>
    /// 설명 텍스트 안에서 키워드 사전에 등록된 단어를 찾아 밑줄 + 사전 색상(badgeColor)의 TMP 링크 태그로 감쌉니다.
    /// 호버 툴팁은 설명 글자에 붙은 KeywordTooltipController가 맡는다(X24-13). 카드가 매 프레임 마우스를 보지 않는다.
    /// </summary>
    private string ApplyKeywordHighlighting(string text)
    {
        return AstroNuts.Localization.KeywordHighlighter.ApplyTags(text, keywordDictionary);
    }

    // 툴팁은 설명 글자의 KeywordTooltipController.OnDisable이 자기 것일 때만 닫는다.
    private void OnDisable() => UnbindStrings();
}
