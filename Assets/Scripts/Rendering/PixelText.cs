using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Uses authored bitmap strikes at their native size or an integer multiple in the game frame.</summary>
[DisallowMultipleComponent]
public sealed class PixelText : MonoBehaviour
{
    private static readonly int[] Sizes = { 8, 10, 12, 15, 20, 24, 30, 36, 45, 48 };
    private static readonly HashSet<PixelText> Active = new();
    private static readonly Dictionary<string, TMP_FontAsset> Faces = new();

    [SerializeField, Min(0)] private int logicalSize;
    [SerializeField] private bool emphasis;
    [SerializeField] private bool fit;

    private TMP_Text text;
    private string previousText;
    private string checkedMarkup;
    private Vector3 previousScale;
    private TMP_FontAsset appliedFace;
    private float appliedSize;
    private float previousLens;
    private float authoredSize;
    private float preferredPixels;
    private bool pending = true;
    private System.Func<TMP_FontAsset,TMP_FontAsset> resolveFace;
    private Vector2 snappedPhase = new(float.NaN, float.NaN);   // 마지막으로 줄을 격자에 맞출 때 글 상자 원점의 소수 자리

    internal void UseFaceResolver(System.Func<TMP_FontAsset,TMP_FontAsset> resolver)
    {
        resolveFace=resolver;
        pending=true;
        if (text!=null && isActiveAndEnabled) PrepareForRender();
    }

    private void OnEnable()
    {
        if (text == null && TryGetComponent(out text))
            authoredSize = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
        if (text == null) return;

        fit |= text.enableAutoSizing;
        pending = true;
        Active.Add(this);
        text.OnPreRenderText -= SnapLines;
        text.OnPreRenderText += SnapLines;
    }

    private void OnDisable()
    {
        Active.Remove(this);
        if (text != null) text.OnPreRenderText -= SnapLines;
    }

    // 화면 UI 글자: 가운데·오른쪽 정렬은 줄 폭의 홀짝에 따라 줄 전체가 반 픽셀에 놓여 획 굵기가 들쭉날쭉해진다.
    // 메시가 만들어질 때 줄마다 첫 글자를 게임 픽셀 격자에 붙인다. (글자끼리의 간격은 비트맵 원래 크기라 이미 정수다)
    private void SnapLines(TMP_TextInfo info)
    {
        if (info == null || text is not TextMeshProUGUI || text.canvas == null || text.canvas.rootCanvas.renderMode == RenderMode.WorldSpace) return;
        if (!TryGrid(text, out var grid)) return;
        snappedPhase = Phase(grid.Pixel(Vector3.zero));
        for (int line = 0; line < info.lineCount; line++)
        {
            var row = info.lineInfo[line];
            int last = Mathf.Min(row.lastCharacterIndex, info.characterCount - 1);
            int first = -1;
            for (int i = row.firstCharacterIndex; i <= last; i++)
                if (info.characterInfo[i].isVisible) { first = i; break; }
            if (first < 0) continue;

            var head = info.characterInfo[first];
            Vector2 at = grid.Pixel(info.meshInfo[head.materialReferenceIndex].vertices[head.vertexIndex]);
            Vector2 delta = new(Mathf.Round(at.x) - at.x, Mathf.Round(at.y) - at.y);
            if (Mathf.Abs(delta.x) < .01f && Mathf.Abs(delta.y) < .01f) continue;
            Vector3 offset = grid.LocalOffset(delta);
            for (int i = first; i <= last; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible) continue;
                var verts = info.meshInfo[c.materialReferenceIndex].vertices;
                for (int v = 0; v < 4; v++) verts[c.vertexIndex + v] += offset;
            }
        }
    }

    private static Vector2 Phase(Vector2 pixel) => new(pixel.x - Mathf.Floor(pixel.x), pixel.y - Mathf.Floor(pixel.y));

    private void OnRectTransformDimensionsChange() => pending = true;
    private void OnCanvasHierarchyChanged() => pending = true;
    private void OnTransformParentChanged() => pending = true;

    public static PixelText Configure(TMP_Text label, int pixels, bool bold = false)
    {
        if (!label.TryGetComponent<PixelText>(out var pixel)) pixel = label.gameObject.AddComponent<PixelText>();
        pixel.emphasis = bold;
        pixel.SetLogicalSize(pixels);
        if (!Application.isPlaying)
        {
            var face = ChooseFace(pixels > 0 ? Sizes[NearestSize(pixels)] : 12, bold);
            if (face != null) SetFace(label, face);
        }
        return pixel;
    }

    public void SetLogicalSize(int pixels)
    {
        if (logicalSize == pixels) return;
        logicalSize = pixels;
        pending = true;
    }

    internal static void Prepare()
    {
        foreach (var label in Active)
            label.PrepareForRender();
    }

    internal void PrepareForRender()
    {
        // TMP가 먼저 파괴된 라벨이 Prepare 순회에서 예외를 내면 그 프레임의 뒤 라벨이 모두 크기를 못 맞춘다.
        if (text == null || !text.isActiveAndEnabled) return;
        string raw = text.text;
        if (!ReferenceEquals(checkedMarkup, raw))
        {
            if (Application.isPlaying && text.richText && TextEffectParser.HasMarkup(raw) &&
                text.GetComponentInParent<TMP_InputField>() == null)
            {
                if (!text.TryGetComponent<TMPTextEffectPlayer>(out var effect))
                    effect = text.gameObject.AddComponent<TMPTextEffectPlayer>();
                effect.AcceptMarkup(raw);
            }
            checkedMarkup = text.text;
        }
        if (!float.IsNaN(snappedPhase.x) && TryGrid(text, out var placed))
        {
            var phase = Phase(placed.Pixel(Vector3.zero));
            if (Mathf.Abs(phase.x - snappedPhase.x) > .01f || Mathf.Abs(phase.y - snappedPhase.y) > .01f)
            {
                snappedPhase = phase;
                text.havePropertiesChanged = true;
                text.SetVerticesDirty();
            }
        }
        var scale = transform.lossyScale;
        var canvas = text.canvas;
        bool worldText = canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace;
        float lens = worldText && PixelViewport.WorldCamera != null ? PixelViewport.WorldCamera.orthographicSize : 0;
        if (!pending && lens == previousLens && scale == previousScale && previousText == text.text &&
            appliedFace != null && text.font == appliedFace && text.fontSharedMaterial == appliedFace.material &&
            Mathf.Abs(text.fontSize - appliedSize) <= .001f && !text.enableAutoSizing) return;
        if (!TryGrid(text, out var grid)) return;

        float units = grid.VerticalScale * (text.isOrthographic ? 1f : .1f);
        if (units <= .0001f) return;
        if (preferredPixels <= 0f) preferredPixels = authoredSize * units;
        int index = NearestSize(logicalSize > 0 ? logicalSize : preferredPixels);
        text.enableAutoSizing = false;
        text.fontStyle &= ~FontStyles.Bold;
        while (true)
        {
            int pixels = Sizes[index];
            var face = ChooseFace(pixels, emphasis);
            if (face == null) return;

            if (resolveFace!=null) face=resolveFace(face);
            SetFace(text, face);

            float size = pixels / (units * face.faceInfo.scale);
            if (Mathf.Abs(text.fontSize - size) > .001f) text.fontSize = size;
            appliedFace = face;
            appliedSize = size;
            if (!fit || index == 0 || FitsCurrentRect()) break;
            index--;
        }

        previousLens = lens;
        previousScale = scale;
        previousText = text.text;
        pending = false;
    }

    private static void SetFace(TMP_Text label, TMP_FontAsset face)
    {
        if (label.font != face) label.font = face;
        if (label.fontSharedMaterial != face.material) label.fontSharedMaterial = face.material;
    }

    private bool FitsCurrentRect()
    {
        Vector2 bounds = text.rectTransform.rect.size;
        if (bounds.x <= 0f || bounds.y <= 0f) return true;
        var margin = text.margin;
        var available = new Vector2(bounds.x - margin.x - margin.z, bounds.y - margin.y - margin.w);
        if (available.x <= 0f || available.y <= 0f) return true;
        var preferred = text.GetPreferredValues(text.text, available.x, available.y);
        return preferred.x <= bounds.x + .5f && preferred.y <= bounds.y + .5f;
    }

    private static int NearestSize(float request)
    {
        for (int index = 0; index < Sizes.Length - 1; index++)
            if (request <= (Sizes[index] + Sizes[index + 1]) * .5f) return index;
        return Sizes.Length - 1;
    }

    // 크기 → 글꼴 단계. 단계표 원본은 PixelFontAssetBuilder.Faces이고 PixelTypographyCheck가 둘이 맞는지 본다.
    internal static TMP_FontAsset ChooseFace(int pixels, bool bold)
    {
        string face = pixels switch
        {
            8 => "Micro",
            10 or 20 => "Small",
            15 or 30 or 45 => "Large",
            _ => bold ? "Emphasis" : "Body"
        };
        if (!Faces.TryGetValue(face, out var asset) || asset == null)
        {
            asset = Resources.Load<TMP_FontAsset>("PixelFonts/" + face);
            if (asset != null) Faces[face] = asset;
        }
        return asset;
    }

#if UNITY_EDITOR || LEVEL_WORKSHOP
    // 정적 비트맵 아틀라스 다섯 개 중 하나라도 없는 글자. 공백·제어 문자는 뺀다. 게임 UI는 크기마다 다른 아틀라스를 쓰므로 모두 본다.
    // 제작실 화면만 부르므로 일반 배포판에는 넣지 않는다.
    internal static string MissingGlyphs(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var missing = new SortedSet<char>();
        foreach (int size in new[] { 8, 10, 12, 15 })
        foreach (bool bold in new[] { false, true })
        {
            var face = ChooseFace(size, bold);
            if (face == null || face.HasCharacters(text, out List<char> absent) || absent == null) continue;
            foreach (char c in absent) if (!char.IsWhiteSpace(c) && !char.IsControl(c)) missing.Add(c);
        }
        return string.Concat(missing);
    }
#endif

    internal static bool TryGrid(TMP_Text label, out GlyphGrid grid)
    {
        grid = default;
        if (PixelArtUpscaleRig.RenderCamera == null) return false;
        Transform origin = label.transform;
        if (label is TextMeshProUGUI ui)
        {
            var canvas = ui.canvas;
            if (canvas == null) return false;
            var root = canvas.rootCanvas;
            if (root.renderMode != RenderMode.WorldSpace)
            {
                // Screen labels belong to the logical canvas. The camera can move between layout and drawing.
                var rect = ((RectTransform)root.transform).rect;
                if (rect.width <= 0 || rect.height <= 0) return false;
                var local = Matrix4x4.identity;
                for (var node = origin; node != root.transform; node = node.parent)
                    local = Matrix4x4.TRS(node.localPosition, node.localRotation, node.localScale) * local;
                var ratio = new Vector2(PixelViewport.Width / rect.width, PixelViewport.Height / rect.height);
                grid = new GlyphGrid(Vector2.Scale((Vector2)local.MultiplyPoint3x4(Vector3.zero) - rect.min, ratio),
                    Vector2.Scale(local.MultiplyVector(Vector3.right), ratio),
                    Vector2.Scale(local.MultiplyVector(Vector3.up), ratio));
                return grid.IsValid;
            }
            if (PixelViewport.CanvasCamera(canvas) == null) return false;
            var pixel = PixelViewport.CanvasToGamePoint(canvas, origin.position);
            var horizontal = PixelViewport.CanvasToGamePoint(canvas, origin.TransformPoint(Vector3.right));
            var vertical = PixelViewport.CanvasToGamePoint(canvas, origin.TransformPoint(Vector3.up));
            grid = new GlyphGrid(pixel, horizontal - pixel, vertical - pixel);
        }
        else
        {
            if (!PixelViewport.TryWorldToGamePoint(origin.position, out var pixel)
                || !PixelViewport.TryWorldToGamePoint(origin.TransformPoint(Vector3.right), out var horizontal)
                || !PixelViewport.TryWorldToGamePoint(origin.TransformPoint(Vector3.up), out var vertical)) return false;
            grid = new GlyphGrid(pixel, horizontal - pixel, vertical - pixel);
        }
        return grid.IsValid;
    }

    internal readonly struct GlyphGrid
    {
        private readonly Vector2 origin;
        private readonly Vector2 horizontal;
        private readonly Vector2 vertical;
        private readonly float determinant;

        internal GlyphGrid(Vector2 origin, Vector2 horizontal, Vector2 vertical)
        {
            this.origin = origin;
            this.horizontal = horizontal;
            this.vertical = vertical;
            determinant = horizontal.x * vertical.y - horizontal.y * vertical.x;
        }

        internal float VerticalScale => vertical.magnitude;
        internal Vector2 Pixel(Vector3 local) => origin + horizontal * local.x + vertical * local.y;
        internal bool IsValid => Mathf.Abs(determinant) > .000001f;

        internal Vector3 LocalOffset(Vector2 pixel)
            => new((vertical.y * pixel.x - vertical.x * pixel.y) / determinant,
                (horizontal.x * pixel.y - horizontal.y * pixel.x) / determinant, 0f);
    }
}
