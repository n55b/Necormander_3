using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public static class PixelTypographyCheck
{
    private static readonly string[] Roots = { "Assets/Prefabs", "Assets/Resources" };
    private static readonly Regex RichTextTag = new("<[^<>]+>");

    [MenuItem("Tools/UI/Verify Pixel Typography")]
    public static void Run()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run in Edit Mode.");
        CheckInvariantNumbers();
        foreach (var (name, pixels) in new[] { ("Micro", 8), ("Small", 10), ("Body", 12), ("Emphasis", 12), ("Large", 15) })
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"Assets/Resources/PixelFonts/{name}.asset");
            Require(font != null && font.faceInfo.pointSize == pixels && IsBitmap(font), $"native font {name} at {pixels}px");
            Require(font.HasCharacters("English 한국어 체력 콘텐츠 수치 123 / +−%"), $"{name} bilingual sample");
            foreach (var texture in font.atlasTextures)
            {
                Require(texture.format == TextureFormat.Alpha8 && texture.isReadable, name + " glyph alpha texture");
                foreach (byte alpha in texture.GetRawTextureData<byte>())
                    if (alpha != 0 && alpha != 255)
                        throw new InvalidOperationException($"[PixelTypographyCheck] {name} contains filtered glyph alpha ({alpha}).");
            }
        }

        int prefabCount = 0;
        int sceneCount = 0;
        var report = new System.Text.StringBuilder("asset\tlabel\tanchor\tlocalSize\tparentScale\tfont\n");
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", Roots))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root != null) prefabCount += Inspect(root, path, report);
        }

        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                    sceneCount += Inspect(root, path, report);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        if (Application.isBatchMode)
        {
            Directory.CreateDirectory(ProjectVerification.Output);
            File.WriteAllText(Path.Combine(ProjectVerification.Output, "pixel-typography.tsv"), report.ToString());
        }
        Require(prefabCount > 0 && sceneCount > 0, "authored text inventory");
        Debug.Log($"[PixelTypographyCheck] PASS — {prefabCount} prefab labels, {sceneCount} scene instances, five monochrome static atlases.");
    }

    private static int Inspect(GameObject root, string file, System.Text.StringBuilder report)
    {
        var legacy = root.GetComponentInChildren<Text>(true);
        Require(legacy == null, $"{file}: legacy UI Text at {legacy?.name}");

        var labels = root.GetComponentsInChildren<TMP_Text>(true);
        foreach (var label in labels)
        {
            string asset = $"{file}: {label.name}";
            Require(label.TryGetComponent<PixelText>(out _) && IsBitmap(label.font) && !label.enableAutoSizing,
                $"{asset}: authored PixelText and bitmap");
            Require(label.fontSharedMaterial != null && label.fontSharedMaterial.mainTexture == label.font.atlasTexture,
                $"{asset}: font material uses the bitmap atlas");
            string words = RichTextTag.Replace(label.text ?? "", "").Trim();
            Require(words.Length == 0 || label.font.HasCharacters(words),
                $"{asset}: authored glyph coverage ({string.Join(" ", words.Distinct().Where(c => !char.IsWhiteSpace(c) && !label.font.HasCharacter(c)))})");
            var rect = label.rectTransform;
            report.Append(file).Append('\t').Append(AnimationUtility.CalculateTransformPath(rect, root.transform)).Append('\t')
                .Append(rect.anchoredPosition).Append('\t').Append(rect.rect.size).Append('\t')
                .Append(rect.lossyScale).Append('\t').AppendLine(label.font.name);
        }
        return labels.Length;
    }

    private static bool IsBitmap(TMP_FontAsset font)
        => font != null && font.atlasPopulationMode == AtlasPopulationMode.Static
            && AssetDatabase.GetAssetPath(font).StartsWith("Assets/Resources/PixelFonts/", StringComparison.Ordinal)
            && font.atlasRenderMode == GlyphRenderMode.RASTER_HINTED
            && font.atlasTextures.All(texture => texture != null && texture.filterMode == FilterMode.Point && texture.mipmapCount == 1);

    // X26-1·X26-2: 소수점이 ','인 문화권(de-DE 등) PC에서도 툴팁 수치가 '1.5'로 나와야 한다(B-011).
    // RuntimeCulture.Apply가 비면 de-DE가 남아 여기서 실패한다. 문화권은 에디터 도메인 전체에 걸리므로 finally에서 되돌린다.
    private static void CheckInvariantNumbers()
    {
        var current = CultureInfo.CurrentCulture;
        var threadDefault = CultureInfo.DefaultThreadCurrentCulture;
        try
        {
            var german = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentCulture = german;
            CultureInfo.DefaultThreadCurrentCulture = german;
            RuntimeCulture.Apply();
            Require(Equals(CultureInfo.CurrentCulture, CultureInfo.InvariantCulture) &&
                Equals(CultureInfo.DefaultThreadCurrentCulture, CultureInfo.InvariantCulture), "RuntimeCulture.Apply sets the invariant culture");

            // 실제 아이템 효과 문구에서 숫자 사이 ','는 문화권 소수점이 새어 나온 것이다.
            var decimalComma = new Regex(@"\d,\d");
            int effects = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:ItemSO"))
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemSO>(AssetDatabase.GUIDToAssetPath(guid));
                if (item == null || item.effects == null) continue;
                foreach (var effect in item.effects.Where(e => e != null))
                {
                    effects++;
                    string text = effect.AutoDescribe(1);
                    Require(!decimalComma.IsMatch(text), $"{item.name}: item number uses a culture decimal comma: {text}");
                }
            }
            Require(effects > 0, "item effects to describe");
            // 지금 아이템 수치는 대부분 비율(0.04 → 4%)이라 정수로 나온다. 소수 하나는 직접 만들어 단언이 비지 않게 한다.
            string shield = new ItemRoomEntryShieldEffect { amount = 1.5f }.AutoDescribe(1);
            Require(shield.EndsWith("+1.5", StringComparison.Ordinal), "invariant decimal in item text: " + shield);
            // X26-2: Invariant의 P0는 '50 %'(공백)라 백분율은 '0' 형식 뒤에 '%'를 붙인다. GroundItem·SceneLoader가 같은 식을 쓴다.
            float progress = 0.5f;
            Require($"{progress * 100f:0}%" == "50%", "percent text without a culture space");
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
            CultureInfo.DefaultThreadCurrentCulture = threadDefault;
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("[PixelTypographyCheck] " + label);
    }
}
