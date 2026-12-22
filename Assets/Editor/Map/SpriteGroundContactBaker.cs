using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal sealed class SpriteGroundContactBaker : AssetPostprocessor
{
    private const string Output = "Assets/Resources/" + SpriteGroundContacts.ResourcePath + ".json";
    private const string Root = "Assets/Resources/Sprites/";
    private static bool queued;
    private static readonly HashSet<string> pending = new(StringComparer.Ordinal);

    private static bool IsSource(string path)
    {
        if (!path.StartsWith(Root, StringComparison.Ordinal) ||
            !(path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".aseprite", StringComparison.OrdinalIgnoreCase))) return false;
        string relative = path.Substring(Root.Length);
        return relative.StartsWith("Player/") || relative.StartsWith("NPC/") || relative.StartsWith("Enemy/") ||
            relative.StartsWith("Minion/") || relative.StartsWith("Object/") || relative.StartsWith("Traps/") ||
            relative.StartsWith("Tile/Field_Object") || relative.StartsWith("Tile/Field_AnimatedObject") ||
            relative.StartsWith("Tile/Legacy/Field_Object");
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] oldPaths)
    {
        foreach (var path in imported.Concat(deleted).Concat(moved).Concat(oldPaths))
            if (IsSource(path)) pending.Add(path);
        if (queued || pending.Count == 0) return;
        queued = true;
        EditorApplication.delayCall += RefreshChanged;
    }

    private static void RefreshChanged()
    {
        queued = false;
        var changed = new HashSet<string>(pending, StringComparer.Ordinal);
        pending.Clear();
        Bake(changed);
    }

    [MenuItem("Tools/Art/Rebuild Sprite Ground Contacts")]
    public static void Rebuild() => Bake(null);

    private static void Bake(HashSet<string> changed)
    {
        Dictionary<string, SpriteGroundContacts.Sheet> existing = null;
        if (changed != null && File.Exists(Output))
            existing = JsonUtility.FromJson<SpriteGroundContacts.Table>(File.ReadAllText(Output))
                .sheets.ToDictionary(sheet => sheet.texture, StringComparer.Ordinal);
        var sheets = new List<SpriteGroundContacts.Sheet>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in AssetDatabase.GetAllAssetPaths().Where(IsSource).OrderBy(p => p,StringComparer.Ordinal))
        {
            if (existing != null && !changed.Contains(path) &&
                existing.TryGetValue(Path.GetFileNameWithoutExtension(path), out var saved))
            {
                if (!names.Add(saved.texture)) throw new InvalidDataException("Duplicate ground-contact atlas name: " + path);
                sheets.Add(saved);
                continue;
            }
            var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            if (sprites.Length == 0) continue;
            var atlas = sprites[0].texture;
            if (!names.Add(atlas.name)) throw new InvalidDataException("Duplicate ground-contact atlas name: " + path);
            var pixels = ReadAtlas(atlas);
            // Props stand on wide bases (tent pegs, splayed roots); characters keep their single-row foot contact.
            bool prop = path.StartsWith(Root + "Tile/", StringComparison.Ordinal);
            var frames = new Dictionary<RectInt,SpriteGroundContacts.Entry>();
            foreach (var sprite in sprites)
            {
                var source = sprite.rect;
                var r = new RectInt((int)source.x,(int)source.y,(int)source.width,(int)source.height);
                if (frames.ContainsKey(r)) continue;
                var low = Support(r, pixels, atlas.width, false);
                if (low.y < 0) continue;
                var footprint = prop ? Footprint(r, pixels, atlas.width) : null;
                // The contact sits mid-way along the base outline; otherwise the lowest-row centre.
                if (footprint != null) low.x = (footprint[0].x + footprint[footprint.Length-1].x) * .5f;
                else if (prop) low.x = BaseCenter(r, pixels, atlas.width, (int)low.y);
                frames.Add(r, new SpriteGroundContacts.Entry { rect = r, low = low, high = Support(r,pixels,atlas.width,true),
                    footprint = footprint });
            }
            sheets.Add(new SpriteGroundContacts.Sheet { texture = atlas.name,
                frames = frames.Values.OrderBy(f => f.rect.y).ThenBy(f => f.rect.x).ThenBy(f => f.rect.width).ThenBy(f => f.rect.height).ToArray() });
        }
        string json = JsonUtility.ToJson(new SpriteGroundContacts.Table { sheets = sheets.ToArray() });
        if (!File.Exists(Output) || File.ReadAllText(Output) != json)
        {
            File.WriteAllText(Output,json);
            AssetDatabase.ImportAsset(Output);
        }
    }

    private static Vector2 Support(RectInt rect, Color32[] pixels, int stride, bool top)
    {
        for (int row = 0; row < rect.height; row++)
        {
            int y = top ? rect.height-1-row : row;
            int start = (rect.y+y)*stride+rect.x;
            int first = rect.width, last = -1;
            for (int x = 0; x < rect.width; x++)
            {
                if (pixels[start+x].a < 128) continue;
                first = Mathf.Min(x,first);
                last = x;
            }
            if (last < first) continue;
            int mid = (first+last)/2;
            for (int d = 0; d <= last-first; d++)
            {
                if (mid-d >= first && pixels[start+mid-d].a >= 128) { mid -= d; break; }
                if (mid+d <= last && pixels[start+mid+d].a >= 128) { mid += d; break; }
            }
            return new Vector2(mid+.5f,top ? y+1 : y);
        }
        return new Vector2(0,-1);
    }

    // Centre of the opaque span across the lowest few rows, so one root tip or tent peg does not own the contact.
    private static float BaseCenter(RectInt rect, Color32[] pixels, int stride, int bottom)
    {
        int band = Mathf.Max(2, Mathf.RoundToInt(rect.height * .04f));
        int first = rect.width, last = -1;
        for (int y = bottom; y < Mathf.Min(rect.height, bottom + band); y++)
        {
            int start = (rect.y+y)*stride+rect.x;
            for (int x = 0; x < rect.width; x++)
            {
                if (pixels[start+x].a < 128) continue;
                first = Mathf.Min(first,x);
                last = Mathf.Max(last,x);
            }
        }
        return last < first ? rect.width * .5f : (first + last + 1) * .5f;
    }

    // Lower convex hull of each column's lowest opaque texel: the outline a sloped base rests on.
    // Hull bridges doorways and gaps so openings do not read as raised ground.
    private static Vector2[] Footprint(RectInt rect, Color32[] pixels, int stride)
    {
        var bottom = new int[rect.width];
        float lowestBottom = float.MaxValue;
        for (int x = 0; x < rect.width; x++)
        {
            bottom[x] = -1;
            for (int y = 0; y < rect.height; y++)
                if (pixels[(rect.y+y)*stride+rect.x+x].a >= 128) { bottom[x] = y; lowestBottom = Mathf.Min(lowestBottom, y); break; }
        }
        // Overhangs are not ground. Walk out from the lowest column and skip columns whose underside jumps well above
        // the base just walked (a leaning totem's body, a fence rail between posts); a gentle climb is a sloped base.
        int start = 0;
        for (int x = 0; x < rect.width; x++) if (bottom[x] >= 0 && bottom[x] == lowestBottom) { start = x; break; }
        var kept = new bool[rect.width];
        kept[start] = true;
        for (int dir = -1; dir <= 1; dir += 2)
        {
            int last = bottom[start];
            for (int x = start + dir; x >= 0 && x < rect.width; x += dir)
            {
                if (bottom[x] < 0) continue;
                if (bottom[x] - last > 8 || bottom[x] - lowestBottom > rect.height * .3f) continue;
                kept[x] = true;
                last = bottom[x];
            }
        }
        var points = new List<Vector2>();
        for (int x = 0; x < rect.width; x++) if (kept[x]) points.Add(new Vector2(x+.5f, bottom[x]));
        if (points.Count < 2) return null;
        var hull = new List<Vector2>();
        foreach (var p in points)
        {
            while (hull.Count >= 2)
            {
                Vector2 a = hull[hull.Count-2], b = hull[hull.Count-1];
                if ((b.x-a.x)*(p.y-a.y) - (b.y-a.y)*(p.x-a.x) > 0) break;
                hull.RemoveAt(hull.Count-1);
            }
            hull.Add(p);
        }
        // A level base is the old single floor line; skip it to keep the table small.
        float lowest = float.MaxValue, highest = float.MinValue;
        foreach (var p in hull) { lowest = Mathf.Min(lowest,p.y); highest = Mathf.Max(highest,p.y); }
        return highest - lowest < 2 ? null : hull.ToArray();
    }

    internal static Color32[] ReadAtlas(Texture2D atlas)
    {
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(atlas.width,atlas.height,0,RenderTextureFormat.ARGB32);
        var copy = new Texture2D(atlas.width,atlas.height,TextureFormat.RGBA32,false);
        try
        {
            Graphics.Blit(atlas,rt);
            RenderTexture.active = rt;
            copy.ReadPixels(new Rect(0,0,atlas.width,atlas.height),0,0);
            copy.Apply();
            return copy.GetPixels32();
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(copy); }
    }
}
