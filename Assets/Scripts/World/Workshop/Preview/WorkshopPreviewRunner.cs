#if UNITY_EDITOR || LEVEL_WORKSHOP
using UnityEngine;

// Lives on the room drawing's stage and draws the smooth map once a frame (WorkshopPreview.Smooth.cs).
internal sealed class WorkshopPreviewRunner : MonoBehaviour
{
    internal WorkshopPreview preview;
    private void LateUpdate() => preview?.RenderSmooth();
}
#endif
