#if UNITY_EDITOR || LEVEL_WORKSHOP
using UnityEngine;
using UnityEngine.UI;

// How the map is drawn, always. Drawing the room straight at the view's scale would sample one source texel per
// map texel, so at 25-75% and 150% the chosen texels would change as the view moves (shimmer) and the view could
// only move in whole map texels. Instead the room is drawn at its own resolution (one sprite texel per texel),
// then scaled onto a screen-sized frame: averaged through mipmaps when zoomed out, sharp-bilinear when zoomed in.
// The view moves by whole screen pixels and the room texture is shifted by the rest. Overlays (grid, frames,
// cursor) are drawn last at screen resolution, so their one-map-pixel lines stay sharp and follow the room.
internal sealed partial class WorkshopPreview
{
    // Unnamed like Layer (31): no project setting changes. Room art stays on Layer, overlays move here.
    private const int OverlayLayer = 30, MaxMapSide = 4096;
    private Camera mapCamera;
    private RenderTexture mapFrame, screenFrame, overlayFrame;
    private static readonly Color Clear = new(0, 0, 0, 0);
    private Material smoothMaterial;
    private bool smoothActive;
    private int displayScale = 3;
    private RawImage shownOn;
    private int nextSearch;

    private bool SmoothReady => smoothMaterial != null;

    private void SetupSmooth()
    {
        // Safety net only: if the shader is missing from a build, the room is drawn straight into the fallback
        // frame (pixel-exact, as before smooth drawing) instead of showing nothing.
        var shader = Shader.Find("Hidden/Workshop/SmoothMap");
        if (shader != null) smoothMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        var holder = new GameObject("Workshop room camera") { layer = Layer };
        holder.transform.SetParent(stage.transform, false);
        mapCamera = holder.AddComponent<Camera>();
        mapCamera.CopyFrom(camera);
        mapCamera.cullingMask = 1 << Layer;
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.targetTexture = null;
        mapCamera.enabled = false;
        stage.AddComponent<WorkshopPreviewRunner>().preview = this;
        ApplyMode();
    }

    private void ApplyMode()
    {
        smoothActive = SmoothReady;
        if (smoothActive && screenFrame == null)
        {
            screenFrame = new RenderTexture(1, 1, 0) { name = "Workshop map (smooth)", filterMode = FilterMode.Point };
            overlayFrame = new RenderTexture(1, 1, 16) { name = "Workshop map overlays", filterMode = FilterMode.Point };
            SizeScreenFrame();
        }
        camera.enabled = !smoothActive;
        camera.cullingMask = smoothActive ? 1 << OverlayLayer : (1 << Layer) | (1 << OverlayLayer);
        // Overlays go to their own transparent frame and are laid over the room afterwards
        // (URP does not keep a target it is told not to clear, so they cannot draw straight onto the room).
        camera.backgroundColor = smoothActive ? Clear : (Color)new Color32(28, 27, 38, 255);
        camera.targetTexture = smoothActive ? overlayFrame : legacyFrame;
    }

    private void SizeScreenFrame()
    {
        int w = viewWidth * displayScale, h = viewHeight * displayScale;
        if (screenFrame.width == w && screenFrame.height == h && screenFrame.IsCreated()) return;
        bool bound = camera.targetTexture == overlayFrame;
        if (bound) camera.targetTexture = null;
        foreach (var frame in new[] { screenFrame, overlayFrame })
        {
            frame.Release();
            frame.width = w; frame.height = h;
            frame.Create();
        }
        if (bound) camera.targetTexture = overlayFrame;
    }

    // The room camera covers the view plus a texel of margin, on whole texels of the room grid, so tiles land
    // on texels exactly. The view's rectangle inside that texture goes to the shader.
    private void PlaceMapCamera(Vector3 origin)
    {
        float density = Density;
        float viewW = viewWidth / density, viewH = viewHeight / density;
        float mapDensity = nativeDensity;
        // The fitted view of a large room would need a huge texture; past MaxMapSide it halves the resolution.
        while ((viewW * mapDensity + 4 > MaxMapSide || viewH * mapDensity + 4 > MaxMapSide) && mapDensity > density) mapDensity *= .5f;
        int w = Mathf.CeilToInt(viewW * mapDensity) + 2, h = Mathf.CeilToInt(viewH * mapDensity) + 2;
        w += w & 1; h += h & 1;   // even sizes keep the texture edge on a texel boundary of the grid
        if (mapFrame == null || mapFrame.width != w || mapFrame.height != h)
        {
            if (mapFrame != null) { mapCamera.targetTexture = null; mapFrame.Release(); Object.Destroy(mapFrame); }
            mapFrame = new RenderTexture(w, h, 16)
            {
                name = "Workshop room (native)", useMipMap = true, autoGenerateMips = true,
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
            };
            mapFrame.Create();
        }
        mapCamera.targetTexture = mapFrame;
        mapCamera.orthographic = true;
        mapCamera.aspect = w / (float)h;
        mapCamera.orthographicSize = h / (2f * mapDensity);
        var view = camera.transform.position;
        float x = origin.x + Mathf.Round((view.x - origin.x) * mapDensity) / mapDensity;
        float y = origin.y + Mathf.Round((view.y - origin.y) * mapDensity) / mapDensity;
        mapCamera.transform.position = new Vector3(x, y, view.z);
        float mapW = w / mapDensity, mapH = h / mapDensity;
        float left = (view.x - viewW * .5f) - (x - mapW * .5f), bottom = (view.y - viewH * .5f) - (y - mapH * .5f);
        smoothMaterial.SetVector("_View", new Vector4(viewW / mapW, viewH / mapH, left / mapW, bottom / mapH));
    }

    // Once a frame (WorkshopPreviewRunner.LateUpdate), after the window has moved the view.
    internal void RenderSmooth()
    {
        if (disposed) return;
        if (!smoothActive) return;
        // The frame matches the screen pixels of the image showing it (3 at 1920×1080).
        if ((shownOn == null || shownOn.texture != screenFrame) && Time.frameCount >= nextSearch)
        {
            shownOn = null;
            foreach (var image in Object.FindObjectsByType<RawImage>(FindObjectsSortMode.None))
                if (image.texture == screenFrame) { shownOn = image; break; }
            if (shownOn == null) nextSearch = Time.frameCount + 30;
        }
        if (shownOn != null && shownOn.canvas != null)
        {
            int scale = Mathf.Clamp(Mathf.RoundToInt(shownOn.canvas.scaleFactor * shownOn.rectTransform.rect.width / viewWidth), 1, 8);
            if (scale != displayScale) { displayScale = scale; SizeScreenFrame(); SetView(); PositionOutlines(); }
        }
        mapCamera.Render();
        camera.Render();
        Graphics.Blit(mapFrame, screenFrame, smoothMaterial, 0);
        Graphics.Blit(overlayFrame, screenFrame, smoothMaterial, 1);
    }

    private void DisposeSmooth()
    {
        if (mapCamera != null) mapCamera.targetTexture = null;
        if (mapFrame != null) { mapFrame.Release(); Object.Destroy(mapFrame); }
        if (screenFrame != null) { screenFrame.Release(); Object.Destroy(screenFrame); }
        if (overlayFrame != null) { overlayFrame.Release(); Object.Destroy(overlayFrame); }
        if (smoothMaterial != null) Object.Destroy(smoothMaterial);
    }
}
#endif
