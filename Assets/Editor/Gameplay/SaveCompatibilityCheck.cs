using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class SaveCompatibilityCheck
{
    private const string ModeKey = "SaveCompatibilityCheck.Mode";
    private const int LegacyGold = 137;
    private const int GoldAdded = 9;
    private const float LegacyHealth = 68.25f;
    private const float UpdatedHealth = 55.5f;
    private static string FilePath => Path.Combine(Application.persistentDataPath, SaveSystem.FileName);
    // 에셋 이름이 바뀌었거나 빠진 세이브 키. 해석하지 못해도 다음 저장에 그대로 남아야 한다(X11 무손실).
    private const string MissingMinion = "QA Missing Minion", MissingItem = "QA Missing Item", MissingTreasure = "QA Missing Treasure";
    private const int MissingTreasureStacks = 4;

    // Layout used before v2 stored the active slot and the second summon's enhancement.
    private const string OlderV2 = @"{
        ""saveVersion"":2, ""currentFloor"":1, ""playerHP"":68.25, ""gold"":137,
        ""slots"":[{""equippedMinionName"":""MeleeDoll Minion"",""quantity"":1}],
        ""treasures"":[{""treasureSOAddress"":""Minion Stat Treasure"",""stackCount"":2}],
        ""equipment"":{""equipmentSOName"":""Serendipity"",""enhanceLevel"":3,
                       ""serendipityElapsed"":8.25,""moveBuffRemaining"":3.5},
        ""pouchSlotCount"":6,""pouchItemNames"":[""Whetstone"","""",""CrackedWhetstone"",""Whetstone""],
        ""augmentMaxHpBonus"":12.5, ""mainSummonEnhanceLevel"":1
    }";

    private static IEnumerator _checks;
    private static double _deadline;
    private static bool _keepSavedLayout;

    static SaveCompatibilityCheck()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            int mode = SessionState.GetInt(ModeKey, 0);
            if (state != PlayModeStateChange.EnteredPlayMode || mode == 0) return;
            _checks = VerifyContinue(afterRestart: mode == 2);
            _deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Tick;
        };
    }

    public static void VerifyFileStorage()
    {
        RequireIsolatedProject();
        string backup = FilePath + ".bak";
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        try
        {
            Directory.CreateDirectory(Application.persistentDataPath);
            File.WriteAllText(FilePath, OlderV2);
            var save = SaveSystem.Load();
            Require(SaveSystem.SaveExists() && save?.gold == LegacyGold && save.secondSummonEnhanceLevel == 0
                && save.activeSummonSlot == 0, "older v2 fields and defaults");
            save.gold = 140;
            // 쓰는 도중 꺼진 프로세스가 남긴 임시 파일: 다음 저장이 치워야 한다.
            string stale = FilePath + ".crashed.tmp";
            File.WriteAllText(stale, "partial");
            Require(SaveSystem.Save(save) && SaveSystem.Load()?.gold == 140
                && File.ReadAllText(backup) == OlderV2, "atomic replacement retains the previous v2 bytes");
            Require(!File.Exists(stale), "a successful write sweeps a stale temporary file");

            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Require(!SaveSystem.Save(save), "a locked checkpoint rejects the write");
            Require(SaveSystem.Load()?.gold == 140, "a failed write preserves the current checkpoint");

            File.WriteAllText(FilePath, "{\"saveVersion\":2,\"currentFloor\":1,");
            Require(SaveSystem.SaveExists() && SaveSystem.Load()?.gold == LegacyGold, "truncated primary recovers from backup");
            File.WriteAllText(FilePath, "{\"saveVersion\":2,\"currentFloor\":1}");
            Require(SaveSystem.Load()?.gold == LegacyGold, "missing checkpoint HP is detected and uses backup");
            Require(SaveSystem.Save(save) && File.ReadAllText(backup) == OlderV2
                && SaveSystem.Load()?.gold == 140, "writing after recovery preserves the good backup");
            File.Delete(FilePath);
            Require(SaveSystem.SaveExists() && SaveSystem.Load()?.gold == LegacyGold, "missing primary recovers from backup");

            foreach (string unsupported in new[] {
                "{\"currentFloor\":1,\"gold\":3}",
                "{\"saveVersion\":1,\"currentFloor\":1}",
                "{\"saveVersion\":3,\"currentFloor\":1}" })
            {
                File.WriteAllText(FilePath, unsupported);
                Require(!SaveSystem.SaveExists() && SaveSystem.Load() == null && !SaveSystem.Save(save)
                    && File.ReadAllText(FilePath) == unsupported, "unsupported save is preserved and cannot be overwritten");
            }

            Require(SaveSystem.DeleteSave() && !File.Exists(FilePath) && !File.Exists(backup)
                && !SaveSystem.SaveExists(), "explicit reset clears both checkpoint files");
            File.WriteAllText(backup, "{\"saveVersion\":3,\"currentFloor\":1}");
            Require(!SaveSystem.Save(save) && File.Exists(backup) && !File.Exists(FilePath),
                "unsupported backup is preserved when it is the only copy");
            Require(Directory.GetFiles(Application.persistentDataPath, SaveSystem.FileName + ".*.tmp").Length == 0,
                "no temporary writes left behind");
        }
        finally
        {
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] File storage PASS");
    }

    // DATA 새 콘텐츠로 있던 때의 세이브 키 content_<id>가 굽기 후 새 에셋으로 해석된다(아이템·장비·보물·소환수).
    public static void VerifyBakedVariantKeys()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        try
        {
            using var fixture = new ProjectDataBakeFixture();
            var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
            var shop = AssetDatabase.LoadAssetAtPath<ShopRegistrySO>("Assets/SOData/Registry/Shop Registry.asset");
            fixture.Keep(growth, shop);
            // 마지막은 새 형식(autoJoin:false) 아이템: 세이브 해석 목록에만 가입한 채 구워진다.
            ScriptableObject[] templates = { growth.items.First(i => i != null), growth.equipments.First(e => e != null),
                growth.treasures.First(t => t != null), growth.minionDatas.OfType<MainMinionDataSO>().First(), growth.items.First(i => i != null) };
            string[] ids = templates.Select((t, n) => fixture.Variant(t, "QA 세이브 굽기 " + n, autoJoin: n == 4 ? false : (bool?)null)).ToArray();
            Object Resolve(SaveData save, int n) => n switch
            {
                0 => growth.ResolveSavedItem(save.pouchItemNames[0]),
                1 => growth.ResolveSavedEquipment(save.equipment.equipmentSOName),
                2 => growth.ResolveSavedTreasure(save.treasures[0].treasureSOAddress),
                4 => growth.ResolveSavedItem(save.pouchItemNames[1]),
                _ => growth.ResolveSavedMinion(save.slots[0].equippedMinionName),
            };
            // 변형이 DATA에 있을 때 쓴 세이브: 실행 중 복제본의 이름이 content_<id>다.
            ProjectParameterBindings.WithPublished(() =>
            {
                var save = new SaveData { currentFloor = 1, playerHP = 10, pouchSlotCount = 2,
                    pouchItemNames = { "content_" + ids[0], "content_" + ids[4] }, equipment = new EquipmentSaveData { equipmentSOName = "content_" + ids[1] },
                    treasures = { new TreasureSaveData { treasureSOAddress = "content_" + ids[2], stackCount = 1 } },
                    slots = { new CoreSlotSaveData { equippedMinionName = "content_" + ids[3], quantity = 1 } } };
                for (int n = 0; n < ids.Length; n++)
                    Require(Resolve(save, n)?.name == "content_" + ids[n], "variant save key resolves before baking " + n);
                Require(SaveSystem.Save(save), "write the variant-era save");
            });
            ProjectDataBake.Execute(ids.Select(id => ProjectDataBakeFixture.Variants + "/" + id).ToArray(), requireCleanGit: false);
            var loaded = SaveSystem.Load();
            for (int n = 0; n < ids.Length; n++)
            {
                var asset = Resolve(loaded, n);
                Require(asset != null && asset.name == "QA 세이브 굽기 " + n && AssetDatabase.Contains(asset)
                    && asset.GetType() == templates[n].GetType(), "content_ save key resolves to the baked asset " + n);
            }
            // 소환수 변형의 이름은 minionName 하나다. 카드 이름(itemName)과 원본 번역을 비워 카드가 title을 보인다(DashDoll은 번역 키가 있다).
            var minion = (MainMinionDataSO)Resolve(loaded, 3);
            Require(minion.minionName == "QA 세이브 굽기 3" && (minion.rewardItemData == null || string.IsNullOrEmpty(minion.rewardItemData.itemName) &&
                (minion.rewardItemData.localizedItemName == null || minion.rewardItemData.localizedItemName.IsEmpty)), "baked minion names itself by minionName only");
            var equipment = (EquipmentSO)Resolve(loaded, 1);
            Require(equipment.equipmentName == "QA 세이브 굽기 1" && equipment.upgradeStage == ((EquipmentSO)templates[1]).upgradeStage,
                "baked equipment names itself by equipmentName and keeps its stage");
            var saveOnly = (ItemSO)Resolve(loaded, 4);
            Require(growth.items.Contains(saveOnly) && !shop.itemPool.Contains(saveOnly), "autoJoin:false variant baked into the save list only");
            Require(growth.ResolveSavedItem(templates[0].name) == templates[0] && growth.ResolveSavedMinion(templates[3].name) == templates[3],
                "original save keys still resolve to the originals");
        }
        finally
        {
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] Baked variant keys PASS");
    }

    // DATA 구조 문서: 삭제 표시(원본·새 콘텐츠)는 목록에서 빠지고 세이브 해석만 남는다. 가입 끔·autoJoin:false·이름 변경과 복원 순서를 본다.
    public static void VerifyItemLifecycle()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        var shop = AssetDatabase.LoadAssetAtPath<ShopRegistrySO>("Assets/SOData/Registry/Shop Registry.asset");
        var items = growth.items.ToList();
        var pool = shop.itemPool.ToList();
        try
        {
            using var fixture = new ProjectDataBakeFixture();
            var picks = growth.items.Where(i => i != null && i != growth.startingItem && shop.itemPool.Contains(i)).Distinct().Take(3).ToArray();
            Require(picks.Length == 3, "three shop items to edit");
            ItemSO a = picks[0], b = picks[1], c = picks[2];
            string originalB = b.DisplayName;
            JObject Removed() => new JObject { ["removed"] = true };
            string docA = fixture.Write(ProjectDataBakeFixture.Document(a), "removed.json", Removed());
            string v = fixture.Variant(b, "QA 삭제한 새 아이템");
            fixture.Write(ProjectDataBakeFixture.Variants + "/" + v, "removed.json", Removed());
            string va = fixture.Variant(a, "QA 삭제한 원본의 새 아이템");
            fixture.Parameters(b, new JObject { ["itemName"] = "QA 새 이름" });
            fixture.Write(ProjectDataBakeFixture.Document(c), "MEMBERS/" + ProjectDataBakeFixture.Guid(shop) + "/itemPool.json", new JObject { ["included"] = false });
            string w = fixture.Variant(c, "QA 등장 꺼진 새 아이템", autoJoin: false);
            bool Has(System.Collections.Generic.IEnumerable<ItemSO> list, string id) => list.Any(i => i != null && i.name == "content_" + id);

            ProjectParameterBindings.ValidatePublished();
            Require(growth.items.SequenceEqual(items) && shop.itemPool.SequenceEqual(pool), "build validation applies structure only while checking");
            ProjectParameterBindings.WithPublished(() =>
            {
                Require(!growth.items.Contains(a) && !shop.itemPool.Contains(a) && growth.ResolveSavedItem(a.name) == a, "removed original leaves the lists and still resolves");
                Require(!Has(growth.items, v) && !Has(shop.itemPool, v) && growth.ResolveSavedItem("content_" + v)?.name == "content_" + v, "removed new content still resolves");
                Require(Has(growth.items, va) && Has(shop.itemPool, va) && growth.ResolveSavedItem("content_" + va) != null,
                    "new content of a removed original keeps the original's lists");
                Require(b.DisplayName == "QA 새 이름" && growth.ResolveSavedItem(b.name) == b, "a renamed original keeps its save key");
                Require(!shop.itemPool.Contains(c) && growth.items.Contains(c), "membership off leaves the shop only");
                Require(Has(growth.items, w) && !Has(shop.itemPool, w), "autoJoin:false joins only the save lists");
                // 씬마다 다시 오는 Bind: 가입 판정은 원래 목록으로 하므로 결과가 같다.
                var once = (growth.items.ToList(), shop.itemPool.ToList());
                typeof(ProjectParameterBindings).GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { ProjectParameterBindings.Published(strict: true) });
                Require(growth.items.SequenceEqual(once.Item1) && shop.itemPool.SequenceEqual(once.Item2), "a second bind gives the same lists");
                var save = new SaveData { currentFloor = 1, playerHP = 10, pouchSlotCount = 3, pouchItemNames = { a.name, "content_" + v, b.name } };
                Require(SaveSystem.Save(save), "write a save holding removed items");
                Require(SaveSystem.Load()?.pouchItemNames.All(n => growth.ResolveSavedItem(n) != null) == true, "every saved item resolves after reload");
            });
            File.Delete(Path.Combine(ProjectContentStore.Root, docA, "removed.json"));
            ProjectParameterBindings.WithPublished(() =>
                Require(growth.items.IndexOf(a) == items.IndexOf(a) && shop.itemPool.IndexOf(a) == pool.IndexOf(a), "restored original returns to its original place"));
            Require(growth.items.SequenceEqual(items) && shop.itemPool.SequenceEqual(pool) && growth.ResolveSavedItem(a.name) == a && b.DisplayName == originalB,
                "registry lists and values restored after the check");
            fixture.Write(ProjectDataBakeFixture.Document(growth.startingItem), "removed.json", Removed());
            bool refused = false;
            try { ProjectParameterBindings.ValidatePublished(); }
            catch (InvalidDataException e) { refused = e.Message.Contains("시작 아이템"); }
            Require(refused, "removing the starting item is refused");
        }
        finally
        {
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] Item lifecycle PASS");
    }

    // 소환수 수명 주기(P4-4b): 원본·새 소환수의 삭제 표시는 성장 목록에서 빠지고 세이브 해석(retired)만 남는다. 새 소환수의 이름·카드 이름·빈 진화,
    // 진화 참조 목록의 새 진화형, 현현 효과 새 행, 다시 묶어도 같은 목록, 삭제한 소환수를 든 세이브 왕복과 원래 값 복원을 본다.
    public static void VerifyMinionLifecycle()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        const string main = "Assets/SOData/Minion/Main/";
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        var dash = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "DashDoll Minion.asset");
        var fighter = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Fighter Minion.asset");
        var knight = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Knight Minion.asset");
        Require(dash != null && fighter != null && knight != null && growth.minionDatas.Contains(dash), "original minions as expected");
        // 진화·현현 효과의 원래 내용은 제작실에서 바뀔 수 있으니 고정값 대신 지금 값을 잡고 '원래 + 새 원소'로 단언한다.
        var minions = growth.minionDatas.ToList();
        var evolutions = knight.evolutions.ToArray();
        var standby = knight.standbyInfusions.ToList();
        try
        {
            using (var fixture = new ProjectDataBakeFixture())
            {
                string row = System.Guid.NewGuid().ToString("N").Substring(0, 12);
                fixture.Write(ProjectDataBakeFixture.Document(dash), "removed.json", new JObject { ["removed"] = true });
                string v2 = fixture.Variant(knight, "QA 진화형", new JObject { ["isEvolvedForm"] = "True", ["evolutions"] = "" }, autoJoin: false);
                string v1 = fixture.Variant(fighter, "QA 새 소환수", new JObject { ["evolutions"] = "" }, autoJoin: false);
                fixture.Write(ProjectDataBakeFixture.Document(knight), "LISTS/standbyInfusions/" + row + ".json", new JObject { ["type"] = nameof(MinionStandbyInfusion), ["order"] = standby.Count });
                fixture.Parameters(knight, new JObject { ["evolutions"] = string.Join(",", evolutions.Select(e => ProjectDataBakeFixture.Guid(e)).Append(v2)),
                    ["standbyInfusions/@" + row + "/status"] = nameof(StatusType.Freeze), ["standbyInfusions/@" + row + "/chance"] = "0.25" });
                bool Has(string id) => growth.minionDatas.Any(m => m != null && m.name == "content_" + id);

                ProjectParameterBindings.ValidatePublished();
                ProjectParameterBindings.WithPublished(() =>
                {
                    Require(!growth.minionDatas.Contains(dash) && growth.ResolveSavedMinion(dash.name) == dash, "a removed original leaves the growth list and still resolves");
                    var copy = growth.ResolveSavedMinion("content_" + v1) as MainMinionDataSO;
                    Require(Has(v1) && copy != null && copy.name == "content_" + v1, "a new minion joins the growth list under its content_ key");
                    Require(copy.minionName == "QA 새 소환수" && copy.rewardItemData != null && string.IsNullOrEmpty(copy.rewardItemData.itemName) &&
                        (copy.rewardItemData.localizedItemName == null || copy.rewardItemData.localizedItemName.IsEmpty) && copy.evolutions.Length == 0,
                        "the new minion names itself by minionName only and starts without evolutions");
                    int n = evolutions.Length, k = standby.Count;
                    Require(knight.evolutions.Length == n + 1 && knight.evolutions.Take(n).SequenceEqual(evolutions) && knight.evolutions[n] != null
                        && knight.evolutions[n].name == "content_" + v2, "the knight's evolution list ends with the new evolved form");
                    Require(knight.standbyInfusions.Count == k + 1 && knight.standbyInfusions.Take(k).SequenceEqual(standby) && knight.standbyInfusions[k].id == row
                        && knight.standbyInfusions[k].status == StatusType.Freeze && Mathf.Approximately(knight.standbyInfusions[k].chance, 0.25f), "the knight gets the new standby row");
                    // 씬마다 다시 오는 Bind: 가입 판정은 원래 목록으로 하므로 결과가 같다.
                    var once = growth.minionDatas.ToList();
                    typeof(ProjectParameterBindings).GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { ProjectParameterBindings.Published(strict: true) });
                    Require(growth.minionDatas.SequenceEqual(once), "a second bind gives the same list");
                });
                fixture.Write(ProjectDataBakeFixture.Variants + "/" + v1, "removed.json", new JObject { ["removed"] = true });
                ProjectParameterBindings.WithPublished(() =>
                {
                    Require(!Has(v1) && growth.ResolveSavedMinion("content_" + v1)?.name == "content_" + v1, "a removed new minion leaves the list and still resolves");
                    var save = new SaveData { currentFloor = 1, playerHP = 10, mainSummonEnhanceLevel = 1,
                        slots = { new CoreSlotSaveData { equippedMinionName = "content_" + v1, quantity = 1 }, new CoreSlotSaveData { equippedMinionName = dash.name, quantity = 1 } } };
                    Require(SaveSystem.Save(save), "write a save holding removed minions");
                    var loaded = SaveSystem.Load();
                    Require(loaded != null && loaded.slots.Count == 2 && loaded.mainSummonEnhanceLevel == 1 &&
                        loaded.slots.All(s => growth.ResolveSavedMinion(s.equippedMinionName) != null), "every saved minion resolves after reload");
                });
            }
            Require(growth.minionDatas.SequenceEqual(minions) && knight.evolutions.SequenceEqual(evolutions) && knight.standbyInfusions.SequenceEqual(standby) &&
                growth.ResolveSavedMinion(dash.name) == dash, "lists, evolutions and standby rows are restored after the check");
        }
        finally
        {
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] Minion lifecycle PASS");
    }

    // 장비 수명 주기(P5-4): 원본·새 장비의 삭제 표시는 성장 목록에서 빠지고 세이브 해석(retired)만 남는다. 새 장비(autoJoin:false)의 이름·단계,
    // 강화 선택지 참조 목록의 새 장비, 다시 묶어도 같은 목록, 세이브 왕복의 해석과 강화 레벨(Roll = 단계, 세이브 값과 무관), 시작 장비 삭제 거부와 원래 값 복원을 본다.
    // 실제 불러오기 경로(LoadFromData)는 VerifyGrowth(이전 v2 세이브의 세렌디피티 단계 3)가 본다.
    public static void VerifyEquipmentLifecycle()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        const string weapons = "Assets/SOData/Equipment/Weapons/";
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        var gauntlet = growth.startingEquipment;
        var viper = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "Viper.asset");
        var viperAS = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "ViperAS.asset");
        // 시작 장비의 강화 선택지는 제작실에서 바뀔 수 있으니 지금 값을 잡고 '원래 + 새 장비'로 단언한다.
        Require(gauntlet != null && viper != null && viperAS != null && viper.upgradeOptions.Contains(viperAS) &&
            growth.equipments.Contains(viperAS) && viperAS.upgradeStage == 2, "original equipment as expected");
        var equipments = growth.equipments.ToList();
        var options = gauntlet.upgradeOptions.ToArray();
        try
        {
            using (var fixture = new ProjectDataBakeFixture())
            {
                JObject Removed() => new JObject { ["removed"] = true };
                fixture.Write(ProjectDataBakeFixture.Document(viperAS), "removed.json", Removed());
                string v = fixture.Variant(viper, "QA 새 장비", new JObject { ["upgradeStage"] = "2" }, autoJoin: false);
                fixture.Parameters(gauntlet, new JObject { ["upgradeOptions"] = string.Join(",", options.Select(o => ProjectDataBakeFixture.Guid(o)).Append(v)) });
                bool Has(string id) => growth.equipments.Any(e => e != null && e.name == "content_" + id);

                // 바이퍼(와 그 사본 v)의 강화 선택지가 삭제 표시한 ViperAS를 가리키면 게시 검사가 막아야 한다(X12-2).
                bool dangling = false;
                try { ProjectParameterBindings.ValidatePublished(); }
                catch (InvalidDataException e) { dangling = e.Message.Contains("삭제 표시한 콘텐츠"); }
                Require(dangling, "an upgrade option pointing at removed equipment is refused");
                string kept = string.Join(",", viper.upgradeOptions.Where(o => o != null && o != viperAS).Select(o => ProjectDataBakeFixture.Guid(o)));
                fixture.Parameters(viper, new JObject { ["upgradeOptions"] = kept });
                fixture.Write(ProjectDataBakeFixture.Variants + "/" + v, "parameters.json", new JObject { ["upgradeStage"] = "2", ["upgradeOptions"] = kept });

                ProjectParameterBindings.ValidatePublished();
                ProjectParameterBindings.WithPublished(() =>
                {
                    Require(!growth.equipments.Contains(viperAS) && growth.ResolveSavedEquipment(viperAS.name) == viperAS, "a removed original leaves the growth list and still resolves (retired)");
                    var copy = growth.ResolveSavedEquipment("content_" + v);
                    Require(Has(v) && copy != null && copy.name == "content_" + v, "a new equipment joins the growth list under its content_ key");
                    Require(copy.equipmentName == "QA 새 장비" && copy.upgradeStage == 2, "the new equipment names itself by equipmentName and keeps its stage 2");
                    Require(gauntlet.upgradeOptions.SequenceEqual(options.Append(copy)), "the starting equipment's upgrade options end with the new equipment");
                    // 씬마다 다시 오는 Bind: 가입 판정은 원래 목록으로 하므로 결과가 같다.
                    var once = growth.equipments.ToList();
                    typeof(ProjectParameterBindings).GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { ProjectParameterBindings.Published(strict: true) });
                    Require(growth.equipments.SequenceEqual(once), "a second bind gives the same list");
                    // 세이브 왕복: 이름은 그대로 저장되고 해석은 사본·삭제한 원본(retired), 강화 레벨은 Roll이 단계로 다시 정한다(세이브의 0과 무관).
                    foreach (var (key, level, expected) in new[] { ("content_" + v, 2, copy), (viperAS.name, 0, viperAS) })
                    {
                        Require(SaveSystem.Save(new SaveData { currentFloor = 1, playerHP = 10, equipment = new EquipmentSaveData { equipmentSOName = key, enhanceLevel = level } }),
                            "write a save holding " + key);
                        var loaded = SaveSystem.Load();
                        var resolved = growth.ResolveSavedEquipment(loaded?.equipment?.equipmentSOName);
                        Require(loaded?.equipment?.equipmentSOName == key && resolved == expected && EquipmentInstance.Roll(resolved).enhanceLevel == 2,
                            key + " round-trips, resolves and rolls stage 2");
                    }
                });
                fixture.Write(ProjectDataBakeFixture.Variants + "/" + v, "removed.json", Removed());
                ProjectParameterBindings.WithPublished(() =>
                    Require(!Has(v) && growth.ResolveSavedEquipment("content_" + v)?.name == "content_" + v, "a removed new equipment leaves the list and still resolves"));
                fixture.Write(ProjectDataBakeFixture.Document(gauntlet), "removed.json", Removed());
                bool refused = false;
                try { ProjectParameterBindings.ValidatePublished(); }
                catch (InvalidDataException e) { refused = e.Message.Contains("시작 아이템·장비"); }
                Require(refused, "removing the starting equipment is refused");
            }
            Require(growth.equipments.SequenceEqual(equipments) && gauntlet.upgradeOptions.SequenceEqual(options) && growth.ResolveSavedEquipment(viperAS.name) == viperAS,
                "the growth list and the gauntlet's upgrade options are restored after the check");
        }
        finally
        {
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] Equipment lifecycle PASS");
    }

    // 세이브 가장자리(2026-12-09 점검): ① 사망·클리어 뒤 체크포인트 삭제가 잠금으로 실패하면 게임 오버 창이 떠나기 전에 다시 지운다.
    // ② 식당 런 상태의 못 찾은 요리·재료 키는 원문 그대로 되쓰고, 옛 이름(formerAssetNames)은 지금 요리로 찾는다.
    // ③ 1번 칸 소환수를 못 찾아 활성 칸이 2번으로 옮겨져도 저장은 원래 활성 칸을 되쓴다.
    public static void VerifyRunEdges()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        var host = new GameObject("SaveCompatibilityCheck edges");
        var food = RestaurantData.Foods().FirstOrDefault(f => f.HasBuff);
        var ingredient = RestaurantData.Ingredients().FirstOrDefault();
        Require(food != null && ingredient != null, "the restaurant catalog has a buff food and an ingredient");
        var formerFood = food.formerAssetNames;
        var previousInventory = InventoryManager.Instance;
        try
        {
            // ① 잠긴 체크포인트
            Require(SaveSystem.Save(new SaveData { currentFloor = 2, playerHP = 10 }), "write a checkpoint");
            var over = host.AddComponent<GameOverManager>();
            var leave = typeof(GameOverManager).GetMethod("LeaveRun", BindingFlags.Instance | BindingFlags.NonPublic);
            using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                Require(!(bool)leave.Invoke(over, null) && File.Exists(FilePath), "a locked checkpoint keeps the game over screen open");
            Require((bool)leave.Invoke(over, null) && !SaveSystem.SaveExists(), "leaving after the lock clears deletes the checkpoint");

            // ② 식당 키
            food.formerAssetNames = new[] { "QA Old Food" };
            var save = new SaveData { currentFloor = 3, playerHP = 10, restaurant = new RestaurantRunSaveData {
                buffFood = "QA Old Food", floor = 3,
                ingredientNames = { ingredient.name, "QA Missing Ingredient" }, ingredientCounts = { 2, 5 } } };
            RestaurantRun.Initialize(save, 3);
            Require(RestaurantRun.BuffFood == food, "a renamed buff food resolves by its former name");
            var written = new SaveData();
            RestaurantRun.SaveToData(written);
            Require(written.restaurant.buffFood == food.name, "the buff food is rewritten under its current name");
            int missing = written.restaurant.ingredientNames.IndexOf("QA Missing Ingredient"), found = written.restaurant.ingredientNames.IndexOf(ingredient.name);
            Require(missing >= 0 && written.restaurant.ingredientCounts[missing] == 5 && found >= 0 && written.restaurant.ingredientCounts[found] == 2,
                "an unknown ingredient key and its count survive the next checkpoint");
            save.restaurant.buffFood = "QA Missing Food";
            RestaurantRun.Initialize(save, 3);
            written = new SaveData();
            RestaurantRun.SaveToData(written);
            Require(RestaurantRun.BuffFood == null && written.restaurant.buffFood == "QA Missing Food", "an unknown buff food key survives the next checkpoint");

            // ③ 1번 칸을 못 찾은 활성 칸
            var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
            var fighter = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>("Assets/SOData/Minion/Main/Fighter Minion.asset");
            Require(growth != null && fighter != null, "growth registry and Fighter Minion");
            var inventory = host.AddComponent<InventoryManager>();
            inventory.Initialize(true);
            inventory.LoadFromData(new SaveData { currentFloor = 2, playerHP = 10, activeSummonSlot = 0,
                slots = { new CoreSlotSaveData { equippedMinionName = MissingMinion }, new CoreSlotSaveData { equippedMinionName = fighter.name } } }, growth);
            Require(inventory.ActiveSummonSlot == 1, "the run plays with the summon that resolved");
            written = new SaveData();
            inventory.SaveToData(written);
            Require(written.activeSummonSlot == 0 && written.slots[0].equippedMinionName == MissingMinion,
                "the checkpoint keeps the original active slot while its summon is unresolved");
        }
        finally
        {
            food.formerAssetNames = formerFood;
            RestaurantRun.Initialize(null, 0);
            InventoryManager.Instance = previousInventory;
            Object.DestroyImmediate(host);
            SaveSystem.DeleteSave();
        }
        Debug.Log("[SaveCompatibilityCheck] Run edges PASS");
    }

    public static void WriteAndReload()
    {
        RequireIsolatedProject();
        Require(SaveSystem.DeleteSave(), "reset isolated files");
        Directory.CreateDirectory(Application.persistentDataPath);
        // 상수는 VerifyFileStorage가 백업 바이트로 비교하므로 고치지 않고, 해석되지 않는 키를 덧붙인 사본을 쓴다.
        string json = OlderV2;
        foreach (var (from, to) in new[] {
            ("\"quantity\":1}]", "\"quantity\":1},{\"equippedMinionName\":\"" + MissingMinion + "\",\"quantity\":1}]"),
            ("\"Whetstone\"]", "\"Whetstone\",\"" + MissingItem + "\"]"),
            ("\"stackCount\":2}]", "\"stackCount\":2},{\"treasureSOAddress\":\"" + MissingTreasure + "\",\"stackCount\":" + MissingTreasureStacks + "}]") })
        {
            Require(json.Contains(from), "older v2 fixture has " + from);
            json = json.Replace(from, to);
        }
        File.WriteAllText(FilePath, json);
        StartPlayMode(1);
    }

    public static void ReadAfterRestart()
    {
        RequireIsolatedProject();
        StartPlayMode(2);
    }

    private static void StartPlayMode(int mode)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/StartScene.unity");
        SessionState.SetInt(ModeKey, mode);
        EditorApplication.EnterPlaymode();
    }

    private static void Tick()
    {
        int exit;
        try
        {
            if (EditorApplication.timeSinceStartup > _deadline)
                throw new TimeoutException("Save verification timed out.");
            if (_checks.MoveNext()) return;
            Debug.Log("[SaveCompatibilityCheck] Play Mode PASS");
            exit = 0;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            exit = 1;
        }
        EditorApplication.update -= Tick;
        SessionState.EraseInt(ModeKey);
        EditorApplication.Exit(exit);
    }

    private static IEnumerator VerifyContinue(bool afterRestart)
    {
        Application.runInBackground = true;
        Debug.Log($"[SaveCompatibilityCheck] Checking Continue (after restart: {afterRestart}).");
        Require(SaveSystem.Load()?.currentFloor == (afterRestart ? 2 : 1), "checkpoint floor on disk before Continue");
        var menu = Object.FindFirstObjectByType<MainMenuManager>();
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        while (UnityNote.SceneLoader.IsLoading || menu == null)
        {
            yield return null;
            menu = Object.FindFirstObjectByType<MainMenuManager>();
        }
        // 찾은 프레임에는 MainMenuManager.Start(버튼 배선)가 아직 안 돌았을 수 있다. 한 프레임 더 기다린다.
        yield return null;
        var button = (Button)typeof(MainMenuManager).GetField("loadButton", privateInstance).GetValue(menu);
        Require(button != null && button.interactable, "real Continue button is enabled");

        // 재시작 뒤 이어하기는 시드를 강제하지 않고 체크포인트의 지도를 다시 만든다.
        int savedSeed = SaveSystem.Load()?.layoutSeed ?? 0;
        _keepSavedLayout = afterRestart;
        SceneManager.sceneLoaded += ConfigureBattle;
        button.onClick.Invoke();
        Require(UnityNote.SceneLoader.IsLoading, "Continue starts changing scenes");
        while (UnityNote.SceneLoader.IsLoading || SceneManager.GetActiveScene().name != "BattleScene")
            yield return null;

        var manager = GameManager.Instance;
        // 이어하기는 디스크 체크포인트의 층에서 열린다. 배포 프리팹의 debugStartFloor가 켜져 있으면 여기서 실패한다.
        int expectedFloor = afterRestart ? 2 : 1;
        Require(manager.IsPlayerReady && manager.currentFloor == expectedFloor,
            $"Continue opens the checkpoint floor {expectedFloor} (got {manager.currentFloor}, debugStartFloor {manager.debugStartFloor})");
        VerifyGrowth(manager, afterRestart);

        if (afterRestart)
        {
            Require(savedSeed != 0 && manager.mapGenerator.LastLayoutSeed == savedSeed,
                $"Continue rebuilds the checkpoint floor's map (saved {savedSeed}, built {manager.mapGenerator.LastLayoutSeed})");
            // 두 번째 체크포인트: .bak 교체를 거쳐도 해석되지 않는 키가 남는다.
            Require(manager.SaveCurrentState() && KeepsUnknownKeys(SaveSystem.Load()), "unresolved keys survive a second checkpoint after restart");
            Require(SaveSystem.DeleteSave(), "clean up isolated checkpoint after restart");
            yield break;
        }

        var inventory = manager.inventoryManager;
        var registry = manager.dataManager.GET_GROWTH_REGISTRY();
        var probe = new SaveData();
        inventory.SaveToData(probe);
        manager.itemPouch.SaveToData(probe);
        Require(probe.slots.Count > 1 && probe.slots[1].equippedMinionName == MissingMinion && KeepsUnknownKeys(probe),
            "unresolved minion, item and treasure keys are written back");
        Require(inventory.EquipMinion(1, registry.ResolveSavedMinion("IceMage Minion"))
            && inventory.SetActiveSummonSlot(1) && inventory.EnhanceMainSummon(), "equip and enhance the second summon");
        inventory.AddGold(GoldAdded);
        Health(manager).SetHP(UpdatedHealth);

        Require(manager.SaveCurrentState() && SaveSystem.Load()?.currentFloor == manager.currentFloor,
            "same-floor checkpoint captures the live loadout");
        Require(SaveSystem.Load()?.layoutSeed == manager.mapGenerator.LastLayoutSeed, "same-floor checkpoint keeps the current map seed");
        var portal = new GameObject("Save verification portal").AddComponent<FloorProceedPortal>();
        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Require(!portal.Interact(manager.PLAYERCONTROLLER.gameObject) && portal.isActiveAndEnabled
                && !UnityNote.SceneLoader.IsLoading, "failed checkpoint keeps the floor portal available for retry");
        Require(Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None)
            .Any(t => t.isActiveAndEnabled && t.text != null && t.text.Contains("저장하지 못했습니다")), "a failed checkpoint tells the player");
        SceneManager.sceneLoaded += ConfigureBattle;
        Require(portal.Interact(manager.PLAYERCONTROLLER.gameObject), "floor portal accepts retry after the checkpoint unlocks");
        yield return null;
        while (UnityNote.SceneLoader.IsLoading) yield return null;
        var next = GameManager.Instance;
        Require(next != manager && next.IsPlayerReady && next.currentFloor == 2, "next floor checkpoint reloads BattleScene at floor two");
        VerifyGrowth(next, updated: true);
        Require(SaveSystem.Load()?.currentFloor == 2, "floor two checkpoint is available for the next Unity process");
        Require(SaveSystem.Load()?.layoutSeed is int floorTwoSeed && floorTwoSeed != 0 && floorTwoSeed != 907, "floor two checkpoint picks its own map seed");
        Require(KeepsUnknownKeys(SaveSystem.Load()), "unresolved item and treasure keys survive the floor two checkpoint");

        // 해석되지 않는 장비: 시작 장비로 대신 들고, 바꾸기 전까지는 원본 기록을 되쓴다. 디스크에는 쓰지 않아 재시작 단계와 무관하다.
        var equipment = next.playerSkillInventoryManager;
        var nextRegistry = next.dataManager.GET_GROWTH_REGISTRY();
        equipment.LoadFromData(new SaveData { equipment = new EquipmentSaveData { equipmentSOName = "QA Missing Equipment", serendipityElapsed = 2f } }, nextRegistry);
        var written = new SaveData();
        equipment.SaveToData(written);
        Require(equipment.Weapon == nextRegistry.startingEquipment && written.equipment?.equipmentSOName == "QA Missing Equipment"
            && Mathf.Approximately(written.equipment.serendipityElapsed, 2f), "unresolved equipment falls back to the starting one and keeps its saved entry");
    }

    private static bool KeepsUnknownKeys(SaveData data)
        => data != null && data.pouchItemNames != null && data.pouchItemNames.Contains(MissingItem) && data.treasures != null
            && data.treasures.Any(t => t != null && t.treasureSOAddress == MissingTreasure && t.stackCount == MissingTreasureStacks);

    private static void ConfigureBattle(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "BattleScene") return;
        SceneManager.sceneLoaded -= ConfigureBattle;
        var manager = Object.FindFirstObjectByType<GameManager>();
        manager.playerStateUI = null; // HP is restored even when the scene has no bound HUD.
        if (!_keepSavedLayout) Object.FindFirstObjectByType<MapGenerator>().SetNextLayoutSeed(907);
        _keepSavedLayout = false;
    }

    private static void VerifyGrowth(GameManager manager, bool updated)
    {
        var inventory = manager.inventoryManager;
        var registry = manager.dataManager.GET_GROWTH_REGISTRY();
        var fighter = registry.ResolveSavedMinion("Fighter Minion") as MainMinionDataSO;
        Require(fighter != null && inventory.GetSummonAt(0) == fighter && inventory.GetEnhanceLevelOf(fighter) == 1,
            "renamed first summon and its enhancement are restored");
        Require(inventory.ActiveSummonSlot == (updated ? 1 : 0), "active summon slot is restored");
        var mage = registry.ResolveSavedMinion("IceMage Minion") as MainMinionDataSO;
        Require(updated ? mage != null && inventory.GetSummonAt(1) == mage && inventory.GetEnhanceLevelOf(mage) == 1
            : inventory.GetSummonAt(1) == null, "second summon defaults in older saves and survives the new checkpoint");
        var equipment = manager.playerSkillInventoryManager.EquippedEquipment;
        Require(equipment?.baseData.name == "Serendipity" && equipment.enhanceLevel == 3, "equipment and upgrade stage are restored");
        var equipmentState = new SaveData();
        manager.playerSkillInventoryManager.SaveToData(equipmentState);
        Require(equipmentState.equipment.serendipityElapsed >= 8f && equipmentState.equipment.moveBuffRemaining > 0f,
            "equipment effect timers are restored");
        Require(inventory.GOLD == LegacyGold + (updated ? GoldAdded : 0)
            && Mathf.Approximately(inventory.AugmentMaxHpBonus, 12.5f)
            && Mathf.Approximately(Health(manager).CurHP, updated ? UpdatedHealth : LegacyHealth),
            "gold, max HP bonus, and current HP are restored");
        var treasure = registry.ResolveSavedTreasure("Minion Stat Treasure");
        Require(treasure != null && inventory.TreasureStacks.TryGetValue(treasure, out int stacks) && stacks == 2,
            "treasure stacks are restored");
        var written = new SaveData();
        inventory.SaveToData(written);
        Require(written.treasures.Any(t => t != null && t.treasureSOAddress == treasure.name && t.stackCount == 2),
            "restored treasure stacks are written back");
        // 보물은 능력치에 영향이 없다(사용자 결정 2026-12-07, 감사 6.3 #2). 스택을 잠시 비워도 ATK·MAXHP가 같아야 한다.
        var stat = manager.PLAYERCONTROLLER.GetComponentInChildren<CharacterStat>();
        float atk = stat.ATK, maxHp = stat.MAXHP;
        inventory.TreasureStacks.Remove(treasure);
        bool noEffect = Mathf.Approximately(atk, stat.ATK) && Mathf.Approximately(maxHp, stat.MAXHP);
        inventory.TreasureStacks[treasure] = 2; // 위에서 2스택으로 확인했다
        Require(noEffect, "restored treasure stacks do not change ATK or max HP");
        var pouch = manager.itemPouch;
        Require(pouch.Get(0)?.name == "Whetstone" && pouch.Get(1)?.name == "CrackedWhetstone"
            && pouch.Get(2)?.name == "Whetstone", "pouch keeps acquisition order and duplicate copies");
    }

    private static CharacterHealth Health(GameManager manager)
        => manager.PLAYERCONTROLLER.GetComponentInChildren<CharacterHealth>();

    private static void RequireIsolatedProject()
        => Require(Application.isBatchMode && PlayerSettings.companyName == "NecromanderVerification",
            "Use the isolated verification runner.");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[SaveCompatibilityCheck] " + message);
    }
}
