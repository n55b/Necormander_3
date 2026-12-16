using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
        CheckInlineIconsAttachOrder();
        foreach (var (name, _, pixels, _) in PixelFontAssetBuilder.Faces)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"Assets/Resources/PixelFonts/{name}.asset");
            Require(font != null && font.faceInfo.pointSize == pixels && IsBitmap(font), $"native font {name} at {pixels}px");
            Require(PixelText.ChooseFace(pixels, name == "Emphasis")?.name == "Pixel " + name, $"PixelText.ChooseFace({pixels}) picks {name}");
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
            string shield = new ItemShieldProcEffect { amount = 1.5f }.AutoDescribe(1);
            Require(shield.EndsWith(" 1.5", StringComparison.Ordinal), "invariant decimal in item text: " + shield);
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

    // X24-22(C-135): 효과 재생기를 VectorUiInlineIcons보다 먼저 붙이면 재생기 Awake가 null을 기억한다.
    // 그러면 LateUpdate의 Pose가 기준 메시(TMP 비트맵 아이콘이 보이는 색)를 되살려 비트맵과 벡터 아이콘이 겹쳐 그려진다.
    // 플레이에서 AddComponent는 그 자리에서 Awake·OnEnable을 부르지만 에디트 모드는 부르지 않으므로 같은 순서로 직접 부른다.
    private static void CheckInlineIconsAttachOrder()
    {
        var sprites = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>("Assets/Resources/Sprite Assets/Tutorial.asset");
        Require(sprites != null, "Tutorial inline sprite asset");
        sprites.UpdateLookupTables();
        int index = sprites.spriteCharacterTable.FindIndex(c => c.glyph is TMP_SpriteGlyph g && VectorUiCatalog.TryGet(g.sprite, out _));
        Require(index >= 0, "a vector-cataloged inline sprite in Tutorial.asset");

        var canvas = new GameObject("PixelTypographyCheck inline icons", typeof(RectTransform), typeof(Canvas)) { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var holder = new GameObject("Label", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
            holder.transform.SetParent(canvas.transform, false);
            var label = holder.AddComponent<TextMeshProUGUI>();
            label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/PixelFonts/Body.asset");
            label.spriteAsset = sprites;
            label.rectTransform.sizeDelta = new Vector2(200, 40);
            var effect = holder.AddComponent<TMPTextEffectPlayer>();
            Invoke(effect, "Awake");
            Invoke(effect, "OnEnable");
            var icons = holder.AddComponent<VectorUiInlineIcons>();
            Invoke(icons, "Awake");
            Invoke(icons, "OnEnable");

            label.text = $"체<sprite index={index}>";   // '체'는 위 bilingual 견본이 보장하는 글자
            effect.PlayPreset("Wave");
            Require(effect.PlayingPreset != null, "looping Wave preset for the inline icon check");
            label.ForceMeshUpdate();
            Invoke(effect, "LateUpdate");

            var info = label.textInfo;
            int found = 0;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (!ch.isVisible || ch.elementType != TMP_TextElementType.Sprite) continue;
                found++;
                byte alpha = info.meshInfo[ch.materialReferenceIndex].colors32[ch.vertexIndex].a;
                Require(alpha == 0, $"vector inline icon hides TMP's bitmap quad when the effect player is attached first (alpha {alpha})");
            }
            Require(found == 1, "inline sprite glyph in the attach-order label");
            Invoke(icons, "OnDisable");
            Invoke(effect, "OnDisable");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(canvas);
        }
    }

    private static void Invoke(object target, string method)
        => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(target, null);

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("[PixelTypographyCheck] " + label);
    }
}
