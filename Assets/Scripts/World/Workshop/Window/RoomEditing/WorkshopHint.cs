#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Room editor buttons: hovering shows a line in the status bar, leaving puts the usual line back.
// (WorkshopHover, used by the content pages, has no leave event; this one is for the map page only.)
internal sealed class WorkshopHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal Action enter, exit;
    public void OnPointerEnter(PointerEventData _) => enter?.Invoke();
    public void OnPointerExit(PointerEventData _) => exit?.Invoke();
    private void OnDisable() => exit?.Invoke();
}
#endif
