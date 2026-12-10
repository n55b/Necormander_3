using System;
using System.Collections;
using System.IO;
using System.Linq;
using TMPro;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class PresentationRegressionCheck
{
    private const string Running = "PresentationRegressionCheck.Running";
    private static IEnumerator checks;
    private static double deadline;
    // 'Verification.ArtDirection'은 Play 진입 때 한 번 읽어 실행 내내 고정한다. 예전에는 중간 검사(TakeRequest)가 지워서
    // 그 뒤 검사들이 같은 실행 안에서 다른 값을 봤다(D2-083). 지우는 곳은 Exit 하나다.
    internal static bool ArtDirection { get; private set; }

    static PresentationRegressionCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
            ArtDirection = SessionState.GetBool(ArtDirectionPlayModeCheck.Request, false);
            checks = Verify();
            // +20초: Phase 4 웨이브 0의 연기 측정(마을·던전 각 6초+정리)과 방별 미니맵 갱신 측정.
            deadline = EditorApplication.timeSinceStartup + (ArtDirection ? 300 : 120) + 20;
            EditorApplication.update += Tick;
        };
    }

    public static void Run()
    {
        if (!Application.isBatchMode || PlayerSettings.companyName != "NecromanderVerification")
            throw new InvalidOperationException("Use Tools/Invoke-UnityVerification.ps1 to isolate player data.");
        EditorSceneManager.OpenScene("Assets/Scenes/StartScene.unity");
        SessionState.SetBool(Running, true);
        EditorApplication.EnterPlaymode();
    }

    internal static void UpdateCamera(CinemachineBrain brain)
    {
        var method = brain.UpdateMethod;
        try
        {
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            brain.ManualUpdate();
        }
        finally { brain.UpdateMethod = method; }
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Presentation checks timed out.");
            if (checks.MoveNext()) return;
            Debug.Log("[PresentationRegressionCheck] PASS");
            Exit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Exit(1);
        }
    }

    private static void Exit(int code)
    {
        EditorApplication.update -= Tick;
        SessionState.EraseBool(Running);
        SessionState.EraseBool(ArtDirectionPlayModeCheck.Request);
        EditorApplication.Exit(code);
    }

    private static IEnumerator CheckVisibility(OptionManager options)
    {
        float previousScale = Time.timeScale;
        Time.timeScale = 0f;
        try
        {
            var settings = options.settingsMenuPanel;
            var pause = options.pauseMenuPanel;
            float until = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < until) yield return null;
            options.SwitchToPausePanel();
            var input = settings.GetComponent<CanvasGroup>();
            Require(!UIOpenMotion.IsShown(settings) && settings.activeSelf && !input.blocksRaycasts && !input.interactable,
                "Closing settings releases input immediately during pause");
            yield return null;
            options.SwitchToSettingsPanel();
            Require(UIOpenMotion.IsShown(settings) && input.blocksRaycasts && !UIOpenMotion.IsShown(pause),
                "Reopening settings cancels its pending exit");
            until = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Require(settings.activeSelf && !pause.activeSelf && input.alpha > .99f, "Paused menu reversal settles on the requested panel");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Interactables/RoomRewardBox.prefab");
            var chest = Object.Instantiate(prefab);
            try
            {
                var sprite = chest.GetComponent<SpriteRenderer>();
                var collider = chest.GetComponent<Collider2D>();
                var origin = chest.transform.position;
                Require(sprite.color.a == 0f && collider.enabled, "Reward chest appears with its floor contact and collider ready");
                until = Time.realtimeSinceStartup + .35f;
                bool intermediate = false;
                while (Time.realtimeSinceStartup < until)
                {
                    intermediate |= sprite.color.a > 0f && sprite.color.a < 1f;
                    yield return null;
                }
                Require(intermediate && sprite.color.a > .99f && chest.transform.position == origin,
                    "Reward chest interpolates opacity at a fixed ground position");
                PopupSystem.ShowInteractionIcon(collider, .2f);
                var first = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                    .Single(r => r.name.StartsWith("Interaction F Icon"));
                while (first.color.a < .99f) yield return null;
                var point = first.transform.position;
                var second = new GameObject("Next interaction").AddComponent<BoxCollider2D>();
                try
                {
                    second.transform.position = origin + Vector3.right * 3f;
                    PopupSystem.ShowInteractionIcon(second, .2f);
                    Require(first.transform.position == point && first.color.a > .99f,
                        "Interaction prompt leaves its previous target in place");
                    PopupSystem.HideInteractionIcon();
                    while (first.gameObject.activeSelf) yield return null;
                    Require(!Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                        .Any(r => r.name.StartsWith("Interaction F Icon")), "Both interaction prompts finish fading");
                }
                finally { Object.Destroy(second.gameObject); }
            }
            finally { PopupSystem.ReleaseInteractionIcon(); Object.Destroy(chest); }
            Debug.Log("[Visibility] PASS paused option reversal, input, chest reveal and prompt crossfade.");
        }
        finally { Time.timeScale = previousScale; }
    }

    private static IEnumerator Verify()
    {
        Application.runInBackground = true;
        PlayModeWindow.SetCustomRenderingResolution(640,360,"Presentation reference");
        while (Screen.width != 640 || Screen.height != 360) yield return null;
        Require(PixelViewport.CalculateDisplayRect(1280, 720) == new RectInt(0, 0, 1280, 720), "1280×720 output");
        Require(PixelViewport.CalculateDisplayRect(1366, 768) == new RectInt(0, 0, 1366, 768), "1366×768 output");
        Require(PixelViewport.CalculateDisplayRect(1920, 1080) == new RectInt(0, 0, 1920, 1080), "1920×1080 output");
        Require(PixelViewport.CalculateDisplayRect(2560, 1440) == new RectInt(0, 0, 2560, 1440), "2560×1440 output");
        Require(PixelViewport.CalculateDisplayRect(1280, 960) == new RectInt(0, 120, 1280, 720), "4:3 letterbox");
        Require(PixelViewport.CalculateDisplayRect(512, 384) == new RectInt(0, 48, 512, 288), "small window fits entire frame");
        Require(PixelViewport.CalculateDisplayRect(0, 0) == default, "empty viewport before window initialization");
        foreach (var size in new[] { new Vector2Int(1280, 960), new Vector2Int(1366, 768) })
        {
            var display = PixelViewport.CalculateDisplayRect(size.x, size.y);
            var game = new Vector2(160, 270);
            var screen = PixelViewport.GameToScreenPoint(game, display);
            Require((PixelViewport.ScreenToGamePoint(screen, display) - game).sqrMagnitude < .0001f,
                $"Logical and display coordinates round trip at {size.x}×{size.y}");
        }
        while (UnityNote.SceneLoader.IsLoading) yield return null;
        var crossfade = VerifyBgmCrossfadeWhilePaused();
        while (crossfade.MoveNext()) yield return crossfade.Current;

        foreach (string scene in new[] { "StartScene", "OptionScene", "VillageScene", "BattleScene" })
        {
            if (scene == "OptionScene") SceneManager.LoadScene(scene, LoadSceneMode.Additive);
            else if (scene != "StartScene")
            {
                if (scene == "BattleScene") SceneManager.sceneLoaded += SetBattleSeed;
                Require(UnityNote.SceneLoader.Load(scene), "Load " + scene);
            }
            yield return null;
            while (UnityNote.SceneLoader.IsLoading) yield return null;
            yield return null;
            yield return null;
            if (scene == "OptionScene")
            {
                Object.FindFirstObjectByType<OptionManager>().SwitchToSettingsPanel();
                yield return null;
            }

            Canvas.ForceUpdateCanvases();
            var camera = PixelArtUpscaleRig.RenderCamera;
            Require(camera != null && camera.targetTexture != null, scene + " frame camera");
            var frame = camera.targetTexture;
            Require(frame.width == 640 && frame.height == 360 && frame.filterMode == FilterMode.Point &&
                frame.antiAliasing == 1 && !camera.allowMSAA, scene + " point-sampled frame");

            if (scene == "VillageScene" || scene == "BattleScene")
            {
                var birds = scene == "VillageScene" ? AmbientBirdCheck.Village(camera) : AmbientBirdCheck.Dungeon();
                while (birds.MoveNext()) yield return birds.Current;
            }
            if (scene is "StartScene" or "OptionScene") VerifyButton(scene, camera);
            if (scene == "StartScene")
            {
                if (UiResolutionCheck.Enabled)
                {
                    var sizes = UiResolutionCheck.Verify("Title", GameObject.Find("Start Button").GetComponent<RectTransform>(), GameObject.Find("Start Button").GetComponent<Button>());
                    while (sizes.MoveNext()) yield return sizes.Current;
                }
                VerifyMenuFontRecovery();
                var logo = Object.FindObjectsByType<VectorUiImage>(FindObjectsSortMode.None)
                    .FirstOrDefault(image => image.sprite != null && image.sprite.name == "title_0");
                Require(logo != null && logo.UsesVector && logo.mainTexture == Texture2D.whiteTexture,
                    "the authored title logo renders as vector geometry");
            }
            if (scene == "OptionScene")
            {
                var visibility = CheckVisibility(Object.FindFirstObjectByType<OptionManager>());
                while (visibility.MoveNext()) yield return visibility.Current;
                VerifyVectorImageLayout();
                // 한국어 우선(X26-5 A): 영어를 고르면 메뉴·보상만 영어가 되고 HUD·튜토리얼·상점·대사는 한국어로 남아 언어 선택 줄을 뺐다.
                // 예전에 English를 고른 플레이어(PlayerPrefs selected-locale=en)도 다음 시작은 ko여야 하므로 PlayerPrefs 선택기도 없어야 한다.
                // en 표와 '-language=' 실행 인수(CommandLineLocaleSelector)는 번역 작업용으로 남는다.
                Require(!Object.FindObjectsByType<TMP_Dropdown>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Any(dropdown => dropdown.gameObject.scene.name == scene), "OptionScene has no language dropdown");
                Require(!LocalizationSettings.StartupLocaleSelectors.OfType<PlayerPrefLocaleSelector>().Any(),
                    "startup locale ignores an old PlayerPrefs language choice");

                while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
                var before = LocalizationSettings.SelectedLocale;
                var korean = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(locale => locale.Identifier.Code == "ko");
                Require(korean != null, "Korean locale exists");
                LocalizationSettings.SelectedLocale = korean;
                var koreanLabel = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None)
                    .First(label => label.name == "Text_OptionName" && label.gameObject.scene.name == scene);
                float localeDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < localeDeadline &&
                    !koreanLabel.text.Any(c => c is >= '\uAC00' and <= '\uD7A3'))
                    yield return null;
                Require(koreanLabel.text.Any(c => c is >= '\uAC00' and <= '\uD7A3') && UsesPixelGlyphs(koreanLabel),
                    $"localized settings labels use the same pixel font ({koreanLabel.text} / expected {(koreanLabel.TryGetComponent(out LocalizeStringEvent localized) ? localized.StringReference.GetLocalizedString() : null)})");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var continueLabel = GameObject.Find("Load Button").GetComponentInChildren<TextMeshProUGUI>();
                continueLabel.ForceMeshUpdate();
                Require(continueLabel.textInfo.lineCount == 1 && !continueLabel.isTextOverflowing,
                    "the Korean Continue label fits its clickable button on a single line");
                Require(continueLabel.font.name == "Pixel Emphasis", "language changes keep the authored menu face");
                if (UiResolutionCheck.Enabled)
                {
                    // 예전 기준이던 언어 드롭다운이 빠져 설정 창(404×253, 논리 픽셀 경계)과 그 안의 배경음 슬라이더로 본다.
                    var settingsUi = Object.FindFirstObjectByType<OptionManager>();
                    var sizes = UiResolutionCheck.Verify("Options", (RectTransform)settingsUi.settingsMenuPanel.transform, settingsUi.bgmSlider);
                    while (sizes.MoveNext()) yield return sizes.Current;
                }
                SaveFrame(frame, "OptionSceneKorean");
                LocalizationSettings.SelectedLocale = before;
            }

            var labels = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None)
                .Where(label => label.gameObject.scene.name == scene && label.isActiveAndEnabled &&
                    !string.IsNullOrWhiteSpace(label.text))
                .ToArray();
            Require(labels.Length > 0, scene + " active labels");
            foreach (var label in labels)
                VerifyPixelLabel(label);

            if (scene is "VillageScene" or "BattleScene")
            {
                var movement = VerifyTileAlignment(scene, camera);
                while (movement.MoveNext()) yield return movement.Current;
            }
            yield return null;
            SaveFrame(frame, scene);
            if (scene is "VillageScene" or "BattleScene")
            {
                var depthPair = CaptureDepthPair(frame, scene);
                while (depthPair.MoveNext()) yield return depthPair.Current;
            }
            if (scene == "VillageScene") PixelDensityAudit.Capture(camera, scene);
            if (scene == "OptionScene")
            {
                Object.FindFirstObjectByType<OptionManager>().OnBackButtonClicked();
                while (SceneManager.GetSceneByName("OptionScene").isLoaded) yield return null;
                Canvas.ForceUpdateCanvases();
                VerifyMenuFontRecovery();
            }
            if (scene == "BattleScene")
            {
                // Phase 4 웨이브 0 기준선(기록만): 전투 전환 전이라 HUD가 모든 방을 그리는 개요 상태에서 잰다(문 이동과 같은 상태).
                while (MapGenerator.Instance != null && !MapGenerator.Instance.IsMapGenerationCompleted) yield return null;
                var refresh = MeasureMiniMapRefresh();
                while (refresh.MoveNext()) yield return refresh.Current;
                var battleDust = MeasureMovementDust(scene);
                try { while (battleDust.MoveNext()) yield return battleDust.Current; }
                finally { (battleDust as IDisposable)?.Dispose(); }
                GameManager.Instance.PLAYERCONTROLLER.ChangeState(PlayerStates.Battle);
                for (int i = 0; i < 4; i++) yield return null;
                var terrain = Object.FindFirstObjectByType<MiniMapTerrainGraphic>();
                Require(terrain != null && terrain.GetComponentInParent<RectMask2D>() != null &&
                    terrain.canvasRenderer != null && !terrain.raycastTarget,
                    "Combat minimap terrain shares the HUD clipping and leaves input available");
                while (MapGenerator.Instance != null && !MapGenerator.Instance.IsMapGenerationCompleted) yield return null;
                var corners = VerifyCornerHud(camera);
                while (corners.MoveNext()) yield return corners.Current;
                var contacts = Object.FindObjectsByType<TilemapRenderer>(FindObjectsSortMode.None)
                    .Where(r => r.name == "Shadow").ToArray();
                var scan = GroundShadowRenderCheck.InspectScene(camera, scene);
                while (scan.MoveNext()) yield return scan.Current;
                var scroll = TileScrollRenderCheck.Verify(camera, scene);
                while (scroll.MoveNext()) yield return scroll.Current;
                var added = Object.FindFirstObjectByType<WallContactShadows>();
                Require(added != null && added.ReceiverCount > 0, "Dungeon floor meets the exposed walls");
                Debug.Log($"[GroundShadowCheck] {added.ReceiverCount} dungeon terrain shadow receiver cells");
                Require(contacts.Length > 0 && contacts.All(r => r.sharedMaterial != null &&
                    r.sharedMaterial.shader.name == "Necromancer/Terrain Contact Shadow"),
                    "Dungeon wall-contact maps: " + string.Join(", ", Object.FindObjectsByType<TilemapRenderer>(FindObjectsSortMode.None)
                        .Select(r => $"{r.name}/{r.GetComponent<Tilemap>().GetUsedTilesCount()}/{r.sharedMaterial?.shader.name}")));
                if (UiResolutionCheck.Enabled)
                {
                    var sizes = UiResolutionCheck.Verify("Minimap", terrain.GetComponentInParent<RectMask2D>().rectTransform);
                    while (sizes.MoveNext()) yield return sizes.Current;
                }
                SaveFrame(frame, "BattleHud");
                if (UiResolutionCheck.Enabled)
                {
                    var player = GameManager.Instance.PLAYERCONTROLLER;
                    player.ChangeState(PlayerStates.Idle);
                    yield return null;
                    var mapUi = Object.FindFirstObjectByType<MapUIManager>();
                    mapUi.ToggleFullMap(true);
                    try
                    {
                        float opened = Time.unscaledTime + .35f;
                        while (Time.unscaledTime < opened) yield return null;
                        var room = Object.FindObjectsByType<RoundedPlate>(FindObjectsSortMode.None)
                            .Select(p => p.GetComponent<Button>()).FirstOrDefault(b => b != null && b.IsInteractable());
                        Require(mapUi.IsMapOpen && room != null, "Expanded map exposes a visited room");
                        var rect = (RectTransform)room.transform;
                        var bounds = rect.rect;
                        var events = new PointerEventData(EventSystem.current);
                        ExecuteEvents.Execute(room.gameObject, events, ExecuteEvents.pointerEnterHandler);
                        ExecuteEvents.Execute(room.gameObject, events, ExecuteEvents.pointerDownHandler);
                        float pressed = Time.unscaledTime + .16f;
                        while (Time.unscaledTime < pressed) yield return null;
                        var mesh = room.GetComponent<Image>().canvasRenderer.GetMesh();
                        Require(mesh != null && mesh.bounds.size.x < bounds.width && mesh.bounds.size.x > bounds.width * .75f &&
                            rect.rect == bounds, "Pressed map face insets inside its stable hit region");
                        SaveFrame(frame, "TabMapPressed");
                        ExecuteEvents.Execute(room.gameObject, events, ExecuteEvents.pointerUpHandler);
                        ExecuteEvents.Execute(room.gameObject, events, ExecuteEvents.pointerExitHandler);
                    }
                    finally { mapUi.CloseMapUI(); player.ChangeState(PlayerStates.Battle); }
                    yield return null;
                }
                PixelDensityAudit.Capture(camera, scene);
                var tutorial = Object.FindFirstObjectByType<TutorialQuestPanelController>(FindObjectsInactive.Include);
                Require(tutorial != null, "the tutorial quest panel exists in BattleScene");
                tutorial.ShowStage(TutorialQuestPanelController.TutorialStage.Combat);
                for (int i = 0; i < 4; i++) yield return null;
                var visibleKeys = new System.Collections.Generic.List<string>();
                foreach (var label in tutorial.GetComponentsInChildren<TextMeshProUGUI>())
                {
                    if (label.TryGetComponent(out TMPTextEffectPlayer typing)) typing.FinishReveal();
                    label.ForceMeshUpdate();
                    var info = label.textInfo;
                    for (int i = 0; i < info.characterCount; i++)
                    {
                        var ch = info.characterInfo[i];
                        if (!ch.isVisible || ch.elementType != TMP_TextElementType.Sprite) continue;
                        var glyph = (TMP_SpriteGlyph)ch.textElement.glyph;
                        // TMP never fills characterInfo.material for sprites; the sprite's draw material is its mesh's.
                        var mesh = info.meshInfo[ch.materialReferenceIndex];
                        Require(!VectorUiCatalog.TryGet(glyph.sprite, out _) &&
                            mesh.material.mainTexture == glyph.sprite.texture &&
                            mesh.colors32[ch.vertexIndex].a > 0,
                            "tutorial draws the visible glyph directly from its authored pixel sheet");
                        visibleKeys.Add(glyph.sprite.name);
                    }
                }
                Require(visibleKeys.OrderBy(key => key).SequenceEqual(new[] { "Keyboard_LShift", "Keyboard_Tab", "Mouse_Left" }),
                    "combat tutorial shows the three authored input icons");
                SaveFrame(frame, "TutorialPixelIcons");
                tutorial.Hide();
                if (SessionState.GetBool("Verification.CombatPolishRoom", false))
                {
                    SessionState.EraseBool("Verification.CombatPolishRoom");
                    var reward = ArtDirectionPlayModeCheck.VerifyClearedRoom(camera);
                    while (reward.MoveNext()) yield return reward.Current;
                }
            }
            if (scene == "VillageScene")
            {
                var scan = GroundShadowRenderCheck.InspectScene(camera, scene);
                while (scan.MoveNext()) yield return scan.Current;
                var scroll = TileScrollRenderCheck.Verify(camera, scene);
                while (scroll.MoveNext()) yield return scroll.Current;
                var depth = VerifyVillageDepth(camera);
                while (depth.MoveNext()) yield return depth.Current;
                var finalGear = ArtDirectionPlayModeCheck.VerifyFinalEquipment(camera, GameManager.Instance.PLAYERCONTROLLER);
                try { while (finalGear.MoveNext()) yield return finalGear.Current; }
                finally { (finalGear as IDisposable)?.Dispose(); }
                if (ArtDirection)
                {
                    var warning = CaptureEnemyWarning(camera);
                    try { while (warning.MoveNext()) yield return warning.Current; }
                    finally { (warning as IDisposable)?.Dispose(); }
                }
                var explain = SkillExplainUI.Instance;
                Require(explain != null, "Village skill information panel");
                explain.SetOpen(true);
                explain.ToggleDetails();
                Require(explain.IsExpanded, "expanded skill information");
                float reveal = Time.realtimeSinceStartup + .25f;
                while (Time.realtimeSinceStartup < reveal) yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (var label in explain.GetComponentsInChildren<TextMeshProUGUI>()
                    .Where(label => !string.IsNullOrWhiteSpace(label.text)))
                    VerifyPixelLabel(label);
                if (UiResolutionCheck.Enabled)
                {
                    var sizes = UiResolutionCheck.Verify("PlayerInfo", explain.GetComponentsInChildren<RectTransform>().First(r=>r.name=="LoadoutPanel"));
                    while (sizes.MoveNext()) yield return sizes.Current;
                }
                SaveFrame(frame, "VillageSkillInfo");
                var scrollPanel = VerifyPanelScroll(camera, explain);
                while (scrollPanel.MoveNext()) yield return scrollPanel.Current;
                var edgeCheck = VerifyEdgeMist(camera);
                while (edgeCheck.MoveNext()) yield return edgeCheck.Current;
                explain.SetOpen(false);
                var pouch = PouchUI.Instance;
                if (pouch != null)
                {
                    pouch.SetOpen(true);
                    Require(PouchUI.IsOpen, "Village item pouch opens");
                    float pouchReady = Time.realtimeSinceStartup + .25f;
                    while (Time.realtimeSinceStartup < pouchReady) yield return null;
                    Canvas.ForceUpdateCanvases();
                    foreach (var label in pouch.GetComponentsInChildren<TextMeshProUGUI>()
                        .Where(label => !string.IsNullOrWhiteSpace(label.text)))
                        VerifyPixelLabel(label);
                    if (UiResolutionCheck.Enabled)
                    {
                        var sort = (Button)new SerializedObject(pouch).FindProperty("sortButtons").GetArrayElementAtIndex(0).objectReferenceValue;
                        var window = (GameObject)new SerializedObject(pouch).FindProperty("panelRoot").objectReferenceValue;
                        var sizes = UiResolutionCheck.Verify("Pouch", (RectTransform)window.transform, sort);
                        while (sizes.MoveNext()) yield return sizes.Current;
                    }
                    SaveFrame(frame, "VillagePouch");
                    var panel = new SerializedObject(pouch).FindProperty("panelRoot").objectReferenceValue as GameObject;
                    pouch.SetOpen(false);
                    while (panel != null && panel.activeInHierarchy) yield return null;
                }
                var atmosphere = VerifyWorldEffects(camera);
                while (atmosphere.MoveNext()) yield return atmosphere.Current;
                var hit = VerifyDamageText(camera);
                while (hit.MoveNext()) yield return hit.Current;
                var spread = VerifyEntryStrikeSpread();
                while (spread.MoveNext()) yield return spread.Current;
                // 주머니·조명·아트 방향·카메라 충격 검사를 PlayerControl 안에서 빼서 나란히 부른다. 안에 있으면 실패가
                // PlayerControl 이름으로 보고되고 중첩 이터레이터의 finally가 돌지 않을 수 있었다(D2-047). 각자 Dispose한다.
                using (var pad = new PlayerControlPlayModeCheck.VirtualInput(GameManager.Instance.PLAYERCONTROLLER))
                {
                    if (PouchUI.Instance != null)
                    {
                        var livePouch = InventoryUICheck.CheckLivePouch(pad.mouse, camera);
                        try { while (livePouch.MoveNext()) yield return livePouch.Current; }
                        finally { (livePouch as IDisposable)?.Dispose(); }
                    }
                    var lighting = LightingPanelCheck.Run(camera, pad.keyboard, pad.mouse);
                    try { while (lighting.MoveNext()) yield return lighting.Current; }
                    finally { (lighting as IDisposable)?.Dispose(); }
                }
                var controls = PlayerControlPlayModeCheck.Run(camera);
                try { while (controls.MoveNext()) yield return controls.Current; }
                finally { (controls as IDisposable)?.Dispose(); }
                // 카메라 충격 검사는 바로 앞 PlayerControl의 허수아비 실타격이 남긴 화면 효과 기록을 읽는다.
                // 그 사이에는 원래 순서대로 아트 방향 검사만 둔다.
                using (var pad = new PlayerControlPlayModeCheck.VirtualInput(GameManager.Instance.PLAYERCONTROLLER))
                {
                    if (ArtDirection)
                    {
                        var direction = ArtDirectionPlayModeCheck.Verify(camera, (pressed, point) => pad.ClickWorld(camera, pressed, point));
                        try { while (direction.MoveNext()) yield return direction.Current; }
                        finally { (direction as IDisposable)?.Dispose(); }
                    }
                    var effects = CameraImpactPlayModeCheck.Run(camera);
                    try { while (effects.MoveNext()) yield return effects.Current; }
                    finally { (effects as IDisposable)?.Dispose(); }
                }
                // 연기 측정은 PlayerControl 바로 뒤가 아니라 카메라 충격 검사 뒤에 둔다: 그 둘 사이에는 허수아비 실타격 기록을 읽는
                // 순서 계약이 있고(위 주석), 6초 걷기·대시가 그 기록을 바꿀 수 있다.
                var villageDust = MeasureMovementDust(scene);
                try { while (villageDust.MoveNext()) yield return villageDust.Current; }
                finally { (villageDust as IDisposable)?.Dispose(); }
                var dodge = VerifyProjectileDodge(GameManager.Instance.PLAYERCONTROLLER);
                while (dodge.MoveNext()) yield return dodge.Current;
                var choices = VerifyCompanionChoices(camera);
                while (choices.MoveNext()) yield return choices.Current;
                var lifetime = VerifyUiLifetime();
                while (lifetime.MoveNext()) yield return lifetime.Current;
            }
        }
    }

    internal static IEnumerator VerifyProjectileDodge(PlayerController player)
    {
        var settings = CameraSettingsSO.Instance;
        var body = player.GetComponent<Collider2D>();
        var shot = new GameObject("Ranged dodge check");
        var shape = shot.AddComponent<CircleCollider2D>();
        shape.isTrigger = true;
        shape.radius = .06f;
        var projectile = shot.AddComponent<Projectile>();
        projectile.enabled = false;
        Vector3 center = body.bounds.center;
        void Sample(Vector3 position)
        {
            shot.transform.position = position;
            Physics2D.SyncTransforms();
            projectile.SendMessage("Update");
        }
        int accents = 0;
        void OnSound(FeedbackCue cue, AudioClip clip) { if (cue == FeedbackCue.ProjectileGraze && clip != null) accents++; }
        PolishFeedback.SoundPlayed += OnSound;
        try
        {
            float ready = Time.unscaledTime + settings.grazeCooldown + .1f;
            while (Time.unscaledTime < ready) yield return null;
            Vector3 beside = center + Vector3.up * (body.bounds.extents.y + shape.radius + settings.grazeMargin * .5f);
            shot.transform.position = beside + Vector3.left * 2;
            Physics2D.SyncTransforms();
            projectile.Init(center, 1, Layers.PlayerMask, null, 0, 15, false);
            Sample(shot.transform.position + Vector3.up * 2);
            Sample(beside + Vector3.right * 2 + Vector3.up * 2);
            Require(Mathf.Approximately(Time.timeScale, 1) && accents == 0, "a distant shot gives no dodge reward");
            Sample(beside + Vector3.right * 2);
            Sample(beside + Vector3.left * 2);
            Require(Mathf.Approximately(Time.timeScale, settings.grazeTimeScale), "fast projectile crossing the graze band triggers slow motion");
            float deadline = Time.unscaledTime + settings.grazeCooldown + .1f;
            while (Time.unscaledTime < deadline) yield return null;
            Require(Mathf.Approximately(Time.timeScale, 1), "graze releases the game clock");

            projectile.Init(center, 1, Layers.PlayerMask, null, 0, 15, false);
            Sample(center);
            Sample(center + Vector3.left * 2);
            Require(Mathf.Approximately(Time.timeScale, 1), "an ordinary overlap does not count as a dodge");
            float hp = player.Stat.Health.CurHP;
            Require(player.GetComponent<MeleeDodgeController>().TryDash(Vector2.right, 1), "player starts an invulnerable dash");
            projectile.Init(center, 1, Layers.PlayerMask, null, 0, 15, false);
            Sample(body.bounds.center);
            Require(Mathf.Approximately(Time.timeScale, settings.grazeTimeScale) && player.Stat.Health.CurHP == hp,
                "dashing through a live projectile rewards the dodge and preserves HP");
            Require(accents == 2, "two dodges play the dedicated cue once each");
            Debug.Log("[TravelFeedback] Fast graze, clock recovery, ordinary contact, invulnerable dash and two audio cues verified.");
        }
        finally { PolishFeedback.SoundPlayed -= OnSound; Object.Destroy(shot); }
    }

    internal static IEnumerator VerifyCornerHud(Camera camera)
    {
        var elements = Object.FindObjectsByType<HudMotionElement>(FindObjectsSortMode.None);
        var map = (RectTransform)elements.Single(e => e.name == "Image_MiniMap").transform;
        var icons = elements.Where(e => e.name is "Icon_Character" or "Icon_Map" or "Icon_Items")
            .Select(e => (RectTransform)e.transform).ToArray();
        Require(icons.Length == 3, "Three lower-right shortcuts are visible");
        Vector2 ScreenPoint(RectTransform rect, Vector2 local) => camera.WorldToScreenPoint(rect.TransformPoint(local));
        var brain = camera.GetComponent<CinemachineBrain>();
        bool following = brain.enabled;
        var start = camera.transform.position;
        float mapError = 0, iconX = 0, iconY = 0;
        try
        {
            brain.enabled = false;
            for (int frame = 0; frame < 180; frame++)
            {
                camera.transform.position = start + new Vector3(Mathf.Sin(frame * .051f) * 6, Mathf.Sin(frame * .069f) * 3);
                yield return null;
                var edge = ScreenPoint(map, map.rect.max);
                // UI 키트(68334e74) 뒤 MiniMap.prefab의 Image_MiniMap은 오른쪽 위에서 9px 안쪽이다.
                mapError = Mathf.Max(mapError, Vector2.Distance(edge, new Vector2(631, 351)));
                foreach (var icon in icons)
                {
                    var slot = (RectTransform)icon.parent;
                    Vector2 offset = ScreenPoint(icon, icon.rect.center) - ScreenPoint(slot, slot.rect.center);
                    iconX = Mathf.Max(iconX, Mathf.Abs(offset.x));
                    iconY = Mathf.Max(iconY, Mathf.Abs(offset.y));
                }
            }
        }
        finally { camera.transform.position = start; brain.enabled = following; }
        string measurement = $"HUD camera pan: minimap 9px inset error {mapError:F3}px, shortcut idle X {iconX:F3}px Y {iconY:F3}px";
        Require(mapError < .1f && iconX < .1f && iconY > .05f && iconY <= .82f, measurement);
        Debug.Log("[PresentationRegressionCheck] " + measurement);
    }

    internal static IEnumerator VerifyPanelScroll(Camera camera, SkillExplainUI panel, bool followPlayer = false)
    {
        var rows = new SerializedObject(panel).FindProperty("statRows");
        var points = new Vector3[4];
        var area = new RectInt(640, 360, 0, 0);
        int right = 0, top = 0;
        for (int n = 0; n < rows.arraySize; n++)
        {
            var label = rows.GetArrayElementAtIndex(n).FindPropertyRelative("value").objectReferenceValue as TMP_Text;
            if (label == null || !label.isActiveAndEnabled) continue;
            ((RectTransform)label.transform.parent).GetWorldCorners(points);
            foreach (var point in points)
            {
                var px = camera.WorldToScreenPoint(point);
                area.x = Mathf.Min(area.x, Mathf.FloorToInt(px.x));
                area.y = Mathf.Min(area.y, Mathf.FloorToInt(px.y));
                right = Mathf.Max(right, Mathf.CeilToInt(px.x));
                top = Mathf.Max(top, Mathf.CeilToInt(px.y));
            }
        }
        area.x = Mathf.Clamp(area.x, 0, 639);
        area.y = Mathf.Clamp(area.y, 0, 359);
        area.size = new Vector2Int(Mathf.Min(right, 640) - area.x, Mathf.Min(top, 360) - area.y);
        var brain = camera.GetComponent<CinemachineBrain>();
        Vector3 origin = camera.transform.position;
        bool following = brain.enabled;
        var texture = new Texture2D(area.width, area.height, TextureFormat.RGB24, false);
        bool[] reference = null;
        try
        {
            if (!followPlayer) brain.enabled = false;
            for (int frame = 0; frame < 10; frame++)
            {
                if (!followPlayer) camera.transform.position = origin + new Vector3(.139f, -.083f) * frame;
                foreach (var label in panel.GetComponentsInChildren<TextMeshProUGUI>()) label.SetVerticesDirty();
                yield return null; yield return null;
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = camera.targetTexture;
                    texture.ReadPixels(new Rect(area.x, area.y, area.width, area.height), 0, 0);
                    texture.Apply();
                }
                finally { RenderTexture.active = previous; }
                var mask = Array.ConvertAll(texture.GetPixels32(), c => c.g > c.r + 24 && c.b > c.r + 24 && c.g > 100);
                if (reference == null)
                {
                    Require(mask.Count(p => p) > 100, "Visible player info text in scroll probe");
                    reference = mask;
                }
                int changed = mask.Where((value, index) => value != reference[index]).Count();
                Debug.Log($"[PanelScroll] follow={followPlayer} frame {frame}, changed {changed}, ink {mask.Count(p => p)}");
                if (frame == 0 || changed > 0) File.WriteAllBytes(Path.Combine(ProjectVerification.Output, $"PanelScroll{frame}.png"), texture.EncodeToPNG());
                Require(changed == 0, $"Player info glyphs moved during camera scroll ({changed} pixels, frame {frame})");
            }
        }
        finally
        {
            Object.DestroyImmediate(texture);
            if (!followPlayer) camera.transform.position = origin;
            brain.enabled = following;
            if (following) UpdateCamera(brain);
        }
    }

    private static IEnumerator VerifyEdgeMist(Camera camera)
    {
        var graphic = Object.FindFirstObjectByType<FrameEdgeMist>();
        var settings = CameraSettingsSO.Instance;
        Require(graphic != null && graphic.canvas.worldCamera == camera &&
            !ShaderUtil.ShaderHasError(graphic.material.shader), "logical vignette is bound to the game camera");
        var backdrop = new GameObject("Edge measurement backdrop",typeof(RectTransform),typeof(Image));
        var rect = (RectTransform)backdrop.transform;
        rect.SetParent(graphic.transform.parent,false); rect.SetAsFirstSibling();
        rect.anchorMin = rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = rect.anchoredPosition = Vector2.zero;
        backdrop.GetComponent<Image>().raycastTarget = false;
        var texture = new Texture2D(640,360,TextureFormat.RGB24,false);
        Color32[] Read()
        {
            var prev = RenderTexture.active;
            try
            {
                RenderTexture.active = camera.targetTexture;
                texture.ReadPixels(new Rect(0,0,640,360),0,0); texture.Apply();
                return texture.GetPixels32();
            }
            finally { RenderTexture.active = prev; }
        }
        int draws = 0;
        void Drawn(UnityEngine.Rendering.ScriptableRenderContext ctx,Camera rendered) { if (rendered == camera) draws++; }
        UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += Drawn;
        float opacity = settings.edgeMistOpacity, speed = settings.edgeMistSpeed;
        try
        {
            settings.edgeMistOpacity = 0;
            while (draws < 4) yield return null;
            var plain = Read();
            Require(plain[320+640*180].r > 245, "white vignette measurement backdrop");
            settings.edgeMistOpacity = opacity; settings.edgeMistSpeed = 0;
            draws = 0; while (draws < 4) yield return null;
            var a = Read();
            settings.edgeMistSpeed = 1;
            draws = 0; while (draws < 4) yield return null;
            var b = Read();
            int changed = 0;
            int inward = 0;
            var sides = new int[4];
            for (int y = 0; y < 360; y++)
            for (int x = 0; x < 640; x++)
            {
                int i = y*640+x;
                if (a[i].r != b[i].r) changed++;
                if (a[i].r == plain[i].r) continue;
                int inset = Math.Min(Math.Min(x,639-x), Math.Min(y,359-y));
                if (inset >= settings.edgeMistWidth * .55f) inward++;
                if (x < settings.edgeMistWidth) sides[0]++;
                else if (x >= 640-settings.edgeMistWidth) sides[1]++;
                else if (y < settings.edgeMistWidth) sides[2]++;
                else if (y >= 360-settings.edgeMistWidth) sides[3]++;
                else throw new InvalidOperationException("Edge mist reached the center");
            }
            Debug.Log($"[EdgeMist] edges {string.Join("/",sides)}, animated pixels {changed}, canvas {graphic.canvas.sortingOrder}, rect {graphic.rectTransform.rect}");
            Require(changed > 200 && sides.All(n => n > 200), "animated rectangular vignette on all four edges");
            Require(inward > 640, "soft falloff continues inward beyond the narrow noise border");
        }
        finally
        {
            settings.edgeMistOpacity = opacity; settings.edgeMistSpeed = speed;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= Drawn;
            Object.DestroyImmediate(backdrop); Object.DestroyImmediate(texture);
        }
        yield return null; yield return null;
        SaveFrame(camera.targetTexture,"EdgeMistPanel");
    }

    private static IEnumerator VerifyWorldEffects(Camera camera)
    {
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var ground = player.transform.position;
        Require(camera.GetComponent<WorldAtmosphere>() != null, "Village world atmosphere attached");
        var shadows = GroundShadowRenderCheck.Verify(camera);
        while (shadows.MoveNext()) yield return shadows.Current;
        var swatches = Resources.Load<Texture2D>(WorldAtmosphere.PalettePath);
        Require(swatches != null && swatches.width == 16 && swatches.height == 9 &&
            swatches.filterMode == FilterMode.Point && swatches.mipmapCount == 1 && swatches.isReadable, "artist palette");
        foreach (string path in new[] { "Assets/Resources/WorldAtmosphere/WorldSparks.shader",
            "Assets/Resources/WorldAtmosphere/GroundProjection.shader", "Assets/Resources/WorldAtmosphere/TerrainContactShadow.shader",
            "Assets/Resources/WorldAtmosphere/WorldAtmosphere.shader", "Assets/Shaders/PixelArt/TreeCanopyLit.shader" })
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Require(shader != null && shader.isSupported && !ShaderUtil.ShaderHasError(shader), path);
        }
        var tree = Object.FindObjectsByType<TreeCanopyWind>(FindObjectsSortMode.None).FirstOrDefault();
        if (tree == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Map/Objects/Tree/Tree_New_0.prefab");
            tree = prefab.GetComponent<TreeCanopyWind>();
        }
        Require(tree != null && tree.GetComponent<Animator>() == null && tree.GetComponent<SpriteRenderer>().sprite != null &&
            tree.GetComponent<SpriteRenderer>().sharedMaterial.shader.name == "Necromancer/Tree Canopy Lit", "static lit tree pose");

        var hud = Object.FindFirstObjectByType<PlayerStateUI>();
        var fill = (Image)new SerializedObject(hud).FindProperty("hpSprite").objectReferenceValue;
        // UI 키트(68334e74) 뒤 PlayerStateUI.prefab의 채움은 9분할 판 UIKit_HpFill이고 액체 재질을 쓰지 않는다.
        Require(fill != null && fill.isActiveAndEnabled && fill.sprite != null && fill.sprite.name == "UIKit_HpFill",
            "player health fill uses the UI kit plate");
        var corners=new Vector3[4];
        fill.rectTransform.GetWorldCorners(corners);
        Vector2 lower = PixelViewport.CanvasToGamePoint(fill.canvas,corners[0]);
        Vector2 upper = PixelViewport.CanvasToGamePoint(fill.canvas,corners[2]);
        Require(upper.x-lower.x>12 && upper.y-lower.y>3, "visible health fill area");
        WorldSparkField.Emit(WorldSparkField.Kind.EnemyHit,ground+Vector3.left,Vector2.left,14);
        WorldSparkField.Emit(WorldSparkField.Kind.Projectile,ground+Vector3.right,Vector2.right,6);
        yield return null;
        var batch = GameObject.Find("GPU combat sparks").GetComponent<MeshRenderer>();
        Require(batch.enabled && batch.sharedMaterial.shader.isSupported, "GPU spark batch is drawing");
        SaveFrame(camera.targetTexture,"VillageAtmosphereAndSparks");

        Require(Resources.Load<HandPoseCatalog>("PlayerHandPoses") != null, "split hand dependencies imported");
        var travel = VerifyFloorDeparture(camera, player);
        try { while (travel.MoveNext()) yield return travel.Current; }
        finally { (travel as IDisposable)?.Dispose(); }
    }

    internal static IEnumerator VerifyFloorDeparture(Camera camera, PlayerController player)
    {
        var pouch = ItemPouch.Instance;
        var borrowed = new System.Collections.Generic.List<int>();
        var known = new System.Collections.Generic.HashSet<Sprite>();
        for (int i = 0; i < pouch.SlotCount; i++)
            if (GroundItem.ItemIcon(pouch.Get(i)) is Sprite icon) known.Add(icon);
        foreach (var guid in AssetDatabase.FindAssets("t:ItemSO", new[] { "Assets/SOData" }))
        {
            if (known.Count >= 3) break;
            var item = AssetDatabase.LoadAssetAtPath<ItemSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (item == null || item.icon == null || known.Contains(item.icon)) continue;
            int slot = pouch.FirstEmptySlot();
            if (slot < 0) slot = pouch.SlotCount;
            if (pouch.TryAdd(item)) { borrowed.Add(slot); known.Add(item.icon); }
        }
        Require(known.Count >= 3, "three distinct carried sprites for the portal check");
        var carried = Enumerable.Range(0, pouch.SlotCount).Select(pouch.Get).ToArray();
        var inventory = InventoryManager.Instance;
        var skills = player.GetComponentInChildren<PlayerSkillController>();
        int activeSlot = skills.ActiveSlot;
        bool loanedSummon = inventory.GetSummonAt(activeSlot) == null;
        if (loanedSummon)
        {
            var ally = GameManager.Instance.dataManager.GET_GROWTH_REGISTRY().minionDatas.OfType<MainMinionDataSO>()
                .First(data => data.basicAnim != null && data.basicAnim.visual != null);
            Require(inventory.EquipMinion(activeSlot, ally), "equip a field companion for departure");
            yield return null;
        }
        var bodySprite = player.GetComponentInChildren<YSortableObject>().Renderer;
        var hudRects = Object.FindObjectsByType<HudMotionElement>(FindObjectsSortMode.None)
            .Where(group => group.transform.parent.GetComponentInParent<HudMotionElement>() == null)
            .Select(group => (RectTransform)group.transform).ToArray();
        Require(hudRects.Length > 0, "HUD elements participate in floor travel");
        var homes = hudRects.ToDictionary(rect => rect, rect => rect.anchoredPosition);
        FloorPortalGraphic portal = null;
        try
        {
            portal = FloorPortalGraphic.Capture(player);
            Require(portal != null && !bodySprite.forceRenderingOff, "departure begins on the existing world pose");
            Require(portal.material.GetFloat("_Coverage") == 0 && portal.transform.childCount == 0, "opening preserves the original scene");
            portal.SetProgress(.065f);
            float coverage = portal.material.GetFloat("_Coverage");
            Require(coverage > .04f && coverage < .14f && portal.transform.childCount == 0 &&
                !bodySprite.forceRenderingOff, "the soft background tint precedes the HUD and party handoff");
            float tintUntil = Time.unscaledTime + .24f;
            while (Time.unscaledTime < tintUntil) yield return null;
            portal.SetProgress(.08f);
            var hero = portal.transform.Find("Portal hero").GetComponent<RawImage>();
            var ally = portal.transform.Find("Portal summon")?.GetComponent<RawImage>();
            Require(ally != null, "the active field summon participates");
            foreach (var picture in new[] { hero, ally })
            {
                var pose = (RenderTexture)picture.texture;
                var prev = RenderTexture.active;
                var sample = new Texture2D(pose.width, pose.height, TextureFormat.RGBA32, false);
                try
                {
                    RenderTexture.active = pose;
                    sample.ReadPixels(new Rect(0, 0, pose.width, pose.height), 0, 0);
                    int opaque = sample.GetPixels32().Count(c => c.a > 64);
                    File.WriteAllBytes(Path.Combine(ProjectVerification.Output, picture.name + ".png"), sample.EncodeToPNG());
                    Require(pose.filterMode == FilterMode.Point && opaque > 20,
                        $"{picture.name} pose {pose.width}x{pose.height} has {opaque} opaque pixels");
                }
                finally { RenderTexture.active = prev; Object.Destroy(sample); }
            }
            Vector2 expected = camera.WorldToScreenPoint(bodySprite.bounds.center);
            Require(Vector2.Distance(hero.rectTransform.anchoredPosition, expected) < 23, "departure starts at the hero");
            var images = portal.GetComponentsInChildren<Image>();
            Require(images.All(image => !image.enabled), "inventory starts inside the hero");
            portal.SetProgress(.11f);
            Require(!bodySprite.forceRenderingOff && hero.material.GetFloat("_Opacity") > .1f &&
                hero.material.GetFloat("_Opacity") < .9f, "world and captured poses crossfade");
            portal.SetProgress(.2135f);
            Require(images[0].color.a > .1f && images[0].color.a < .9f && images[images.Length-1].color.a == 0,
                "the leading item fades in before the tail");
            portal.SetProgress(.35f);
            Require(bodySprite.forceRenderingOff && !ShaderUtil.ShaderHasError(portal.material.shader), "floor shader and party handoff");
            Canvas.ForceUpdateCanvases();
            Require(hero.rectTransform.anchoredPosition.x < 320 && ally.rectTransform.anchoredPosition.x > 320,
                $"party flanks the center (hero {hero.rectTransform.anchoredPosition}, ally {ally.rectTransform.anchoredPosition})");
            foreach (var rect in hudRects)
                Require(Vector2.Distance(homes[rect], rect.anchoredPosition) > 10,
                    $"{rect.name} retreats from {homes[rect]} to {rect.anchoredPosition}");
            Require(images.Count(image => known.Contains(image.sprite) && image.enabled) >= 3, "carried items emerge during assembly");
            yield return null;
            Require(hudRects.All(rect => rect.GetComponent<CanvasGroup>().alpha == 0), "HUD remains hidden after its outward travel");
            SaveFrame(camera.targetTexture, "FloorPortalAssemble");
            portal.SetProgress(.456f);
            yield return null;
            SaveFrame(camera.targetTexture, "FloorPortal");
            foreach (var beat in new[] { .57f, .695f })
            {
                portal.SetProgress(beat);
                yield return null;
                var actor = beat < .6f ? hero : ally;
                VerifyGrains(camera, portal, actor, beat < .6f ? "Hero" : "Ally");
            }
            portal.SetProgress(.65f);
            Require(!hero.enabled && ally.enabled, "hero enters before the minion");
            yield return null;
            SaveFrame(camera.targetTexture, "FloorPortalSummon");
            portal.SetProgress(.81f);
            Require(!hero.enabled && !ally.enabled && images.All(image => image.enabled), "entire item train follows the party");
            Require(images.All(image => image.rectTransform.anchoredPosition ==
                (Vector2)Vector2Int.RoundToInt(image.rectTransform.anchoredPosition)), "train stays on the logical grid");
            yield return null;
            SaveFrame(camera.targetTexture, "FloorPortalItems");
            portal.SetProgress(.819f);
            Require(images[0].color.a > .1f && images[0].color.a < .9f, "lead item fades as it falls through the horizon");
            portal.SetProgress(.857f);
            Require(!images[0].enabled && images[images.Length-1].enabled, "train enters in order");
            portal.SetProgress(1);
            Require(images.All(image => !image.enabled), "all icons disappear");
            portal.SetProgress(0);
            Canvas.ForceUpdateCanvases();
            Require(hudRects.All(rect => Vector2.Distance(homes[rect], rect.anchoredPosition) < 4), "HUD returns to its original anchor");
            Object.Destroy(portal.gameObject);
            yield return null;
            Require(!bodySprite.forceRenderingOff, "world pose restored after travel");

            var door = new GameObject("Door departure check");
            var exit = new GameObject("Door destination check");
            try
            {
                door.transform.position = player.transform.position + Vector3.right;
                exit.transform.position = player.transform.position - Vector3.right;
                Vector2 destination = exit.transform.position + Vector3.right * 2.5f;
                var controller = door.AddComponent<DoorController>();
                controller.SetupTeleport(exit.AddComponent<DoorController>(), Vector2Int.right);
                controller.SetTriggerEnabled(true);
                controller.SendMessage("OnTriggerEnter2D", player.GetComponent<Collider2D>());
                controller.SetTriggerEnabled(false);
                Require(player.IsInputBlocked, "ordinary doorway starts its fade and blocks input");
                float until = Time.unscaledTime + Fader.FullScreenFader.FadeDuration(FadeSignal.방이동) * 2 + 3;
                do
                {
                    Require(Object.FindFirstObjectByType<PortalItemStream>() == null &&
                        Object.FindFirstObjectByType<FloorPortalGraphic>() == null, "ordinary room fade never creates floor effects");
                    yield return null;
                } while (player.IsInputBlocked && Time.unscaledTime < until);
                Require(!player.IsInputBlocked && Vector2.Distance(player.transform.position, destination) < .2f,
                    $"ordinary doorway arrives and restores input (blocked {player.IsInputBlocked}, at {(Vector2)player.transform.position} want {destination}, " +
                    $"overlap {string.Join(",", Physics2D.OverlapCircleAll(destination, .5f).Where(c => !c.isTrigger && c.attachedRigidbody != player.GetComponent<Rigidbody2D>()).Select(c => c.name))})");
                Require(carried.SequenceEqual(Enumerable.Range(0,pouch.SlotCount).Select(pouch.Get)), "travel preserves every inventory slot");
            }
            finally { Object.Destroy(door); Object.Destroy(exit); }
            Debug.Log("[TravelFeedback] Floor handoff, staggered item fades, ordinary door without items, input and inventory verified.");
        }
        finally
        {
            if (portal != null) Object.Destroy(portal.gameObject);
            if (loanedSummon)
            {
                inventory.EquipMinion(activeSlot, null);
            }
            foreach (int slot in borrowed) pouch.RemoveAt(slot);
        }
        yield return null;
    }

    private static IEnumerator VerifyVillageDepth(Camera camera)
    {
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var body = player.GetComponent<Rigidbody2D>();
        var sort = player.GetComponentInChildren<YSortableObject>();
        var barrier = Object.FindObjectsByType<YSortableObject>(FindObjectsSortMode.None)
            .Where(candidate => candidate.name.StartsWith("Barricade_Normal", StringComparison.Ordinal))
            .OrderBy(candidate => (candidate.GroundPosition - player.transform.position).sqrMagnitude)
            .FirstOrDefault();
        Require(sort != null && sort.Group != null && barrier != null && barrier.Renderer != null,
            "Village player and authored barricade are depth participants");

        var origin = player.transform.position;
        bool simulated = body.simulated;
        var contact = new GameObject("Test ground contact");
        var bounds = barrier.Renderer.bounds;
        var foot = barrier.GroundPosition;
        var brain = camera.GetComponent<CinemachineBrain>();
        bool brainEnabled = brain.enabled;
        try
        {
            body.simulated = false;
            // A controlled overlap shows the real frames without a collider moving the player out of view.
            player.transform.position = new Vector3(bounds.center.x, bounds.max.y - .23f, origin.z);
            contact.transform.position = foot + Vector3.up * .25f;
            sort.SetPivot(contact.transform);
            UpdateCamera(brain);
            for (int i = 0; i < 4; i++) yield return null;
            brain.enabled = false;
            yield return null;
            Require(sort.Group.sortingOrder < barrier.Renderer.sortingOrder, "Village barricade occludes the player from behind");
            SaveFrame(camera.targetTexture, "VillageDepthBehind");

            contact.transform.position = foot + Vector3.down * .25f;
            for (int i = 0; i < 4; i++) yield return null;
            Require(sort.Group.sortingOrder > barrier.Renderer.sortingOrder, "Village player and its hand draw in front as one unit");
            SaveFrame(camera.targetTexture, "VillageDepthInFront");
        }
        finally
        {
            sort.SetPivot(player.transform);
            player.transform.position = origin;
            body.simulated = simulated;
            Object.DestroyImmediate(contact);
            brain.enabled = brainEnabled;
            UpdateCamera(brain);
        }

        for (int i = 0; i < 3; i++) yield return null;
    }

    private static void VerifyVectorImageLayout()
    {
        var frame = AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Sprites/UI/UI_Panel.png")
            .OfType<Sprite>().Single(sprite => sprite.name == "UI_Panel_Red_Big");
        // The fixture only needs OptionScene's canvas. Since the UI kit (68334e74) the scene no longer shows this frame.
        var canvas = Object.FindObjectsByType<VectorUiImage>(FindObjectsSortMode.None)
            .First(image => image.gameObject.scene.name == "OptionScene").canvas;
        var fixture = new GameObject("Vector image layout fixture", typeof(RectTransform), typeof(VectorUiImage));
        fixture.transform.SetParent(canvas.transform, false);
        var image = fixture.GetComponent<VectorUiImage>();
        image.rectTransform.sizeDelta = new Vector2(120f, 64f);
        image.raycastTarget = false;
        image.sprite = frame;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = canvas.referencePixelsPerUnit / frame.pixelsPerUnit;
        Canvas.ForceUpdateCanvases();
        Require(image.UsesVector && image.mainTexture == Texture2D.whiteTexture &&
            image.canvasRenderer.GetMesh().bounds.size.x > 118f, "nine-sliced vector frame spans the authored width");
        float fullArea = NetMeshArea(image.canvasRenderer.GetMesh());
        Require(fullArea > 7400f, "vector panel includes the opaque center behind its labels");
        image.fillCenter = false;
        Canvas.ForceUpdateCanvases();
        Require(NetMeshArea(image.canvasRenderer.GetMesh()) < fullArea * .85f, "nine-slice center can remain transparent");

        image.type = Image.Type.Filled;
        image.fillMethod = Image.FillMethod.Horizontal;
        image.fillOrigin = 0;
        image.fillAmount = .25f;
        Canvas.ForceUpdateCanvases();
        Require(Mathf.Abs(image.canvasRenderer.GetMesh().bounds.size.x - 30f) < 1f,
            "vector horizontal gauge stays clipped to a quarter of its range");
        image.fillMethod = Image.FillMethod.Radial360;
        image.fillOrigin = 2;
        image.fillAmount = .125f;
        Canvas.ForceUpdateCanvases();
        float radialArea = NetMeshArea(image.canvasRenderer.GetMesh());
        Require(radialArea > 820f && radialArea < 1150f, "vector radial cooldown preserves its partial sector");

        var texture = new Texture2D(8, 8);
        var spriteAsset = Sprite.Create(texture, new Rect(0, 0, 8, 8), new Vector2(.5f, .5f));
        image.overrideSprite = spriteAsset;
        Canvas.ForceUpdateCanvases();
        Require(!image.UsesVector && image.mainTexture == texture, "sprite swaps can show authored illustrations");
        VerifyWorldGaugeReuse(frame);
        Object.DestroyImmediate(fixture);
        Object.DestroyImmediate(spriteAsset);
        Object.DestroyImmediate(texture);
    }

    private static void VerifyWorldGaugeReuse(Sprite frame)
    {
        var root = new GameObject("Shared world gauge check", typeof(RectTransform), typeof(Canvas));
        try
        {
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var bars = new VectorUiImage[2];
            for (int i = 0; i < bars.Length; i++)
            {
                var bar = new GameObject("Gauge", typeof(RectTransform), typeof(VectorUiImage));
                bar.transform.SetParent(root.transform, false);
                bars[i] = bar.GetComponent<VectorUiImage>();
                bars[i].rectTransform.sizeDelta = new Vector2(100, 10);
                bars[i].sprite = frame;
                bars[i].type = Image.Type.Filled;
                bars[i].fillMethod = Image.FillMethod.Horizontal;
                bars[i].fillAmount = .5f;
            }
            Canvas.ForceUpdateCanvases();
            float original = NetMeshArea(bars[0].canvasRenderer.GetMesh());
            Require(original > 0 && Mathf.Approximately(original, NetMeshArea(bars[1].canvasRenderer.GetMesh())),
                "equal world health fills show the same silhouette");
            for (int i = 1; i <= 20; i++)
            {
                bars[1].fillAmount = i / 25f;
                Canvas.ForceUpdateCanvases();
            }
            Require(Mathf.Approximately(original, NetMeshArea(bars[0].canvasRenderer.GetMesh())) &&
                NetMeshArea(bars[1].canvasRenderer.GetMesh()) > original,
                "changing one world health fill preserves the other after mesh reuse");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static float NetMeshArea(Mesh mesh)
    {
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        float area = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 a = vertices[triangles[i]];
            Vector3 b = vertices[triangles[i + 1]];
            Vector3 c = vertices[triangles[i + 2]];
            area += Mathf.Abs(Vector3.Cross(b - a, c - a).z) * .5f;
        }
        return area;
    }

    private static void VerifyMenuFontRecovery()
    {
        var button = GameObject.Find("Start Button").GetComponent<Button>();
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        var face = label.font;
        Require(face != null && face.name == "Pixel Emphasis", "start menu has its baked font");

        var stale = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        Require(stale != null, "legacy font fixture");
        label.font = stale;
        label.fontSharedMaterial = stale.material;
        label.fontSize = 36f;
        label.enableAutoSizing = true;
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
        Canvas.ForceUpdateCanvases();
        Require(label.font == face && label.fontSharedMaterial == face.material && Mathf.Abs(label.fontSize - 12f) < .01f,
            "menu restores its authored bitmap face, material and size after a stale override");
        VerifyPixelLabel(label);
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerExitHandler);
    }

    internal static void VerifyPixelLabel(TextMeshProUGUI label)
    {
        Require(UsesPixelGlyphs(label), $"{label.gameObject.scene.name} '{label.name}' uses pixel glyphs");
        float units = PixelViewport.CanvasPixelsPerUnit(label.canvas, label.rectTransform);
        float multiple = label.fontSize * label.font.faceInfo.scale * units / label.font.faceInfo.pointSize;
        Require(multiple >= .99f && IsWhole(multiple), $"{label.name} fits a native bitmap size or integer multiple ({multiple:F3}×)");
    }

    private static IEnumerator CaptureEnemyWarning(Camera camera)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<BaseHitBox>("Assets/Prefabs/Effect/Combat/Skills/TelegraphHitbox Prefab.prefab");
        Vector3 center = camera.ViewportToWorldPoint(new Vector3(.55f,.54f,-camera.transform.position.z));
        var warning = Object.Instantiate(prefab, center, Quaternion.Euler(0,0,-32));
        warning.transform.localScale = new Vector3(4.2f,1.6f,1);
        var edge = warning.GetComponentsInChildren<SpriteRenderer>().First(r=>!r.transform.IsChildOf(warning.fillingTransform));
        var props = new MaterialPropertyBlock();
        float originalStep = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f/60;
            warning.Init(default,0,.5f,1f);
            for (int phase = 0; phase < 3; phase++)
            {
                float deadline = Time.realtimeSinceStartup + 5;
                do
                {
                    yield return null;
                    edge.GetPropertyBlock(props);
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Enemy preview countdown");
                } while (props.GetVector("_ThreatCue").y < (phase == 0 ? .1f : phase == 1 ? .55f : .93f));
                if (phase == 2) Require(props.GetVector("_ThreatCue").z > .5f, "Enemy outline pulses before contact");
                SaveFrame(camera.targetTexture, "EnemyWarning-" + phase);
            }
        }
        finally { Time.captureDeltaTime = originalStep; Object.Destroy(warning.gameObject); }
    }

    // Phase 4 웨이브 0(X27-U0e) 기준선, 웨이브 1(X27-U1·U2)부터 Require: 걷기·대시 연기(AutoDestroyEffect: Walk_Smog_Effect·DashSmogEffect)는
    // 풀(AutoDestroyEffect.Spawn·Prewarm)에서 다시 켜고, 발걸음 색 조회는 할당하지 않는다. 기기 부하와 무관한 개수만 센다.
    // 웨이브 0은 I == S(연기마다 새 인스턴스)였다. 풀이면 I는 미리 채운 두 풀(prewarmMovementCount씩)을 넘지 않는다.
    // S = 새로 켜진 연기(처음 본 활성 인스턴스, 또는 꺼져 있다 다시 켜진 인스턴스 = 풀 재사용), I = 관찰한 서로 다른 인스턴스(시작 시 남아 있던 것 포함),
    // N = 'Instantiate' 프로파일러 마커 호출 수(연기 외 생성도 포함), B = 발걸음 색 조회 100회의 GC.Alloc 샘플 수(footstepColorAllocs).
    private static IEnumerator MeasureMovementDust(string scene)
    {
        var player = GameManager.Instance.PLAYERCONTROLLER;
        Vector2 origin = player.transform.position;
        var active = new System.Collections.Generic.Dictionary<int, bool>();
        int spawns = 0;
        void Scan(bool count)
        {
            foreach (var dust in Object.FindObjectsByType<AutoDestroyEffect>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool on = dust.gameObject.activeInHierarchy;
                bool known = active.TryGetValue(dust.GetInstanceID(), out bool wasOn);
                if (count && on && (!known || !wasOn)) spawns++;
                active[dust.GetInstanceID()] = on;
            }
        }
        var handles = new System.Collections.Generic.List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
        Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
        var marker = handles.FirstOrDefault(h => Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h).Name == "Instantiate");
        // 링 버퍼: 검사 틱(EditorApplication.update) 사이에 프레임이 여러 개 지나가도 그 프레임들의 호출 수를 모두 더한다.
        var recorder = marker.Valid ? new Unity.Profiling.ProfilerRecorder(marker, 256) : default;
        long instantiates = 0;
        int lastFrame = Time.frameCount;
        void Sample()
        {
            if (!recorder.Valid) return;
            int frames = Mathf.Min(Time.frameCount - lastFrame, recorder.Count);
            for (int i = recorder.Count - frames; i < recorder.Count; i++) instantiates += recorder.GetSample(i).Count;
            lastFrame = Time.frameCount;
        }
        float travel = 0;
        var map = MapGenerator.Instance;
        var room = map != null ? map.CurrentRoom : null;
        bool leftRoom = false;
        float step = Time.captureDeltaTime;
        try
        {
            if (recorder.Valid && !recorder.IsRunning) recorder.Start();
            Scan(false);
            using var pad = new PlayerControlPlayModeCheck.VirtualInput(player);
            // 게임 시간을 1/60초로 고정하고 프레임 번호로 창(360프레임)과 대시 시점을 정한다: 실시간으로 재면 편집기 부하·deltaTime 상한에 따라 생성 수가 달라진다.
            Time.captureDeltaTime = 1f / 60;
            int first = Time.frameCount, taps = 0;
            Vector2 last = player.transform.position;
            for (int f = 0; f < 360; f = Time.frameCount - first)
            {
                // 1초마다 D+S ↔ A+W를 번갈아 대각선으로 움직인다. 스폰 방(Room_Spawn)의 문은 네 변의 가운데에 있어,
                // 대각선 왕복은 문 통로를 지나지 않고 옆 방으로 순간이동(문 연출·전투 시작)하지 않는다. 벽에 닿으면 모서리로 미끄러진다.
                bool forth = f / 60 % 2 == 0;
                var x = forth ? UnityEngine.InputSystem.Key.D : UnityEngine.InputSystem.Key.A;
                var y = forth ? UnityEngine.InputSystem.Key.S : UnityEngine.InputSystem.Key.W;
                // LeftShift 4번(90프레임부터 36프레임 간격): 한 틱 누르고 다음 틱에 뗀다. 배치 에디터가 가상 키보드를 초기화할 수 있어 매 틱 상태를 다시 넣는다.
                bool tap = taps < 4 && f >= 90 + 36 * taps;
                if (tap) { pad.Keys(x, y, UnityEngine.InputSystem.Key.LeftShift); taps++; }
                else pad.Keys(x, y);
                yield return null;
                Scan(true);
                Sample();
                travel += Vector2.Distance(last, player.transform.position);
                last = player.transform.position;
            }
            pad.Keys();
            for (float end = Time.realtimeSinceStartup + 2f; player.IsDashing && Time.realtimeSinceStartup < end;) yield return null;
        }
        finally
        {
            Time.captureDeltaTime = step;
            if (recorder.Valid) recorder.Dispose();
            // TeleportTo는 몸만 되돌린다. 문을 지나 방이 바뀌었으면 문 연출·전투 상태가 남으므로 기준선을 무효로 적는다.
            leftRoom = map != null && map.CurrentRoom != room;
            player.TeleportTo(origin);
        }
        string allocs = "n/a";
        if (scene == "BattleScene" && map != null)
        {
            // 에디터(Mono)의 GC.GetAllocatedBytesForCurrentThread는 8 KiB 확인 할당도 세지 못했다(웨이브 0 첫 실행 'unverified').
            // 그래서 바이트 대신 GC.Alloc 샘플 수(PlaytestRegressionCheck.GcAllocs)를 세고, 확인 할당을 못 세면 0을 '할당 없음'으로 읽지 않는다.
            if (PlaytestRegressionCheck.GcAllocs(() => GC.KeepAlive(new byte[64])) <= 0) allocs = "unverified";
            else
            {
                Vector3 at = player.transform.position;
                map.FootstepColor(at); // 첫 호출의 캐시·JIT 할당은 뺀다.
                allocs = PlaytestRegressionCheck.GcAllocs(() => { for (int i = 0; i < 100; i++) map.FootstepColor(at); }).ToString();
            }
        }
        string line = $"[Performance] movement dust {scene}: spawns={spawns} instances={active.Count} " +
            $"instantiate={(marker.Valid ? instantiates.ToString() : "missing")} footstepColorAllocs={allocs} travel={travel:0.0}" +
            (leftRoom ? " invalid: left room" : "");
        // N(instantiate)은 연기 외 생성도 섞여 기록만 한다.
        Debug.Log(line);
        var catalog = PolishFeedback.Catalog;
        int prewarm = catalog != null ? catalog.prewarmMovementCount : 0;
        Require(!leftRoom && spawns >= 8 && active.Count <= 2 * prewarm, "걷기·대시 연기 풀 재사용(S >= 8, I <= 2 x " + prewarm + "): " + line);
        // "unverified"(확인 할당도 못 셈)도 실패로 본다: 0을 '할당 없음'으로 읽지 않는다.
        if (scene == "BattleScene") Require(allocs == "0", "발걸음 색 조회 할당 없음(B == 0): " + line);
    }

    // Phase 4 웨이브 0(X27-U8/X24-6 관문): 모든 방을 방문한 시드 907 층에서 방마다 미니맵을 다시 그리는 비용.
    // 문 이동과 같은 경로(MapGenerator.UpdateMiniMapCameraFocus = SetCurrentRoom + RefreshMap)를 밟되, 에디터 Debug.Log 비용이
    // 섞이지 않게 RefreshMap만 잰다. 생성·제거 수는 활성 하위 오브젝트 집합의 차이라 부하와 무관하다(Destroy는 프레임 끝이라 개수로는 못 센다).
    private static IEnumerator MeasureMiniMapRefresh()
    {
        var map = MapGenerator.Instance;
        var minimap = UIBasedMiniMap.Instance;
        if (map == null || minimap == null)
        {
            Debug.Log("[Performance] minimap refresh: skipped (MapGenerator 또는 UIBasedMiniMap 없음)");
            yield break;
        }
        var settings = new SerializedObject(minimap);
        var containers = new[] { "hudMapContainer", "fullMapContainer" }
            .Select(name => settings.FindProperty(name).objectReferenceValue as RectTransform).Where(c => c != null).ToArray();
        System.Collections.Generic.HashSet<int> Live() => new(containers
            .SelectMany(c => c.GetComponentsInChildren<Transform>(false).Where(t => t != c)).Select(t => t.gameObject.GetInstanceID()));
        var current = map.CurrentRoom;
        var rooms = map.AllRooms.Where(r => r != null).ToList();
        // 방문 표시는 UIBasedMiniMap에 공개 경로가 없어 RoomInstance의 공개 칸을 쓰고, 끝나면 되돌린다.
        var visited = rooms.ToDictionary(r => r, r => r.hasBeenVisited);
        // SetCurrentRoom은 들어가 본 적 없는 방에도 AmbientBirdFlock을 붙인다(Visit). 검사 뒤 월드가 검사 없는 실행과 같도록 새로 붙은 무리는 지운다.
        var hadFlock = rooms.Where(r => r.TryGetComponent<AmbientBirdFlock>(out _)).ToHashSet();
        var ms = new System.Collections.Generic.List<double>();
        int created = 0, destroyed = 0;
        try
        {
            foreach (var room in rooms) room.hasBeenVisited = true;
            // 버리는 한 번: 모든 방을 처음 그리는 JIT·캐시 비용이 첫 방의 시간(최댓값 = 관문 수치)에 섞이지 않게 한다.
            minimap.RefreshMap();
            yield return null;
            foreach (var room in rooms)
            {
                map.SetCurrentRoom(room);
                var before = Live();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                minimap.RefreshMap();
                watch.Stop();
                ms.Add(watch.Elapsed.TotalMilliseconds);
                var after = Live();
                created += after.Count(id => !before.Contains(id));
                destroyed += before.Count(id => !after.Contains(id));
                yield return null; // 지운 방 UI가 실제로 사라진 뒤 다음 방을 잰다.
            }
        }
        finally
        {
            foreach (var pair in visited) if (pair.Key != null) pair.Key.hasBeenVisited = pair.Value;
            if (current != null) map.UpdateMiniMapCameraFocus(current);
            foreach (var room in rooms)
            {
                if (room == null || hadFlock.Contains(room) || !room.TryGetComponent<AmbientBirdFlock>(out var flock)) continue;
                Object.Destroy(flock);
                // 무리 그림은 방의 자식으로 따로 만든다(AmbientBirdFlock의 group 이름).
                var birds = room.transform.Find("Dusk finch flock");
                if (birds != null) Object.Destroy(birds.gameObject);
            }
        }
        if (ms.Count == 0) { Debug.Log("[Performance] minimap refresh: rooms=0"); yield break; }
        ms.Sort();
        bool battle = GameManager.Instance.PLAYERCONTROLLER.GetPlayerState() == PlayerStates.Battle;
        // 관문은 p90으로 판단한다: 최댓값은 편집기 GC 한 번에도 튄다.
        Debug.Log($"[Performance] minimap refresh: rooms={ms.Count} median={ms[ms.Count / 2]:0.00}ms " +
            $"p90={ms[Mathf.Min(ms.Count - 1, (int)(ms.Count * .9f))]:0.00}ms max={ms[^1]:0.00}ms " +
            $"created={(float)created / ms.Count:0.0} destroyed={(float)destroyed / ms.Count:0.0} per refresh (hud={(battle ? "battle" : "overview")})");
    }

    private static void SetBattleSeed(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "BattleScene") return;
        SceneManager.sceneLoaded -= SetBattleSeed;
        Object.FindFirstObjectByType<MapGenerator>().SetNextLayoutSeed(907);
    }

    private static void VerifyButton(string scene, Camera camera)
    {
        var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .First(button => button.gameObject.scene.name == scene && button.IsInteractable());
        var rect = (RectTransform)button.transform;
        var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
        Require(hits.Any(hit => hit.gameObject == button.gameObject || hit.gameObject.transform.IsChildOf(button.transform)),
            scene + " button raycast at its visual position");
    }

    private static IEnumerator VerifyTileAlignment(string scene, Camera camera)
    {
        var ground = Object.FindObjectsByType<Tilemap>(FindObjectsSortMode.None)
            .First(map => map.gameObject.scene.name == scene && map.name == "Ground");
        var player = GameManager.Instance.PLAYERCONTROLLER.transform;
        var origin = player.position;
        var initialCamera = camera.transform.position;
        var brain = camera.GetComponent<CinemachineBrain>();
        var settings = CameraSettingsSO.Instance;
        var authoredStep = settings.cameraMotion;
        // 이동 단계만 본다: 방 카메라 범위는 화면보다 작은 방(스폰 방 14×13.5)에서 카메라를 가운데에 고정해 움직이지 않는다.
        bool authoredBounds = settings.roomBoundsEnabled;
        settings.roomBoundsEnabled = false;
        bool sawFractional = false;
        try {
        for (int step = 0; step < 15; step++)
        {
            settings.cameraMotion = step < 8 ? PixelMotionStep.Continuous : PixelMotionStep.Whole;
            player.position = origin + new Vector3(.0913f * step, .0237f * step, 0);
            yield return null;
            UpdateCamera(brain);
            Vector2 cell = camera.WorldToScreenPoint(ground.CellToWorld(Vector3Int.zero));
            Vector2 adjacent = camera.WorldToScreenPoint(ground.CellToWorld(Vector3Int.right));
            if (step < 8) sawFractional |= !IsWhole(cell.x) || !IsWhole(cell.y);
            Require((step < 8 || IsWhole(cell.x) && IsWhole(cell.y)) && Mathf.Abs(adjacent.x - cell.x - 16f) < .01f,
                scene + " tile alignment during camera movement");
        }
        } finally { settings.cameraMotion = authoredStep; settings.roomBoundsEnabled = authoredBounds; }
        Require(sawFractional, scene + " continuous camera preserves fractional positions");
        Require((initialCamera - camera.transform.position).sqrMagnitude > .002f, scene + " camera followed the player");
    }

    private static IEnumerator VerifyDamageText(Camera camera)
    {
        var target = GameObject.Find("Enemy Scarecrow");
        Require(target != null, "Village scarecrow");
        var spawner = target.GetComponentInChildren<FloatingTextSpawner>();
        var anchor = spawner.FloatPoint;
        var player = GameManager.Instance.PLAYERCONTROLLER;
        player.transform.position = target.transform.position + Vector3.left * 2f;
        for (int frame = 0; frame < 12; frame++) yield return null;
        UpdateCamera(camera.GetComponent<CinemachineBrain>());

        var playerSort = player.GetComponentInChildren<YSortableObject>();
        var scarecrowSort = target.GetComponentInChildren<YSortableObject>();
        var stake = scarecrowSort.Renderer.bounds;
        Require(Mathf.Abs(scarecrowSort.GroundPosition.y - stake.min.y) < .05f,
            "scarecrow sorts at the bottom of its stake");
        var saved = player.transform.position;
        var rigid = player.GetComponent<Rigidbody2D>();
        bool simulated = rigid.simulated;
        try
        {
            rigid.simulated = false;
            foreach (float side in new[] { .08f, -.08f })
            {
                player.transform.position += new Vector3(stake.center.x - playerSort.GroundPosition.x,
                    scarecrowSort.GroundPosition.y + side - playerSort.GroundPosition.y, 0);
                yield return null;
                yield return null;
                Require((playerSort.Group.sortingOrder > scarecrowSort.Group.sortingOrder) == (side < 0),
                    "whole player crosses the scarecrow at its stake");
                SaveFrame(camera.targetTexture, side < 0 ? "ScarecrowFront" : "ScarecrowBehind");
            }
        }
        finally { player.transform.position = saved; rigid.simulated = simulated; }
        for (int i = 0; i < 4; i++) yield return null;
        var previous = Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None).ToHashSet();
        target.GetComponentInChildren<CharacterHealth>().TakeDamage(new DamageInfo(15, DamageType.Physical, player.gameObject));
        var actual = Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None).First(text => !previous.Contains(text));
        var normal = actual.GetComponent<TextMeshProUGUI>();
        // 피해 숫자는 DamagePoint(fallFromCenter면 몸 그림 중심, 아니면 머리 위 FloatPoint)에서 시작한다.
        var expected = camera.WorldToScreenPoint(spawner.DamagePoint);
        if (FloatingTextManager.Instance.DamageFallsFromCenter)
            Require(((Vector2)(spawner.DamagePoint - scarecrowSort.Renderer.bounds.center)).sqrMagnitude < 1e-4f, "damage anchor is the scarecrow body centre");
        var displayed = PixelViewport.CanvasToGamePoint(normal.canvas, actual.transform.position);
        Require(normal.enabled && !normal.raycastTarget && Mathf.Abs(displayed.x - expected.x) < 17f &&
            Mathf.Abs(displayed.y - expected.y) < 1.1f, "Damage number starts at the damage anchor");

        previous.Add(actual);
        object criticalBonus = new object();
        bool resolvedCritical = false;
        var health = target.GetComponentInChildren<CharacterHealth>();
        var kinds = new System.Collections.Generic.List<DamagePopupKind>();
        void OnDamage(int amount, DamageType type, DamagePopupKind kind, bool crit) { resolvedCritical |= crit; kinds.Add(kind); }
        health.TakeDamageEvent += OnDamage;
        player.Stat.Mods.AddFlat(criticalBonus, StatType.CritChance, 101);
        try
        {
            health.TakeDamage(new DamageInfo(27, DamageType.Physical, player.gameObject));
        }
        finally
        {
            player.Stat.Mods.RemoveSource(criticalBonus);
            health.TakeDamageEvent -= OnDamage;
        }
        Require(resolvedCritical, "scarecrow resolved a critical strike");
        var critical = Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None)
            .Single(text => !previous.Contains(text)).GetComponent<TextMeshProUGUI>();
        // X26-3: 팝업 종류는 판정(회피·보호막·연타)이 정한다. 예전엔 출처 이름(popupText)이 'Shield' 면 보호막 색·스타일로 그려졌다.
        previous.Add(critical.GetComponent<TextFloating>());
        kinds.Clear();
        health.TakeDamageEvent += OnDamage;
        try { health.TakeDamage(new DamageInfo(27, DamageType.Physical, player.gameObject, 1f, "Shield")); }
        finally { health.TakeDamageEvent -= OnDamage; }
        var named = Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None).Where(text => !previous.Contains(text))
            .Select(text => text.GetComponent<TextMeshProUGUI>()).ToArray();
        Require(kinds.SequenceEqual(new[] { DamagePopupKind.Hit }) && named.Length == 1,
            $"a hit whose source name is 'Shield' still shows a Hit number ({string.Join(",", kinds)}, {named.Length} labels)");
        // 종류 → 색 연결(ShowDamageText)도 본다: 이름만 'Shield' 인 타격이 보호막 색으로 칠해지면 옛 버그가 그리기 쪽에 남은 것이다.
        var palette = new UnityEditor.SerializedObject(spawner).FindProperty("colorConfig").objectReferenceValue as StatusEffectPalette;
        Color shieldColor = palette != null ? palette.shieldColor : Color.grey;
        Require(named[0].color != shieldColor, $"a hit whose source name is 'Shield' is not drawn in the shield colour ({named[0].color})");
        previous.Add(named[0].GetComponent<TextFloating>());
        var criticalPoint = PixelViewport.CanvasToGamePoint(critical.canvas, critical.transform.position);
        expected = camera.WorldToScreenPoint(spawner.DamagePoint);
        Require(Mathf.Abs(criticalPoint.x - expected.x) < 17f && Mathf.Abs(criticalPoint.y - expected.y) < 1.1f,
            "critical damage uses the struck target's anchor");
        for (int frame = 0; frame < 12; frame++)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (var label in new[] { normal, critical })
            {
                var rect = label.rectTransform;
                var pixel = PixelViewport.CanvasToGamePoint(label.canvas, rect.position);
                var pixels = label.fontSize * PixelViewport.CanvasPixelsPerUnit(label.canvas, rect);
                Require(float.IsFinite(pixel.x) && float.IsFinite(pixel.y) && IsWhole(pixels) &&
                    rect.localRotation == Quaternion.identity && rect.localScale == Vector3.one && UsesPixelGlyphs(label),
                    $"Damage text {label.name} pixel={pixel:F3} size={pixels:F3} scale={rect.localScale} face={label.font.name}");
            }
            if (frame == 4) SaveFrame(camera.targetTexture, "Scarecrow");
        }
        var burstCheck = VerifyCombatTextBurst(camera, anchor);
        while (burstCheck.MoveNext()) yield return burstCheck.Current;
    }

    // 역병 운반자(ItemReactiveSpreadEffect)는 교대 진입 일격도 소환수 타격으로 센다. 일격에는 minionSource 가 없고 triggersReaction 만 있다.
    private static IEnumerator VerifyEntryStrikeSpread()
    {
        var scarecrow = GameObject.Find("Enemy Scarecrow");
        var pouch = ItemPouch.Instance;
        var dodge = GameManager.Instance.PLAYERCONTROLLER.GetComponent<MeleeDodgeController>();
        Require(scarecrow != null && pouch != null && dodge != null, "Village scarecrow, item pouch and summon strike");
        var target = scarecrow.GetComponentInChildren<CharacterStatus>();
        var health = scarecrow.GetComponentInChildren<CharacterHealth>();
        var plague = ScriptableObject.CreateInstance<ItemSO>();
        plague.effects.Add(new ItemReactiveSpreadEffect { chance = 1f, radius = 6f, stacks = 1 });
        var incoming = ScriptableObject.CreateInstance<MainMinionDataSO>();
        incoming.entryStrike.causesHitstun = false;
        var neighbour = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Enemy Scarecrow.prefab"),
            scarecrow.transform.position + Vector3.right * 4f, Quaternion.identity);
        var other = neighbour.GetComponentInChildren<CharacterStatus>();
        int slot = -1;
        bool spread = false;
        // Read after ItemReactionDriver, which subscribed first, handles the same strike.
        void OnHit(CharacterHealth struck, CharacterStat attacker, DamageInfo info, bool critical)
        {
            if (info.triggersReaction && struck == health) spread |= other.HasStatus(StatusType.Vulnerable);
        }
        try
        {
            for (int frame = 0; frame < 4; frame++) yield return null;
            slot = pouch.FirstEmptySlot();
            if (slot < 0) slot = pouch.SlotCount;
            Require(pouch.TryAdd(plague) && CharacterStatus.ActiveEnemies.Contains(other) &&
                !other.HasStatus(StatusType.Vulnerable), "a second scarecrow stands clean beside the plague item");
            target.ApplyStatus(StatusType.Vulnerable);
            DamageEventBus.OnAttackHitResolved += OnHit;
            Require(dodge.CastSummonEntryStrike(incoming, target.transform.position), "entry strike casts on the scarecrow");
            float until = Time.realtimeSinceStartup + 1f;
            while (!spread && Time.realtimeSinceStartup < until) yield return null;
            Require(spread, "swap entry strike spreads a carried reactive status to nearby enemies (plague item)");
        }
        finally
        {
            DamageEventBus.OnAttackHitResolved -= OnHit;
            pouch.RemoveAt(slot);
            target.RemoveStatus(StatusType.Vulnerable);
            Object.Destroy(neighbour);
            Object.Destroy(plague);
            Object.Destroy(incoming);
        }
    }

    private static IEnumerator VerifyCombatTextBurst(Camera camera, Transform anchor)
    {
        var manager = FloatingTextManager.Instance;
        var field = manager.GetComponentInChildren<CombatTextBurstField>();
        var book = Resources.Load<CombatTextLibrary>("UI/CombatText");
        string[] styles = { "Hit", "Shield", "Miss", "Combo", "Critical", "Finisher" };
        foreach (var id in styles)
            Require(book != null && book.Find(id) is { } style && TextMotionLibrary.Instance.Find(style.glyphMotion) != null,
                id + " has a combat style and glyph motion");
        Require(field != null && !field.raycastTarget, "combat ornaments share a non-interactive mesh");
        manager.SetShowDamageNumbers(false);
        manager.SetShowDamageNumbers(true);
        manager.ShowDamage("128", Color.white, anchor.position, true, "Finisher");
        float strike = Time.time + .14f;
        while (Time.time < strike) yield return null;
        Canvas.ForceUpdateCanvases();
        var finisher = manager.GetComponentsInChildren<TextMeshProUGUI>().Single(label => label.text == "128");
        Require(finisher.materialForRendering.shader.name == "Necromancer/Combat Text Ink" &&
            !ShaderUtil.ShaderHasError(finisher.materialForRendering.shader) && finisher.materialForRendering.mainTexture == finisher.font.atlasTexture,
            "damage ink uses the native bitmap atlas");
        SaveFrame(camera.targetTexture, "CombatTextFinisher");
        manager.SetShowDamageNumbers(false);
        manager.SetShowDamageNumbers(true);
        for (int i = 0; i < 64; i++)
        {
            var offset = new Vector3((i % 8 - 3.5f) * .94f, (i / 8 - 3.5f) * .47f);
            manager.ShowDamage((5100 + i).ToString(), Color.white, anchor.position + offset, i % 6 == 4, styles[i % 6]);
        }
        int start = Time.frameCount;
        while (Time.frameCount < start + 2) yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();
        var labels = manager.GetComponentsInChildren<TextMeshProUGUI>().Where(label => int.TryParse(label.text, out var n) &&
            n >= 5100 && n < 5164).ToArray();
        Require(labels.Select(label => label.text).Distinct().Count() == 64 && labels.All(UsesPixelGlyphs),
            "all 64 distinct damage values use native bitmap glyphs");
        var mesh = field.canvasRenderer.GetMesh();
        Require(field.ActiveCount > 0 && field.ActiveCount <= CombatTextBurstField.Capacity &&
            mesh != null && mesh.vertexCount > 100, "bounded shared burst mesh is populated");
        var pixels = mesh.vertices.Select(v => PixelViewport.CanvasToGamePoint(field.canvas, field.rectTransform.TransformPoint(v))).ToArray();
        Require(pixels.All(p => float.IsFinite(p.x) && float.IsFinite(p.y)) && pixels.Min(p => p.x) < 20 &&
            pixels.Max(p => p.x) > 620 && pixels.Min(p => p.y) < 15 && pixels.Max(p => p.y) > 345, "pixel rays reach all four edges");
        SaveFrame(camera.targetTexture, "CombatTextBurst");
        Debug.Log($"[CombatText] PASS 64 distinct labels, {field.ActiveCount} active bursts, {mesh.vertexCount} vertices.");
        manager.SetShowDamageNumbers(false);
        Require(field.ActiveCount == 0 && labels.All(label => !label.gameObject.activeSelf), "damage toggle clears numbers and particles");
        manager.SetShowDamageNumbers(true);
        var skin = UISkinSettings.Active;
        bool motion = skin.motionEnabled;
        try
        {
            skin.motionEnabled = false;
            manager.ShowDamage("13", Color.white, anchor.position, false, "Finisher");
            Require(field.ActiveCount == 0 && manager.GetComponentsInChildren<TextMeshProUGUI>().Any(v => v.text == "13"),
                "reduced motion preserves the value without bursts");
        }
        finally { skin.motionEnabled = motion; }
        float until = Time.time + 1.6f;
        while (Time.time < until) yield return null;
        Require(field.ActiveCount == 0 && labels.All(label => !label.gameObject.activeSelf), "reused combat effects expire");
    }

    private static void VerifyGrains(Camera camera, FloorPortalGraphic portal, RawImage actor, string name)
    {
        var grains = portal.GetComponentsInChildren<RawImage>().Where(g => g.name == "Pose grains" && g.texture == actor.texture).ToArray();
        Require(grains.Length > 0, name + " uses its captured pose for grains");
        var frame = camera.targetTexture;
        var sample = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
        var before = RenderTexture.active;
        Color32[] Read()
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = frame;
            sample.ReadPixels(new Rect(0,0,frame.width,frame.height),0,0);
            return sample.GetPixels32();
        }
        try
        {
            var visible = Read();
            SaveFrame(frame, "FloorGrains" + name);
            foreach (var g in grains) g.enabled = false;
            var hidden = Read();
            var center = actor.rectTransform.anchoredPosition;
            var half = actor.rectTransform.sizeDelta * .5f;
            int outside = 0;
            for (int i = 0; i < visible.Length; i++)
            {
                var p = new Vector2(i % frame.width, i / frame.width);
                if (Mathf.Abs(p.x-center.x) <= half.x && Mathf.Abs(p.y-center.y) <= half.y) continue;
                if (Vector2.Distance(p, new Vector2(320,180)) > 90) continue;
                if (Mathf.Abs(visible[i].r-hidden[i].r)+Mathf.Abs(visible[i].g-hidden[i].g)+Mathf.Abs(visible[i].b-hidden[i].b)>30) outside++;
            }
            Require(outside >= 4, $"{name} detached grains outside silhouette near intake: {outside}");
            Debug.Log($"[FloorGrains] {name}: {outside} detached pixels outside actor bounds.");
        }
        finally
        {
            foreach (var g in grains) g.enabled = true;
            RenderTexture.active = before;
            Object.Destroy(sample);
        }
    }

    // 창 수명(X24-9·7·19): 열림/닫힘 소리 이벤트는 창이 실제로 열리고 닫힐 때만 나가고, 꺼지는 대화 UI는 남은 콜백(NPC 창 열기)을 버리며,
    // 흔들리다 꺼진 상점 카드는 다시 켜질 때 제자리다. 마을 안내 NPC의 창은 VillageScene의 ShopUI 패널이다.
    private static IEnumerator VerifyUiLifetime()
    {
        var mgr = UIPopUpManager.Instance;
        var player = GameManager.Instance.PLAYERCONTROLLER;
        // 마을 안내 NPC는 씬에서 꺼진 채 저장돼 있다(마을 DATA가 보이게 할 때만 켜진다). 검사 동안만 켠다.
        var guide = Object.FindObjectsByType<NPCBase>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(npc => npc.WorkshopId == "village-guide");
        var actor = guide.WorkshopActor != null ? guide.WorkshopActor.gameObject : guide.gameObject;
        bool actorWasActive = actor.activeSelf;
        actor.SetActive(true);
        var popup = guide.GetComponent<PopupSystem>();
        Require(mgr != null && popup != null && popup.Panel != null, "the village guide NPC has its popup window");
        string key = guide.displayName;   // NPCBase의 표시 이름이 UI 소리 키다
        int opens = 0, closes = 0;
        Action<string> opened = ui => { if (ui == key) opens++; };
        Action<string> closed = ui => { if (ui == key) closes++; };
        var errors = new System.Collections.Generic.List<string>();
        Application.LogCallback log = (message, _, type) => { if (type is LogType.Error or LogType.Exception) errors.Add(message); };
        var dialogue = DialogueUI.Instance;
        string greeting = guide.WorkshopGreeting;
        UIEventBus.OnUIOpen += opened;
        UIEventBus.OnUIClose += closed;
        Application.logMessageReceived += log;
        try
        {
            // (a) 옵션이 거절한 창은 열림 소리를 내지 않는다.
            Require(mgr.OpenOption(), "the option token opens");
            popup.ShowPopup();
            Require(!popup.IsOpen && opens == 0, $"a popup the option screen rejects sends no open event (opens {opens})");
            mgr.CloseOption();
            // (b) 매니저가 대신 닫아도(ESC) 닫힘 이벤트가 한 번 나간다.
            popup.ShowPopup();
            Require(popup.IsOpen && opens == 1, $"the NPC window opens with one open event (opens {opens})");
            Require(mgr.CloseTopByEscape() && !popup.IsOpen && closes == 1, $"Esc closes the NPC window with one close event (closes {closes})");
            for (float end = Time.realtimeSinceStartup + 1f; popup.Panel.activeSelf && Time.realtimeSinceStartup < end;) yield return null;

            // (c) 대화 UI가 꺼지면(씬 내리기) 인사말 뒤의 NPC 창 열기를 부르지 않는다. 부르면 사라지는 씬 위에 창이 뜬다.
            Require(dialogue != null, "the village dialogue UI");
            var dialoguePanel = (GameObject)VerifyKit.Field(typeof(DialogueUI), "panel").GetValue(dialogue);
            guide.WorkshopGreeting = "검사 인사말";
            Require(guide.InteractWithGreeting(player.gameObject) && dialogue.IsPlaying, "the greeting dialogue starts");
            yield return null;
            dialogue.gameObject.SetActive(false);
            Require(!dialogue.IsPlaying && !popup.IsOpen && !mgr.IsOpen(popup.Panel) && opens == 1,
                $"tearing the dialogue UI down drops its pending NPC callback (popup {popup.IsOpen}, opens {opens})");
            Require(!mgr.IsOpen(dialoguePanel), "the torn-down dialogue panel leaves the popup stack");
            Require(!errors.Any(e => e.Contains("already being activated")),
                "dialogue teardown changes no hierarchy mid-deactivation: " + string.Join(" | ", errors));
            dialogue.gameObject.SetActive(true);
            yield return null;
            yield return null;
            var owners = (PlayerController.InputBlockOwner)VerifyKit.Field(typeof(PlayerController), "_inputBlockOwners").GetValue(player);
            Require(!dialoguePanel.activeSelf && (owners & PlayerController.InputBlockOwner.Dialogue) == 0,
                $"the re-enabled dialogue UI starts hidden and releases its input block ({owners})");
        }
        finally
        {
            UIEventBus.OnUIOpen -= opened;
            UIEventBus.OnUIClose -= closed;
            Application.logMessageReceived -= log;
            guide.WorkshopGreeting = greeting;
            if (mgr.IsOptionOpen) mgr.CloseOption();
            if (dialogue != null)
            {
                if (!dialogue.gameObject.activeSelf) dialogue.gameObject.SetActive(true);
                dialogue.StopDialogue();
            }
            popup.HidePopup();
            actor.SetActive(actorWasActive);
        }
        Debug.Log("[UiLifetime] PASS NPC popup events, dialogue teardown");

        // (d) 구매 실패 흔들림 중에 상점이 닫혀도(카드 비활성) 다시 열 때 카드 내용이 제자리다(X24-19).
        var template = Resources.Load<ShopPopupUI>("UI/ShopPopupUI").GetComponentInChildren<ShopPopupSlot>(true);
        var host = new GameObject("Shop slot lifetime", typeof(RectTransform), typeof(Canvas));
        try
        {
            var slot = Object.Instantiate(template, host.transform);
            slot.gameObject.SetActive(true);
            var content = (RectTransform)((CanvasGroup)VerifyKit.Field(typeof(ShopPopupSlot), "canvasGroup").GetValue(slot)).transform;
            // 흔들기 코루틴의 첫 걸음은 StartCoroutine 안에서 바로 돈다. 프레임을 기다리면 느린 배치 프레임에 0.25초가 끝날 수 있다.
            slot.PlayFail();
            Require(content.anchoredPosition != Vector2.zero, "a failed purchase shakes the card content");
            slot.gameObject.SetActive(false);
            slot.gameObject.SetActive(true);
            Require(content.anchoredPosition == Vector2.zero, $"a card disabled mid-shake comes back in place ({content.anchoredPosition})");
        }
        finally { Object.Destroy(host); }
        Debug.Log("[UiLifetime] PASS shop card shake reset");
    }

    private static IEnumerator VerifyCompanionChoices(Camera camera)
    {
        // 'Reward' 닫힘 이벤트는 창이 실제로 닫힐 때 한 번만 나간다(X24-10). 예전에는 Awake의 Hide와 겹친 Hide마다 UI 소리·재생 기록에 가짜 닫힘이 갔다.
        // 검사가 실패하면 실행 전체가 끝나므로 구독 해제는 아래 finally 하나로 충분하다.
        int rewardOpens = 0, rewardCloses = 0;
        Action<string> rewardOpened = ui => { if (ui == "Reward") rewardOpens++; };
        Action<string> rewardClosed = ui => { if (ui == "Reward") rewardCloses++; };
        UIEventBus.OnUIOpen += rewardOpened;
        UIEventBus.OnUIClose += rewardClosed;
        var npc = Object.FindFirstObjectByType<MinionSelectNPC>();
        Require(npc != null && npc.Interact(GameManager.Instance.PLAYERCONTROLLER.gameObject), "village companion selector opens");
        Require(rewardOpens == 1 && rewardCloses == 0, $"opening the picker (and its first Awake) sends one open and no close ({rewardOpens}/{rewardCloses})");
        var picker = Object.FindFirstObjectByType<RewardSelectionUI>();
        var choiceFocus = VerifyChoiceFocus(picker);
        while (choiceFocus.MoveNext()) yield return choiceFocus.Current;
        var before = LocalizationSettings.SelectedLocale;
        // 이 검사는 카드 선택·교체로 소환수 두 칸을 바꾼다. 뒤 검사가 바뀐 장착에 기대지 않게 finally에서 되돌린다.
        var inventory = InventoryManager.Instance;
        var savedSlots = new MainMinionDataSO[InventoryManager.SLOT_COUNT];
        for (int i = 0; i < savedSlots.Length; i++) savedSlots[i] = inventory.GetSummonAt(i);
        try
        {
            foreach (var language in new[] { "ko", "en" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.First(l => l.Identifier.Code == language);
                float until = Time.realtimeSinceStartup + .45f;
                while (Time.realtimeSinceStartup < until) yield return null;
                Canvas.ForceUpdateCanvases();
                var labels = picker.GetComponentsInChildren<TextMeshProUGUI>();
                var cards = picker.GetComponentsInChildren<RewardCard>();
                // UI 키트(68334e74)가 선택 창의 머리글(heading)과 건너뛰기 판(RewardSkipSurface)을 뺐다. 카드 수와 글자만 본다.
                Require(cards.Length == 3, language + " three village choices");
                // 기대 문구는 카드가 받은 후보 데이터(이름·설명 첫 줄의 스킬 이름)를 지금 언어로 읽어 만든다. 콘텐츠 이름을 바꿔도 깨지지 않는다.
                foreach (var candidate in Candidates(picker))
                {
                    var data = candidate.displayData;
                    string name = data.localizedItemName != null && !data.localizedItemName.IsEmpty ? data.localizedItemName.GetLocalizedString() : data.itemName;
                    string body = data.localizedDescription != null && !data.localizedDescription.IsEmpty ? data.localizedDescription.GetLocalizedString() : data.description;
                    string skill = Plain(body.Split('\n')[0]);
                    Require(labels.Any(l => Plain(l.text).Contains(name)) && labels.Any(l => Plain(l.text).Contains(skill)),
                        $"{language} localized name '{name}' and skill text '{skill}'");
                }
                foreach (var label in labels) VerifyPixelLabel(label);
                foreach (var card in cards)
                {
                    var scroll = card.GetComponentInChildren<ScrollRect>();
                    var body = scroll.content.GetComponent<TextMeshProUGUI>();
                    body.ForceMeshUpdate();
                    Require(body.preferredHeight <= scroll.viewport.rect.height + 1,
                        $"{language} {card.name} description needs {body.preferredHeight} of {scroll.viewport.rect.height} pixels");
                    Require(!card.GetComponentsInChildren<TextMeshProUGUI>().First(v => v.name == "Name").isTextOverflowing,
                        "companion name fits card");
                }
                var skipCaption = picker.GetComponentInChildren<RewardSkipButton>().GetComponentInChildren<TextMeshProUGUI>();
                skipCaption.ForceMeshUpdate();
                Require(skipCaption.text == (language == "ko" ? "건너뛰기" : "Skip") && !skipCaption.isTextOverflowing &&
                    skipCaption.preferredWidth <= skipCaption.rectTransform.rect.width, language + " Skip caption fits before its icon");
                SaveFrame(camera.targetTexture, "CompanionChoice-" + language);
            }
            var keywordHover = VerifyRewardKeywordHover(picker);
            try { while (keywordHover.MoveNext()) yield return keywordHover.Current; }
            finally { (keywordHover as IDisposable)?.Dispose(); }
            var skip = picker.GetComponentsInChildren<Button>().First(b => b.name == "Skip Button");
            if (UiResolutionCheck.Enabled)
            {
                var sizes = UiResolutionCheck.Verify("Companions", picker.GetComponent<RectTransform>(), skip);
                while (sizes.MoveNext()) yield return sizes.Current;
            }
            var focus = ChoiceButtons(picker)[0];
            Require(focus.FindSelectableOnRight() != null && focus.FindSelectableOnDown() == skip && skip.FindSelectableOnUp() != null,
                "card navigation stays inside the choice panel");
            var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(camera, skip.transform.position) };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            Require(skip.targetGraphic != null && skip.targetGraphic.name == "Kit Skip", "Skip receives the pointer on its UI kit plate");
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler) == skip.gameObject,
                "pointer hits Skip at its displayed position");
            Require(npc.Interact(GameManager.Instance.PLAYERCONTROLLER.gameObject), "skip permits reopening companion selection");
            skip.Select();
            ExecuteEvents.Execute(skip.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            for (float end = Time.realtimeSinceStartup + 1f; skip.gameObject.activeInHierarchy && Time.realtimeSinceStartup < end;) yield return null;
            Require(!skip.gameObject.activeInHierarchy && npc.Interact(GameManager.Instance.PLAYERCONTROLLER.gameObject),
                "keyboard Skip closes the picker and permits reopening");
            var thirdCard = picker.GetComponentsInChildren<RewardCard>()[2];
            var chosen = (MainMinionDataSO)Candidates(picker)[(int)VerifyKit.Field(typeof(RewardCard), "_myIndex").GetValue(thirdCard)].rawData;
            // 마을 선택은 고른 칸을 활성으로 하고 강화를 0부터 다시 시작하며, 갱신 알림은 한 번만 낸다(X17-17).
            // 활성 소환수를 먼저 강화해 두면 같은 소환수를 다시 고른 경우에도 초기화를 확인할 수 있다.
            // 활성 칸이 비어 있으면 강화가 아무것도 하지 않아 초기화를 보지 못한다. 고를 소환수를 먼저 활성 칸에 둔다.
            if (inventory.MainSummon == null) inventory.EquipMinion(inventory.ActiveSummonSlot, chosen);
            Require(inventory.EnhanceMainSummon(), $"the active summon enhances before the village pick ({inventory.MainSummon?.minionName})");
            int notifies = 0;
            System.Action countNotify = () => notifies++;
            inventory.OnMinionUpdated += countNotify;
            try { ExecuteEvents.Execute(thirdCard.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); }
            finally { inventory.OnMinionUpdated -= countNotify; }
            Require(chosen != null && inventory.MainSummon == chosen, "submit equips the selected companion");
            Require(inventory.MainSummonEnhanceLevel == 0 && notifies == 1,
                $"the village pick restarts enhance on the active slot and notifies once (enhance {inventory.MainSummonEnhanceLevel}, notifies {notifies})");
            Require(rewardOpens == 3 && rewardCloses == 3, $"two skips and a pick close the picker once each ({rewardOpens}/{rewardCloses})");
            var template = AssetDatabase.LoadAssetAtPath<RewardSelectionUI>("Assets/Prefabs/UI/Reward Selection/EquipmentUpgradeSelectionUI.prefab");
            var shop = Object.Instantiate(template, picker.transform.parent, false);
            Require(rewardCloses == 3, $"a fresh selection window's Awake sends no close ({rewardCloses})");
            try
            {
                var entry = new RewardCandidate { displayData = new GrowthItemData { itemName = "Upgrade",
                    description = string.Join("\n", Enumerable.Repeat("A longer upgrade description.", 12)) } };
                var offers = new System.Collections.Generic.List<RewardCandidate> { entry, entry };
                shop.ShowWithCallbacks(offers, _ => shop.Hide(), shop.Hide, "Choice_Upgrade");
                float settle = Time.realtimeSinceStartup + .3f;
                while (Time.realtimeSinceStartup < settle) yield return null;
                Canvas.ForceUpdateCanvases();
                var active = shop.GetComponentsInChildren<RewardCard>();
                var scroll = active[0].GetComponentInChildren<ScrollRect>();
                Require(active.Length == 2, "equipment upgrade inherits the shared two-card layout");
                Require(scroll.viewport.GetComponent<RectMask2D>() != null, "long upgrade descriptions scroll within the card");
                var wheel = VerifyWheelStep(scroll, "upgrade description");
                while (wheel.MoveNext()) yield return wheel.Current;
                shop.Hide();
                offers.RemoveAt(1);
                shop.Show(offers);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var only = shop.GetComponentsInChildren<RewardCard>().Single();
                var canvas = only.GetComponentInParent<Canvas>();
                var point = PixelViewport.CanvasToGamePoint(canvas, only.transform.position);
                Require(Mathf.Abs(point.x-320) <= 1, "single regular reward is centered");
            }
            finally { shop.Hide(); shop.Hide(); Object.Destroy(shop.gameObject); }
            // finally의 첫 Hide가 열린 창을 닫고(5번째 닫힘) 두 번째 Hide는 이미 닫힌 창이라 닫힘 이벤트를 내지 않는다.
            Require(rewardOpens == 5 && rewardCloses == 5, $"a repeated Hide on a closed window sends no second close ({rewardOpens}/{rewardCloses})");
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.Locales.First(l => l.Identifier.Code == "ko");
            var mage = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>("Assets/SOData/Minion/Main/IceMage Minion.asset");
            var doll = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>("Assets/SOData/Minion/Main/DashDoll Minion.asset");
            int other = 1 - inventory.ActiveSummonSlot;
            Require(inventory.EquipMinion(other, mage), "second slot set for companion comparison");
            var swap = MainMinionSelectionUI.Instance;
            if (swap == null)
            {
                var asset = AssetDatabase.LoadAssetAtPath<MainMinionSelectionUI>("Assets/Prefabs/UI/Hand Slot Selection/HandSlotSelectionUI.prefab");
                swap = Object.Instantiate(asset,picker.transform.parent,false);
            }
            Require(swap.ShowPending(doll), "replacement panel opens from a pending reward");
            float ready = Time.unscaledTime + .35f;
            while (Time.unscaledTime < ready) yield return null;
            SaveFrame(camera.targetTexture,"CompanionSwap");
            swap.ToggleTargetSlot();
            int slot = swap.TargetSlot;
            swap.Hover(MainMinionSelectionAction.ActionKind.Compare,true);
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (var label in swap.GetComponentsInChildren<TextMeshProUGUI>())
            {
                VerifyPixelLabel(label);
                if (label.name != "Description" || !label.transform.parent.name.EndsWith("Details")) continue;
                Require(label.preferredHeight <= label.rectTransform.rect.height + 1,
                    $"{label.transform.parent.name} needs {label.preferredHeight} of {label.rectTransform.rect.height} pixels");
            }
            SaveFrame(camera.targetTexture,"CompanionComparison");
            swap.Select(MainMinionSelectionAction.ActionKind.Replace);
            Require(!swap.IsOpen && inventory.GetSummonAt(slot) == doll, "replacement equips the chosen slot");
        }
        finally
        {
            UIEventBus.OnUIOpen -= rewardOpened;
            UIEventBus.OnUIClose -= rewardClosed;
            LocalizationSettings.SelectedLocale = before;
            // 같은 계열 중복 장착은 거부되므로 두 칸을 먼저 비우고 되돌린다.
            for (int i = 0; i < savedSlots.Length; i++) inventory.EquipMinion(i, null);
            for (int i = 0; i < savedSlots.Length; i++) inventory.EquipMinion(i, savedSlots[i]);
        }
    }

    // 고르기 창의 강조는 EventSystem 선택 하나다(ChoiceFocus). 열자마자는 창이 선택을 쥐어 카드가 강조되지 않고,
    // 가상 키보드의 첫 방향키가 실제 입력 모듈(InputSystemUIInputModule의 Navigate)을 거쳐 첫 카드를 고르며,
    // 둘째 카드에 마우스를 올리면 그 카드가 선택이 되고 떠나면 창으로 돌아간다. 열린 직후 같은 프레임에 불러야 한다.
    private static IEnumerator VerifyChoiceFocus(RewardSelectionUI picker)
    {
        var events = EventSystem.current;
        var buttons = ChoiceButtons(picker);
        Require(buttons.Length >= 2, $"the picker shows at least two cards ({buttons.Length})");
        bool Resting() => events.currentSelectedGameObject != null && events.currentSelectedGameObject.GetComponent<ChoiceFocus>() != null;
        Require(Resting(), $"opening the picker highlights no card (selected '{(events.currentSelectedGameObject != null ? events.currentSelectedGameObject.name : "none")}')");
        using (var pad = new PlayerControlPlayModeCheck.VirtualInput(GameManager.Instance.PLAYERCONTROLLER))
        {
            // 한 프레임만 누른다. 누른 채 두면 반복 지연 뒤 다음 카드로 넘어간다.
            pad.Keys(UnityEngine.InputSystem.Key.RightArrow);
            yield return null;
            pad.Keys();
            yield return null;
        }
        Require(events.currentSelectedGameObject == buttons[0].gameObject,
            $"the first arrow press selects the first card (selected '{(events.currentSelectedGameObject != null ? events.currentSelectedGameObject.name : "none")}')");
        var pointer = new PointerEventData(events);
        ExecuteEvents.Execute(buttons[1].gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        Require(events.currentSelectedGameObject == buttons[1].gameObject, "hovering the second card makes it the only selection");
        ExecuteEvents.Execute(buttons[1].gameObject, pointer, ExecuteEvents.pointerExitHandler);
        Require(Resting(), "leaving the card returns the selection to the picker, leaving no stale highlight");
        Debug.Log("[Presentation] PASS reward choice focus: none on open, arrow selects the first card, hover moves the one selection");
    }

    // X24-13: 보상 카드 설명의 키워드 호버는 설명 글자의 KeywordTooltipController 한 길이다. 가상 마우스로 실제 입력 모듈
    // (InputSystemUIInputModule → ViewportPointProcessor → 레이캐스트)을 거쳐 링크 위에서 툴팁이 뜨고, 스크롤로 뷰포트 밖에
    // 나간 링크는 RectMask2D가 레이캐스트에서 빼며, 설명 글자 위 클릭·휠은 여전히 카드 버튼·스크롤로 올라가는지 본다.
    private static IEnumerator VerifyRewardKeywordHover(RewardSelectionUI picker)
    {
        var card = picker.GetComponentsInChildren<RewardCard>()[0];
        int index = (int)VerifyKit.Field(typeof(RewardCard), "_myIndex").GetValue(card);
        var dictionary = (AstroNuts.Localization.KeywordDictionary)VerifyKit.Field(typeof(RewardCard), "keywordDictionary").GetValue(card);
        var entry = dictionary.entries.First(e => e != null && !string.IsNullOrEmpty(e.id) && e.displayName != null && !e.displayName.IsEmpty);
        string word = entry.displayName.GetLocalizedString();
        var tooltip = CommonTooltipUI.Instance;
        Require(tooltip != null, "village has the shared tooltip");
        var panel = (RectTransform)VerifyKit.Field(typeof(CommonTooltipUI), "tooltipPanel").GetValue(tooltip);
        var title = (TMP_Text)VerifyKit.Field(typeof(CommonTooltipUI), "titleText").GetValue(tooltip);
        var scroll = card.GetComponentInChildren<ScrollRect>();
        var viewport = scroll.viewport;
        var body = scroll.content.GetComponent<TextMeshProUGUI>();
        var keyword = body.GetComponent<AstroNuts.UI.KeywordTooltipController>();
        Require(keyword != null && body.raycastTarget, "reward description hovers through its KeywordTooltipController");
        // 첫 줄에 키워드, 아래로 긴 글: 스크롤로 키워드를 뷰포트 밖으로 올릴 수 있게 한다.
        card.Setup(new RewardCandidate { displayData = new GrowthItemData { itemName = "Keyword",
            description = word + "\n" + string.Join("\n", Enumerable.Repeat("line", 30)) } }, index);
        yield return null;
        Canvas.ForceUpdateCanvases();
        Vector3 LinkWorld()
        {
            body.ForceMeshUpdate();
            Require(body.textInfo.linkCount > 0, $"reward description links '{word}': {body.text}");
            var link = body.textInfo.linkInfo[0];
            var first = body.textInfo.characterInfo[link.linkTextfirstCharacterIndex];
            var last = body.textInfo.characterInfo[link.linkTextfirstCharacterIndex + link.linkTextLength - 1];
            return body.transform.TransformPoint((first.bottomLeft + last.topRight) * .5f);
        }
        Vector2 Physical(Vector3 world) => PixelViewport.GameToScreenPoint(PixelViewport.CanvasToGamePoint(body.canvas, world),
            PixelViewport.CalculateDisplayRect(Screen.width, Screen.height));
        using var pad = new PlayerControlPlayModeCheck.VirtualInput(GameManager.Instance.PLAYERCONTROLLER);
        void Move(Vector2 point) { pad.pointer = point; pad.Left(false); }
        try
        {
            Move(Physical(LinkWorld()));
            yield return null; yield return null;
            for (float end = Time.realtimeSinceStartup + .5f; Plain(title.text) != word && Time.realtimeSinceStartup < end;) yield return null;
            Require(tooltip.IsShownBy(keyword) && Plain(title.text) == word,
                $"hovering '{word}' in a reward description shows its keyword tooltip (title '{title.text}')");
            if (UiResolutionCheck.Enabled)
            {
                var sizes = UiResolutionCheck.VerifyTooltipHover("Reward keyword", keyword, () => Physical(LinkWorld()), Move);
                while (sizes.MoveNext()) yield return sizes.Current;
            }
            // 링크 중심을 뷰포트 위 가장자리보다 6 논리 px 위로 올린다. 그 자리는 카드 안이지만 마스크 밖이다.
            scroll.StopMovement();
            float lift = viewport.rect.yMax - viewport.InverseTransformPoint(LinkWorld()).y + 6f / PixelViewport.CanvasPixelsPerUnit(body.canvas, viewport);
            scroll.content.anchoredPosition += new Vector2(0, lift);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(viewport.InverseTransformPoint(LinkWorld()).y > viewport.rect.yMax, "the description scrolls its keyword above the viewport");
            Move(Physical(LinkWorld()));
            yield return null; yield return null;
            Require(!UIOpenMotion.IsShown(panel.gameObject), "a keyword scrolled out of the viewport shows no tooltip");
            var inside = PixelViewport.PointerForCanvas(body.canvas, Physical(viewport.TransformPoint(viewport.rect.center)));
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = inside }, hits);
            Require(hits.Count > 0 && hits[0].gameObject == body.gameObject,
                $"the description text takes the pointer inside its viewport, got [{string.Join(", ", hits.Select(h => h.gameObject.name))}]");
            Require(ExecuteEvents.GetEventHandler<IPointerClickHandler>(body.gameObject) == card.gameObject &&
                ExecuteEvents.GetEventHandler<IScrollHandler>(body.gameObject) == scroll.gameObject,
                "a click over the description still picks the card and the wheel still scrolls it");
            Debug.Log($"[Presentation] PASS reward keyword hover '{word}', masked when scrolled out, click and wheel pass through");
        }
        finally
        {
            if (tooltip != null) tooltip.Hide();
            card.Setup(Candidates(picker)[index], index);
        }
    }

    // 창의 카드 칸 순서(RewardSelectionUI.cards) 그대로의 보이는 카드 버튼. 첫 방향키가 고르는 첫 카드가 [0]이다.
    private static Button[] ChoiceButtons(RewardSelectionUI picker) =>
        ((RewardCard[])VerifyKit.Field(typeof(RewardSelectionUI), "cards").GetValue(picker))
            .Where(card => card != null && card.gameObject.activeSelf).Select(card => card.GetComponent<Button>()).ToArray();

    private static System.Collections.Generic.List<RewardCandidate> Candidates(RewardSelectionUI picker)
    {
        var list = (System.Collections.Generic.List<RewardCandidate>)VerifyKit.Field(typeof(RewardSelectionUI), "_currentCandidates").GetValue(picker);
        Require(list != null, "selection UI holds its current candidates");
        return list;
    }

    // 리치 텍스트 태그(<fx>·<color>·키워드 <link>)를 걷어 화면 글자만 비교한다.
    private static string Plain(string text) => System.Text.RegularExpressions.Regex.Replace(text ?? "", "<[^>]+>", "");

    private static bool UsesPixelGlyphs(TextMeshProUGUI label) =>
        label.font != null && label.TryGetComponent<PixelText>(out _) && !label.enableAutoSizing &&
        label.font.atlasPopulationMode == AtlasPopulationMode.Static &&
        label.font.atlasRenderMode == GlyphRenderMode.RASTER_HINTED &&
        label.font.atlasTextures.All(texture => texture.filterMode == FilterMode.Point && texture.mipmapCount == 1);

    private static bool IsWhole(float value) => Mathf.Abs(value - Mathf.Round(value)) < .01f;

    private static IEnumerator CaptureDepthPair(RenderTexture frame, string scene)
    {
        var preview = LightingPreview.Active;
        var property = typeof(LightingPreview).GetProperty(nameof(LightingPreview.Active));
        // 렌더러가 그리는 모습(Current = 조정 ?? 마을 기본)에서 시작해야 마을 조명이 있을 때도 같은 장면을 비교한다.
        var comparison = LightingPreview.Current != null ? LightingPreview.Current.Copy() :
            LightingPreview.From(CameraSettingsSO.Instance);
        float speed = Time.timeScale;
        try
        {
            Time.timeScale = 0;
            property.SetValue(null,comparison);
            foreach (bool enabled in new[] { false,true })
            {
                comparison.depthSuppression = enabled ? 0 : 1;
                yield return null;
                yield return null;
                Require((Shader.GetGlobalFloat("_WorldDepthStrength") > 0) == enabled, scene+" depth control");
                SaveFrame(frame,"Depth/"+scene+(enabled?"-with-depth":"-without-depth"));
            }
            comparison.cloudSuppression = 1;
            yield return null; yield return null;
            Require(Shader.GetGlobalVector("_CloudProjection").z == 0,scene+" cloud opacity can be isolated");
            SaveFrame(frame,"CloudLight/"+scene+"-clear");
            comparison.cloudSuppression = 0;
            yield return null; yield return null;
            Require(Shader.GetGlobalVector("_CloudProjection").z > 0,scene+" cloud shadow reaches the floor");
            SaveFrame(frame,"CloudLight/"+scene+"-cloud");
        }
        finally
        {
            property.SetValue(null,preview);
            Time.timeScale = speed;
        }
        if (scene == "VillageScene" && ArtDirection && speed > 0)
        {
            var camera = PixelArtUpscaleRig.RenderCamera;
            var brain = camera.GetComponent<CinemachineBrain>();
            bool following = brain != null && brain.enabled;
            var position = camera.transform.position;
            try
            {
                if (following) brain.enabled = false;
                double start = Time.timeAsDouble;
                var initial = Shader.GetGlobalVector("_CloudProjection");
                for (int i = 0; i < 37; i++)
                {
                    while (Time.timeAsDouble < start + i/8.0) yield return null;
                    SaveFrame(frame,$"CloudLight/Drift/{i:D2}");
                }
                var drift = Shader.GetGlobalVector("_CloudProjection");
                Require(drift.w > 0 && Mathf.Abs(Mathf.DeltaAngle(initial.x*360,drift.x*360)) > 5 &&
                    Vector3.Distance(camera.transform.position,position) < .02f,
                    "clouds travel past a stationary camera at game speed");
            }
            finally { if (following) brain.enabled = true; }
        }
    }

    internal static void SaveFrame(RenderTexture frame, string name)
    {
        var image = ReadFrame(frame, TextureFormat.RGB24);
        try { SaveFrame(image, name); }
        finally { Object.Destroy(image); }
    }

    internal static void SaveFrame(Texture2D image, string name)
    {
        var path = Path.Combine(ProjectVerification.Output, name + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, image.EncodeToPNG());
    }

    internal static Texture2D ReadFrame(RenderTexture frame, TextureFormat format = TextureFormat.RGBA32) => VerifyKit.Read(frame, format);

    /// <summary>휠 한 칸은 설명을 글 한 줄만큼, 즉시 점프하지 않고 짧게 미끄러지며 내린다(SmoothWheelScroll).</summary>
    internal static IEnumerator VerifyWheelStep(ScrollRect scroll, string what)
    {
        scroll.verticalNormalizedPosition = 1f;
        yield return null;
        float range = scroll.content.rect.height - scroll.viewport.rect.height;
        Require(range > 0f, what + " overflows its viewport");
        float tick = EventSystem.current.currentInputModule is UnityEngine.InputSystem.UI.InputSystemUIInputModule module &&
            module.scrollDeltaPerTick > 0f ? module.scrollDeltaPerTick : 6f;
        ExecuteEvents.Execute(scroll.gameObject, new PointerEventData(EventSystem.current) { scrollDelta = Vector2.down * tick },
            ExecuteEvents.scrollHandler);
        float immediate = (1f - scroll.verticalNormalizedPosition) * range;
        for (float end = Time.realtimeSinceStartup + .3f; Time.realtimeSinceStartup < end;) yield return null;
        float moved = (1f - scroll.verticalNormalizedPosition) * range;
        Debug.Log($"[PresentationRegressionCheck] {what}: wheel notch {immediate:0.#}px at once, {moved:0.#}px after easing (range {range:0.#}px)");
        Require(immediate < 1f && moved >= Mathf.Min(8f, range) - .5f && moved <= 24f,
            $"{what}: one wheel notch eases about one line ({immediate:0.#} -> {moved:0.#}px)");
    }

    // 방 배경음 교체 중 ESC 정지나 보스 처치 슬로모션이 걸려도 두 곡이 섞인 채 멈추지 않아야 한다(X22-9).
    private static IEnumerator VerifyBgmCrossfadeWhilePaused()
    {
        var sound = SoundManager.Instance;
        Require(sound != null && sound.sourceA != null && sound.sourceB != null, "StartScene SoundManager with two BGM sources");
        var a = AudioClip.Create("Crossfade check A", 44100, 1, 44100, false);
        var b = AudioClip.Create("Crossfade check B", 44100, 1, 44100, false);
        float scale = Time.timeScale;
        try
        {
            sound.ChangeBGM(a, 0f);
            sound.ChangeBGM(b, .2f);
            Time.timeScale = 0f;
            float until = Time.realtimeSinceStartup + .4f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var oldSource = sound.sourceA.clip == a ? sound.sourceA : sound.sourceB;
            var newSource = oldSource == sound.sourceA ? sound.sourceB : sound.sourceA;
            Require(!oldSource.isPlaying && newSource.clip == b && Mathf.Approximately(newSource.volume, sound.globalBgmVolume),
                $"BGM crossfade finishes on unscaled time while paused (old playing={oldSource.isPlaying}, new volume={newSource.volume:0.###}/{sound.globalBgmVolume:0.###})");
        }
        finally
        {
            Time.timeScale = scale;
            sound.StopBGM(0f);
            Object.Destroy(a); Object.Destroy(b);
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("[PresentationRegressionCheck] " + label);
    }
}
