using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// One-shot applier for ARTIST/UI/UI_Kit.aseprite. Layout values are canvas units of the 960×540
// authoring canvas: 1 art pixel = 1.5 units, so sliced images use pixelsPerUnitMultiplier 2/3.
public static class UIKitApply
{
    private const string Sheet = "Assets/Resources/Sprites/UI/UI_Kit.png";
    private const float Px = 1.5f;
    private const float Ppum = 1f / Px;
    private static Dictionary<string, Sprite> sprites;
    private static readonly List<string> log = new();

    private static Sprite S(string name)
    {
        sprites ??= AssetDatabase.LoadAllAssetsAtPath(Sheet).OfType<Sprite>().ToDictionary(s => s.name);
        if (!sprites.TryGetValue(name, out var sprite)) throw new Exception("UI_Kit에 없는 조각: " + name);
        return sprite;
    }

    private static Transform Find(Transform root, string path)
    {
        var t = root.Find(path);
        if (t == null) throw new Exception($"{root.name}/{path} 없음");
        return t;
    }

    private static RectTransform Rect(Transform root, string path) => (RectTransform)Find(root, path);

    private static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    private static Image Paint(Transform t, string sprite, Image.Type type, Color? color = null, bool dropSkin = true)
    {
        if (dropSkin)
            foreach (var part in t.GetComponents<UISkinPart>()) UnityEngine.Object.DestroyImmediate(part, true);
        var image = t.GetComponent<Image>();
        if (image == null) throw new Exception(t.name + "에 Image 없음");
        image.sprite = S(sprite);
        image.overrideSprite = null;
        image.type = type;
        image.pixelsPerUnitMultiplier = Ppum;
        if (color.HasValue) image.color = color.Value;
        log.Add($"{t.name} ← {sprite}");
        return image;
    }

    [MenuItem("Tools/UI/UI 키트/1 인게임 HUD 적용")]
    public static void ApplyHud()
    {
        log.Clear();
        sprites = null;
        try
        {
            ApplySkin();
            ApplyPlayerState();
            ApplyMiniMap();
            ApplyBossBar();
            AssetDatabase.SaveAssets();
            Debug.Log("[UI 키트] HUD 적용 완료 " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] HUD 적용 실패: " + e); }
    }

    // UI.png sprites UI_Enemy_HPFrame / UI_Enemy_HPBar, matched by local file id.
    private static readonly (long from, string to)[] EnemyBar =
    {
        (-1557013538026691241, "UIKit_EnemyHpFrame"),
        (82707731993968007, "UIKit_EnemyHpFill"),
    };

    private static string EnemyTarget(Image image)
    {
        if (image.sprite == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(image.sprite, out string guid, out long id) ||
            guid != "0e0c10cd3ab210e4a9ea1660e799fa15") return null;
        return EnemyBar.FirstOrDefault(p => p.from == id).to;
    }

    [MenuItem("Tools/UI/UI 키트/2 적 체력바 적용")]
    public static void ApplyEnemyBars() => EnemyBars(true);

    [MenuItem("Tools/UI/UI 키트/2a 적 체력바 조사")]
    public static void InspectEnemyBars() => EnemyBars(false);

    private static void EnemyBars(bool write)
    {
        log.Clear();
        sprites = null;
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // Variants inherit the change from their base prefab, so only edit objects the prefab owns.
                var hits = asset.GetComponentsInChildren<Image>(true)
                    .Where(i => EnemyTarget(i) != null && PrefabUtility.GetCorrespondingObjectFromSource(i) == null).ToList();
                if (hits.Count == 0) continue;
                foreach (var i in hits)
                    log.Add($"{path} :: {i.transform.name} {i.sprite.name} size={i.rectTransform.rect.size} type={i.type} ppum={i.pixelsPerUnitMultiplier} col={i.color} fill={i.fillMethod} scale={i.transform.lossyScale}");
                if (!write) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // Frames first, so each fill can size itself from the converted frame next to it.
                    foreach (var i in root.GetComponentsInChildren<Image>(true).OrderBy(x => EnemyTarget(x) == "UIKit_EnemyHpFrame" ? 0 : 1))
                    {
                        string to = EnemyTarget(i);
                        if (to == null || PrefabUtility.GetCorrespondingObjectFromSource(i) != null) continue;
                        float ppum = i.pixelsPerUnitMultiplier;
                        bool frame = to == "UIKit_EnemyHpFrame";
                        // The 35×7 frame fills its 5:1 rect exactly; the 29×3 fill sits 3 px / 2 px inside it.
                        var image = Paint(i.transform, to, frame ? Image.Type.Simple : i.type, Color.white, false);
                        image.pixelsPerUnitMultiplier = ppum;
                        if (!frame)
                        {
                            var frameRect = root.GetComponentsInChildren<Image>(true).FirstOrDefault(x => x.transform.parent == i.transform.parent && x != i && x.sprite != null && x.sprite.name == "UIKit_EnemyHpFrame");
                            float width = frameRect != null ? frameRect.rectTransform.sizeDelta.x : 1f;
                            i.rectTransform.sizeDelta = new Vector2(width * 29f / 35f, width * 3f / 35f);
                        }
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            Debug.Log($"[UI 키트] 적 체력바 {(write ? "적용" : "조사")} " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] 적 체력바 실패: " + e); }
    }

    // ─── 보상 카드 (RewardSelectionUI는 640×360 논리 프레임: 1 단위 = 1 px) ───────────────
    [MenuItem("Tools/UI/UI 키트/3 보상 카드 적용")]
    public static void ApplyReward()
    {
        log.Clear();
        sprites = null;
        try
        {
            const string cardPath = "Assets/Prefabs/UI/Reward Selection/RewardCard 1.prefab";
            var card = PrefabUtility.LoadPrefabContents(cardPath);
            try
            {
                var layout = card.GetComponent<LayoutElement>();
                layout.minWidth = layout.preferredWidth = 176;
                layout.minHeight = layout.preferredHeight = 218;
                var back = Find(card.transform, "Background Image");
                back.GetComponent<RewardCardSurface>().enabled = false;
                var art = back.Find("Kit Card") ?? new GameObject("Kit Card", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).transform;
                art.SetParent(back, false);
                art.SetAsFirstSibling();
                var rect = (RectTransform)art;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var image = Paint(art, "UIKit_Card", Image.Type.Sliced, Color.white);
                image.pixelsPerUnitMultiplier = 1;
                image.raycastTarget = false;
                // Portrait, name and description keep their places; the board centres the name under the band.
                Rect(card.transform, "Name").GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
                PrefabUtility.SaveAsPrefabAsset(card, cardPath);
                log.Add("RewardCard 저장");
            }
            finally { PrefabUtility.UnloadPrefabContents(card); }

            const string uiPath = "Assets/Prefabs/UI/Reward Selection/RewardSelectionUI.prefab";
            var ui = PrefabUtility.LoadPrefabContents(uiPath);
            try
            {
                // Card (232,78) 176×218 and SKIP pill (281,299) 77×22 on the 640×360 board.
                Rect(ui.transform, "Background Image/RewardCard Layout Group").anchoredPosition = new Vector2(0, 180 - 187);
                var skip = Rect(ui.transform, "Background Image/Skip Button");
                Place(skip, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-.5f, 180 - 310), new Vector2(77, 22));
                skip.GetComponent<RewardSkipSurface>().enabled = false;
                var art = skip.Find("Kit Skip") ?? new GameObject("Kit Skip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).transform;
                art.SetParent(skip, false);
                art.SetAsFirstSibling();
                var rect = (RectTransform)art;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var image = Paint(art, "UIKit_SkipButton", Image.Type.Sliced, Color.white);
                image.pixelsPerUnitMultiplier = 1;
                var caption = Rect(skip, "Text (TMP)");
                caption.anchoredPosition = Vector2.zero;
                caption.sizeDelta = Vector2.zero;
                caption.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
                // The surface drew the button; the kit image now receives the pointer.
                skip.GetComponent<Button>().targetGraphic = image;
                PrefabUtility.SaveAsPrefabAsset(ui, uiPath);
                log.Add("RewardSelectionUI 저장");
            }
            finally { PrefabUtility.UnloadPrefabContents(ui); }
            Debug.Log("[UI 키트] 보상 카드 적용 완료 " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] 보상 카드 실패: " + e); }
    }

    // ─── C·V 창 (960×540 캔버스: 1 px = 1.5 단위) ─────────────────────────────────────
    private static void Skin(UISkinSettings.SkinEntry entry, string sprite, float scale = Px)
    {
        entry.sprite = sprite == null ? null : S(sprite);
        entry.color = Color.white;
        entry.drawMode = UISkinSettings.SkinEntry.DrawMode.Sliced;
        entry.pixelScale = scale;
    }

    private static void Hide(Transform t)
    {
        foreach (var part in t.GetComponents<UISkinPart>()) UnityEngine.Object.DestroyImmediate(part, true);
        t.GetComponent<Image>().enabled = false;
        log.Add(t.name + " 바탕 숨김 (키트 패널이 그림)");
    }

    [MenuItem("Tools/UI/UI 키트/4 C·V 창 적용")]
    public static void ApplyInventory()
    {
        log.Clear();
        sprites = null;
        try
        {
            var skin = AssetDatabase.LoadAssetAtPath<UISkinSettings>("Assets/Resources/UI/UISkinSettings.asset");
            Undo.RecordObject(skin, "UI 키트 스킨");
            // Windows without their own kit panel become a plain plate in the kit colour.
            skin.windowFrame.sprite = null;
            skin.windowFrame.color = new Color32(55, 56, 66, 255);
            Skin(skin.infoPanel, "UIKit_BoxPlate");
            Skin(skin.itemListBack, "UIKit_BoxDark");
            Skin(skin.tabOuter, "UIKit_ButtonSmall");
            skin.tabFace.sprite = null;
            skin.tabFace.color = new Color(0, 0, 0, 0);
            Skin(skin.itemSlot, "UIKit_Slot");
            Skin(skin.itemDetailFrame, "UIKit_SlotLarge");
            Skin(skin.smallIconSlot, "UIKit_Slot");
            EditorUtility.SetDirty(skin);
            log.Add("UISkinSettings: 창·칸·탭 = UI_Kit");

            const string loadoutPath = "Assets/Prefabs/UI/SkillExplainUI.prefab";
            var loadout = PrefabUtility.LoadPrefabContents(loadoutPath);
            try
            {
                var stats = Rect(loadout.transform, "LoadoutPanel/StatsPanel");
                stats.anchoredPosition = new Vector2(stats.anchoredPosition.x, -2 * Px);
                stats.sizeDelta = new Vector2(147 * Px, 320 * Px);
                Paint(stats, "UIKit_CPanel", Image.Type.Simple, Color.white);
                Hide(Find(stats, "Summary"));
                // Keep the heading below the kit header's 2 px top line.
                Rect(stats, "Summary/Heading").anchoredPosition = new Vector2(12, -11);
                Hide(Find(stats, "PlayerStats"));
                var expand = Rect(stats, "ExpandButton");
                expand.sizeDelta = new Vector2(14 * Px, 31 * Px);
                Paint(expand, "UIKit_TabArrow", Image.Type.Simple, Color.white);
                Find(expand, "Label").gameObject.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(loadout, loadoutPath);
                log.Add("SkillExplainUI 저장");
            }
            finally { PrefabUtility.UnloadPrefabContents(loadout); }

            const string pouchPath = "Assets/Prefabs/UI/PouchUI.prefab";
            var pouch = PrefabUtility.LoadPrefabContents(pouchPath);
            try
            {
                var window = Rect(pouch.transform, "PouchWindow");
                window.anchoredPosition = new Vector2(window.anchoredPosition.x, -2 * Px);
                window.sizeDelta = new Vector2(455 * Px, 320 * Px);
                Paint(window, "UIKit_VPanel", Image.Type.Simple, Color.white);
                Hide(Find(window, "InventoryPanel"));
                Hide(Find(window, "InventoryPanel/ItemArea"));
                Hide(Find(window, "ItemDetails"));
                // The sort tabs show the kit button through their transparent face; the face stays the click target.
                foreach (string tab in new[] { "Sort0", "Sort1", "Sort2" })
                {
                    Paint(Find(window, "InventoryPanel/" + tab), "UIKit_ButtonSmall", Image.Type.Sliced, Color.white).enabled = true;
                    Find(window, "InventoryPanel/" + tab + "/Face").GetComponent<Image>().color = new Color(0, 0, 0, 0);
                }
                PrefabUtility.SaveAsPrefabAsset(pouch, pouchPath);
                log.Add("PouchUI 저장");
            }
            finally { PrefabUtility.UnloadPrefabContents(pouch); }
            AssetDatabase.SaveAssets();
            Debug.Log("[UI 키트] C·V 창 적용 완료 " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] C·V 창 실패: " + e); }
    }

    // ─── 설정창 (OptionScene, 640×360 캔버스: 1 단위 = 1 px) ───────────────────────────
    [MenuItem("Tools/UI/UI 키트/5 설정창 적용")]
    public static void ApplyOption()
    {
        log.Clear();
        sprites = null;
        try
        {
            const string scenePath = "Assets/Scenes/OptionScene.unity";
            var previous = EditorSceneManager.GetActiveScene().path;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("열린 씬 저장이 취소됨");
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var canvas = scene.GetRootGameObjects().First(g => g.name == "Canvas_Pause").transform;
            var window = Rect(canvas, "Panel_BackGround/Image_Option");
            // Board: window (118,62) 404×253, rows 372×37 every 46 px from y 118, close (258,276) 124×26.
            window.anchoredPosition = new Vector2(0, 180 - (62 + 126.5f));
            window.sizeDelta = new Vector2(404, 253);
            Paint(window, "UIKit_OptionWindow", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;
            Find(window, "Skin_TitleBanner").gameObject.SetActive(false);
            var title = Rect(window, "Text_NameThisImage");
            title.anchoredPosition = new Vector2(0, -19.5f);
            title.sizeDelta = new Vector2(170, 30);

            var scroll = Rect(window, "Scroll View_Option");
            scroll.anchorMin = Vector2.zero; scroll.anchorMax = Vector2.one;
            scroll.offsetMin = new Vector2(17, 44);
            scroll.offsetMax = new Vector2(-15, -56);
            foreach (var part in scroll.GetComponents<UISkinPart>()) UnityEngine.Object.DestroyImmediate(part, true);
            var scrollImage = scroll.GetComponent<Image>();
            scrollImage.sprite = null;
            scrollImage.color = new Color(0, 0, 0, 0);
            var content = scroll.GetComponent<ScrollRect>().content;
            var group = content.GetComponent<VerticalLayoutGroup>();
            group.padding = new RectOffset(0, 0, 0, 0);
            group.spacing = 9;
            int rows = 0;
            foreach (RectTransform row in content)
            {
                if (!row.name.StartsWith("Panel_")) continue;
                row.sizeDelta = new Vector2(row.sizeDelta.x, 37);
                Paint(row, "UIKit_OptionRow", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;
                rows++;
            }
            content.sizeDelta = new Vector2(content.sizeDelta.x, rows * 37 + Mathf.Max(0, rows - 1) * 9);

            var close = Rect(window, "Button_Exit");
            Place(close, new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(0, 26), new Vector2(124, 26));
            Paint(close, "UIKit_CloseButton", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("OptionScene 저장");
            if (!string.IsNullOrEmpty(previous) && previous != scenePath) EditorSceneManager.OpenScene(previous);
            Debug.Log("[UI 키트] 설정창 적용 완료 " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] 설정창 실패: " + e); }
    }

    // ─── 6 HUD 보완 + 소환수 습득/교체 창 ─────────────────────────────────────────────
    private static RectTransform Child(Transform parent, string name)
    {
        var t = parent.Find(name) ?? new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).transform;
        t.SetParent(parent, false);
        return (RectTransform)t;
    }

    private static void Stretch(RectTransform r, Vector2 inset)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = inset;
    }

    [MenuItem("Tools/UI/UI 키트/6 HUD 보완 · 소환수 선택창 적용")]
    public static void ApplyHudExtras()
    {
        log.Clear();
        sprites = null;
        try
        {
            ApplyHudDetails();
            ApplyMinionSelection();
            AssetDatabase.SaveAssets();
            Debug.Log("[UI 키트] HUD 보완 · 소환수 선택창 적용 완료 " + string.Join(" ¦ ", log));
        }
        catch (Exception e) { Debug.LogError("[UI 키트] HUD 보완 · 소환수 선택창 실패: " + e); }
    }

    private static void ApplyHudDetails()
    {
        const string path = "Assets/Prefabs/UI/Player State/PlayerStateUI.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var t = root.transform;
            // Skill icons sit inside the ring's 25 px white disc (UIKit_SkillMask), so portraits are cut to the circle.
            foreach (var (slotName, mask) in new[] { ("Icon_SummonSkill2", "UIKit_SkillMask"), ("Icon_MinionSkill", "UIKit_SkillMaskAlt") })
            {
                var slot = Rect(t, "Panel_PlayerState/Panel_Skill/" + slotName);
                var icon = (RectTransform)slot.GetComponentsInChildren<Transform>(true).First(x => x.name == "Image_SkillIcon");
                var cool = (RectTransform)slot.GetComponentsInChildren<Transform>(true).First(x => x.name == "Image_CoolTime");
                var holder = Child(slot, "Icon Mask");
                if (holder.GetComponent<Mask>() == null) holder.gameObject.AddComponent<Mask>();
                holder.GetComponent<Mask>().showMaskGraphic = true;
                Place(holder, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(25 * Px, 25 * Px));
                var disc = Paint(holder, mask, Image.Type.Simple, Color.white, false);
                disc.raycastTarget = false;
                holder.SetSiblingIndex(0);
                icon.SetParent(holder, false);
                Stretch(icon, Vector2.zero);
                // The cooldown disc covers the whole 33 px ring, above the masked portrait.
                cool.SetParent(slot, false);
                Stretch(cool, Vector2.zero);
                cool.SetSiblingIndex(1);
            }

            // Shield behind the HP fill uses the kit's teal fill; damage trails are the kit fills, half transparent.
            var hpTrack = Find(t, "Panel_PlayerState/Panel_HP/BG_HPBar/Track1006");
            Paint(Find(hpTrack, "Field_ShieldBar"), "UIKit_SwapFill", Image.Type.Simple, Color.white);
            Paint(Find(hpTrack, "Skin_DamageTrail"), "UIKit_HpFill", Image.Type.Sliced, new Color(1, 1, 1, .5f));
            Paint(Find(t, "Panel_PlayerState/Panel_HP/BG_SwapCooldown/Track1006/Skin_DamageTrail"), "UIKit_SwapFill", Image.Type.Simple, new Color(1, 1, 1, .5f));

            // Board: coin (621,319) 12 px with the amount left of it; C/V/TAB 24 px at x 562/588/614, y 333.
            var under = Rect(t, "Panel_UnderRight");
            Place(under, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-2 * Px, 3 * Px), new Vector2(76 * Px, 38 * Px));
            under.GetComponent<VerticalLayoutGroup>().spacing = 2 * Px;
            var goldSlot = Rect(under, "Panel_Gold Slot");
            goldSlot.sizeDelta = new Vector2(76 * Px, 12 * Px);
            var gold = Rect(goldSlot, "Panel_Gold");
            gold.sizeDelta = new Vector2(76 * Px, 12 * Px);
            var goldRow = gold.GetComponent<HorizontalLayoutGroup>();
            goldRow.childAlignment = TextAnchor.MiddleRight;
            goldRow.childForceExpandWidth = goldRow.childForceExpandHeight = false;
            goldRow.spacing = 2 * Px;
            goldRow.padding = new RectOffset(0, 7, 0, 0);
            var goldText = Rect(gold, "Text_Gold");
            goldText.sizeDelta = new Vector2(40 * Px, 12 * Px);
            goldText.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.MidlineRight;
            var coin = Rect(gold, "Image_Gold");
            coin.sizeDelta = new Vector2(12 * Px, 12 * Px);
            Paint(coin, "UIKit_Coin", Image.Type.Simple, Color.white);

            var buttons = Rect(under, "Panel_UIButton");
            buttons.sizeDelta = new Vector2(76 * Px, 24 * Px);
            buttons.GetComponent<HorizontalLayoutGroup>().spacing = 2 * Px;
            foreach (var (slotName, sprite) in new[] { ("Icon_Character", "UIKit_IconC"), ("Icon_Items", "UIKit_IconV"), ("Icon_Map", "UIKit_IconTab") })
            {
                var slot = Rect(buttons, slotName + " Slot");
                slot.sizeDelta = new Vector2(24 * Px, 24 * Px);
                var holder = Rect(slot, slotName);
                holder.sizeDelta = new Vector2(24 * Px, 24 * Px);
                Paint(Find(holder, "Image"), sprite, Image.Type.Simple, Color.white);
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
            log.Add("PlayerStateUI 저장");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ApplyMinionSelection()
    {
        // MainMinionSelectionUI fits a 640×360 logical frame, so 1 unit = 1 px here.
        const string path = "Assets/Prefabs/UI/Hand Slot Selection/HandSlotSelectionUI.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var panel = Find(root.transform, "MinionSelection");
            // Board: card (232,78) 176×218 → centre y -7; the button pill (281,299) h 22 → centre y -130.
            const float cardY = -7, buttonY = -130;
            foreach (var (cardName, x) in new[] { ("Current", -120f), ("Candidate", 120f) })
            {
                var card = Rect(panel, cardName);
                Place(card, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, cardY), new Vector2(176, 218));
                var back = Find(card, "Background Image");
                back.GetComponent<RewardCardSurface>().enabled = false;
                var art = Child(back, "Kit Card");
                art.SetAsFirstSibling();
                Stretch(art, Vector2.zero);
                var image = Paint(art, "UIKit_Card", Image.Type.Sliced, Color.white);
                image.pixelsPerUnitMultiplier = 1;
                image.raycastTarget = false;
                // Portrait in the band's notch, name under the band, description below it.
                Place(Rect(card, "Image"), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 73), new Vector2(48, 48));
                var name = Rect(card, "Name");
                Place(name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 28), new Vector2(154, 20));
                name.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
                Place(Rect(card, "Description"), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -42), new Vector2(150, 106));
            }
            Rect(panel, "SingleCardAnchor").anchoredPosition = new Vector2(0, cardY);
            Rect(panel, "CandidateAnchor").anchoredPosition = new Vector2(120, cardY);
            var compare = Rect(panel, "CompareHover");
            compare.anchoredPosition = new Vector2(0, cardY);
            Paint(compare, "UIKit_ButtonSmall", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;
            foreach (string details in new[] { "CurrentDetails", "CandidateDetails" })
                Paint(Find(panel, details), "UIKit_BoxPlate", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;

            foreach (var (buttonName, x) in new[] { ("Replace", -120f), ("Skip", 120f) })
            {
                var button = Rect(panel, buttonName);
                Place(button, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, buttonY), new Vector2(124, 22));
                Paint(button, "UIKit_SkipButton", Image.Type.Sliced, Color.white).pixelsPerUnitMultiplier = 1;
                // Hold progress stays inside the pill's rounded ends.
                Rect(button, "HoldProgress").sizeDelta = new Vector2(-8, -8);
                Place(Rect(button, "Label"), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(116, 22));
            }

            var ui = root.GetComponent<MainMinionSelectionUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("skipButton").objectReferenceValue = Rect(panel, "Skip");
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
            log.Add("HandSlotSelectionUI 저장");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ─── 플레이 중 미리보기 ────────────────────────────────────────────────────────────
    [MenuItem("Tools/UI/UI 키트/미리보기 · C·V 창 열기")]
    public static void PreviewInventory()
    {
        // Shows the panels directly: the real open path closes them again while no player exists.
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var ui in UnityEngine.Object.FindObjectsByType<SkillExplainUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            (typeof(SkillExplainUI).GetField("panelRoot", flags)?.GetValue(ui) as GameObject)?.SetActive(true);
        foreach (var ui in UnityEngine.Object.FindObjectsByType<PouchUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            (typeof(PouchUI).GetField("panelRoot", flags)?.GetValue(ui) as GameObject)?.SetActive(true);
    }

    [MenuItem("Tools/UI/UI 키트/미리보기 · 설정창 열기")]
    public static void PreviewOption()
    {
        // StartScene 플레이 중: 메뉴의 옵션 버튼과 같은 경로로 설정창을 연다.
        if (UnityEngine.SceneManagement.SceneManager.GetSceneByName("OptionScene").isLoaded) return;
        OptionManager.OpenDirectlyToSettings = true;
        UnityEngine.SceneManagement.SceneManager.LoadScene("OptionScene", UnityEngine.SceneManagement.LoadSceneMode.Additive);
    }

    [MenuItem("Tools/UI/UI 키트/미리보기 · 소환수 선택창 열기")]
    public static void PreviewMinionSelection()
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var ui in UnityEngine.Object.FindObjectsByType<MainMinionSelectionUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            ui.gameObject.SetActive(true);
            typeof(PixelViewport).GetMethod("FitLogicalFrame", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                ?.Invoke(null, new object[] { (RectTransform)ui.transform });
            (typeof(MainMinionSelectionUI).GetField("panel", flags)?.GetValue(ui) as GameObject)?.SetActive(true);
            ui.RefreshSlots();
        }
    }

    [MenuItem("Tools/UI/UI 키트/미리보기 · 보상 카드 열기")]
    public static void PreviewReward()
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var ui in UnityEngine.Object.FindObjectsByType<RewardSelectionUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            typeof(PixelViewport).GetMethod("FitLogicalFrame", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                ?.Invoke(null, new object[] { (RectTransform)ui.transform });
            (typeof(RewardSelectionUI).GetField("panel", flags).GetValue(ui) as GameObject)?.SetActive(true);
            var cards = typeof(RewardSelectionUI).GetField("cards", flags).GetValue(ui) as RewardCard[];
            for (int i = 0; cards != null && i < cards.Length; i++) cards[i]?.gameObject.SetActive(i == 0);
        }
    }

    private static void ApplySkin()
    {
        var skin = AssetDatabase.LoadAssetAtPath<UISkinSettings>("Assets/Resources/UI/UISkinSettings.asset");
        Undo.RecordObject(skin, "UI 키트 스킨");
        skin.hpBarFrame.sprite = S("UIKit_HpFrame");
        skin.hpBarFrame.color = Color.white;
        skin.hpBarFrame.drawMode = UISkinSettings.SkinEntry.DrawMode.Sliced;
        skin.hpBarFrame.pixelScale = Px;
        skin.gaugeFrame.sprite = S("UIKit_SwapFrame");
        skin.gaugeFrame.color = Color.white;
        skin.gaugeFrame.drawMode = UISkinSettings.SkinEntry.DrawMode.Sliced;
        skin.gaugeFrame.pixelScale = Px;
        // The kit frames already paint their own dark inside, so the old track only needs to define the inset.
        skin.gaugeTrack.sprite = null;
        skin.gaugeTrack.color = new Color(0, 0, 0, 0);
        EditorUtility.SetDirty(skin);
        log.Add("UISkinSettings: 체력바·게이지 테두리 = UI_Kit");
    }

    private static void ApplyPlayerState()
    {
        const string path = "Assets/Prefabs/UI/Player State/PlayerStateUI.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var t = root.transform;
            // Art cluster: x 239..367, y 288..353 of the 640×360 board, centered 17 px left of the screen.
            Place(Rect(t, "Panel_PlayerState"), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(-17 * Px, 7 * Px), new Vector2(128 * Px, 65 * Px));
            Place(Rect(t, "Panel_PlayerState/Panel_HP"), Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(128 * Px, 27 * Px));
            Place(Rect(t, "Panel_PlayerState/Panel_HP/BG_HPBar"), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(128 * Px, 15 * Px));
            Rect(t, "Panel_PlayerState/Panel_HP/BG_HPBar/Track1006").sizeDelta = new Vector2(-4 * Px, -6 * Px);
            var hp = Paint(Find(t, "Panel_PlayerState/Panel_HP/BG_HPBar/Track1006/Field_HPBar"), "UIKit_HpFill", Image.Type.Sliced, Color.white);
            hp.material = null;
            Place(Rect(t, "Panel_PlayerState/Panel_HP/BG_SwapCooldown"), Vector2.zero, Vector2.zero, new Vector2(2 * Px, 0), new Vector2(124 * Px, 10 * Px));
            Rect(t, "Panel_PlayerState/Panel_HP/BG_SwapCooldown/Track1006").sizeDelta = new Vector2(-4 * Px, -4 * Px);
            Paint(Find(t, "Panel_PlayerState/Panel_HP/BG_SwapCooldown/Track1006/Field_SwapCooldown"), "UIKit_SwapFill", Image.Type.Simple, Color.white);

            var state = root.GetComponent<PlayerStateUI>();
            var so = new SerializedObject(state);
            so.FindProperty("swapReadyColor").colorValue = Color.white;
            so.FindProperty("swapUnavailableColor").colorValue = new Color(.55f, .55f, .55f, 1);
            so.ApplyModifiedPropertiesWithoutUndo();

            Place(Rect(t, "Panel_PlayerState/Panel_Skill"), Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(128 * Px, 65 * Px));
            // Rings: 33 px at (270,288) and (305,288). Their inner white disc is 25 px.
            var standby = Rect(t, "Panel_PlayerState/Panel_Skill/Icon_SummonSkill2");
            Place(standby, Vector2.zero, new Vector2(.5f, .5f), new Vector2(47.5f * Px, 48.5f * Px), new Vector2(33 * Px, 33 * Px));
            Paint(standby, "UIKit_SkillRing", Image.Type.Simple, Color.white);
            Find(standby, "Skin_Frame").gameObject.SetActive(false);
            Find(standby, "Text (TMP)").gameObject.SetActive(false);
            Rect(standby, "Image_SkillIcon").sizeDelta = new Vector2(-8 * Px, -8 * Px);
            var standbyCool = Rect(standby, "Image_SkillIcon/Image_CoolTime");
            standbyCool.sizeDelta = new Vector2(8 * Px, 8 * Px);
            Paint(standbyCool, "UIKit_SkillDisc", Image.Type.Filled, new Color(1, 1, 1, .8f));

            var active = Rect(t, "Panel_PlayerState/Panel_Skill/Icon_MinionSkill");
            Place(active, Vector2.zero, new Vector2(.5f, .5f), new Vector2(82.5f * Px, 48.5f * Px), new Vector2(33 * Px, 33 * Px));
            Paint(active, "UIKit_SkillRingAlt", Image.Type.Simple, Color.white);
            Find(active, "Skill_Rim").gameObject.SetActive(false);
            Find(active, "Text (TMP)").gameObject.SetActive(false);
            Rect(active, "Image_SkillIcon").sizeDelta = new Vector2(25 * Px, 25 * Px);
            var activeCool = Rect(active, "Image_CoolTime");
            activeCool.sizeDelta = Vector2.zero;
            Paint(activeCool, "UIKit_SkillDiscAlt", Image.Type.Filled, new Color(1, 1, 1, .8f));

            PrefabUtility.SaveAsPrefabAsset(root, path);
            log.Add("PlayerStateUI 저장");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ApplyMiniMap()
    {
        const string path = "Assets/Prefabs/UI/MiniMap.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var map = Rect(root.transform, "Image_MiniMap");
            Place(map, Vector2.one, Vector2.one, new Vector2(-9 * Px, -9 * Px), new Vector2(80 * Px, 67 * Px));
            Paint(Find(map, "Background"), "UIKit_MiniMap", Image.Type.Sliced, Color.white);
            Find(map, "Skin_Frame").gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            log.Add("MiniMap 저장");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ApplyBossBar()
    {
        const string scenePath = "Assets/Scenes/BattleScene.unity";
        var previous = EditorSceneManager.GetActiveScene().path;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new Exception("열린 씬 저장이 취소됨");
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var boss = scene.GetRootGameObjects().Select(g => g.transform.Find("BossHPBarUI")).FirstOrDefault(x => x != null);
        if (boss == null) throw new Exception("BattleScene에 BossHPBarUI 없음");
        var root = Rect(boss, "Root");
        // Board: frame (118,11) 406×30, fill (123,16) 396×20, name centered at y 51.
        // Root spans 12..112 units from the top, so its center is 62 units down.
        Vector2 bar = new(1 * Px, 62 - 26 * Px);
        var delay = Rect(root, "DelayFill");
        var frame = Rect(delay, "BarBG");
        frame.SetParent(root, false);
        frame.SetAsFirstSibling();
        Place(frame, new Vector2(.5f, .5f), new Vector2(.5f, .5f), bar, new Vector2(406 * Px, 30 * Px));
        Paint(frame, "UIKit_BossFrame", Image.Type.Sliced, Color.white);
        Place(delay, new Vector2(.5f, .5f), new Vector2(.5f, .5f), bar, new Vector2(396 * Px, 20 * Px));
        Paint(delay, "UIKit_BossFill", Image.Type.Filled, new Color(1, .93f, .85f, .55f));
        var fill = Rect(delay, "Fill");
        Place(fill, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(396 * Px, 20 * Px));
        Paint(fill, "UIKit_BossFill", Image.Type.Filled, Color.white);

        var name = Rect(root, "NameText");
        Place(name, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 62 - 51 * Px), new Vector2(300, 18));
        name.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
        var hp = Rect(root, "HPText");
        Place(hp, new Vector2(.5f, .5f), new Vector2(.5f, .5f), bar, new Vector2(300, 15));
        hp.GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
        hp.SetAsLastSibling();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        log.Add("BattleScene 보스 체력바 저장");
        if (!string.IsNullOrEmpty(previous) && previous != scenePath) EditorSceneManager.OpenScene(previous);
    }
}
