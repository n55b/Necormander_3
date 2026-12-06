using System;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using AstroNuts.Localization;
using Object = UnityEngine.Object;

/// <summary>실제 프리팹/데이터로 재실행하는 회귀 검사. 저장 데이터와 현재 씬은 수정하지 않는다.</summary>
public static class InventoryUICheck
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string PouchPath = "Assets/Prefabs/UI/PouchUI.prefab";
    private const string ExplainPath = "Assets/Prefabs/UI/SkillExplainUI.prefab";
    private const string PickerPath = "Assets/Prefabs/UI/Hand Slot Selection/HandSlotSelectionUI.prefab";
    private const string TooltipPath = "Assets/Prefabs/UI/Hand Slot Selection/CommonTooltipUI.prefab";
    private const string RuntimeKey = "InventoryUICheck.Runtime";
    private const string RuntimeBatchKey = "InventoryUICheck.RuntimeBatch";
    private static readonly Vector2 WorldDropPoint = new Vector2(950, 80);
    private static System.Collections.IEnumerator _runtime;
    [Serializable] private class SceneBackup { public SceneSetup[] scenes; }

    [InitializeOnLoadMethod]
    private static void RegisterRuntimeCheck() => EditorApplication.playModeStateChanged += state =>
    {
        if (!SessionState.GetBool(RuntimeKey, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            _runtime = RuntimeCheck();
            EditorApplication.update += TickRuntime;
        }
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            // Play가 검사 도중 끝나도(수동 정지·예외) 편집 모드에서 이터레이터를 계속 돌리지 않는다.
            EditorApplication.update -= TickRuntime;
            _runtime = null;
            SessionState.SetBool(RuntimeKey, false);
            if (SessionState.GetBool(RuntimeBatchKey, false))
            {
                SessionState.SetBool(RuntimeBatchKey, false);
                EditorApplication.Exit(SessionState.GetBool(RuntimeKey + ".Failed", false) ? 1 : 0);
                return;
            }
            var backup = JsonUtility.FromJson<SceneBackup>(SessionState.GetString(RuntimeKey + ".Scenes", ""));
            if (backup != null) EditorSceneManager.RestoreSceneManagerSetup(backup.scenes);
        }
    };

    public static void RunRuntimeBatch()
    {
        if (!Application.isBatchMode) throw new Exception("배치 검증 전용입니다.");
        SessionState.SetBool(RuntimeBatchKey, true);
        SessionState.SetBool(RuntimeKey, true);
        SessionState.SetBool(RuntimeKey + ".Failed", false);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    [MenuItem("Tools/UI/0928/Check runtime pickup and hold")]
    public static void StartRuntimeCheck()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("플레이를 끈 뒤 실행하세요.");
        var setup = EditorSceneManager.GetSceneManagerSetup();
        Check(setup.All(s => !string.IsNullOrEmpty(s.path) && !SceneManager.GetSceneByPath(s.path).isDirty), "씬을 먼저 저장하세요. 검사는 씬/세이브를 수정하지 않습니다.");
        SessionState.SetString(RuntimeKey + ".Scenes", JsonUtility.ToJson(new SceneBackup { scenes = setup }));
        SessionState.SetBool(RuntimeKey, true);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorApplication.EnterPlaymode();
    }

    private static void TickRuntime()
    {
        if (!EditorApplication.isPlaying) { EditorApplication.update -= TickRuntime; return; }
        try { if (_runtime != null && _runtime.MoveNext()) return; }
        catch (Exception error) { SessionState.SetBool(RuntimeKey + ".Failed", true); Debug.LogException(error); }
        EditorApplication.update -= TickRuntime;
        _runtime = null;
        EditorApplication.ExitPlaymode();
    }

    // 같은 프레임의 두 드롭은 둘 다 착지 그림을 탄다(X23-7: DropLand는 간격·예산을 건너뛴다). 착지 효과가 꺼진 드롭은 페이드로 나타난다.
    private static System.Collections.IEnumerator CheckDropLanding(MainMinionDataSO minion)
    {
        var recipe = PolishFeedback.Catalog.Find(FeedbackCue.DropLand);
        float interval = recipe.interval;
        bool enabled = recipe.enabled;
        GroundItem first = null, second = null, third = null;
        try
        {
            recipe.interval = .5f;   // 간격이 남아도 둘째 드롭이 막히지 않아야 한다
            first = GroundItem.Drop(minion, Vector3.left);
            second = GroundItem.Drop(minion, Vector3.right);
            var a = first.GetComponentInChildren<SpriteRenderer>();
            var b = second.GetComponentInChildren<SpriteRenderer>();
            bool arcA = false, arcB = false;
            float deadline = Time.realtimeSinceStartup + 2f;
            do
            {
                yield return null;
                arcA |= !a.enabled; arcB |= !b.enabled;
                if (arcA && arcB && a.enabled && b.enabled && a.color.a > .99f && b.color.a > .99f) break;
            } while (Time.realtimeSinceStartup < deadline);
            Check(arcA && arcB && a.enabled && b.enabled && a.color.a > .99f && b.color.a > .99f
                && first.IsAvailable && second.IsAvailable, $"동시 드롭 둘 다 착지 그림 (arc {arcA}/{arcB})");

            recipe.enabled = false;
            third = GroundItem.Drop(minion, Vector3.up);
            var c = third.GetComponentInChildren<SpriteRenderer>();
            bool faded = false;
            deadline = Time.realtimeSinceStartup + 2f;
            do
            {
                yield return null;
                faded |= c.enabled && c.color.a < .99f;
                if (faded && c.color.a > .99f) break;
            } while (Time.realtimeSinceStartup < deadline);
            Check(faded && c.enabled && c.color.a > .99f && third.IsAvailable, "착지 효과가 꺼진 드롭은 페이드로 나타남");
            Debug.Log("[InventoryUICheck] DROP PASS — simultaneous animated landings, fade fallback without the cue, pickups available.");
        }
        finally
        {
            recipe.interval = interval;
            recipe.enabled = enabled;
            if (first != null) first.Consume();
            if (second != null) second.Consume();
            if (third != null) third.Consume();
        }
    }

    internal static System.Collections.IEnumerator CheckLivePouch(UnityEngine.InputSystem.Mouse mouse, Camera camera)
    {
        var bag = ItemPouch.Instance;
        var ui = PouchUI.Instance;
        var stone = AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/CrackedWhetstone.asset");
        var charm = AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/HealingCharm.asset");
        var snapshot = Enumerable.Range(0,bag.SlotCount).Select(bag.Get).ToArray();
        try
        {
            bag.TryAdd(charm); bag.TryAdd(stone); bag.TryAdd(stone);
            ui.SetOpen(true);
            float until = Time.unscaledTime+.35f;
            while(Time.unscaledTime < until) yield return null;
            var buttons = (Button[])Read(ui,"sortButtons");
            foreach (int sort in new[]{1,2,0})
            {
                var click = LightingPanelCheck.Click(mouse,(RectTransform)buttons[sort].transform,.5f);
                while(click.MoveNext()) yield return click.Current;
                Check((int)Read(ui,"_sort") == sort,"physical pointer sorts pouch by " + sort);
            }
            var cell = ui.GetComponentsInChildren<PouchSlotUI>().First(c=>c.Item==stone);
            var pick = LightingPanelCheck.Click(mouse,(RectTransform)cell.transform,.5f);
            while(pick.MoveNext()) yield return pick.Current;
            Check((ItemSO)Read(ui,"_selected")==stone && cell.GetComponentInChildren<ControlFocusRing>() != null,"physical click selects the stone and draws its rim");
            var labels = ((ScrollRect)Read(ui,"detailScroll")).content.GetComponentsInChildren<TMP_Text>();
            float preceding = float.PositiveInfinity;
            foreach (var label in labels.Where(l=>l.text.Length>0))
            {
                label.ForceMeshUpdate();
                var top = label.transform.TransformPoint(label.textBounds.max).y;
                var bottom = label.transform.TransformPoint(label.textBounds.min).y;
                Check(top <= preceding+.001f && bottom<top,"pouch text has its own row: "+label.name);
                preceding=bottom;
            }
            PresentationRegressionCheck.SaveFrame(camera.targetTexture,"PouchSelection");
        }
        finally
        {
            ui.SetOpen(false);
            // TryAdd는 빈 칸이 없으면 목록 끝에 칸을 붙인다. 스냅숏 뒤의 칸과 원래 빈 칸에 들어간 것을 모두 비운다.
            for(int i=bag.SlotCount-1;i>=0;i--)
                if((i>=snapshot.Length || snapshot[i]==null) && bag.Get(i)!=null) bag.RemoveAt(i);
        }
    }

    // 공용 툴팁(실제 프리팹·실제 키워드 사전). X24-14 키워드 부록은 하이라이터와 같은 단어 경계와 사전 색,
    // X24-16 다른 아이콘이 꺼지거나 Hide()로 닫혀도 주인 판정이 맞고, X24-17 멈춘 마우스에서는 다시 배치하지 않는다.
    private static System.Collections.IEnumerator CheckTooltip(Canvas canvas)
    {
        var init = UnityEngine.Localization.Settings.LocalizationSettings.InitializationOperation;
        while (!init.IsDone) yield return null;
        var tooltip = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TooltipPath), canvas.transform).GetComponent<CommonTooltipUI>();
        var dictionary = (KeywordDictionary)Read(tooltip, "keywordDictionary");
        var panel = (RectTransform)Read(tooltip, "tooltipPanel");
        var body = (TMP_Text)Read(tooltip, "descriptionText");
        var entry = dictionary.entries.First(e => e != null && !string.IsNullOrEmpty(e.id) && e.displayName != null && !e.displayName.IsEmpty);
        string word = entry.displayName.GetLocalizedString();
        // 예전 Contains 규칙은 낱말 속 키워드('충격파' 속 '격파')도 찾았다.
        Check(KeywordHighlighter.FirstKeyword("가" + word + "다", dictionary) == null, $"낱말 속 '{word}'는 키워드가 아님");
        Check(KeywordHighlighter.FirstKeyword(word + " 부여", dictionary) == entry, $"'{word} 부여'의 첫 키워드는 {entry.id}");
        // 툴팁 배치가 Input System 마우스를 읽으므로 가상 마우스를 둔다. 배치 모드에서도 이벤트가 들어오도록 입력 설정을 잠시 바꾼다.
        var previous = InputSystem.settings;
        var settings = Object.Instantiate(previous);
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        InputSystem.settings = settings;
        var mouse = InputSystem.AddDevice<Mouse>();
        void Point(Vector2 at) { InputSystem.QueueStateEvent(mouse, new MouseState { position = at }); InputSystem.Update(); }
        GameObject keywordHost = null, iconHost = null;
        try
        {
            var center = new Vector2(Screen.width, Screen.height) * .5f;
            Point(center);
            tooltip.Show(new TooltipData("t", word + " 부여"));
            string tag = $"<color=#{ColorUtility.ToHtmlStringRGB(entry.badgeColor)}>[{word}]</color>";
            Check(body.text.StartsWith(word + " 부여") && body.text.Contains(tag), $"평문 설명 부록은 사전 색 {tag}: {body.text}");
            tooltip.Show(new TooltipData("t", "가" + word + "다"));
            Check(body.text == "가" + word + "다", "낱말 속 키워드에는 부록이 없음: " + body.text);

            keywordHost = new GameObject("Keyword tooltip check", typeof(RectTransform), typeof(TextMeshProUGUI));
            keywordHost.transform.SetParent(canvas.transform, false);
            ((RectTransform)keywordHost.transform).sizeDelta = new Vector2(400, 60);
            var label = keywordHost.GetComponent<TextMeshProUGUI>();
            label.font = body.font;
            label.text = KeywordHighlighter.ApplyTags(word + " 부여", dictionary);
            var keyword = keywordHost.AddComponent<AstroNuts.UI.KeywordTooltipController>();
            Field(keyword, "dictionary", dictionary);
            label.ForceMeshUpdate();
            Check(label.textInfo.linkCount > 0, "하이라이터가 키워드 링크를 씌움: " + label.text);
            var link = label.textInfo.linkInfo[0];
            var first = label.textInfo.characterInfo[link.linkTextfirstCharacterIndex];
            var last = label.textInfo.characterInfo[link.linkTextfirstCharacterIndex + link.linkTextLength - 1];
            var over = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, label.transform.TransformPoint((first.bottomLeft + last.topRight) * .5f)) };
            keyword.OnPointerMove(over);
            Check(tooltip.IsShownBy(keyword), "키워드 링크 호버가 툴팁을 띄움");
            iconHost = new GameObject("Unrelated icon tooltip");
            iconHost.AddComponent<SkillTooltipTrigger>();
            iconHost.SetActive(false);
            Check(tooltip.IsShownBy(keyword), "상관없는 아이콘이 꺼져도 키워드 툴팁은 남음");
            tooltip.Hide();
            Check(!UIOpenMotion.IsShown(panel.gameObject), "Hide()는 누가 띄웠든 닫음");
            keyword.OnPointerMove(over);
            Check(tooltip.IsShownBy(keyword), "닫힌 뒤 같은 링크 위 움직임은 툴팁을 다시 띄움");
            tooltip.Hide();

            var far = new Vector3(-5000, -5000, 0);
            panel.position = far;
            tooltip.Show(new TooltipData("Still", "mouse"));
            Check(panel.position != far, "Show가 툴팁을 마우스 옆에 놓음");
            yield return null; yield return null;
            var parked = panel.position + new Vector3(37, 23, 0);
            panel.position = parked;
            yield return null; yield return null;
            Check(panel.position == parked, "멈춘 마우스와 같은 패널 크기에서는 다시 배치하지 않음");
            Point(center + new Vector2(20, -10));
            yield return null; yield return null;
            Check(panel.position != parked, "마우스가 움직이면 다시 배치");
            Debug.Log("[InventoryUICheck] TOOLTIP PASS — 키워드 부록 단어 경계·사전 색, 주인 판정, 멈춘 마우스 배치 생략.");
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings = previous;
            Object.Destroy(settings);
            if (keywordHost != null) Object.Destroy(keywordHost);
            if (iconHost != null) Object.Destroy(iconHost);
            Object.Destroy(tooltip.gameObject);
        }
    }

    private static System.Collections.IEnumerator RuntimeCheck()
    {
        // MCP 실행 중 에디터가 비활성이어도 실제 Game Update가 진행되게 한다.
        Application.runInBackground = true;
        if (!Application.isBatchMode)
            EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        // Let the empty scene finish its opening fade before introducing an inactive fixture manager.
        while (UnityNote.SceneLoader.IsLoading) yield return null;
        var fixture = new GameObject("Isolated runtime check"); fixture.SetActive(false);
        var gm = fixture.AddComponent<GameManager>(); GameManager.Instance = gm;
        var player = fixture.AddComponent<PlayerController>(); Field(gm, "playerController", player);
        var stat = fixture.AddComponent<CharacterStat>(); Field(player, "stat", stat);
        var health = fixture.GetComponent<CharacterHealth>(); Field(stat, "<Health>k__BackingField", health); Field(health, "_stat", stat); health.SetHP(50);
        var inventory = fixture.AddComponent<InventoryManager>(); InventoryManager.Instance = inventory;
        inventory.Slots.Add(new InventoryManager.CoreSlot()); inventory.Slots.Add(new InventoryManager.CoreSlot());
        var pouch = fixture.AddComponent<ItemPouch>(); ItemPouch.Instance = pouch;
        var popup = fixture.AddComponent<UIPopUpManager>(); Singleton<UIPopUpManager>(popup);
        var minions = new[] { "Fighter Minion", "IceMage Minion", "DashDoll Minion" }
            .Select(name => AssetDatabase.LoadAssetAtPath<MainMinionDataSO>($"Assets/SOData/Minion/Main/{name}.asset")).ToArray();
        Check(minions.All(minion => minion != null), "교체 시나리오의 소환수 에셋");
        var canvas = new GameObject("Canvas", typeof(Canvas)).GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var tooltipCheck = CheckTooltip(canvas);
        while (tooltipCheck.MoveNext()) yield return tooltipCheck.Current;
        var picker = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PickerPath), canvas.transform).GetComponent<MainMinionSelectionUI>();
        var landing = CheckDropLanding(minions[0]);
        while (landing.MoveNext()) yield return landing.Current;
        var drop = GroundItem.Drop(minions[0], Vector3.zero);
        Check(drop.Interact(fixture), "F로 미니언 선택창");
        picker.Select(MainMinionSelectionAction.ActionKind.Candidate);
        Check(inventory.MainSummon == minions[0] && !drop.IsAvailable, "빈 슬롯 카드 클릭으로 장착/원본 소비");
        yield return null;
        Check(inventory.EquipMinion(1, minions[2]), "두 슬롯을 채워 교체 UI 진입");
        drop = GroundItem.Drop(minions[1], Vector3.zero);
        Check(drop.Interact(fixture), "F로 교체 비교창");
        var pointer = new UnityEngine.EventSystems.PointerEventData(null) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left };
        var replace = ((GameObject)Read(picker, "replaceButton")).GetComponent<MainMinionSelectionAction>();
        Check(replace.isActiveAndEnabled, "교체 버튼이 표시됨");
        // 배치 모드 첫 셰이더 컴파일 프레임은 1초를 넘을 수 있으므로 클릭 취소는 같은 프레임에 검증한다.
        replace.OnPointerDown(pointer);
        replace.OnPointerUp(pointer);
        Check(inventory.MainSummon == minions[0] && drop.IsAvailable, "짧은 누름은 교체 안 함");
        replace.OnPointerDown(pointer); float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < picker.ConfirmHoldSeconds + 0.3f) yield return null;
        Check(inventory.MainSummon == minions[1] && (drop == null || !drop.IsAvailable), $"1초 홀드로 교체 (Update 누적={Read(replace, "_elapsed")}, 활성={replace.isActiveAndEnabled})");
        Check(Object.FindObjectsByType<GroundItem>(FindObjectsSortMode.None).Count(d => d.IsAvailable && d.Minion == minions[0]) == 1, "교체한 기존 미니언 1개 드랍");
        var recycle = GroundItem.Drop(minions[0], Vector3.zero);
        recycle.OnHoldComplete(fixture); recycle.OnHoldComplete(fixture);
        Check(health.CurHP == 60f, "미니언 분해 +10 회복/중복 호출 방지");
        var item = AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/Whetstone.asset");
        var shop = new GameObject("Shop transaction").AddComponent<ShopNPC>();
        var offer = new ShopOffer(new RewardCandidate { category = RewardCategory.Item, rawData = item, goldAmount = 100 });
        ((System.Collections.Generic.List<ShopOffer>)Read(shop, "_stock")).Add(offer);
        inventory.AddGold(500);
        Check(ShopPopupUI.Open(shop), "실제 상점 창 열기");
        yield return null;
        Canvas.ForceUpdateCanvases();
        var buy = ShopPopupUI.Ensure().GetComponentsInChildren<Button>().Single(b => b.name == "BuyButton");
        Check(buy.targetGraphic is VectorUiImage plate && plate.UsesVector, "구매 버튼 벡터 연결");
        if (UiResolutionCheck.Enabled)
        {
            if (EventSystem.current == null) new GameObject("Shop test input", typeof(EventSystem));
            for (float end = Time.unscaledTime + .3f; Time.unscaledTime < end;) yield return null;
            var window = ShopPopupUI.Ensure().GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Window");
            var sizes = UiResolutionCheck.Verify("Shop",window,buy);
            while (sizes.MoveNext()) yield return sizes.Current;
        }
        buy.onClick.Invoke();
        Check(!buy.interactable && !shop.TryPurchase(offer) && inventory.GOLD == 400 && pouch.Get(0) == item, "상점 정확히 1회 결제/습득");
        ShopPopupUI.Ensure().Close();
        yield return null;
        for (int i = 0; i < pouch.SlotCount; i++) pouch.RemoveAt(i);
        for (int i = 0; i < 10; i++) Check(pouch.TryAdd(AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/GaleDashRecovery.asset")), "충전 아이템 10개");
        var rechargeObject = new GameObject("Runtime recharge check");
        var dodge = rechargeObject.AddComponent<MeleeDodgeController>();
        Field(dodge, "_player", player); Field(dodge, "rechargeTime", .3f);
        Field(dodge, "_lastRechargeTime", .3f); Field(dodge, "_currentCharges", 0); Field(dodge, "_rechargeTimer", .3f);
        float rechargeStarted = Time.time;
        while (Time.time - rechargeStarted < .24f) yield return null;
        Check(dodge.CurrentCharges == 1, "실제 Update에서 +50% 충전 속도로 0.3초 → 0.2초");
        for (int i = 0; i < 9; i++) Check(pouch.TryAdd(AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/HermesContract.asset")), "계약서 9개");
        yield return null;
        Check(dodge.MaxCharges == 5 && dodge.CurrentCharges >= 4, "실제 Update에서 최대 횟수/새 충전 반영");
        Object.Destroy(rechargeObject);

        var pouchUI = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PouchPath), canvas.transform).GetComponent<PouchUI>();
        pouchUI.SetOpen(true);
        yield return null;
        var cell = pouchUI.GetComponentsInChildren<PouchSlotUI>().First(c => c.Item.name == "HermesContract");
        ExecuteEvents.Execute(cell.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Check(((TMP_Text)Read(pouchUI, "detailTitle")).text == cell.Item.DisplayName, "실제 UI 클릭으로 상세 선택");
        var sort = ((Button[])Read(pouchUI, "sortButtons"))[1];
        ExecuteEvents.Execute(sort.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Check((int)Read(pouchUI, "_sort") == 1, "프리팹 정렬 버튼 영구 이벤트 연결");
        pouchUI.SetOpen(false); pouchUI.SetOpen(true); yield return null;
        Check(PouchUI.IsOpen, "실제 Play Mode 반복 토글");
        pouchUI.SetOpen(false);
        Debug.Log("[InventoryUICheck] STACK RUNTIME PASS — 실제 Update 충전/추가 횟수/UI 포인터 클릭/정렬 버튼/반복 토글.");
        Debug.Log("[InventoryUICheck] RUNTIME PASS — F 습득, 짧은 클릭 취소, 1초 홀드 교체, 기존 미니언 드랍, 분해 1회 회복, 결제 중복 방지.");
    }


    [MenuItem("Tools/UI/Inventory/Check stacked pouch and render")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("플레이를 끈 뒤 검사하세요.");
        InventoryUISetup.Validate();
        VerifyKit.EnsureSavedActiveScene();   // 배치(-executeMethod)의 Untitled 씬 위에는 Additive 씬을 만들 수 없다
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var oldManager = GameManager.Instance;
        var oldInventory = InventoryManager.Instance;
        var oldPouch = ItemPouch.Instance;
        var oldUI = PouchUI.Instance;
        var oldExplain = SkillExplainUI.Instance;
        var oldPopup = UIPopUpManager.Instance;
        var otherCameras = Camera.allCameras.ToArray();
        var tempItems = new System.Collections.Generic.List<ItemSO>();
        ItemPouch pouch = null;
        try
        {
            foreach (var camera in otherCameras) camera.enabled = false;
            var host = new GameObject("Inventory check fixture"); host.SetActive(false);
            var gm = host.AddComponent<GameManager>(); GameManager.Instance = gm;
            var inventory = host.AddComponent<InventoryManager>(); InventoryManager.Instance = inventory; gm.inventoryManager = inventory;
            var player = host.AddComponent<PlayerController>(); Field(gm, "playerController", player);
            var stat = host.AddComponent<CharacterStat>(); Field(player, "stat", stat); Field(stat, "_isPlayer", true);
            var health = host.GetComponent<CharacterHealth>(); var status = host.GetComponent<CharacterStatus>();
            Field(stat, "<Health>k__BackingField", health); Field(stat, "<Status>k__BackingField", status);
            health.Init(stat, status);
            var data = host.AddComponent<DataManager>(); gm.dataManager = data;
            var registry = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
            Field(data, "growthRegistry", registry);
            // 일반방 골드 검사가 0 + 0으로 통과하지 않게 실제 상점 데이터를 연결한다.
            Field(data, "shopRegistry", AssetDatabase.LoadAssetAtPath<ShopRegistrySO>("Assets/SOData/Registry/Shop Registry.asset"));
            pouch = host.AddComponent<ItemPouch>(); ItemPouch.Instance = pouch; Call(pouch, "OnEnable");
            var popup = host.AddComponent<UIPopUpManager>(); Singleton<UIPopUpManager>(popup);
            ItemSO Item(string id) => AssetDatabase.LoadAssetAtPath<ItemSO>("Assets/SOData/Items/" + id + ".asset");
            void Clear() { for (int i = 0; i < pouch.SlotCount; i++) pouch.RemoveAt(i); }
            void Add(string id, int count) { for (int i = 0; i < count; i++) Check(pouch.TryAdd(Item(id)), "중첩 습득: " + id); }
            void Equal(float actual, float expected, string label) => Check(Mathf.Abs(actual - expected) < .001f, label + ": " + actual + " != " + expected);
            // 기대값은 지금 아이템 에셋 수치에서 계산한다(제작실 아이템 화면에서 밸런스를 바꿔도 같은 동작을 검사).
            float PerCopy(string id, StatType type, bool percent) => Item(id).effects.OfType<ItemStatEffect>()
                .Where(e => e.statType == type && e.isPercent == percent).Sum(e => e.value);
            int Fill(string id) { int max = Item(id).MaxStack; Add(id, max); return max; }

            var stone = Item("Whetstone");
            int stones = Fill("Whetstone");
            Check(pouch.CountOf(stone) == stones && !pouch.TryAdd(stone) && !RewardProcessor.CanOfferItem(stone), "최대 중첩/초과분 차단/보상 제외");
            // 기본 치명타 확률을 숫돌 합계에 맞춰 총 107% / 110% / 125% 를 만든다.
            float stoneCrit = stones * PerCopy("Whetstone", StatType.CritChance, false);
            Field(stat, "baseCritChance", 107f - stoneCrit); Equal(stat.CRIT_OVERFLOW_DAMAGE, 0, "107% 절삭");
            Field(stat, "baseCritChance", 110f - stoneCrit); Equal(stat.CRIT_OVERFLOW_DAMAGE, 10, "110% 변환 1회");
            Field(stat, "baseCritChance", 125f - stoneCrit); Equal(stat.CRIT_OVERFLOW_DAMAGE, 20, "125% 변환");
            Clear(); Equal(stat.CRIT_OVERFLOW_DAMAGE, 0, "숫돌 없으면 변환 없음"); Field(stat, "baseCritChance", 0f);
            float critDamage = stat.CRIT_DAMAGE;
            int n = Fill("CrackedWhetstone"); Equal(stat.CRIT_DAMAGE, critDamage + n * PerCopy("CrackedWhetstone", StatType.CritDamage, false), "치명타 피해 최대 중첩");
            n = Fill("GaleDashRecovery"); Equal(stat.ApplyDashCooldown(3f), 3f / (1f + n * PerCopy("GaleDashRecovery", StatType.DashRechargeSpeed, true)), "충전 속도 최대 중첩");
            n = Fill("GaleDashLeap"); Equal(stat.DASH_DISTANCE_MULTIPLIER, 1f + n * PerCopy("GaleDashLeap", StatType.DashDistance, true), "대시 거리 최대 중첩");
            var dodge = host.AddComponent<MeleeDodgeController>(); Call(dodge, "Awake");
            Add("HermesContract", 2); Call(dodge, "SyncItemBonuses"); Check(dodge.MaxCharges == 2, "계약서 2개 0회");
            Add("HermesContract", 1); Call(dodge, "SyncItemBonuses"); Check(dodge.MaxCharges == 3 && dodge.CurrentCharges == 3, "계약서 3개 +1회");
            Add("HermesContract", 6); Call(dodge, "SyncItemBonuses"); Check(dodge.MaxCharges == 5 && dodge.CurrentCharges == 5, "계약서 9개 +3회");
            Check(!pouch.TryAdd(Item("HermesContract")), "계약서 10번째 차단");
            n = Fill("ClothArmor"); float armorDef = n * PerCopy("ClothArmor", StatType.Defense, false);
            Equal(stat.Mods.Flat(StatType.Defense), armorDef, "방어력 최대 중첩");
            n = Fill("LightBoots"); Equal(stat.Mods.Percent(StatType.MoveSpeed), n * PerCopy("LightBoots", StatType.MoveSpeed, true), "이동 속도 최대 중첩");
            n = Fill("WindFeather"); Equal(stat.EVASION, Mathf.Clamp01(n * PerCopy("WindFeather", StatType.Evasion, false)), "회피율 최대 중첩");
            Add("PortableShield", 10);
            var room1 = new GameObject("Room 1").AddComponent<RoomInstance>();
            var room2 = new GameObject("Room 2").AddComponent<RoomInstance>();
            var entry = typeof(ItemPouch).GetMethod("HandleRoomEntered", Flags);
            status.AddShield(7, float.PositiveInfinity);
            entry.Invoke(pouch, new object[] { room1 }); Equal(status.TotalShield, 67, "방 진입 보호막 +60");
            entry.Invoke(pouch, new object[] { room1 }); Equal(status.TotalShield, 67, "중복 진입 트리거 무시");
            status.ConsumeShield(10);
            entry.Invoke(pouch, new object[] { room2 }); Equal(status.TotalShield, 60, "다른 방에서 아이템 보호막 갱신");
            status.AddShield(9, float.PositiveInfinity);
            entry.Invoke(pouch, new object[] { room1 }); Equal(status.TotalShield, 69, "다른 출처 보호막 유지");

            foreach (var item in registry.items.Where(i => i != null)) if (!pouch.Contains(item)) Check(pouch.TryAdd(item), "9종 초과 습득");
            var unique = new System.Collections.Generic.List<ItemSO>(); pouch.GetUniqueItems(unique);
            Check(unique.Count > 9, "종류/칸 제한 없음");
            Check(!pouch.TryAdd(Item("HealingCharm")), "기본 부적 1개 제한");
            var save = new SaveData(); pouch.SaveToData(save);
            pouch.LoadFromData(save); var restored = new SaveData(); pouch.SaveToData(restored);
            Check(save.pouchItemNames.SequenceEqual(restored.pouchItemNames), "중첩 수/획득순 저장 복원");
            pouch.LoadFromData(new SaveData { pouchSlotCount = 9, pouchItemNames = new System.Collections.Generic.List<string> { "Whetstone", "", "Whetstone", "LifeCharm" } });
            Check(pouch.CountOf(stone) == 2 && pouch.CountOf(Item("HealingCharm")) == 1, "구 아이템 제거/빈칸/중복 보존/기본 부적 지급");
            pouch.LoadFromData(save); pouch.Refresh(); Equal(stat.Mods.Flat(StatType.Defense), armorDef, "로드/Refresh 중복 효과 없음");

            var ground = GroundItem.Drop(stone, Vector3.zero);
            Check(ground.HoldSeconds == 0 && !ground.InteractionPrompt.Contains("분해"), "아이템 길게 누르기 제거");
            ground.OnHoldComplete(host); Check(ground.IsAvailable, "아이템 분해 호출도 무효");
            Clear();
            int drops = Drops(scene);
            int goldBefore = inventory.GOLD;
            var reward = host.AddComponent<RewardManager>();
            reward.RequestClearReward(RoomType.Normal);
            Check(Drops(scene) == drops + 1, "일반방 아이템 정확히 1개 드랍");
            Check(RewardManager.NormalClearGold > 0 && inventory.GOLD == goldBefore + RewardManager.NormalClearGold, "일반방 골드 = 상점 데이터의 normalClearGold(" + RewardManager.NormalClearGold + ")");
            foreach (var item in registry.items.Where(i => i != null)) pouch.TryAdd(item);
            Add("Whetstone", 8); Add("ClothArmor", 5); Add("LightBoots", 3);
            foreach (var world in scene.GetRootGameObjects().Where(g => g.GetComponent<GroundItem>() != null)) world.SetActive(false);

            var canvas = new GameObject("Preview Canvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            var cam = new GameObject("Preview Camera", typeof(Camera)).GetComponent<Camera>();
            cam.transform.position = new Vector3(0, 0, -10); cam.orthographic = true; cam.orthographicSize = 270;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.12f, .14f, .15f);
            canvas.worldCamera = cam; canvas.planeDistance = 1;
            var texture = new RenderTexture(960, 540, 24); cam.targetTexture = texture;
            var ui = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PouchPath), canvas.transform).GetComponent<PouchUI>();
            Call(ui, "Awake"); ui.SetOpen(true);
            Check(PouchUI.IsOpen && Time.timeScale == 1f, "V 열기/시간 진행");
            var cells = ui.GetComponentsInChildren<PouchSlotUI>(true);
            Check(ui.GetComponentsInChildren<Transform>(true).All(t => t.gameObject.layer == LayerMask.NameToLayer("UI")), "새 uGUI 오브젝트는 UI 레이어 유지");
            Check(cells.Count(c => c.gameObject.activeSelf) == registry.items.Distinct().Count(), "종류별 셀 하나");
            Check(ui.GetComponentInChildren<ScrollRect>(true) != null && ui.transform.Find("DragGhost") == null, "스크롤/드래그 고스트 삭제");
            Check(typeof(PouchSlotUI).GetInterface(nameof(IBeginDragHandler)) == null, "버리기 드래그 제거");
            ui.SortByCount();
            Check(ui.GetComponentsInChildren<PouchSlotUI>().First().Item == stone, "개수순 내림차순");
            ui.SortByTier();
            Check(ui.GetComponentsInChildren<PouchSlotUI>().First().Item.tier == registry.items.Min(i => i.tier), "등급순");
            ui.SortByAcquired(); ui.Select(stone);
            Check(((TMP_Text)Read(ui, "stackText")).text.Contains("9 / 10"), "선택 상세 수량");
            Check(((TMP_Text)Read(ui, "totalEffectText")).text.Contains(stone.EffectSummary(pouch.CountOf(stone))), "선택 상세 총 효과");
            Check(((TMP_Text)Read(ui, "nextEffectText")).text.Contains(stone.EffectSummary(pouch.CountOf(stone) + 1)), "다음 중첩 미리보기");
            Render(cam, texture, "Logs/StackedPouch.png");
            // 목록이 화면을 넘어도 프리팹 셀/스크롤만 늘어나고 아이템 유실이 없다.
            for (int i = 0; i < 35; i++) { var item = ScriptableObject.CreateInstance<ItemSO>(); item.name = "ScrollCheck" + i; tempItems.Add(item); pouch.TryAdd(item); }
            Call(ui, "Refresh"); Canvas.ForceUpdateCanvases();
            var scroll = (ScrollRect)Read(ui, "itemScroll");
            Check(scroll.content.rect.height > scroll.viewport.rect.height, "많은 종류에서 스크롤 영역 확장");
            scroll.verticalNormalizedPosition = 0; Canvas.ForceUpdateCanvases();
            Check(scroll.content.anchoredPosition.y > 0, "끝 아이템까지 스크롤");
            for (int i = 0; i < pouch.SlotCount; i++) if (tempItems.Contains(pouch.Get(i))) pouch.RemoveAt(i);
            Call(ui, "Refresh");
            scroll.verticalNormalizedPosition = 1;
            var explain = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ExplainPath), canvas.transform).GetComponent<SkillExplainUI>();
            Singleton<SkillExplainUI>(explain); Call(explain, "OnAwake"); explain.SetOpen(true);
            Check(explain.IsOpen && PouchUI.IsOpen, "C/V 독립 공존");
            Render(cam, texture, "Logs/StackedPouch-CV-Collapsed.png");
            CheckCollapsedLayout(ui, explain, (RectTransform)canvas.transform);
            foreach (int height in new[] { 600, 720 })
            {
                var aspectTexture = new RenderTexture(960, height, 24);
                cam.targetTexture = aspectTexture;
                try
                {
                    Render(cam, aspectTexture, $"Logs/StackedPouch-CV-{height}.png");
                    CheckCollapsedLayout(ui, explain, (RectTransform)canvas.transform);
                }
                finally { cam.targetTexture = texture; aspectTexture.Release(); Object.DestroyImmediate(aspectTexture); }
            }
            explain.ToggleDetails(); Check(explain.IsExpanded && PouchUI.IsOpen, "C 확장/V 유지");
            Render(cam, texture, "Logs/StackedPouch-CV.png");
            explain.SetOpen(false); Check(PouchUI.IsOpen, "C만 닫기");
            ui.SetOpen(false); Check(!PouchUI.IsOpen, "V 토글 닫기");
            cam.targetTexture = null; texture.Release(); Object.DestroyImmediate(texture);
            Debug.Log("[InventoryUICheck] STACK PASS — 중첩/상한/스탯/대시/보호막/구세이브/보상/분해차단/정렬/상세/스크롤/CV 검사 통과.");
        }
        finally
        {
            if (pouch != null) Call(pouch, "OnDisable");
            EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous);
            foreach (var item in tempItems) Object.DestroyImmediate(item);
            foreach (var camera in otherCameras) if (camera != null) camera.enabled = true;
            GameManager.Instance = oldManager; InventoryManager.Instance = oldInventory; ItemPouch.Instance = oldPouch; PouchUI.Instance = oldUI;
            Singleton<SkillExplainUI>(oldExplain); Singleton<UIPopUpManager>(oldPopup);
        }
    }

    [MenuItem("Tools/UI/0928/Check scene wiring")]
    public static void CheckScenes()
    {
        var previous = SceneManager.GetActiveScene();
        foreach (var name in new[] { "BattleScene", "VillageScene", "BossTestScene", "EliteTestScene" })
        {
            string path = "Assets/Scenes/" + name + ".unity";
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var pouch = roots.SelectMany(r => r.GetComponentsInChildren<PouchUI>(true)).ToArray();
                var info = roots.SelectMany(r => r.GetComponentsInChildren<SkillExplainUI>(true)).ToArray();
                var pickers = roots.SelectMany(r => r.GetComponentsInChildren<MainMinionSelectionUI>(true)).ToArray();
                Check(pouch.Length == 1 && info.Length == 1 && pickers.Length == 1, name + " C/V/미니언 창 단일 배치");
                var pouchRect = (RectTransform)pouch[0].transform;
                Check(pouchRect.anchorMin == Vector2.zero && pouchRect.anchorMax == Vector2.one, name + " V 루트 전체 화면");
                Check(pouch[0].gameObject.activeInHierarchy && info[0].gameObject.activeInHierarchy && pickers[0].gameObject.activeInHierarchy, name + " 싱글턴 초기화 가능한 루트");
                Check((GameObject)Read(info[0], "panelRoot") != info[0].gameObject, name + " C 루트와 표시 패널 분리");
                var statsRoot = (GameObject)Read(info[0], "panelRoot");
                var pouchRoot = (GameObject)Read(pouch[0], "panelRoot");
                bool statsActive = statsRoot.activeSelf, pouchActive = pouchRoot.activeSelf;
                try
                {
                    statsRoot.SetActive(true); pouchRoot.SetActive(true);
                    CheckCollapsedLayout(pouch[0], info[0], (RectTransform)pouch[0].GetComponentInParent<Canvas>().rootCanvas.transform);
                }
                finally { statsRoot.SetActive(statsActive); pouchRoot.SetActive(pouchActive); }
                Check((GameObject)Read(pickers[0], "panel") != pickers[0].gameObject, name + " 미니언 루트와 표시 패널 분리");
                Check(roots.SelectMany(r => r.GetComponentsInChildren<CommonTooltipUI>(true)).Count() == 1, name + " 공용 툴팁 실제 배치");
                var maps = roots.SelectMany(r => r.GetComponentsInChildren<UIBasedMiniMap>(true)).ToArray();
                Check(maps.Length == (name == "VillageScene" ? 0 : 1), name + " 던전 미니맵 배치 수");
                foreach (var map in maps)
                {
                    var hudMap = (RectTransform)map.transform.Find("Image_MiniMap");
                    // MiniMap.prefab은 80×67 바탕의 1.5배(120×100.5)다. MiniMapCheck와 같은 기준을 쓴다.
                    Check(Vector2.Distance(hudMap.sizeDelta, new Vector2(80, 67) * 1.5f) < .01f && hudMap.anchorMin == Vector2.one, name + " 고정 크기 미니맵 우측 상단 배치");
                }
                Debug.Log("[InventoryUICheck] SCENE PASS: " + name);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
        SceneManager.SetActiveScene(previous);
    }

    [MenuItem("Tools/UI/0928/Check nearby drop and hold durations")]
    public static void CheckNearbyDrop()
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode && MapGenerator.Instance == null, "플레이를 끈 뒤 독립 검사하세요.");
        var picker = AssetDatabase.LoadAssetAtPath<GameObject>(PickerPath).GetComponent<MainMinionSelectionUI>();
        Check(picker.HoldSeconds(MainMinionSelectionAction.ActionKind.Replace) == 1f, "교체는 1초");
        Check(picker.HoldSeconds(MainMinionSelectionAction.ActionKind.Skip) == 1f, "스킵도 1초");
        Check(picker.transform.Find("MinionSelection/Skip/Label").GetComponent<TextMeshProUGUI>().text.Contains("1초"), "스킵 문구도 1초");
        Check(picker.transform.Find("MinionSelection/Replace/Label").GetComponent<TextMeshProUGUI>().text.Contains("1초"), "교체 문구도 1초");
        float distance = 1.25f;
        var origin = new Vector3(10000, 10000, 0);
        Check(!GroundItem.TryFindNearbyDropPoint(origin, origin + Vector3.right * 100, distance, out _), "바닥 준비 전에는 드랍 실패/원본 보존");
        var sources = new System.Collections.Generic.List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = new Vector3(10, 0.1f, 10),
                transform = Matrix4x4.TRS(new Vector3(0, -0.05f, 0), Quaternion.identity, Vector3.one), area = 0 }
        };
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
            new Bounds(Vector3.zero, new Vector3(20, 20, 20)), Vector3.zero, Quaternion.identity);
        Check(data != null, "검사용 NavMesh 생성");
        var instance = NavMesh.AddNavMeshData(data, origin, Quaternion.Euler(-90, 0, 0));
        GameObject wall = null;
        try
        {
            Check(GroundItem.TryFindNearbyDropPoint(origin, origin + Vector3.right * 100, distance, out var far), "먼 마우스 방향 드랍");
            Check(Vector2.Distance(far, origin + Vector3.right * distance) < 0.05f, "먼 마우스라도 플레이어 바로 옆 (2D 이동면 기준)");
            Check(GroundItem.TryFindNearbyDropPoint(origin, origin + Vector3.right * 0.2f, distance, out var close) && Vector3.Distance(far, close) < 0.01f, "마우스 거리와 무관한 고정 거리");
            Check(GroundItem.TryFindNearbyDropPoint(origin, origin + Vector3.left * 100, distance, out var left) && left.x < origin.x - 1f, "반대 방향");
            Check(GroundItem.TryFindNearbyDropPoint(origin, origin, distance, out var zero) && zero.y < origin.y, "방향 0일 때 아래쪽");
            Check(GroundItem.TryFindDropPoint(origin + Vector3.right * 10, 10, out var edge), "바닥 가장자리 찾기");
            var nearEdge = edge - Vector3.right * 0.4f;
            Check(GroundItem.TryFindNearbyDropPoint(nearEdge, origin + Vector3.right * 100, distance, out var shore)
                && Vector3.Distance(shore, edge) < 0.05f, "물/낭떠러지 방향은 가장 가까운 바닥 경계");
            wall = new GameObject("Nearby drop wall check"); wall.layer = LayerMask.NameToLayer("Wall");
            wall.transform.position = origin + Vector3.right * 0.8f;
            wall.AddComponent<BoxCollider2D>().size = new Vector2(0.2f, 4f);
            Physics2D.SyncTransforms();
            Check(GroundItem.TryFindNearbyDropPoint(origin, origin + Vector3.right * 100, distance, out var blocked)
                && blocked.x < origin.x + 0.7f && Vector3.Distance(blocked, origin) <= distance,
                "벽 반대편이 아닌 플레이어 주변 안전한 땅");
            Check(!Physics2D.OverlapPoint(blocked, Layers.WallMask), "벽 내부에는 드랍하지 않음");
            Debug.Log("[InventoryUICheck] NEARBY PASS — 교체/스킵 1초, 고정 거리, 방향, 바닥 경계, 벽 우회 및 미준비 실패 검사.");
        }
        finally
        {
            if (wall != null) Object.DestroyImmediate(wall);
            instance.Remove(); Object.DestroyImmediate(data);
        }
    }

    private static void CheckCollapsedLayout(PouchUI pouch, SkillExplainUI info, RectTransform canvas)
    {
        Canvas.ForceUpdateCanvases();
        Rect Bounds(RectTransform panel)
        {
            var corners = new Vector3[4]; panel.GetWorldCorners(corners);
            var min = canvas.InverseTransformPoint(corners[0]);
            var max = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        var c = Bounds((RectTransform)Read(info, "statsPanel"));
        var v = Bounds((RectTransform)((GameObject)Read(pouch, "panelRoot")).transform);
        float gap = v.xMin - c.xMax;
        Check(gap >= 12f, $"접힌 C/V 사이 여백: {gap:0.##} (최소 12)");
        Check(Mathf.Abs(c.yMin - v.yMin) < 1f && Mathf.Abs(c.yMax - v.yMax) < 1f, $"{pouch.gameObject.scene.name} C/V 위아래 정렬: C={c}, V={v}, canvas={canvas.rect}");
        Check(c.xMin >= canvas.rect.xMin && v.xMax <= canvas.rect.xMax, "C/V 양옆 화면 경계");
        Check(c.yMin >= canvas.rect.yMin && c.yMax <= canvas.rect.yMax, "C/V 상하 화면 경계");
        Debug.Log($"[InventoryUICheck] LAYOUT PASS — canvas={canvas.rect.size}, C={c}, V={v}, gap={gap:0.##}");
    }

    private static int Drops(Scene scene) => scene.GetRootGameObjects().Count(g => g.GetComponent<GroundItem>() != null);
    private static void Field(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
    private static object Read(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
    private static void Call(object target, string name) => target.GetType().GetMethod(name, Flags).Invoke(target, null);
    private static void Singleton<T>(T value) where T : Singleton<T> => typeof(Singleton<T>).GetProperty("Instance").SetValue(null, value);
    private static void Check(bool success, string message) { if (!success) throw new Exception("[InventoryUICheck] " + message); }
    private static void Render(Camera camera, RenderTexture texture, string path)
    {
        Canvas.ForceUpdateCanvases();
        foreach (var label in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None)) label.ForceMeshUpdate();
        camera.Render();
        var output = VerifyKit.Read(texture);
        try { System.IO.File.WriteAllBytes(path, output.EncodeToPNG()); }
        finally { Object.DestroyImmediate(output); }
    }
}
