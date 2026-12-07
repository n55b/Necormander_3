using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class UiResolutionCheck
{
    private const string Request = "Verification.UiResolution";
    private const string Preset = "UI resolution check";
    private static readonly Vector2Int[] Sizes = {
        new(640,360), new(1280,720), new(1366,768), new(1920,1080),
        new(1280,960), new(2560,1080), new(512,384)
    };
    public static bool Enabled => SessionState.GetBool(Request,false);
    public static void Run() { SessionState.SetBool(Request,true); PresentationRegressionCheck.Run(); }
    public static void RunInventory() { SessionState.SetBool(Request,true); InventoryUICheck.RunRuntimeBatch(); }

    private static Rect Bounds(RectTransform rect, Camera camera)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        var lo = RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
        var hi = RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
        return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
    }

    private static IEnumerator Resize(Vector2Int size)
    {
        PlayModeWindow.SetCustomRenderingResolution((uint)size.x,(uint)size.y,Preset);
        float end = Time.realtimeSinceStartup + 5;
        while (Screen.width != size.x || Screen.height != size.y)
        {
            if (Time.realtimeSinceStartup > end) throw new InvalidOperationException($"Game View {Screen.width}×{Screen.height}, requested {size}");
            yield return null;
        }
        for (int i = 0; i < 4; i++) yield return null;
        Canvas.ForceUpdateCanvases();
    }

    // Batch mode does not display an OS window. Draw the actual presenter canvas into a physical-size target.
    private static void CaptureOutput(RawImage output, Vector2Int size, string name)
    {
        var canvas = output.canvas.rootCanvas;
        var oldCamera = canvas.worldCamera;
        float distance = canvas.planeDistance;
        var capture = RenderTexture.GetTemporary(size.x,size.y,24,RenderTextureFormat.ARGB32);
        var host = new GameObject("UI output capture");
        var camera = host.AddComponent<Camera>();
        try
        {
            camera.enabled = false;
            camera.orthographic = true;
            camera.transform.position = new Vector3(0, 0, -1000);
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 2;
            camera.allowHDR = camera.allowMSAA = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << output.gameObject.layer;
            camera.targetTexture = capture;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var physical = PresentationRegressionCheck.ReadFrame(capture);
            Texture2D logical = null;
            try
            {
                logical = PresentationRegressionCheck.ReadFrame((RenderTexture)output.texture);
                PresentationRegressionCheck.SaveFrame(physical, name);
                PresentationRegressionCheck.SaveFrame(logical, name + "-logical");
                VerifyPixels(logical, physical, PixelViewport.CalculateDisplayRect(size.x, size.y));
            }
            finally
            {
                UnityEngine.Object.Destroy(physical);
                if (logical != null) UnityEngine.Object.Destroy(logical);
            }
        }
        finally
        {
            canvas.worldCamera = oldCamera;
            canvas.planeDistance = distance;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            camera.targetTexture = null;
            UnityEngine.Object.Destroy(host);
            RenderTexture.ReleaseTemporary(capture);
            Canvas.ForceUpdateCanvases();
        }
    }

    private static bool SameRgb(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

    private static void VerifyPixels(Texture2D logical, Texture2D physical, RectInt frame)
    {
        var source = logical.GetRawTextureData<Color32>();
        var output = physical.GetRawTextureData<Color32>();
        int width = logical.width, height = logical.height;
        int dx = 2 * frame.width, dy = 2 * frame.height;
        for (int y = 0; y < physical.height; y++)
        {
            int ny = (2 * (y - frame.y) + 1) * height;
            int sy = ny / dy;
            for (int x = 0; x < physical.width; x++)
            {
                Color32 drawn = output[y * physical.width + x];
                if (x < frame.xMin || x >= frame.xMax || y < frame.yMin || y >= frame.yMax)
                {
                    if (drawn.r == 0 && drawn.g == 0 && drawn.b == 0) continue;
                    throw new InvalidOperationException($"Nonblack pixel in letterbox at ({x},{y})");
                }
                int nx = (2 * (x - frame.x) + 1) * width;
                int sx = nx / dx;
                int index = sy * width + sx;
                if (SameRgb(drawn, source[index])) continue;
                // A physical pixel exactly between texel centers may sample either neighbor.
                bool onX = nx % dx == 0, onY = ny % dy == 0;
                if (onX && SameRgb(drawn, source[index - 1])) continue;
                if (onY && SameRgb(drawn, source[index - width])) continue;
                if (onX && onY && SameRgb(drawn, source[index - width - 1])) continue;
                throw new InvalidOperationException($"Point sample mismatch at ({x},{y}) in {physical.width}×{physical.height}, source ({sx},{sy})");
            }
        }
    }

    // X23-14: TMP가 먼저 사라진 PixelText 하나가 Prepare 순회를 깨면 그 프레임의 뒤 라벨 크기가 모두 멈춘다.
    private static void VerifyDetachedLabel()
    {
        var label = new GameObject("Detached pixel label", typeof(RectTransform), typeof(TextMeshProUGUI));
        try
        {
            label.AddComponent<PixelText>();
            UnityEngine.Object.DestroyImmediate(label.GetComponent<TextMeshProUGUI>());
            try { PixelText.Prepare(); }
            catch (Exception error) { throw new InvalidOperationException("[UI resolution] PixelText.Prepare throws for a label whose TMP was destroyed", error); }
        }
        finally { UnityEngine.Object.Destroy(label); }
        Debug.Log("[UI resolution] PASS PixelText skips a label whose TMP was destroyed");
    }

    // X23-11(D1): 효과 셰이더는 640×360 논리 픽셀로 잰다. 같은 장면을 640×360과 1920×1080 타깃에 그리면
    // 1080 그림이 640 그림의 3배 확대와 같아야 한다(피해 숫자 그림자 1 논리 px, 화면 전환 디더 칸 1 논리 px).
    private static void VerifyEffectPixels()
    {
        // 8×8 점 필터 글자: 1 텍셀 굵기 십자. 그림자는 (-1,+1) 논리 px 어긋나 합집합 면적이 해상도와 무관해야 한다.
        var glyph = new Texture2D(8, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var clear = new Color32(255, 255, 255, 0);
        var cells = new Color32[64];
        for (int i = 0; i < 64; i++) cells[i] = clear;
        for (int i = 1; i < 7; i++) { cells[3 * 8 + i] = new Color32(255, 255, 255, 255); cells[i * 8 + 3] = new Color32(255, 255, 255, 255); }
        glyph.SetPixels32(cells);
        glyph.Apply();
        var ink = new Material(Resources.Load<Shader>("UI/CombatTextInk")) { mainTexture = glyph };
        var fade = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Material/Feedback/Dither Screen Fade.mat"));
        fade.SetFloat("_WipeSpread", 0f);
        fade.color = new Color(1, 1, 1, .5f);
        float ditherOff = Shader.GetGlobalFloat("_FeedbackDitherDisabled");
        Shader.SetGlobalFloat("_FeedbackDitherDisabled", 0f);
        try
        {
            int Lit(Texture2D frame)
            {
                int count = 0;
                foreach (var c in frame.GetPixels32()) if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > 10) count++;
                return count;
            }
            var small = DrawLogical(ink, new Vector2(8, 8), 640, 360);
            var large = DrawLogical(ink, new Vector2(8, 8), 1920, 1080);
            try
            {
                int a = Lit(small), b = Lit(large);
                float ratio = b / 9f / Mathf.Max(1, a);
                if (a == 0 || Mathf.Abs(ratio - 1f) > .15f)
                    throw new InvalidOperationException($"[UI resolution] damage ink covers {a} px at 640×360 and {b / 9f:F1} logical px at 1920×1080");
            }
            finally { UnityEngine.Object.Destroy(small); UnityEngine.Object.Destroy(large); }
            small = DrawLogical(fade, new Vector2(640, 360), 640, 360);
            large = DrawLogical(fade, new Vector2(640, 360), 1920, 1080);
            try
            {
                var lo = small.GetPixels32();
                var hi = large.GetPixels32();
                int covered = 0;
                for (int y = 0; y < 1080; y++)
                for (int x = 0; x < 1920; x++)
                {
                    bool on = hi[y * 1920 + x].r > 127;
                    if (on != lo[y / 3 * 640 + x / 3].r > 127)
                        throw new InvalidOperationException($"[UI resolution] fade dither at 1920×1080 ({x},{y}) is not the 640×360 cell scaled 3×");
                    if (on) covered++;
                }
                if (covered < 1920 * 1080 * 2 / 5 || covered > 1920 * 1080 * 3 / 5)
                    throw new InvalidOperationException($"[UI resolution] half fade covers {covered} of {1920 * 1080} px");
            }
            finally { UnityEngine.Object.Destroy(small); UnityEngine.Object.Destroy(large); }
        }
        finally
        {
            Shader.SetGlobalFloat("_FeedbackDitherDisabled", ditherOff);
            UnityEngine.Object.Destroy(ink); UnityEngine.Object.Destroy(fade); UnityEngine.Object.Destroy(glyph);
        }
        Debug.Log("[UI resolution] PASS damage ink and fade dither keep 640×360 logical pixels at 1920×1080");
    }

    // 논리 화면 크기(640×360 월드 단위)의 직교 카메라로 사각형 하나를 그려 읽는다. 장면 물체와 겹치지 않게 멀리 둔다.
    private static Texture2D DrawLogical(Material material, Vector2 size, int width, int height)
    {
        var far = new Vector3(50000, 50000, 0);
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var host = new GameObject("Effect pixel capture");
        var quad = new GameObject("Effect pixel quad", typeof(MeshFilter), typeof(MeshRenderer));
        var mesh = new Mesh
        {
            vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) },
            uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
            colors = new[] { Color.white, Color.white, Color.white, Color.white },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        try
        {
            quad.GetComponent<MeshFilter>().sharedMesh = mesh;
            quad.GetComponent<MeshRenderer>().sharedMaterial = material;
            quad.transform.position = far;
            quad.transform.localScale = new Vector3(size.x, size.y, 1);
            var camera = host.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 180;
            camera.transform.position = far + Vector3.back * 10;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 20;
            camera.allowHDR = camera.allowMSAA = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.targetTexture = target;
            camera.Render();
            return PresentationRegressionCheck.ReadFrame(target);
        }
        finally
        {
            var camera = host.GetComponent<Camera>();
            if (camera != null) camera.targetTexture = null;
            UnityEngine.Object.Destroy(host); UnityEngine.Object.Destroy(quad); UnityEngine.Object.Destroy(mesh);
            RenderTexture.ReleaseTemporary(target);
        }
    }

    // X04-3: 공용 툴팁은 Input System 마우스(실제 화면 좌표)를 따른다. 7개 크기에서 같은 링크를 가상 마우스로 짚어
    // 그 주인이 띄운 툴팁이 마우스 옆(오프셋 안)에 오고, 논리 자리는 크기와 무관하게 같은지 본다.
    // target은 지금 크기에서 짚을 실제 화면 좌표, move는 가상 마우스를 그 자리로 옮긴다.
    public static IEnumerator VerifyTooltipHover(string screen, UnityEngine.Object owner, Func<Vector2> target, Action<Vector2> move)
    {
        if (!Enabled) yield break;
        var tooltip = CommonTooltipUI.Instance;
        var panel = (RectTransform)VerifyKit.Field(typeof(CommonTooltipUI), "tooltipPanel").GetValue(tooltip);
        var offset = (Vector2)VerifyKit.Field(typeof(CommonTooltipUI), "offset").GetValue(tooltip);
        var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
        var previous = new Vector2Int(Screen.width, Screen.height);
        Vector2? reference = null;
        foreach (var size in Sizes)
        {
            var resize = Resize(size);
            while (resize.MoveNext()) yield return resize.Current;
            Vector2 physical = target();
            move(physical);
            yield return null;
            yield return null;
            Vector2 mouse = PixelViewport.ScreenToGamePoint(physical, PixelViewport.CalculateDisplayRect(size.x, size.y));
            Vector2 pivot = PixelViewport.CanvasToGamePoint(canvas, panel.position);
            float reach = offset.magnitude * PixelViewport.CanvasPixelsPerUnit(canvas, (RectTransform)canvas.transform) + 2f;
            void Check(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException($"[UI resolution] {screen} tooltip at {size}: {reason}; mouse {mouse}, tooltip pivot {pivot}");
            }
            Check(tooltip.IsShownBy(owner), "the hovered owner's tooltip is not shown");
            Check(Vector2.Distance(pivot, mouse) <= reach, $"tooltip is not beside the mouse (reach {reach})");
            if (reference.HasValue) Check(Vector2.Distance(reference.Value, pivot) < 2, $"tooltip moved from {reference.Value}");
            reference ??= pivot;
            Debug.Log($"[UI resolution] PASS {screen} tooltip {size.x}x{size.y} mouse={mouse} pivot={pivot}");
        }
        var restore = Resize(previous);
        while (restore.MoveNext()) yield return restore.Current;
    }

    public static IEnumerator Verify(string screen, RectTransform panel, Selectable control = null)
    {
        if (!Enabled) yield break;
        if (panel == null) throw new ArgumentNullException(nameof(panel));
        if (screen == "Title") { VerifyEffectPixels(); VerifyDetachedLabel(); }
        var previous = new Vector2Int(Screen.width, Screen.height);
        var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
        var camera = PixelViewport.CanvasCamera(canvas);
        var output = UnityEngine.Object.FindObjectsByType<RawImage>(FindObjectsSortMode.None)
            .Single(i => i.texture == camera.targetTexture && i.canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay);
        Rect? reference = null;
        foreach (var size in Sizes)
        {
            var resize = Resize(size);
            while (resize.MoveNext()) yield return resize.Current;
            var native = Bounds(panel,camera);
            var logicalScale = new Vector2(640f/camera.pixelWidth,360f/camera.pixelHeight);
            var bounds = new Rect(Vector2.Scale(native.position,logicalScale),Vector2.Scale(native.size,logicalScale));
            var display = PixelViewport.CalculateDisplayRect(size.x,size.y);
            var actual = Bounds(output.rectTransform,null);
            void Check(bool ok,string reason)
            {
                if (!ok) throw new InvalidOperationException($"[UI resolution] {screen} at {size}: {reason}; panel {bounds}, output {actual}");
            }
            Check(camera.targetTexture.width == display.width && camera.targetTexture.height == display.height, "native raster size");
            Check(display.xMin >= 0 && display.yMin >= 0 && display.xMax <= size.x && display.yMax <= size.y,
                "presentation exceeds physical screen");
            Check(Vector2.Distance(actual.min,display.min) < 1 && Vector2.Distance(actual.max,display.max) < 1,
                "rendered frame and pointer viewport disagree");
            Check(bounds.xMin >= -1 && bounds.yMin >= -1 && bounds.xMax <= 641 && bounds.yMax <= 361, "content outside logical frame");
            if (screen == "Options" || screen == "Shop")
            {
                bool OnPixel(Vector2 point) => Vector2.Distance(point, Vector2Int.RoundToInt(point)) < .01f;
                Check(OnPixel(bounds.min) && OnPixel(bounds.max), "window edge falls between logical pixels");
            }
            if (reference.HasValue)
                Check(Vector2.Distance(reference.Value.min,bounds.min)<2 && Vector2.Distance(reference.Value.max,bounds.max)<2,
                    $"logical layout moved from {reference.Value}");
            reference ??= bounds;
            // 입력칸 글자는 아틀라스 밖 글자도 보이게 제작실 입력 글꼴(동적)로 그린다(WorkshopCatalog.FontForInput). 그 밖의 글자만 비트맵이어야 한다.
            foreach (var label in panel.GetComponentsInChildren<TextMeshProUGUI>())
            {
                var input = label.GetComponentInParent<TMP_InputField>();
                if (label.enabled && !string.IsNullOrWhiteSpace(label.text) && (input == null || input.textComponent != label))
                    PresentationRegressionCheck.VerifyPixelLabel(label);
            }
            if (control != null)
            {
                var button = (RectTransform)control.transform;
                var center = Vector2.Scale(Bounds(button,camera).center,logicalScale);
                var physical = actual.min + Vector2.Scale(center,new Vector2(actual.width / 640f,actual.height / 360f));
                var point = PixelViewport.PointerForCanvas(canvas,physical);
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
                if (hits.Count == 0 || !hits[0].gameObject.transform.IsChildOf(button))
                    Check(false, $"expected {control.name} at {physical}, got [{string.Join(", ", hits.Select(hit => hit.gameObject.name))}] on {canvas.name}, camera {camera.name}, point {point}");
            }
            if (screen == "Title" || screen == "Companions")
            {
                CaptureOutput(output,size,$"UiResolution/{screen}-{size.x}x{size.y}");
            }
            Debug.Log($"[UI resolution] PASS {screen} {size.x}x{size.y} logical={bounds}, display={display}");
        }
        var restore = Resize(previous);
        while (restore.MoveNext()) yield return restore.Current;
    }
}
