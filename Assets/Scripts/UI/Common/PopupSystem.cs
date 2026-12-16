using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// NPC 팝업 패널과 모든 IInteractable의 공용 F 아이콘을 제어합니다.
/// </summary>
public class PopupSystem : MonoBehaviour
{
    [Header("팝업 패널")]
    [SerializeField] private GameObject popupPanel;

    private string npcName;
    private static SpriteRenderer _interactionIcon, _previousIcon;
    private static Transform _iconTarget;
    private static bool _iconShown;

    private void Awake()
    {
        npcName = GetComponent<NPCBase>().displayName;
    }

    // ─── 팝업 ────────────────────────────────────────────────────────
    // 열림/닫힘 소리 이벤트(키 = NPC 표시 이름)는 매니저가 실제로 열었을 때와 닫았을 때만 낸다.
    // 거절된 열기(옵션 중·전투 중)는 소리가 없고, ESC·Modal 등장처럼 매니저가 대신 닫아도 onClosed로 닫힘이 나간다.
    public void ShowPopup()
    {
        if (popupPanel == null || IsOpen) return;
        if (UIPopUpManager.Instance.Open(popupPanel, UIPopUpManager.Layer.Window, onClosed: () => UIEventBus.NotifyClose(npcName)))
            UIEventBus.NotifyOpen(npcName);
    }

    public void HidePopup()
    {
        if (UIOpenMotion.IsShown(popupPanel)) UIPopUpManager.Instance.Close(popupPanel);
    }

    public bool IsOpen => UIOpenMotion.IsShown(popupPanel);
    internal GameObject Panel => popupPanel;

    // ─── 모든 IInteractable 공용 아이콘 ──────────────────────────────
    private static readonly List<Graphic> _graphicBuffer = new List<Graphic>();
    private static readonly List<Collider2D> _colliderBuffer = new List<Collider2D>();
    private static readonly Vector3[] _corners = new Vector3[4];

    /// <summary>
    /// F 아이콘을 대상 위에 띄운다. 대상 아래에 켜진 월드 스페이스 UI(이름 툴팁 등)가 있으면
    /// 그 UI의 바로 위 가운데에, 없으면 콜라이더 위 offset 지점에 놓는다.
    /// 그래서 어떤 상호작용 대상이든 [F] / [툴팁] 이 위아래 한 쌍으로 붙는다.
    /// 매 프레임 호출되므로 툴팁 크기(이름 길이, 분해 진행 줄)가 바뀌어도 따라간다.
    /// </summary>
    public static void ShowInteractionIcon(Collider2D target, float offset, float uiIconGap = 0.05f)
    {
        if (target == null) { HideInteractionIcon(); return; }
        if (!EnsureInteractionIcon()) return;

        if (!_iconShown || _iconTarget != target.transform)
        {
            if (_iconShown) HideInteractionIcon();
            // The departing prompt stays at the old target while the other copy follows the new one.
            (_previousIcon, _interactionIcon) = (_interactionIcon, _previousIcon);
            _interactionIcon.gameObject.SetActive(true);
            SpriteVisibility.For(_interactionIcon).Reveal(.12f);
            _iconTarget = target.transform;
            _iconShown = true;
        }

        Bounds col = target.bounds;
        // 상자의 몸통/상호작용 콜라이더 중 어느 것이 먼저 검색돼도 같은 위치를 사용한다.
        target.GetComponents(_colliderBuffer);
        foreach (var collider in _colliderBuffer)
            if (collider.enabled) col.Encapsulate(collider.bounds);
        _colliderBuffer.Clear();
        float x = col.center.x;
        float y = col.max.y + offset;

        // 대상이 아이콘 자리를 직접 알려주면(예: 콜라이더보다 그림이 훨씬 큰 비석) 그 지점 바로 위에 놓는다.
        if (target.TryGetComponent<IInteractionIconAnchor>(out var anchor) && anchor.TryGetInteractionIconBase(out Vector3 iconBase))
        {
            float pivotToBottom = -_interactionIcon.sprite.bounds.min.y * _interactionIcon.transform.lossyScale.y;
            x = iconBase.x;
            y = iconBase.y + uiIconGap + pivotToBottom;
        }
        else if (TryGetWorldUIBounds(target.transform, out Bounds ui))
        {
            // 아이콘 피벗이 중앙이 아니어도 아이콘의 '아래 끝'이 툴팁 위에 오도록 맞춘다.
            float pivotToBottom = -_interactionIcon.sprite.bounds.min.y * _interactionIcon.transform.lossyScale.y;
            x = ui.center.x;
            y = Mathf.Max(ui.max.y, col.max.y) + uiIconGap + pivotToBottom;
        }

        _interactionIcon.transform.position = new Vector3(x, y, target.transform.position.z);
    }

    /// <summary>대상 아래에서 현재 보이는 월드 스페이스 UI 그래픽들을 감싸는 월드 bounds.</summary>
    private static bool TryGetWorldUIBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        root.GetComponentsInChildren(false, _graphicBuffer);
        foreach (var g in _graphicBuffer)
        {
            if (!g.enabled || g.color.a <= 0f) continue;
            var canvas = g.canvas;
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) continue;

            g.rectTransform.GetWorldCorners(_corners);
            for (int i = 0; i < 4; i++)
            {
                if (!found) { bounds = new Bounds(_corners[i], Vector3.zero); found = true; }
                else bounds.Encapsulate(_corners[i]);
            }
        }
        _graphicBuffer.Clear();
        return found;
    }

    public static void HideInteractionIcon()
    {
        if (!_iconShown || _interactionIcon == null) return;
        _iconShown = false;
        _iconTarget = null;
        FadeOutIcon(_interactionIcon);
    }

    // 람다가 잡는 지역 변수를 이 메서드에 둔다: HideInteractionIcon 안에 두면 컴파일러가 클로저를 메서드 입구에서 만들어
    // 아이콘이 없어 바로 돌아가는 매 프레임 호출(주변에 상호작용 대상 없음)마다 할당이 생긴다(X27A-1).
    private static void FadeOutIcon(SpriteRenderer icon) =>
        SpriteVisibility.For(icon).FadeOut(.09f, () => icon.gameObject.SetActive(false));

    public static void ReleaseInteractionIcon()
    {
        if (_interactionIcon != null) Destroy(_interactionIcon.gameObject);
        if (_previousIcon != null) Destroy(_previousIcon.gameObject);
        _previousIcon = _interactionIcon = null;
        _iconShown = false;
        _iconTarget = null;
    }

    private static bool EnsureInteractionIcon()
    {
        if (_interactionIcon != null) return true;

        Sprite[] sprites = Resources.LoadAll<Sprite>("Sprites/Icon_F");
        if (sprites.Length == 0)
        {
            Debug.LogWarning("[PopupSystem] Resources/Sprites/Icon_F.png 스프라이트를 찾지 못했습니다.");
            return false;
        }

        // 월드 UI 와 같이 UI 레이어(5)/UI Sorting Layer 에 둔다 → Main Camera 가 화면 해상도로 그려 툴팁 캔버스보다 위에 보인다.
        var iconObject = new GameObject("Interaction F Icon") { layer = 5 };
        _interactionIcon = iconObject.AddComponent<SpriteRenderer>();
        _interactionIcon.sprite = sprites[0];
        _interactionIcon.sortingLayerName = "UI";
        // AddComponent 로 만든 SpriteRenderer 는 기본으로 Sprite-Lit 머티리얼을 쓴다.
        // UI Sorting Layer 는 어떤 Light2D 도 비추지 않아 Lit 이면 새까맣게 나오므로 Unlit 으로 바꾼다.
        var unlit = Resources.Load<Material>("Materials/UI/UISpriteUnlit");
        if (unlit != null) _interactionIcon.sharedMaterial = unlit;
        else Debug.LogWarning("[PopupSystem] Resources/Materials/UI/UISpriteUnlit 머티리얼이 없습니다. F 아이콘이 검게 보일 수 있습니다.");
        _interactionIcon.sortingOrder = 0;
        _previousIcon = Instantiate(_interactionIcon);
        _previousIcon.gameObject.SetActive(false);
        _interactionIcon.gameObject.SetActive(false);
        _iconShown = false;
        return true;
    }
}
