#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A small name tag beside the pointer, like an inventory tooltip. One tag per canvas, shown while the pointer
// rests on a slot that carries WorkshopTip. The tag never takes clicks and stays inside the canvas.
internal sealed class WorkshopTooltip : MonoBehaviour
{
    private static readonly Color32 Fill = new(20, 16, 28, 242), Edge = new(96, 72, 140, 255);
    private const int PadX = 4, Height = 14, OffsetX = 10, OffsetY = 12;

    private Canvas canvas;
    private RectTransform area, plate;
    private TMP_Text label;
    private WorkshopTip owner;

    private static WorkshopTooltip For(Component source)
    {
        var root = source.GetComponentInParent<Canvas>()?.rootCanvas;
        if (root == null) return null;
        var tag = root.GetComponentInChildren<WorkshopTooltip>(true);
        if (tag != null) return tag;

        var rect = WorkshopUI.Rect(root.transform, "Name tag", 0, 0, 40, Height);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(0, 1);
        var edge = rect.gameObject.AddComponent<Image>();
        edge.color = Edge; edge.raycastTarget = false;
        var fill = WorkshopUI.Rect(rect, "Fill", 1, 1, 38, Height - 2);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.pivot = new Vector2(.5f, .5f);
        fill.offsetMin = Vector2.one; fill.offsetMax = -Vector2.one;
        var inside = fill.gameObject.AddComponent<Image>();
        inside.color = Fill; inside.raycastTarget = false;
        tag = rect.gameObject.AddComponent<WorkshopTooltip>();
        tag.canvas = root; tag.area = (RectTransform)root.transform; tag.plate = rect;
        tag.label = WorkshopUI.Label(rect, "", PadX, 0, 32, Height, 10);
        tag.label.overflowMode = TextOverflowModes.Overflow;
        rect.gameObject.SetActive(false);
        return tag;
    }

    internal static void Show(WorkshopTip source)
    {
        var tag = For(source);
        if (tag == null) return;
        string caption = source.caption?.Invoke();
        if (string.IsNullOrEmpty(caption)) { tag.Hide(); return; }
        tag.owner = source;
        tag.label.text = caption;
        tag.label.ForceMeshUpdate();
        int width = Mathf.CeilToInt(tag.label.textBounds.size.x) + PadX * 2 + 1;
        tag.plate.sizeDelta = new Vector2(width, Height);
        tag.label.rectTransform.sizeDelta = new Vector2(width - PadX * 2, Height);
        tag.plate.SetAsLastSibling();
        tag.gameObject.SetActive(true);
        tag.Follow();
    }

    // 캔버스 전체 탐색(GetComponentInChildren) 횟수. 자동 점검의 '그리기 · <화면>' 줄이 다시 그리기 한 번당 값을 남긴다.
    internal static int Lookups;

    internal static void Hide(WorkshopTip source)
    {
        var root = source != null ? source.GetComponentInParent<Canvas>(true)?.rootCanvas : null;
        if (root != null) Lookups++;
        var tag = root != null ? root.GetComponentInChildren<WorkshopTooltip>(true) : null;
        if (tag != null && tag.owner == source) tag.Hide();
    }

    private void Hide() { owner = null; gameObject.SetActive(false); }

    private void LateUpdate()
    {
        if (owner == null || !owner.isActiveAndEnabled) { Hide(); return; }
        Follow();
    }

    // Placed on whole canvas pixels; flips to the other side of the pointer near the right or bottom edge.
    private void Follow()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        var screen = PixelViewport.PointerForCanvas(canvas, mouse.position.ReadValue());
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, PixelViewport.CanvasCamera(canvas), out var point)) return;
        var bounds = area.rect;
        var size = plate.sizeDelta;
        float x = point.x + OffsetX, y = point.y - OffsetY;
        if (x + size.x > bounds.xMax - 2) x = point.x - 4 - size.x;
        if (y - size.y < bounds.yMin + 2) y = point.y + size.y + 4;
        x = Mathf.Clamp(x, bounds.xMin + 2, bounds.xMax - 2 - size.x);
        y = Mathf.Clamp(y, bounds.yMin + 2 + size.y, bounds.yMax - 2);
        plate.anchoredPosition = new Vector2(Mathf.Round(x), Mathf.Round(y));
    }
}

// Put on a slot to give it a name tag. The caption is read when the pointer arrives, so a renamed asset shows its new name.
// An optional overlay lights up while the pointer is over the slot.
internal sealed class WorkshopTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal Func<string> caption;
    internal Graphic glow;

    internal static WorkshopTip On(Component target, Func<string> caption)
    {
        var tip = target.gameObject.AddComponent<WorkshopTip>();
        tip.caption = caption;
        return tip;
    }

    // A text button: the tag shows the whole caption only while the button cuts it short (ellipsis).
    // The caption is read on arrival, so a picker button shows its current choice.
    internal static WorkshopTip Clipped(Component target)
    {
        var label = target.GetComponentInChildren<TMP_Text>();
        return On(target, () => label != null && label.preferredWidth > label.rectTransform.rect.width ? label.text : null);
    }

    public void OnPointerEnter(PointerEventData _)
    {
        if (glow != null) glow.enabled = true;
        WorkshopTooltip.Show(this);
    }
    public void OnPointerExit(PointerEventData _) => Leave();
    private void OnDisable() => Leave();
    private void Leave()
    {
        if (glow != null) glow.enabled = false;
        WorkshopTooltip.Hide(this);
    }
}
#endif
