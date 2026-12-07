using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Focus changes only the outline. The label, control geometry and hit target stay in place.
[DisallowMultipleComponent, AddComponentMenu("UI 스킨/포커스 표시")]
public sealed class UIHoverMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    public RectTransform target;
    private Selectable control;
    private ControlFocusRing ring;
    private VectorUiImage face;
    private RoundedPlate plate;
    private float focus, inset;
    private bool hovered, selected, pressed;

    private static Selectable[] controls = new Selectable[64];
    private static float nextControlRefresh;

    // 모든 조작부에 같은 포커스 표시를 붙인다(프리팹마다 붙이지 않는다). PixelArtUpscaleRig.Update가 플레이 중에만 부른다 —
    // 스스로 정적 구독하면 플레이를 끝낸 Edit Mode에도 남아 열린 씬·프리팹 편집 화면에 이 컴포넌트를 찍는다.
    // 생성과 파괴가 같은 0.2초에 겹치면 수가 같아도 새 조작부가 생기므로 개수 변화가 아니라 매번 훑는다.
    internal static void AttachToAllControls()
    {
        if (Time.unscaledTime < nextControlRefresh) return;
        nextControlRefresh = Time.unscaledTime + .2f;
        int total = Selectable.allSelectableCount;
        if (total > controls.Length) System.Array.Resize(ref controls, Mathf.NextPowerOfTwo(total));
        int count = Selectable.AllSelectablesNoAlloc(controls);
        for (int i = 0; i < count; i++)
        {
            var control = controls[i];
            if (control != null && !control.TryGetComponent<UIHoverMotion>(out _))
                control.gameObject.AddComponent<UIHoverMotion>();
            controls[i] = null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetScan() => nextControlRefresh = 0f;

    private void Awake()
    {
        control = GetComponent<Selectable>();
        if (control == null) return;
        if (control is Slider slider)
        {
            if (slider.handleRect) RoundedPlate.ApplyFlat(slider.handleRect.GetComponent<Image>());
            if (slider.fillRect) RoundedPlate.ApplyFlat(slider.fillRect.GetComponent<Image>());
            var rail = slider.transform.Find("Background/Skin_Track");
            if (rail) RoundedPlate.ApplyFlat(rail.GetComponent<Image>());
        }
        if (control.transition == Selectable.Transition.ColorTint)
        {
            var colors = control.colors;
            colors.highlightedColor = colors.selectedColor = colors.pressedColor = colors.normalColor;
            control.colors = colors;
        }
        else if (control.transition == Selectable.Transition.SpriteSwap)
        {
            var sprites = control.spriteState;
            sprites.highlightedSprite = sprites.selectedSprite = sprites.pressedSprite = null;
            control.spriteState = sprites;
        }
    }

    // 고르기 창(ChoiceFocus) 안에서는 마우스 올림이 곧 선택이라 호버를 따로 그리지 않는다. 마우스가 머문 카드와
    // 방향키로 고른 카드가 함께 강조되지 않는다.
    public void OnPointerEnter(PointerEventData e)
    {
        var choice = GetComponentInParent<ChoiceFocus>();
        if (choice != null) { choice.Hover(control); return; }
        hovered = true; Refresh();
    }
    public void OnPointerExit(PointerEventData e)
    {
        var choice = GetComponentInParent<ChoiceFocus>();
        if (choice != null) choice.Leave(gameObject);
        hovered = false; Refresh();
    }
    public void OnSelect(BaseEventData e) { selected = true; Refresh(); }
    public void OnDeselect(BaseEventData e) { selected = false; Refresh(); }
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { pressed = true; Refresh(); } }
    public void OnPointerUp(PointerEventData e) { pressed = false; Refresh(); }

    private void OnEnable()
    {
        selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        Refresh();
    }

    private void OnDisable()
    {
        hovered = selected = pressed = false;
        if (face != null) face.SetFocus(0);
        if (plate != null) plate.SetInteraction(0, 0);
        focus = inset = 0;
        if (ring != null) ring.canvasRenderer.SetAlpha(0);
    }

    private void LateUpdate()
    {
        if (plate != null)
        {
            float dt = UISkinSettings.MotionOn ? Time.unscaledDeltaTime : 1;
            bool enabledControl = control.IsInteractable();
            focus = Mathf.MoveTowards(focus, enabledControl && (hovered || selected) ? 1 : 0, dt * 9);
            inset = Mathf.MoveTowards(inset, enabledControl && pressed ? 1 : 0, dt * 17);
            plate.SetInteraction(focus, inset);
        }
        if (face != null)
        {
            float to = control.IsInteractable() && (hovered || selected) ? (pressed ? .88f : .48f) : 0f;
            focus = Mathf.MoveTowards(focus,to,UISkinSettings.MotionOn ? Time.unscaledDeltaTime*8 : 1);
            face.SetFocus(focus);
        }
        if (ring != null && ring.gameObject.activeSelf != control.IsInteractable())
            ring.gameObject.SetActive(control.IsInteractable());
    }

    private void Refresh()
    {
        if (control == null || control is RewardSkipButton) return;
        if (TryGetComponent<RoundedPlate>(out plate)) return;
        face = control.targetGraphic as VectorUiImage;
        if (face != null && face.HasFrame) return;
        face = null;
        bool visible = hovered || selected;
        if (ring == null)
        {
            if (!visible || !control.IsInteractable()) return;
            var parent = target != null ? target : control.targetGraphic != null ? control.targetGraphic.rectTransform : (RectTransform)transform;
            ring = ControlFocusRing.Create(parent, "Focus outline");
            ring.canvasRenderer.SetAlpha(0);
        }
        ring.CrossFadeAlpha(visible ? (pressed ? .95f : .68f) : 0f, UISkinSettings.MotionOn ? .075f : 0f, true);
    }
}
