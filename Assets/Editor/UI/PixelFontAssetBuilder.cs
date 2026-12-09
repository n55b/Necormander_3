using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

public static class PixelFontAssetBuilder
{
    private const string Sources = "Assets/TextMesh Pro/Fonts/";
    private const string Destination = "Assets/Resources/PixelFonts";
    // 픽셀 글꼴 단계표 하나. 굽기 순서·제작실 카탈로그(WorkshopBuild.Bake)·검사(PixelTypographyCheck)가 이 표를 읽는다.
    // 런타임 크기 → 글꼴 선택은 PixelText.ChooseFace이고, 검사가 두 쪽이 맞는지 본다.
    internal static readonly (string face, string ttf, int px, int atlas)[] Faces =
    {
        ("Micro", "Galmuri7", 8, 512), ("Small", "Galmuri9", 10, 512), ("Emphasis", "Galmuri11-Bold", 12, 512),
        ("Body", "Galmuri11", 12, 512), ("Large", "Galmuri14", 15, 1024)
    };
    private static readonly string[] ContentRoots =
        { "Assets/Scenes", "Assets/Prefabs", "Assets/Resources", "Assets/SOData", "Assets/Settings/Localization", "Assets/Scripts", "DATA" };
    private static readonly HashSet<string> ContentExtensions = new() { ".cs", ".asset", ".prefab", ".unity" };
    private static readonly Regex EscapedCharacter = new(@"\\u([A-Fa-f0-9]{4})", RegexOptions.CultureInvariant);
    // .cs의 주석 글자는 화면에 나오지 않는데 정적 아틀라스 자리만 차지한다. 축자·일반 문자열과 문자 리터럴을 먼저 잡아(1번 묶음)
    // 그대로 두고, 그 밖의 // 와 /* */만 지운다. 문자열 안의 "//"(URL 등)가 주석으로 오인되지 않게 하는 순서다.
    // 축자 보간(@$"·$@")도 축자로 잡아, 여러 줄 문자열 안의 "//"가 주석으로 지워져 글자가 빠지지 않게 한다.
    // ponytail: 보간 구멍 {…} 안에 다시 문자열을 넣은 경우는 따로 해석하지 않는다. 그런 줄이 생기면 C# 토크나이저로 바꾼다.
    private static readonly Regex CSharpComment = new(@"((?:@\$?|\$@)""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])+')|//[^\n]*|/\*.*?\*/",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    [MenuItem("Tools/UI/Rebuild Pixel Font Atlases")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
        if (!AssetDatabase.IsValidFolder(Destination))
            AssetDatabase.CreateFolder("Assets/Resources", "PixelFonts");

        uint[] characters = CollectCharacters();
        var baked = Faces.ToDictionary(f => f.face, f => Bake(f.ttf, f.face, f.px, characters, f.atlas));

        var body = baked["Body"];
        body.fontWeightTable[7] = new TMP_FontWeightPair { regularTypeface = baked["Emphasis"] };
        EditorUtility.SetDirty(body);
        AssetDatabase.SaveAssets();
        Debug.Log($"[PixelFontAssetBuilder] Five static bitmap faces baked from {characters.Length} used character candidates.");
    }

    private static uint[] CollectCharacters()
    {
        var result = new SortedSet<uint>(Enumerable.Range(32, 95).Select(value => (uint)value));
        foreach (char symbol in "×÷±−–—…·％°↑↓←→★☆♥♡▶◀◆■※　")
            result.Add(symbol);

        foreach (string directory in ContentRoots)
        foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            if (path.Replace('\\', '/').StartsWith(Destination + "/", StringComparison.Ordinal) ||
                !(directory == "DATA" ? Path.GetExtension(path) == ".json" : ContentExtensions.Contains(Path.GetExtension(path))))
                continue;
            string contents = File.ReadAllText(path);
            if (Path.GetExtension(path) == ".cs")
                contents = CSharpComment.Replace(contents, m => m.Groups[1].Value);
            foreach (char value in contents)
                if (IsGameCharacter(value)) result.Add(value);
            foreach (Match match in EscapedCharacter.Matches(contents))
            {
                char value = (char)Convert.ToInt32(match.Groups[1].Value, 16);
                if (IsGameCharacter(value)) result.Add(value);
            }
        }
        return result.ToArray();
    }

    private static bool IsGameCharacter(char value)
        => value is >= '\u00A0' and <= '\u024F'
            or >= '\u1100' and <= '\u11FF'
            or >= '\u2010' and <= '\u2044'
            or >= '\u2190' and <= '\u27BF'
            or >= '\u3000' and <= '\u3163'
            or >= '\uAC00' and <= '\uD7A3';

    private static TMP_FontAsset Bake(string source, string key, int size, uint[] characters, int atlasSize)
    {
        var face = AssetDatabase.LoadAssetAtPath<Font>(Sources + source + ".ttf");
        if (face == null) throw new FileNotFoundException($"Pixel font source {source}.");

        string path = $"{Destination}/{key}.asset";
        var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        var baked = TMP_FontAsset.CreateFontAsset(face, size, 1, GlyphRenderMode.RASTER_HINTED,
            atlasSize, atlasSize, AtlasPopulationMode.Dynamic, false);
        baked.name = "Pixel " + key;
        baked.TryAddCharacters(characters, out uint[] missing);
        if (missing != null && missing.Contains(0x2212u) && baked.characterLookupTable.TryGetValue('-', out var hyphen))
        {
            baked.characterTable.Add(new TMP_Character(0x2212, hyphen.glyph));
            missing = missing.Where(value => value != 0x2212u).ToArray();
        }
        // 원본 글꼴에 있는데 빠진 글자 = 정적 아틀라스가 넘친 것(멀티 아틀라스 꺼짐). 저장하면 런타임에 □로 나오므로
        // 저장된 에셋을 건드리기 전에 굽기를 멈춘다. 원본 글꼴에 없는 글자만 아래 로그로 남긴다.
        FontEngine.LoadFontFace(face, size);
        uint[] overflow = (missing ?? Array.Empty<uint>()).Where(value => FontEngine.TryGetGlyphIndex(value, out uint glyph) && glyph != 0).ToArray();
        if (overflow.Length > 0)
        {
            // 정상 굽기는 CopySerialized 뒤에 지우는 임시 아틀라스·재질·에셋을 여기서도 지워 메모리에 남기지 않는다.
            Object.DestroyImmediate(baked.atlasTexture);
            Object.DestroyImmediate(baked.material);
            Object.DestroyImmediate(baked);
            throw new InvalidOperationException($"[PixelFontAssetBuilder] {key} {atlasSize}² 아틀라스가 넘쳐 {overflow.Length}자가 빠졌습니다: " +
                string.Join(" ", overflow.Select(value => $"U+{value:X4}")));
        }
        baked.atlasPopulationMode = AtlasPopulationMode.Static;
        baked.boldSpacing = 0f;
        baked.boldStyle = 0f;
        baked.normalSpacingOffset = 0f;
        var atlas = baked.atlasTexture;
        atlas.name = baked.name + " Atlas";
        atlas.filterMode = FilterMode.Point;
        atlas.wrapMode = TextureWrapMode.Clamp;
        baked.material.name = baked.name + " Material";
        if (saved == null)
        {
            AssetDatabase.CreateAsset(baked, path);
            AssetDatabase.AddObjectToAsset(atlas, baked);
            AssetDatabase.AddObjectToAsset(baked.material, baked);
            saved = baked;
        }
        else
        {
            var material = baked.material;
            EditorUtility.CopySerialized(atlas, saved.atlasTexture);
            EditorUtility.CopySerialized(material, saved.material);
            saved.material.mainTexture = saved.atlasTexture;
            baked.atlasTextures = saved.atlasTextures;
            baked.material = saved.material;
            EditorUtility.CopySerialized(baked, saved);
            Object.DestroyImmediate(atlas);
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(baked);
        }

        saved.ReadFontAssetDefinition();
        EditorUtility.SetDirty(saved);
        Debug.Log($"[PixelFontAssetBuilder] {key} {size}px — {saved.characterTable.Count} glyphs, missing {string.Join(" ", (missing ?? Array.Empty<uint>()).Select(value => $"U+{value:X4}"))}.");
        return saved;
    }
}
