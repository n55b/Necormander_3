using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 상점 창. 판매자(IShopVendor: 상점 주인 ShopNPC, 야전식당 요리사, 마을 요리사)에게 F 로 말을 걸면 열린다. 카드 + 잔액을 보여준다.
/// UIPopUpManager 의 Window 레이어로 열려서 ESC 로 닫히고, 열려 있는 동안 게임플레이 입력이 막힌다.
/// CanvasCameraBinder가 상점 캔버스를 게임 프레임에 연결한다. CanvasScaler는 저작 좌표를 논리 해상도에 맞춘다.
/// 프리팹: Resources/UI/ShopPopupUI.prefab (손으로 꾸민 프리팹 — 직접 편집한다)
/// </summary>
public class ShopPopupUI : MonoBehaviour
{
    private const string ResourcePath = "UI/ShopPopupUI";
    private const string UIName = "Shop";

    private static ShopPopupUI _instance;

    [SerializeField] private GameObject panel;
    [SerializeField] private TextMeshProUGUI goldText;
    [SerializeField] private Button closeButton;
    [SerializeField] private RectTransform slotContainer;
    [SerializeField] private ShopPopupSlot slotTemplate;
    [SerializeField] private GameObject emptyLabel;

    public static readonly Color GoldColor = new Color(1f, 0.82f, 0.25f, 1f);
    public static readonly Color PoorColor = new Color(0.95f, 0.35f, 0.35f, 1f);
    public static readonly Color SoldColor = new Color(0.55f, 0.55f, 0.55f, 1f);

    private readonly List<ShopPopupSlot> _slots = new List<ShopPopupSlot>();
    private IShopVendor _vendor;
    private TMP_Text _titleText;   // Window/Title. 판매자가 제목을 주면 바꾸고, 아니면 프리팹 제목
    private string _defaultTitle;
    private int _shownGold = int.MinValue;
    private int _openedFrame = -1;
    private int _closedFrame = -1;
    private int _minCardWidth = 88;          // 프리팹 카드 폭(Awake에서 읽음)
    private const int MaxCardWidth = 150;    // 카드가 적을 때 넓히는 한계

    // ─── 공개 API ────────────────────────────────────────────────────
    public static bool IsOpen => _instance != null && UIOpenMotion.IsShown(_instance.panel);

    /// <summary>씬에 없으면 Resources 프리팹을 하나 띄운다. 프리팹이 없으면 null.</summary>
    public static ShopPopupUI Ensure()
    {
        if (_instance != null) return _instance;
        var prefab = Resources.Load<ShopPopupUI>(ResourcePath);
        if (prefab == null)
        {
            Debug.LogWarning($"[ShopPopupUI] Resources/{ResourcePath}.prefab 이 없습니다. git 에서 프리팹을 복구하세요.");
            return null;
        }
        Instantiate(prefab).name = "ShopPopupUI";
        return _instance; // Awake 에서 등록됨
    }

    /// <summary>해당 판매자의 카드로 상점 창을 연다. 규칙상 못 열면 false.</summary>
    public static bool Open(IShopVendor vendor)
    {
        var ui = Ensure();
        return ui != null && vendor != null && ui.OpenInternal(vendor);
    }

    /// <summary>상점 창을 닫는다. (X 버튼, F 키)</summary>
    public void Close()
    {
        if (panel == null) return;
        if (UIPopUpManager.Instance != null && UIPopUpManager.Instance.IsOpen(panel)) UIPopUpManager.Instance.Close(panel); // onClosed 가 불린다
        else if (IsOpen) { panel.SetActive(false); OnClosed(); }
    }

    /// <summary>카드의 구매 버튼에서 호출. 성공/실패 소리를 내고, 실패하면 카드를 흔든다.</summary>
    internal void Purchase(ShopPopupSlot slot, ShopOffer offer)
    {
        if (_vendor != null && _vendor.TryPurchase(offer))
        {
            // 사고 나서 카드가 바뀌는 판매자(식사·쪽 넘김)가 있어 카드를 다시 읽는다. 상점은 같은 카드라 판매 완료만 바뀐다.
            Rebuild();
            UISoundSettings.PlayCue(UISoundSettings.Cue.PurchaseSuccess);
        }
        else
        {
            slot.PlayFail();
            UISoundSettings.PlayCue(UISoundSettings.Cue.PurchaseFail);
        }
        RefreshGold(force: true);
    }

    // ─── 내부 전용 ───────────────────────────────────────────────────
    // 싱글톤 등록. 템플릿/패널은 꺼둔 상태로 시작한다.
    private void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;

        if (slotTemplate != null) slotTemplate.gameObject.SetActive(false);
        if (panel != null) panel.SetActive(false);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        _titleText = panel != null ? panel.transform.Find("Window/Title")?.GetComponent<TMP_Text>() : null;
        _defaultTitle = _titleText != null ? _titleText.text : null;
        if (_titleText != null) _titleText.textWrappingMode = TextWrappingModes.NoWrap;   // 긴 제목이 두 줄로 꺾여 카드 위로 내려오지 않게
        if (slotTemplate != null) _minCardWidth = Mathf.RoundToInt(((RectTransform)slotTemplate.transform).sizeDelta.x);
    }

    // 씬이 내려갈 때 UIPopUpManager 목록에 남지 않도록 빼둔다.
    private void OnDestroy()
    {
        if (_instance != this) return;
        if (UIPopUpManager.Instance != null && panel != null) UIPopUpManager.Instance.Forget(panel);
        _instance = null;
    }

    // 열려 있는 동안 골드 표시를 갱신하고, F 로 닫는다(여는 F 와 같은 프레임은 무시).
    // ESC 는 UIPopUpManager.CloseTopByEscape 쪽에서 처리된다. 제작실 입력 칸에 친 'f'로는 닫지 않는다(IsTypingInField).
    private void Update()
    {
        if (!IsOpen) return;
        RefreshGold();

        var kb = Keyboard.current;
        if (kb != null && kb.fKey.wasPressedThisFrame && Time.frameCount != _openedFrame && !PlayerController.IsTypingInField) Close();
    }

    // Window 레이어로 연다. 닫는 F 와 같은 프레임에 다시 열리는 것을 막는다.
    private bool OpenInternal(IShopVendor vendor)
    {
        if (Time.frameCount == _closedFrame) return false;
        if (IsOpen) return true;

        bool opened;
        if (UIPopUpManager.Instance != null) opened = UIPopUpManager.Instance.Open(panel, UIPopUpManager.Layer.Window, OnClosed);
        else { panel.SetActive(true); opened = true; }
        if (!opened) return false;

        _vendor = vendor;
        if (_titleText != null) _titleText.text = vendor.Title ?? _defaultTitle;
        _openedFrame = Time.frameCount;
        UIEventBus.NotifyOpen(UIName);
        Rebuild();
        return true;
    }

    // 어떤 경로로 닫히든(직접/ESC/매니저) 한 번 불린다.
    private void OnClosed()
    {
        _closedFrame = Time.frameCount;
        var owner = _vendor?.Owner;
        if (owner != null) owner.GetComponentInParent<RoomInstance>()?.FinishShopVisit();
        _vendor = null;
        UIEventBus.NotifyClose(UIName);
    }

    // 재고 수만큼 카드를 맞추고(모자라면 템플릿에서 복제) 내용을 채운다.
    private void Rebuild()
    {
        var stock = _vendor != null ? _vendor.Stock : null;
        int count = stock != null ? stock.Count : 0;

        while (_slots.Count < count) _slots.Add(Instantiate(slotTemplate, slotContainer));

        for (int i = 0; i < _slots.Count; i++)
        {
            bool used = i < count;
            _slots[i].gameObject.SetActive(used);
            if (used) _slots[i].Setup(stock[i], this);
        }

        LayoutCards(count);
        if (emptyLabel != null) emptyLabel.SetActive(count == 0);
        RefreshGold(force: true);
    }

    // 카드가 적으면(식당·마을 요리사) 폭을 넓혀 한 단계 큰 비트맵 글꼴을 쓴다. 많으면 프리팹 폭 그대로.
    // 카드 줄 전체 폭과 칸 폭의 짝이 안 맞으면 가운데 정렬로 반 픽셀에 놓여 글자 획 굵기가 들쭉날쭉해지므로, 왼쪽 여백 1px로 맞춘다.
    private void LayoutCards(int count)
    {
        if (count <= 0 || slotContainer == null) return;
        var group = slotContainer.GetComponent<HorizontalLayoutGroup>();
        float spacing = group != null ? group.spacing : 0f;
        float available = slotContainer.rect.width;
        int width = Mathf.FloorToInt((available - spacing * (count - 1)) / count);
        width -= width % 2;
        width = Mathf.Clamp(width, _minCardWidth, MaxCardWidth);
        for (int i = 0; i < count; i++) _slots[i].ApplyWidth(width);

        if (group == null) return;
        int rest = Mathf.RoundToInt(available - width * count - spacing * (count - 1));
        int left = rest % 2 != 0 ? 1 : 0;
        if (group.padding.left != left) group.padding.left = left;
        LayoutRebuilder.MarkLayoutForRebuild(slotContainer);
    }

    // 골드가 바뀌었을 때만 보유 골드 텍스트와 카드 상태(구매 가능/부족)를 갱신한다.
    private void RefreshGold(bool force = false)
    {
        int gold = CurrentGold();
        if (!force && gold == _shownGold) return;
        _shownGold = gold;

        if (goldText != null) goldText.text = _vendor?.BalanceText(gold) ?? $"보유 골드  <color=#{ColorUtility.ToHtmlStringRGB(GoldColor)}>{gold:N0} G</color>";
        foreach (var s in _slots) if (s.gameObject.activeSelf) s.Refresh(gold);
    }

    private int CurrentGold() => _vendor != null ? _vendor.Balance : InventoryManager.Instance != null ? InventoryManager.Instance.GOLD : 0;
}
