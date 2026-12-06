using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Tools > DATA 굽기. 본체는 ProjectDataBake(Assets/Scripts/World/Workshop/Runtime). 마일스톤 직전에 한 사람이 실행하고 한 커밋으로 올린다.
// 방은 DATA에 두지 않고 프리팹으로 저장하므로(레벨 제작실) 방 굽기(ProjectRoomBake)는 Legacy/Workshop에 보관했다.
public sealed class ProjectDataBakeWindow : EditorWindow
{
    private List<ProjectDataBake.Item> items = new();
    private readonly HashSet<string> open = new(StringComparer.Ordinal);
    private string blocker, result;
    private Vector2 scroll;

    [MenuItem("Tools/DATA 굽기")]
    private static void Open() => GetWindow<ProjectDataBakeWindow>("DATA 굽기").Reload();

    private void OnEnable() => Reload();

    private void Reload()
    {
        blocker = ProjectDataBake.Blocker();
        try { items = blocker == null ? ProjectDataBake.Plan().ToList() : new List<ProjectDataBake.Item>(); }
        catch (Exception e) { blocker = e.Message; items = new List<ProjectDataBake.Item>(); }
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("DATA 문서의 값을 원본 에셋에 쓰고 그 문서를 지웁니다. 새 콘텐츠는 원본 옆에 새 에셋으로 만들고 옛 세이브 키 content_<id>를 남깁니다.\n" +
            "마일스톤 직전에 한 사람이 실행하고, 바뀐 DATA와 에셋을 한 커밋으로 올립니다.", MessageType.Info);
        if (GUILayout.Button("다시 읽기")) { result = null; Reload(); }
        if (blocker != null) { EditorGUILayout.HelpBox(blocker, MessageType.Warning); return; }
        if (items.Count == 0) EditorGUILayout.LabelField("구울 문서가 없습니다.");
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var item in items)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(item.error != null))
                    item.selected = EditorGUILayout.ToggleLeft((item.variant ? "새 콘텐츠  " : "원본 수치  ") + item.title, item.selected && item.error == null);
                bool shown = open.Contains(item.document);
                if (GUILayout.Button(shown ? "접기" : "바뀔 값 " + item.changes.Count, GUILayout.Width(90)))
                    if (shown) open.Remove(item.document); else open.Add(item.document);
            }
            EditorGUILayout.LabelField(item.document, EditorStyles.miniLabel);
            if (item.error != null) EditorGUILayout.HelpBox(item.error, MessageType.Error);
            if (open.Contains(item.document))
                using (new EditorGUI.IndentLevelScope())
                    foreach (string change in item.changes) EditorGUILayout.LabelField(change, EditorStyles.wordWrappedMiniLabel);
        }
        EditorGUILayout.EndScrollView();
        if (result != null) EditorGUILayout.HelpBox(result, MessageType.None);
        var chosen = items.Where(i => i.selected && i.error == null).Select(i => i.document).ToArray();
        using (new EditorGUI.DisabledScope(chosen.Length == 0))
            if (GUILayout.Button($"선택한 {chosen.Length}개 굽기", GUILayout.Height(28)) &&
                EditorUtility.DisplayDialog("DATA 굽기", $"{chosen.Length}개 문서를 에셋에 쓰고 DATA에서 지웁니다. 되돌릴 때는 Git을 사용합니다.", "굽기", "취소"))
            {
                try { result = ProjectDataBake.Execute(chosen); }
                catch (Exception e) { result = "굽기 실패: " + e.Message; Debug.LogException(e); }
                Reload();
            }
    }
}

// 굽기 검사가 만든 에셋을 지우고 바꾼 에셋 파일을 되돌린다. 쓴 DATA 문서 폴더는 처음 쓰기 전 파일로 되살린다(제작실이 저장해 둔 문서도
// 덮어쓰거나 굽기가 지우므로). 같은 실행의 다음 검사(Save·Workshop·검증 빌드)가 원래 에셋과 DATA를 본다.
internal sealed class ProjectDataBakeFixture : IDisposable
{
    internal const string Variants = "CATALOG/VARIANTS";
    private readonly Dictionary<string, byte[]> files = new();
    private readonly Dictionary<string, Dictionary<string, byte[]>> folders = new();   // 문서 폴더 → 처음 쓰기 전 파일(폴더 기준 상대 경로 → 내용)
    private readonly HashSet<string> before = Assets();

    private static HashSet<string> Assets() => new(AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/SOData", "Assets/Resources" }));
    internal static string Guid(UnityEngine.Object asset) => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

    internal void Keep(params UnityEngine.Object[] assets)
    {
        foreach (var asset in assets) files[AssetDatabase.GetAssetPath(asset)] = File.ReadAllBytes(AssetDatabase.GetAssetPath(asset));
    }
    internal string Variant(ScriptableObject template, string title, JObject parameters = null, bool? autoJoin = null)
    {
        string id = System.Guid.NewGuid().ToString("N");
        var definition = new JObject { ["template"] = Guid(template), ["title"] = title };
        if (autoJoin != null) definition["autoJoin"] = autoJoin.Value;
        Write(Variants + "/" + id, "definition.json", definition);
        if (parameters != null) Write(Variants + "/" + id, "parameters.json", parameters);
        return id;
    }
    internal static string Document(ScriptableObject target) => ProjectParameterBindings.Group(AssetDatabase.GetAssetPath(target)) + "/" + Guid(target);
    internal string Parameters(ScriptableObject target, JObject values) => Write(Document(target), "parameters.json", values);
    // name은 문서 안 상대 경로다(예: MEMBERS/<GUID>/itemPool.json). 문서 경로를 돌려준다.
    internal string Write(string document, string name, JObject json)
    {
        string folder = Path.Combine(ProjectContentStore.Root, document);
        string path = Path.Combine(folder, name);
        if (!folders.ContainsKey(folder))
            folders[folder] = Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), f => File.ReadAllBytes(f))
                : new Dictionary<string, byte[]>();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, json.ToString().Replace("\r\n", "\n") + "\n");
        return document;
    }
    public void Dispose()
    {
        try
        {
            foreach (string guid in Assets().Except(before)) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var file in files) { File.WriteAllBytes(file.Key, file.Value); AssetDatabase.ImportAsset(file.Key, ImportAssetOptions.ForceUpdate); }
        }
        finally
        {
            string root = Path.GetFullPath(ProjectContentStore.Root);
            foreach (var (folder, saved) in folders)
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                foreach (var file in saved)
                {
                    string path = Path.Combine(folder, file.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, file.Value);
                }
                for (var up = Directory.GetParent(folder); up != null && up.FullName.Length > root.Length && up.Exists && !up.EnumerateFileSystemInfos().Any(); up = up.Parent)
                    up.Delete();
            }
        }
    }
}

// -Suite ProjectContent: 임시 원본 수치와 새 콘텐츠를 만들어 굽고, 미리보기·이름·목록 가입·참조 교체·세이브 키·Git 차단을 확인한다.
public static class ProjectDataBakeCheck
{
    public static void Run()
    {
        Require(Application.isBatchMode && Application.companyName == "NecromanderVerification", "Run in the isolated verification project.");
        GitGuard();
        var data = DataFiles();
        using (var fixture = new ProjectDataBakeFixture())
        {
            var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
            var shop = AssetDatabase.LoadAssetAtPath<ShopRegistrySO>("Assets/SOData/Registry/Shop Registry.asset");
            var item = growth.items.First(i => i != null && shop.itemPool.Contains(i));
            fixture.Keep(growth, shop, item);
            int raw = item.maxStack;
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(item)).Replace('\\', '/');
            const string title = "QA 굽기 아이템";
            string itemDoc = fixture.Parameters(item, new JObject { ["maxStack"] = (raw + 5).ToString() });
            string first = fixture.Variant(item, title, new JObject { ["maxStack"] = "7" });
            string second = fixture.Variant(item, title);
            string registryDoc = fixture.Parameters(growth, new JObject { ["startingItem"] = first });
            string[] documents = { itemDoc, ProjectDataBakeFixture.Variants + "/" + first, ProjectDataBakeFixture.Variants + "/" + second, registryDoc };

            var plan = ProjectDataBake.Plan();
            foreach (string document in documents)
                Require(plan.Any(i => i.document == document && i.error == null), "preview lists " + document);
            Require(plan.First(i => i.document == itemDoc).changes.Any(c => c.EndsWith(": " + raw + " → " + (raw + 5))), "preview shows the asset value and the DATA value");
            // 번호는 변형 폴더 순서(무작위 id)로 붙는다. 어느 쪽이 번호를 받든 미리보기 경로에 그대로 구워져야 한다.
            string PreviewPath(string document) => plan.First(i => i.document == document).changes
                .First(c => c.StartsWith("새 에셋 ", StringComparison.Ordinal)).Substring(5).Split(" · ")[0];
            string pathA = PreviewPath(documents[1]), pathB = PreviewPath(documents[2]);
            Require(new HashSet<string> { pathA, pathB }.SetEquals(new[] { folder + "/" + title + ".asset", folder + "/" + title + " 2.asset" }),
                "readable asset names, numbered on a clash");
            Require(plan.First(i => i.document == registryDoc).changes.Any(c => c.Contains("새 콘텐츠 " + title)), "preview names the referenced new content");
            Require(Throws(() => ProjectDataBake.Execute(new[] { registryDoc }, requireCleanGit: false), "함께 고르세요"),
                "a document that references an unbaked variant is refused");
            Require(Throws(() => ProjectDataBake.Execute(new[] { itemDoc }, requireCleanGit: false), "함께 고르세요") && item.maxStack == raw,
                "baking an original alone is refused while its new content without that value would inherit it");
            Require(File.Exists(Path.Combine(ProjectContentStore.Root, registryDoc, "parameters.json")) && growth.startingItem != null &&
                Path.GetFileName(AssetDatabase.GetAssetPath(growth.startingItem)) != title + ".asset", "refused bake changes nothing");

            Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(documents, requireCleanGit: false));
            var a = AssetDatabase.LoadAssetAtPath<ItemSO>(pathA);
            var b = AssetDatabase.LoadAssetAtPath<ItemSO>(pathB);
            Require(item.maxStack == raw + 5 && File.ReadAllText(AssetDatabase.GetAssetPath(item)).Contains("maxStack: " + (raw + 5)), "original value written to its .asset");
            Require(a != null && a.maxStack == 7 && a.itemName == title && a.formerAssetNames.SequenceEqual(new[] { "content_" + first }), "variant baked with its values, title and save alias");
            Require(b != null && b.maxStack == raw && b.formerAssetNames.SequenceEqual(new[] { "content_" + second }), "variant without values copies the unbaked original");
            Require(growth.items.Contains(a) && growth.items.Contains(b) && shop.itemPool.Contains(a) && shop.itemPool.Contains(b), "new assets join the original's registries");
            Require(growth.startingItem == a, "DATA reference to the variant now points at the new asset");
            Require(growth.ResolveSavedItem("content_" + first) == a && growth.ResolveSavedItem(item.name) == item, "old and current save keys resolve");
            foreach (string document in documents)
                Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, document)), "baked document removed " + document);
            Require(!ProjectDataBake.Plan().Any(i => documents.Contains(i.document)), "nothing left to bake");
        }
        Structure();
        Monsters();
        Minions();
        Equipment();
        Presentation();
        Sounds();
        var after = DataFiles();
        var changed = data.Keys.Union(after.Keys).Where(k => !data.TryGetValue(k, out var was) || !after.TryGetValue(k, out var now) || was != now)
            .OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Require(changed.Length == 0, "the fixtures restore every DATA file they wrote or the bake removed: " + string.Join(", ", changed.Take(10)));
        Debug.Log("[ProjectDataBakeCheck] PASS");
    }

    // DATA 폴더의 모든 파일(DATA 기준 상대 경로 → 내용). 검사 전후를 비교해 픽스처가 제작실이 저장한 문서까지 되살렸는지 본다.
    private static Dictionary<string, string> DataFiles() => Directory.EnumerateFiles(ProjectContentStore.Root, "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(ProjectContentStore.Root, f).Replace('\\', '/'), f => File.ReadAllText(f), StringComparer.Ordinal);

    // 소리 프로필 굽기(P6 명세 11장 (b)): 전사 그림의 프로필을 복제한 변형에 새 소리(맞았을 때, 음원 A)를 LISTS로 더하고, 전사 소환수가
    // soundProfile로 그 변형을 가리키며, UI 소리 설정에 창 원소(uiName "QA")를 더한다. 소환수만 굽기는 거부, 함께 구우면 프로필 폴더에 새 에셋이 생긴다.
    private static void Sounds()
    {
        using var fixture = new ProjectDataBakeFixture();
        const string profiles = "Assets/SOData/Sound/Entities/";
        var fighter = AssetDatabase.LoadAssetAtPath<EntitySoundProfile>(profiles + "Fighter.asset");
        var warrior = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>("Assets/SOData/Minion/Main/Warrior Minion.asset");
        var ui = AssetDatabase.LoadAssetAtPath<UISoundSettings>("Assets/Resources/UI/UISoundSettings.asset");
        var a = AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath).assets.First(r => r.asset is AudioClip);
        Require(fighter != null && fighter.sounds.Count == 4 && fighter.sounds.All(s => !string.IsNullOrEmpty(s.id)) && warrior != null && warrior.soundProfile == null && ui != null,
            "the fighter profile has four keyed sounds, the warrior has no sound profile override and the UI sound settings exist");
        fixture.Keep(fighter, warrior, ui);
        int windows = ui.windows.Count;
        string row = System.Guid.NewGuid().ToString("N").Substring(0, 12), window = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        const string title = "QA 굽기 소리";
        string variant = fixture.Variant(fighter, title, new JObject { ["sounds/@" + row + "/trigger"] = nameof(SoundTrigger.OnHurt), ["sounds/@" + row + "/clips"] = a.key }, autoJoin: false);
        string variantDoc = fixture.Write(ProjectDataBakeFixture.Variants + "/" + variant, "LISTS/sounds/" + row + ".json", new JObject { ["type"] = nameof(SoundEntry), ["order"] = 9 });
        string warriorDoc = fixture.Parameters(warrior, new JObject { ["soundProfile"] = variant });
        string uiDoc = fixture.Write(ProjectDataBakeFixture.Document(ui), "LISTS/windows/" + window + ".json", new JObject { ["type"] = typeof(UISoundSettings.WindowSound).FullName, ["order"] = windows });
        fixture.Parameters(ui, new JObject { ["windows/@" + window + "/uiName"] = "QA" });
        var plan = ProjectDataBake.Plan();
        foreach (string document in new[] { variantDoc, warriorDoc, uiDoc })
            Require(plan.Any(i => i.document == document && i.error == null), "(b) preview lists " + document + ": " + plan.FirstOrDefault(i => i.document == document)?.error);
        string path = profiles + title + ".asset";
        Require(plan.First(i => i.document == variantDoc).changes.Any(c => c.StartsWith("새 에셋 " + path, StringComparison.Ordinal)) &&
            plan.First(i => i.document == warriorDoc).changes.Any(c => c.EndsWith("(soundProfile): (없음) → 새 콘텐츠 " + title, StringComparison.Ordinal)),
            "(b) preview names the new profile next to the originals and the warrior's override: " + string.Join(" | ", plan.First(i => i.document == warriorDoc).changes));
        Require(Throws(() => ProjectDataBake.Execute(new[] { warriorDoc }, requireCleanGit: false), "함께 고르세요") && warrior.soundProfile == null,
            "(b) the warrior alone is refused while its sound profile is an unbaked variant");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { variantDoc, warriorDoc, uiDoc }, requireCleanGit: false));
        var baked = AssetDatabase.LoadAssetAtPath<EntitySoundProfile>(path);
        Require(baked != null && baked.sounds.Count == 5 && baked.sounds.Take(4).Select(s => s.id).SequenceEqual(fighter.sounds.Select(s => s.id)) &&
            baked.sounds[4].id == row && baked.sounds[4].trigger == SoundTrigger.OnHurt && baked.sounds[4].clips.SequenceEqual(new[] { (AudioClip)a.asset }),
            "(b) " + path + " has the fighter's four sounds and the new hurt sound");
        Require(warrior.soundProfile == baked, "(b) the warrior's .asset sound profile is the new asset");
        Require(ui.windows.Count == windows + 1 && ui.windows[windows].id == window && ui.windows[windows].uiName == "QA", "(b) the UI sound settings .asset has the new window");
        foreach (string folder in new[] { variantDoc, warriorDoc, uiDoc }.Select(d => Path.Combine(ProjectContentStore.Root, d)))
            Require(!Directory.Exists(folder) || !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(), "(b) baked document removed " + folder);
        Debug.Log("[ProjectDataBakeCheck] PASS sounds (b) profile variant, minion override and UI window");
    }

    // 화면·연출 칸 굽기(P6 명세 11장 (a)): 색 한 칸 "#RRGGBBAA", 음원 "<GUID>", 음원 목록 "<GUID>,<GUID>", 실수 벡터 "<칸>/y", 정수 벡터 "<칸>/x|z".
    // 미리보기(색의 지금 값은 에셋 값의 8비트 표기를 계산해 비교, 음원은 카탈로그 제목)와 구운 .asset 값·문서 삭제를 본다. fixture가 에셋을 되돌린다.
    private static void Presentation()
    {
        using var fixture = new ProjectDataBakeFixture();
        var charger = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>("Assets/SOData/Enemy/Enemy Minion Data/Enemy Charger Minion.asset");
        var feedback = AssetDatabase.LoadAssetAtPath<FeedbackCatalog>("Assets/Resources/FeedbackCatalog.asset");
        var motion = AssetDatabase.LoadAssetAtPath<TextMotionLibrary>("Assets/Resources/UI/TextMotion.asset");
        var particles = AssetDatabase.LoadAssetAtPath<ParticleLibrary>("Assets/Resources/WorldAtmosphere/Particles.asset");
        var camera = AssetDatabase.LoadAssetAtPath<CameraSettingsSO>("Assets/Resources/CameraSettings.asset");
        var sounds = AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath).assets.Where(r => r.asset is AudioClip).ToArray();
        var preset = motion.presets.FirstOrDefault(p => p.swatches is { Length: > 0 });
        Require(charger != null && charger.AttackSound == null && feedback != null && feedback.effects.Length > 0 && preset != null && particles != null &&
            particles.decorativePixelBudget.z != 9000 && camera != null && camera.sunIntensity != 1.2f && camera.groundShadowLength != 2 && sounds.Length >= 2,
            "the charger has no attack sound, a preset has swatches and the catalog lists sounds (re-bake it after adding sounds)");
        fixture.Keep(charger, feedback, motion, particles, camera);
        var (a, b) = (sounds[0], sounds[1]);
        var effect = feedback.effects[0];
        int swatchX = preset.swatches[0].x == 3 ? 4 : 3;
        string clipsKey = "effects/@" + Uri.EscapeDataString(effect.id) + "/audio/clips";
        string chargerDoc = fixture.Parameters(charger, new JObject { ["impactColor"] = "#FF336680", ["AttackSound"] = a.key });
        string feedbackDoc = fixture.Parameters(feedback, new JObject { ["chestOpenOffset/y"] = "0.7", [clipsKey] = a.key + "," + b.key });
        string motionDoc = fixture.Parameters(motion, new JObject { ["presets/@" + Uri.EscapeDataString(preset.id) + "/swatches/0/x"] = swatchX.ToString() });
        string particlesDoc = fixture.Parameters(particles, new JObject { ["decorativePixelBudget/z"] = "9000" });
        // P6-3: 장면 조명 기본값(F7 [던전 조명 저장]이 쓰는 칸)과 넓힌 그림자 길이 범위(0~2.75).
        string cameraDoc = fixture.Parameters(camera, new JObject { ["vectorIndicatorStroke"] = "#112233FF", ["sunIntensity"] = "1.2", ["groundShadowLength"] = "2" });
        string[] documents = { chargerDoc, feedbackDoc, motionDoc, particlesDoc, cameraDoc };

        var plan = ProjectDataBake.Plan();
        foreach (string document in documents)
            Require(plan.Any(i => i.document == document && i.error == null), "(a) preview lists " + document + ": " + plan.FirstOrDefault(i => i.document == document)?.error);
        var chargerChanges = plan.First(i => i.document == chargerDoc).changes;
        Require(chargerChanges.Any(c => c.EndsWith("(impactColor): #" + ColorUtility.ToHtmlStringRGBA(charger.impactColor) + " → #FF336680", StringComparison.Ordinal)) &&
            chargerChanges.Any(c => c.EndsWith("(AttackSound): (없음) → " + a.title, StringComparison.Ordinal)),
            "(a) preview shows the color as #RRGGBBAA and the sound by its catalog title: " + string.Join(" | ", chargerChanges));
        var feedbackChanges = plan.First(i => i.document == feedbackDoc).changes;
        Require(feedbackChanges.Any(c => c.Contains("(" + clipsKey + "): ") && c.EndsWith(" → " + a.title + "," + b.title, StringComparison.Ordinal)),
            "(a) preview names each clip of the sound list: " + string.Join(" | ", feedbackChanges));

        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(documents, requireCleanGit: false));
        Color32 impact = charger.impactColor, stroke = camera.vectorIndicatorStroke;
        var clipA = (AudioClip)a.asset;
        Require(impact.r == 255 && impact.g == 0x33 && impact.b == 0x66 && impact.a == 0x80 && charger.AttackSound == clipA &&
            File.ReadAllText(AssetDatabase.GetAssetPath(charger)).Contains("AttackSound: {fileID: 8300000, guid: " + a.key), "(a) the charger .asset has the color and the sound reference");
        Require(Mathf.Approximately(feedback.chestOpenOffset.y, .7f) && feedback.effects[0].audio.clips.SequenceEqual(new[] { clipA, (AudioClip)b.asset }),
            "(a) the feedback .asset has the chest offset and the two-clip list");
        Require(motion.Find(preset.id).swatches[0].x == swatchX && particles.decorativePixelBudget.z == 9000 && stroke.r == 0x11 && stroke.g == 0x22 && stroke.b == 0x33 && stroke.a == 255,
            "(a) the int vector element, the int vector field and the camera color are baked");
        Require(Mathf.Approximately(camera.sunIntensity, 1.2f) && Mathf.Approximately(camera.groundShadowLength, 2f),
            "(a) the camera .asset has the scene light intensity and the widened shadow length (" + camera.sunIntensity + ", " + camera.groundShadowLength + ")");
        foreach (string document in documents)
            Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, document)), "(a) baked document removed " + document);
        // 인스펙터 소유(P6 명세 9장 12 → 11장 (a) 검토, P6-2·P6-5): 화면·연출 설정 SO 11개·맵 생성 SO·소리 셋(UI 소리·플레이어 소리·소리 프로필)은 제작실이 맡는다.
        // Locked는 편집 칸(그 아래 편집 칸이 있는 묶음 포함)만 회색이고 프리팹 칸·읽기 전용 칸(렌즈)은 열어 둔다.
        Type[] owned = { typeof(CameraSettingsSO), typeof(FeedbackCatalog), typeof(AtmosphereLibrary), typeof(TerrainReliefProfile), typeof(ParticleLibrary), typeof(TextMotionLibrary),
            typeof(CombatTextLibrary), typeof(StatusEffectPalette), typeof(HitBoxColorConfigSO), typeof(UISkinSettings), typeof(UIChrome), typeof(MapGenerationDataSO),
            typeof(UISoundSettings), typeof(PlayerAttackSoundData), typeof(EntitySoundProfile) };
        Require(owned.All(t => DesignerInspectorView.OwnedByWorkshop.Contains(t)), "(a) the inspector hands the presentation settings, map generation and sounds to the workshop: missing " +
            string.Join(", ", owned.Where(t => !DesignerInspectorView.OwnedByWorkshop.Contains(t)).Select(t => t.Name)));
        var feedbackProperties = new SerializedObject(feedback);
        Require(DesignerInspectorView.Locked(feedbackProperties.FindProperty("effects.Array.data[0].intensity")) && !DesignerInspectorView.Locked(feedbackProperties.FindProperty("overlayPrefab")) &&
            !DesignerInspectorView.Locked(new SerializedObject(camera).FindProperty("orthographicSize")),
            "(a) Locked grays an effect's intensity but not the overlay prefab or the read-only camera lens");
        Debug.Log("[ProjectDataBakeCheck] PASS presentation (a) color, sound, sound list, vectors and inspector ownership");
    }

    // 장비 굽기(P5 명세 9장). (a) 강화 선택지 참조 목록 + 장비 변형 이름: 건틀렛의 upgradeOptions(참조 목록 칸)가 굽지 않은 장비 변형을
    // 가리키면 건틀렛만 굽기는 거부하고, 함께 구우면 새 에셋이 선택지 끝에 들어간다. 같은 id를 두 번 쓴 목록은 빌드 검증이 거부한다.
    // (b) 패시브 LISTS(새 발동형 + 원래 행 삭제) + 손 AOC(카탈로그 키 "<GUID>") + 평타 배율 Vector 칸(comboMultipliers/z).
    // (c) 원본 장비 삭제 표시 + 값(값만 굽고 removed.json은 DATA에 남는다).
    private static void Equipment()
    {
        using var fixture = new ProjectDataBakeFixture();
        const string weapons = "Assets/SOData/Equipment/Weapons/";
        var gauntlet = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "Gauntlet.asset");
        var viper = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "Viper.asset");
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        Require(gauntlet != null && viper != null && gauntlet.upgradeOptions.SequenceEqual(new[] { viper }) && growth.equipments.Contains(viper),
            "the gauntlet upgrades into the viper only, and the viper is in the growth list");
        fixture.Keep(gauntlet, growth);
        const string title = "QA 굽기 장비";
        string variant = fixture.Variant(viper, title, new JObject { ["upgradeStage"] = "2" });
        string variantDoc = ProjectDataBakeFixture.Variants + "/" + variant;
        string viperId = ProjectDataBakeFixture.Guid(viper);
        string gauntletDoc = fixture.Parameters(gauntlet, new JObject { ["upgradeOptions"] = viperId + "," + viperId });
        Require(Throws(ProjectParameterBindings.ValidatePublished, "두 번"), "(a) the build check refuses an upgrade list with the same id twice");
        fixture.Parameters(gauntlet, new JObject { ["upgradeOptions"] = viperId + "," + variant });
        ProjectParameterBindings.WithPublished(() => Require(gauntlet.upgradeOptions.Length == 2 && gauntlet.upgradeOptions[0] == viper &&
            gauntlet.upgradeOptions[1] != null && gauntlet.upgradeOptions[1].name == "content_" + variant && gauntlet.upgradeOptions[1].equipmentName == title,
            "(a) the published bindings put the variant copy at the end of the gauntlet's upgrade options"));
        var plan = ProjectDataBake.Plan();
        var gauntletItem = plan.FirstOrDefault(i => i.document == gauntletDoc);
        Require(gauntletItem != null && gauntletItem.error == null && gauntletItem.changes.Any(c => c.Contains("(upgradeOptions): ") && c.EndsWith(",새 콘텐츠 " + title, StringComparison.Ordinal)) &&
            plan.Any(i => i.document == variantDoc && i.error == null), "(a) preview names the new upgrade option: " + (gauntletItem?.error ?? string.Join(" | ", gauntletItem?.changes ?? new List<string>())));
        Require(Throws(() => ProjectDataBake.Execute(new[] { gauntletDoc }, requireCleanGit: false), "함께 고르세요") && gauntlet.upgradeOptions.Length == 1,
            "(a) the gauntlet alone is refused while its upgrade options point at an unbaked variant");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { gauntletDoc, variantDoc }, requireCleanGit: false));
        string path = weapons + title + ".asset";
        var baked = AssetDatabase.LoadAssetAtPath<EquipmentSO>(path);
        Require(baked != null && baked.equipmentName == title && baked.upgradeStage == 2 && baked.formerAssetNames.SequenceEqual(new[] { "content_" + variant }),
            "(a) " + path + " carries its title as equipmentName, stage 2 and the save alias");
        Require(growth.equipments.Contains(baked) && growth.ResolveSavedEquipment("content_" + variant) == baked, "(a) the new equipment joined the growth list and its old save key resolves");
        Require(gauntlet.upgradeOptions.SequenceEqual(new[] { viper, baked }), "(a) the gauntlet's .asset upgrade options are the viper and the new asset");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, gauntletDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, variantDoc)), "(a) baked documents removed");
        Require(!ProjectDataBake.Plan().Any(i => i.document == gauntletDoc || i.document == variantDoc), "(a) nothing left to bake");
        Debug.Log("[ProjectDataBakeCheck] PASS equipment (a) upgrade reference list and equipment variant name");

        // (b) 마리오네트: 발동형 패시브를 더하고 원래 둘째 행(공격 속도)을 지우며, 손을 바이퍼-SC 폴더의 AOC로, 3타 배율을 2로 바꾼다.
        var marionette = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "Marionette.asset");
        const string keep = "43d85f25fc0a", gone = "94fbfd0ed604", hand = "38ccdd6faf1def442befdfe5bc560887";
        var viperSC = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(AssetDatabase.GUIDToAssetPath(hand));
        Require(marionette != null && marionette.passives.Select(p => p.id).SequenceEqual(new[] { keep, gone }) && viperSC != null &&
            Path.GetFileName(Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(hand))) == "ViperSC" && marionette.handAnimationOverride != viperSC &&
            Mathf.Approximately(marionette.comboMultipliers.z, 1.5f), "the marionette has two keyed passives, another hand and a 1.5 third-hit multiplier");
        fixture.Keep(marionette);
        string row = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        string marionetteDoc = ProjectDataBakeFixture.Document(marionette);
        fixture.Write(marionetteDoc, "LISTS/passives/" + row + ".json", new JObject { ["type"] = nameof(EquipmentTriggerBuffPassive), ["order"] = 2 });
        fixture.Write(marionetteDoc, "LISTS/passives/" + gone + ".json", new JObject { ["removed"] = true });
        fixture.Parameters(marionette, new JObject { ["passives/@" + row + "/damageBonus"] = "0.3", ["handAnimationOverride"] = hand, ["comboMultipliers/z"] = "2" });
        var marionetteItem = ProjectDataBake.Plan().FirstOrDefault(i => i.document == marionetteDoc);
        var changes = marionetteItem?.changes ?? new List<string>();
        // 제작실이 저장해 둔 마리오네트 문서에 새 행이 있으면 추가 줄은 '패시브 추가 N개 · …' 한 줄로 묶인다.
        Require(marionetteItem != null && marionetteItem.error == null &&
            changes.Any(c => c.StartsWith("패시브 추가 ", StringComparison.Ordinal) && c.Contains(nameof(EquipmentTriggerBuffPassive))) &&
            changes.Contains("패시브 삭제 " + gone) && changes.Any(c => c.Contains("(handAnimationOverride): ViperHand → " + hand)) &&
            changes.Any(c => c.Contains("(comboMultipliers/z): 1.5 → 2")),
            "(b) preview shows the passive rows, the hand and the third-hit multiplier: " + (marionetteItem?.error ?? string.Join(" | ", changes)));
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { marionetteDoc }, requireCleanGit: false));
        Require(marionette.passives.Any(p => p is EquipmentStatPassive && p.id == keep) && marionette.passives.All(p => p?.id != gone) &&
            marionette.passives.FirstOrDefault(p => p?.id == row) is EquipmentTriggerBuffPassive trigger && Mathf.Approximately(trigger.damageBonus, 0.3f) &&
            File.ReadAllText(AssetDatabase.GetAssetPath(marionette)).Contains("id: " + row),
            "(b) the .asset passives keep the stat row, drop " + gone + " and add the new trigger buff (+30%): " + string.Join(", ", marionette.passives.Select(p => p?.GetType().Name + " " + p?.id)));
        Require(marionette.handAnimationOverride == viperSC && Mathf.Approximately(marionette.comboMultipliers.z, 2f) && Mathf.Approximately(marionette.comboMultipliers.x, 1f),
            "(b) the .asset hand is the ViperSC override and the third-hit multiplier is 2");
        string marionetteFolder = Path.Combine(ProjectContentStore.Root, marionetteDoc);
        Require(!Directory.Exists(marionetteFolder) || !Directory.EnumerateFiles(marionetteFolder, "*", SearchOption.AllDirectories).Any(), "(b) baked document removed");
        Debug.Log("[ProjectDataBakeCheck] PASS equipment (b) passive LISTS, hand override and combo multiplier");

        // (c) 원본 장비 삭제 표시 + 값(장비 화면의 삭제가 남기는 DATA): 값은 굽고 removed.json은 DATA에 남는다. retired 해석과 시작 장비 거부는
        // SaveCompatibilityCheck.VerifyEquipmentLifecycle이 본다. removed.json만 있는 문서는 미리보기 목록에 없으므로 값을 함께 쓴다(소환수 (d)와 같다).
        var viperAS = AssetDatabase.LoadAssetAtPath<EquipmentSO>(weapons + "ViperAS.asset");
        Require(viperAS != null && !Mathf.Approximately(viperAS.basicDamagePerHit, 0.9f), "the viper-AS per-hit multiplier is not 0.9");
        fixture.Keep(viperAS);
        string asDoc = fixture.Write(ProjectDataBakeFixture.Document(viperAS), "removed.json", new JObject { ["removed"] = true });
        fixture.Parameters(viperAS, new JObject { ["basicDamagePerHit"] = "0.9" });
        var asItem = ProjectDataBake.Plan().FirstOrDefault(i => i.document == asDoc);
        Require(asItem != null && asItem.error == null && asItem.changes.Any(l => l.Contains("삭제 표시는 굽지 않습니다")),
            "(c) preview says the equipment's delete mark stays: " + (asItem?.error ?? string.Join(" | ", asItem?.changes ?? new List<string>())));
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { asDoc }, requireCleanGit: false));
        string asFolder = Path.Combine(ProjectContentStore.Root, asDoc);
        Require(Mathf.Approximately(viperAS.basicDamagePerHit, 0.9f) && Directory.EnumerateFiles(asFolder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).SequenceEqual(new[] { "removed.json" }),
            "(c) the removed equipment bakes its per-hit multiplier 0.9 and keeps only removed.json");
        Debug.Log("[ProjectDataBakeCheck] PASS equipment (c) removed original equipment");
    }

    // 소환수 굽기(P4 명세 10장). (a) 진화 참조 목록 + 소환수 변형 이름: 전사의 evolutions(참조 목록 칸 "<id>,<id>")가 굽지 않은 진화형 변형을
    // 가리키면 전사만 굽기는 거부하고, 함께 구우면 새 에셋이 진화 목록 끝에 들어간다. 새 에셋은 카드 이름(itemName)·번역 없이 title을 minionName으로 든다.
    // 같은 id를 두 번 쓴 목록은 빌드 검증(바인딩 의존성)이 거부한다. (b) 스킬 변형 + 소환수 참조, (c) 현현 효과 LISTS(새 행 + 원래 행 삭제),
    // (d) 원본 소환수 삭제 표시 + 값(값만 굽고 removed.json은 남아 성장 목록에서 빠지고 세이브 해석만 남는다).
    private static void Minions()
    {
        using var fixture = new ProjectDataBakeFixture();
        const string main = "Assets/SOData/Minion/Main/";
        var fighter = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Fighter Minion.asset");
        var knight = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Knight Minion.asset");
        var warrior = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Warrior Minion.asset");
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        Require(fighter != null && knight != null && warrior != null && fighter.evolutions.SequenceEqual(new[] { knight, warrior }) && growth.minionDatas.Contains(knight),
            "the fighter evolves into the knight and the warrior, and the knight is in the growth list");
        fixture.Keep(fighter, growth);
        const string title = "QA 굽기 진화형";
        string variant = fixture.Variant(knight, title, new JObject { ["isEvolvedForm"] = "True" });
        string variantDoc = ProjectDataBakeFixture.Variants + "/" + variant;
        string knightId = ProjectDataBakeFixture.Guid(knight), warriorId = ProjectDataBakeFixture.Guid(warrior);
        string fighterDoc = fixture.Parameters(fighter, new JObject { ["evolutions"] = knightId + "," + knightId });
        Require(Throws(ProjectParameterBindings.ValidatePublished, "두 번"), "(a) the build check refuses an evolution list with the same id twice");
        fixture.Parameters(fighter, new JObject { ["evolutions"] = knightId + "," + warriorId + "," + variant });
        ProjectParameterBindings.WithPublished(() => Require(fighter.evolutions.Length == 3 && fighter.evolutions[0] == knight && fighter.evolutions[1] == warrior &&
            fighter.evolutions[2] != null && fighter.evolutions[2].name == "content_" + variant && fighter.evolutions[2].minionName == title,
            "(a) the published bindings put the variant copy at the end of the fighter's evolutions"));
        var plan = ProjectDataBake.Plan();
        var fighterItem = plan.FirstOrDefault(i => i.document == fighterDoc);
        Require(fighterItem != null && fighterItem.error == null && fighterItem.changes.Any(c => c.Contains("(evolutions): ") && c.EndsWith(",새 콘텐츠 " + title, StringComparison.Ordinal)) &&
            plan.Any(i => i.document == variantDoc && i.error == null), "(a) preview names the new evolution: " + (fighterItem?.error ?? string.Join(" | ", fighterItem?.changes ?? new List<string>())));
        Require(Throws(() => ProjectDataBake.Execute(new[] { fighterDoc }, requireCleanGit: false), "함께 고르세요") && fighter.evolutions.Length == 2,
            "(a) the fighter alone is refused while its evolutions point at an unbaked variant");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { fighterDoc, variantDoc }, requireCleanGit: false));
        string path = main + title + ".asset";
        var baked = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(path);
        Require(baked != null && baked.minionName == title && baked.isEvolvedForm && baked.rewardItemData != null && string.IsNullOrEmpty(baked.rewardItemData.itemName) &&
            (baked.rewardItemData.localizedItemName == null || baked.rewardItemData.localizedItemName.IsEmpty) && baked.formerAssetNames.SequenceEqual(new[] { "content_" + variant }),
            "(a) " + path + " carries its title as minionName only, no card name or translation, and the save alias");
        Require(growth.minionDatas.Contains(baked) && growth.ResolveSavedMinion("content_" + variant) == baked, "(a) the new minion joined the growth list and its old save key resolves");
        Require(fighter.evolutions.SequenceEqual(new[] { knight, warrior, baked }), "(a) the fighter's .asset evolutions are the knight, the warrior and the new asset");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, fighterDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, variantDoc)), "(a) baked documents removed");
        Require(!ProjectDataBake.Plan().Any(i => i.document == fighterDoc || i.document == variantDoc), "(a) nothing left to bake");
        Debug.Log("[ProjectDataBakeCheck] PASS minions (a) evolution reference list and minion variant name");

        // (b) 스킬 변형 + 소환수 참조(스킬 탭의 '이 소환수 전용으로 분리'가 남기는 DATA): 기사 문서의 minionSkill이 굽지 않은 스킬 변형을 가리키면
        // 기사만 굽기는 거부하고, 함께 구우면 스킬 폴더에 새 에셋을 만들고 기사만 그 스킬을 쓴다(용사는 공유하던 원래 스킬).
        var champion = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "Champion Minion.asset");
        var breaker = knight.minionSkill;
        Require(champion != null && breaker != null && champion.minionSkill == breaker, "the knight and the champion share a skill");
        fixture.Keep(knight);
        const string skillTitle = "QA 굽기 전용 스킬";
        string skill = fixture.Variant(breaker, skillTitle, autoJoin: false);
        string skillDoc = ProjectDataBakeFixture.Variants + "/" + skill;
        string knightDoc = fixture.Parameters(knight, new JObject { ["minionSkill"] = skill });
        plan = ProjectDataBake.Plan();
        Require(plan.Any(i => i.document == knightDoc && i.error == null) && plan.Any(i => i.document == skillDoc && i.error == null), "(b) preview lists the knight and the skill variant");
        Require(Throws(() => ProjectDataBake.Execute(new[] { knightDoc }, requireCleanGit: false), "함께 고르세요") && knight.minionSkill == breaker,
            "(b) the knight alone is refused while it points at an unbaked skill");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { knightDoc, skillDoc }, requireCleanGit: false));
        string skillPath = Path.GetDirectoryName(AssetDatabase.GetAssetPath(breaker)).Replace('\\', '/') + "/" + skillTitle + ".asset";
        var bakedSkill = AssetDatabase.LoadAssetAtPath<MinionSkillSO>(skillPath);
        Require(bakedSkill != null && bakedSkill.GetType() == breaker.GetType() && bakedSkill.skillName == breaker.skillName, "(b) " + skillPath + " is a copy of the shared skill");
        Require(knight.minionSkill == bakedSkill && champion.minionSkill == breaker, "(b) the knight points at the new skill and the champion keeps the shared one");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, knightDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, skillDoc)), "(b) baked documents removed");
        Require(!ProjectDataBake.Plan().Any(i => i.document == knightDoc || i.document == skillDoc), "(b) nothing left to bake");
        Debug.Log("[ProjectDataBakeCheck] PASS minions (b) skill variant and minion reference");

        // (c) 현현 효과 LISTS(현현 효과 탭의 카드 추가·삭제가 남기는 DATA): 얼음 마법사에 새 행(취약 25%)을 더하고 원래 행을 지운다.
        var ice = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "IceMage Minion.asset");
        Require(ice != null && ice.standbyInfusions.Count == 1 && !string.IsNullOrEmpty(ice.standbyInfusions[0].id), "the ice mage has one keyed standby effect");
        fixture.Keep(ice);
        string gone = ice.standbyInfusions[0].id, row = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        string iceDoc = ProjectDataBakeFixture.Document(ice);
        fixture.Write(iceDoc, "LISTS/standbyInfusions/" + row + ".json", new JObject { ["type"] = nameof(MinionStandbyInfusion), ["order"] = 1 });
        fixture.Write(iceDoc, "LISTS/standbyInfusions/" + gone + ".json", new JObject { ["removed"] = true });
        fixture.Parameters(ice, new JObject { ["standbyInfusions/@" + row + "/status"] = nameof(StatusType.Vulnerable), ["standbyInfusions/@" + row + "/chance"] = "0.25" });
        var iceItem = ProjectDataBake.Plan().FirstOrDefault(i => i.document == iceDoc);
        Require(iceItem != null && iceItem.error == null && iceItem.changes.Contains("현현 효과 추가 1개 · " + nameof(MinionStandbyInfusion)) && iceItem.changes.Contains("현현 효과 삭제 " + gone),
            "(c) preview shows the added and the removed standby row: " + (iceItem?.error ?? string.Join(" | ", iceItem?.changes ?? new List<string>())));
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { iceDoc }, requireCleanGit: false));
        Require(ice.standbyInfusions.Count == 1 && ice.standbyInfusions[0].id == row && ice.standbyInfusions[0].status == StatusType.Vulnerable &&
            Mathf.Approximately(ice.standbyInfusions[0].chance, 0.25f) && File.ReadAllText(AssetDatabase.GetAssetPath(ice)).Contains("id: " + row),
            "(c) the .asset standby list is the new row (취약 25%) only");
        string iceFolder = Path.Combine(ProjectContentStore.Root, iceDoc);
        Require(!Directory.Exists(iceFolder) || !Directory.EnumerateFiles(iceFolder, "*", SearchOption.AllDirectories).Any(), "(c) baked document removed");
        Debug.Log("[ProjectDataBakeCheck] PASS minions (c) standby LISTS");

        // (d) 원본 소환수 삭제 표시 + 값(소환수 화면의 삭제가 남기는 DATA): 값은 굽고 removed.json은 DATA에 남아 성장 목록에서만 빠지고 세이브 해석은 retired가 맡는다.
        // removed.json만 있는 문서는 미리보기 목록에 없으므로 값을 함께 쓴다(몬스터 (e)와 같다).
        var dash = AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(main + "DashDoll Minion.asset");
        Require(dash != null && dash.finisher.hitCount != 2 && growth.minionDatas.Contains(dash), "Dash Doll is in the growth list and its auto attack is not two hits");
        fixture.Keep(dash);
        string dashDoc = fixture.Write(ProjectDataBakeFixture.Document(dash), "removed.json", new JObject { ["removed"] = true });
        fixture.Parameters(dash, new JObject { ["finisher/hitCount"] = "2" });
        var dashItem = ProjectDataBake.Plan().FirstOrDefault(i => i.document == dashDoc);
        Require(dashItem != null && dashItem.error == null && dashItem.changes.Any(l => l.Contains("삭제 표시는 굽지 않습니다")),
            "(d) preview says the minion's delete mark stays: " + (dashItem?.error ?? string.Join(" | ", dashItem?.changes ?? new List<string>())));
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { dashDoc }, requireCleanGit: false));
        string dashFolder = Path.Combine(ProjectContentStore.Root, dashDoc);
        Require(dash.finisher.hitCount == 2 && Directory.EnumerateFiles(dashFolder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).SequenceEqual(new[] { "removed.json" }),
            "(d) the removed minion bakes its hit count 2 and keeps only removed.json");
        Require(growth.minionDatas.Contains(dash), "(d) baking leaves the growth list asset as it was");
        ProjectParameterBindings.WithPublished(() => Require(!growth.minionDatas.Contains(dash) && growth.ResolveSavedMinion(dash.name) == dash,
            "(d) the removed minion leaves the published growth list and its save key still resolves (retired)"));
        Debug.Log("[ProjectDataBakeCheck] PASS minions (d) removed original minion");
    }

    // 몬스터 굽기(P3 명세 10장). (b) 패턴 변형 + 적의 참조: 적 문서만 구우면 거부, 함께 구우면 패턴 폴더에 새 에셋을 만들고 그 적의 aiPattern만 바꾼다.
    // (a) 원본 등급 + 몬스터 등록부 가입(MEMBERS 두 목록), (c) 군집 변형: 군집 등록부 가입 + 새 원소. 그 원소의 적은 자기 문서가 없는 mask라
    // 새 원소 안 참조가 일반 플레이·빌드 바인딩(Published)에 드는지도 여기서만 본다. (e) 원본 군집 삭제 표시 + 값: 값은 굽고 removed.json은 남아
    // 군집 등록부에서만 빠진다(아이템 (e)와 같다). (d) 보스 변형 + 맵 생성 설정의 새 층 보스 원소: 맵 문서만 굽기는 거부, 함께 구우면 원소가 새 에셋을 가리킨다.
    private static void Monsters()
    {
        using var fixture = new ProjectDataBakeFixture();
        const string enemies = "Assets/SOData/Enemy/Enemy Minion Data/";
        var lion = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(enemies + "Enemy Small Lion.asset");
        var mask = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(enemies + "Enemy Small Mask.asset");
        var melee = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(enemies + "Monster Doll Melee.asset");
        var minions = AssetDatabase.LoadAssetAtPath<MinionRegistrySO>("Assets/SOData/Registry/Minion Registry.asset");
        var clusterRegistry = AssetDatabase.LoadAssetAtPath<EnemyClusterRegistrySO>("Assets/SOData/Registry/EnemyClusterRegistry.asset");
        var basic = AssetDatabase.LoadAssetAtPath<EnemyClusterSO>("Assets/SOData/Enemy/Enemy Clusters/Basic Enemy Cluster.asset");
        var slime = AssetDatabase.LoadAssetAtPath<EnemyClusterSO>("Assets/SOData/Enemy/Enemy Clusters/Slime Enemy Cluster.asset");
        Require(lion != null && mask != null && lion.aiPattern is DualSplitAIPatternSO && mask.aiPattern == lion.aiPattern, "small lion and small mask share a dual split pattern");
        Require(melee != null && minions != null && clusterRegistry != null && basic != null && melee.tier == EnemyTier.Normal &&
            minions.enemyMinionData.Contains(melee) && !minions.eliteMinionData.Contains(melee), "a normal melee enemy in the minion registry and the Basic cluster");
        const string slimeRow = "96eec536aedb";
        Require(slime != null && clusterRegistry.enemyClusters.Contains(slime) && slime.enemies.Any(r => r.id == slimeRow && r.count == 2), "the Slime cluster with row " + slimeRow + " ×2 in the cluster registry");
        var pattern = lion.aiPattern;
        fixture.Keep(lion, pattern, melee, minions, clusterRegistry, basic, slime);
        const string title = "QA 굽기 패턴";
        string variant = fixture.Variant(pattern, title, new JObject { ["spawnSearchRadius"] = "3" }, autoJoin: false);
        string variantDoc = ProjectDataBakeFixture.Variants + "/" + variant;
        string lionDoc = fixture.Parameters(lion, new JObject { ["aiPattern"] = variant });
        var plan = ProjectDataBake.Plan();
        Require(plan.Any(i => i.document == lionDoc && i.error == null) && plan.Any(i => i.document == variantDoc && i.error == null), "(b) preview lists the enemy and the pattern variant");
        Require(Throws(() => ProjectDataBake.Execute(new[] { lionDoc }, requireCleanGit: false), "함께 고르세요") && lion.aiPattern == pattern,
            "(b) the enemy alone is refused while it points at an unbaked pattern");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { lionDoc, variantDoc }, requireCleanGit: false));
        string path = Path.GetDirectoryName(AssetDatabase.GetAssetPath(pattern)).Replace('\\', '/') + "/" + title + ".asset";
        var baked = AssetDatabase.LoadAssetAtPath<AIPatternSO>(path);
        Require(baked is DualSplitAIPatternSO split && split.spawnSearchRadius == 3f, "(b) " + path + " is a dual split pattern with spawnSearchRadius 3");
        Require(lion.aiPattern == baked && mask.aiPattern == pattern, "(b) the enemy points at the new pattern and the other user keeps the original");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, lionDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, variantDoc)), "(b) baked documents removed");
        Require(!ProjectDataBake.Plan().Any(i => i.document == lionDoc || i.document == variantDoc), "(b) nothing left to bake");
        Debug.Log("[ProjectDataBakeCheck] PASS monsters (b) pattern variant and enemy reference");

        // (a) melee: tier Elite·maxHP 95 + 몬스터 등록부 엘리트 목록 켬·일반 목록 끔
        string minionsGuid = ProjectDataBakeFixture.Guid(minions);
        string meleeDoc = fixture.Parameters(melee, new JObject { ["tier"] = "Elite", ["maxHP"] = "95" });
        fixture.Write(meleeDoc, "MEMBERS/" + minionsGuid + "/eliteMinionData.json", new JObject { ["included"] = true });
        fixture.Write(meleeDoc, "MEMBERS/" + minionsGuid + "/enemyMinionData.json", new JObject { ["included"] = false });
        // (c) Basic의 군집 변형: 군집 후보 켬 + 새 원소(mask 2마리, 순서 3 = 원래 3행 뒤)
        const string clusterTitle = "QA 굽기 군집";
        string row = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        string cluster = fixture.Variant(basic, clusterTitle, new JObject { ["enemies/@" + row + "/enemyData"] = ProjectDataBakeFixture.Guid(mask), ["enemies/@" + row + "/count"] = "2" }, autoJoin: false);
        string clusterDoc = ProjectDataBakeFixture.Variants + "/" + cluster;
        fixture.Write(clusterDoc, "MEMBERS/" + ProjectDataBakeFixture.Guid(clusterRegistry) + "/enemyClusters.json", new JObject { ["included"] = true });
        fixture.Write(clusterDoc, "LISTS/enemies/" + row + ".json", new JObject { ["type"] = nameof(EnemyCount), ["order"] = basic.enemies.Count });
        Require(ProjectParameterBindings.Published().Any(e => e.source == mask), "(c) the published bindings include the enemy a new list element points at (mask has no document)");
        // (e) 원본 군집 Slime: 삭제 표시 + 값 하나(그 행 2 → 3). removed.json만 있는 문서는 미리보기 목록에 없으므로 값을 함께 쓴다
        string slimeDoc = fixture.Write(ProjectDataBakeFixture.Document(slime), "removed.json", new JObject { ["removed"] = true });
        fixture.Parameters(slime, new JObject { ["enemies/@" + slimeRow + "/count"] = "3" });
        plan = ProjectDataBake.Plan();
        var meleeItem = plan.FirstOrDefault(i => i.document == meleeDoc);
        Require(meleeItem != null && meleeItem.error == null && meleeItem.changes.Any(l => l.EndsWith("(tier): Normal → Elite", StringComparison.Ordinal)) &&
            meleeItem.changes.Contains("목록 가입 " + minions.name + "/eliteMinionData: 켬"), "(a) preview shows the tier and the elite membership: " + string.Join(" | ", meleeItem?.changes ?? new List<string>()));
        Require(plan.Any(i => i.document == clusterDoc && i.error == null), "(c) preview lists the cluster variant " + plan.FirstOrDefault(i => i.document == clusterDoc)?.error);
        var slimeItem = plan.FirstOrDefault(i => i.document == slimeDoc);
        Require(slimeItem != null && slimeItem.error == null && slimeItem.changes.Any(l => l.Contains("삭제 표시는 굽지 않습니다")),
            "(e) preview says the cluster's delete mark stays: " + (slimeItem?.error ?? string.Join(" | ", slimeItem?.changes ?? new List<string>())));
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { meleeDoc, clusterDoc, slimeDoc }, requireCleanGit: false));
        Require(melee.tier == EnemyTier.Elite && melee.maxHP == 95f && File.ReadAllText(AssetDatabase.GetAssetPath(melee)).Contains("maxHP: 95"), "(a) tier Elite and maxHP 95 written to the .asset");
        Require(minions.eliteMinionData.Contains(melee) && !minions.enemyMinionData.Contains(melee), "(a) melee joined eliteMinionData and left enemyMinionData");
        string clusterPath = Path.GetDirectoryName(AssetDatabase.GetAssetPath(basic)).Replace('\\', '/') + "/" + clusterTitle + ".asset";
        var bakedCluster = AssetDatabase.LoadAssetAtPath<EnemyClusterSO>(clusterPath);
        Require(bakedCluster != null && bakedCluster.clusterName == clusterTitle && clusterRegistry.enemyClusters.Contains(bakedCluster), "(c) " + clusterPath + " is named and joined the cluster registry");
        Require(bakedCluster.enemies.Count == basic.enemies.Count + 1 && bakedCluster.enemies.Last() is var added && added.id == row && added.enemyData == mask && added.count == 2 &&
            basic.enemies.All(r => bakedCluster.enemies.Any(b => b.id == r.id && b.enemyData == r.enemyData && b.count == r.count)), "(c) the new row " + row + "/mask/2 follows Basic's rows");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, meleeDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, clusterDoc)), "(a)(c) baked documents removed");
        string slimeFolder = Path.Combine(ProjectContentStore.Root, slimeDoc);
        Require(Directory.EnumerateFiles(slimeFolder, "*", SearchOption.AllDirectories).Select(Path.GetFileName).SequenceEqual(new[] { "removed.json" }) &&
            slime.enemies.Single(r => r.id == slimeRow).count == 3, "(e) the removed cluster bakes its row count 3 and keeps only removed.json");
        Require(!ProjectDataBake.Plan().Any(i => i.document == meleeDoc || i.document == clusterDoc || i.document == slimeDoc), "(a)(c)(e) nothing left to bake");
        ProjectParameterBindings.WithPublished(() => Require(!clusterRegistry.enemyClusters.Contains(slime), "(e) the removed cluster leaves the published cluster registry"));
        Debug.Log("[ProjectDataBakeCheck] PASS monsters (a) tier and elite membership, (c) cluster variant with a new row and published reference, (e) removed cluster");

        // (d) 보스 변형 + 층 보스: 맵 생성 설정 문서의 새 floorBosses 원소(7층)가 굽지 않은 보스 변형을 가리키면 그 문서만 굽기는 거부하고,
        // 함께 구우면 새 보스 에셋과 그 에셋을 가리키는 원소가 들어간다. 원래 3층 원소는 그대로다.
        var boss = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(enemies + "Boss/Bone Master Data.asset");
        var map = AssetDatabase.LoadAssetAtPath<MapGenerationDataSO>("Assets/SOData/Map/MapGenerationData.asset");
        var third = map != null ? map.floorBosses.SingleOrDefault(b => b != null && b.floor == 3) : null;
        Require(boss != null && boss.tier == EnemyTier.Boss && third != null && third.boss == boss && map.GetBossForFloor(7) == null, "the bone master is the floor 3 boss and floor 7 has none");
        string thirdId = third.id;
        fixture.Keep(map);
        const string bossTitle = "QA 굽기 보스";
        string bossVariant = fixture.Variant(boss, bossTitle, autoJoin: false);
        string bossDoc = ProjectDataBakeFixture.Variants + "/" + bossVariant;
        string bossRow = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        string mapDoc = fixture.Parameters(map, new JObject { ["floorBosses/@" + bossRow + "/floor"] = "7", ["floorBosses/@" + bossRow + "/boss"] = bossVariant });
        fixture.Write(mapDoc, "LISTS/floorBosses/" + bossRow + ".json", new JObject { ["type"] = typeof(MapGenerationDataSO.FloorBossEntry).FullName, ["order"] = map.floorBosses.Count });
        plan = ProjectDataBake.Plan();
        Require(plan.Any(i => i.document == mapDoc && i.error == null) && plan.Any(i => i.document == bossDoc && i.error == null),
            "(d) preview lists the map document and the boss variant " + plan.FirstOrDefault(i => i.document == mapDoc)?.error);
        Require(Throws(() => ProjectDataBake.Execute(new[] { mapDoc }, requireCleanGit: false), "함께 고르세요") && map.GetBossForFloor(7) == null,
            "(d) the map document alone is refused while its floor boss is an unbaked variant");
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(new[] { mapDoc, bossDoc }, requireCleanGit: false));
        string bossPath = Path.GetDirectoryName(AssetDatabase.GetAssetPath(boss)).Replace('\\', '/') + "/" + bossTitle + ".asset";
        var bakedBoss = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(bossPath);
        Require(bakedBoss != null && bakedBoss.minionName == bossTitle && bakedBoss.tier == EnemyTier.Boss, "(d) " + bossPath + " is the named boss copy");
        Require(map.floorBosses.Any(b => b.id == bossRow && b.floor == 7 && b.boss == bakedBoss) && map.GetBossForFloor(7) == bakedBoss, "(d) the floor 7 element " + bossRow + " points at the baked boss");
        Require(map.floorBosses.Any(b => b.id == thirdId && b.floor == 3 && b.boss == boss) && map.GetBossForFloor(3) == boss, "(d) the original floor 3 element is kept");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, mapDoc)) && !Directory.Exists(Path.Combine(ProjectContentStore.Root, bossDoc)), "(d) baked documents removed");
        Require(!ProjectDataBake.Plan().Any(i => i.document == mapDoc || i.document == bossDoc), "(d) nothing left to bake");
        Debug.Log("[ProjectDataBakeCheck] PASS monsters (d) boss variant and a new floor boss element");
    }

    // 구조 문서 굽기: (a) 원본의 LISTS 새 원소·원소 삭제·MEMBERS 끔, (b)(c) autoJoin:false 변형의 가입, (d) 삭제 표시 변형은 고를 수 없음,
    // (e) 삭제 표시 원본은 값만 굽고 removed.json이 남아 세이브 해석만 된다. R16 가드(구조를 굽는 원본의 변형은 함께)도 본다.
    private static void Structure()
    {
        using var fixture = new ProjectDataBakeFixture();
        var growth = AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>("Assets/SOData/Registry/Growth Reward Registry.asset");
        var shop = AssetDatabase.LoadAssetAtPath<ShopRegistrySO>("Assets/SOData/Registry/Shop Registry.asset");
        var picks = growth.items.Where(i => i != null && i != growth.startingItem && shop.itemPool.Contains(i)).Distinct().ToList();
        var a = picks.FirstOrDefault(i => i.effects.Count > 0 && !string.IsNullOrEmpty(i.effects[0].id));
        Require(a != null, "an item with a keyed effect");
        picks.Remove(a);
        Require(picks.Count >= 2, "two more shop items");
        ItemSO b = picks[0], c = picks[1];
        fixture.Keep(growth, shop, a, b, c);
        string shopGuid = ProjectDataBakeFixture.Guid(shop);
        JObject Removed() => new JObject { ["removed"] = true };

        // (a) 새 효과 하나(값은 parameters), 첫 원래 효과 삭제, 상점 진열 끔
        int effects = a.effects.Count;
        string gone = a.effects[0].id, added = System.Guid.NewGuid().ToString("N").Substring(0, 12);
        string docA = ProjectDataBakeFixture.Document(a);
        fixture.Write(docA, "LISTS/effects/" + added + ".json", new JObject { ["type"] = nameof(ItemRoomEntryShieldEffect), ["order"] = effects });
        fixture.Write(docA, "LISTS/effects/" + gone + ".json", Removed());
        fixture.Write(docA, "MEMBERS/" + shopGuid + "/itemPool.json", new JObject { ["included"] = false });
        fixture.Parameters(a, new JObject { ["effects/@" + added + "/amount"] = "9" });
        string inherit = fixture.Variant(a, "QA 구조 물려받음");                         // 옛 정의(autoJoin 없음): A와 함께 구워야 한다
        string dropped = fixture.Variant(a, "QA 구조 삭제한 새 아이템", autoJoin: false); // (d)
        fixture.Write(ProjectDataBakeFixture.Variants + "/" + dropped, "removed.json", Removed());
        // (b)(c) autoJoin:false 변형: 상점 켬 / 가입 파일 없음
        string joined = fixture.Variant(b, "QA 구조 상점 켬", autoJoin: false);
        fixture.Write(ProjectDataBakeFixture.Variants + "/" + joined, "MEMBERS/" + shopGuid + "/itemPool.json", new JObject { ["included"] = true });
        string saveOnly = fixture.Variant(b, "QA 구조 세이브만", autoJoin: false);
        // (e) 삭제 표시 원본 + 값
        int rawC = c.maxStack;
        string docC = fixture.Write(ProjectDataBakeFixture.Document(c), "removed.json", Removed());
        fixture.Parameters(c, new JObject { ["maxStack"] = (rawC + 3).ToString() });
        string Doc(string id) => ProjectDataBakeFixture.Variants + "/" + id;

        var plan = ProjectDataBake.Plan();
        var itemA = plan.FirstOrDefault(i => i.document == docA);
        Require(itemA != null && itemA.error == null, "preview lists the structured original " + itemA?.error);
        Require(itemA.changes.Any(l => l.Contains("추가 1개")) && itemA.changes.Any(l => l.EndsWith("삭제 " + gone)) &&
            itemA.changes.Any(l => l == "목록 가입 " + shop.name + "/itemPool: 끔") && itemA.changes.Any(l => l.Contains("(effects/@" + added + "/amount)")),
            "preview shows the added effect, its value, the removed effect and the membership");
        Require(itemA.changes.Any(l => l.Contains("QA 구조 삭제한 새 아이템") && l.Contains("물려받습니다")), "preview warns about the removed variant that inherits");
        var itemDropped = plan.FirstOrDefault(i => i.document == Doc(dropped));
        Require(itemDropped != null && !itemDropped.selected && itemDropped.error?.Contains("삭제 표시") == true, "(d) a removed variant cannot be selected");
        Require(plan.FirstOrDefault(i => i.document == docC)?.changes.Any(l => l.Contains("삭제 표시는 굽지 않습니다")) == true, "removed original says the mark stays");
        Require(Throws(() => ProjectDataBake.Execute(new[] { docA }, requireCleanGit: false), "함께 고르세요") && a.effects.Count == effects,
            "structure of an original is not baked without its variants");
        Require(Throws(() => ProjectDataBake.Execute(new[] { Doc(dropped) }, requireCleanGit: false), "오류가 있는 문서"), "(d) a removed variant is refused");

        string[] chosen = { docA, Doc(inherit), Doc(joined), Doc(saveOnly), docC };
        Debug.Log("[ProjectDataBakeCheck] " + ProjectDataBake.Execute(chosen, requireCleanGit: false));
        Require(a.effects.Count == effects && a.effects.Last() is ItemRoomEntryShieldEffect shield && shield.id == added && shield.amount == 9f &&
            a.effects.All(e => e.id != gone), "(a) effects written to the .asset");
        Require(!shop.itemPool.Contains(a) && growth.items.Contains(a), "(a) shop membership off written to the registry");
        Require(!Directory.Exists(Path.Combine(ProjectContentStore.Root, docA)) ||
            !Directory.EnumerateFiles(Path.Combine(ProjectContentStore.Root, docA), "*", SearchOption.AllDirectories).Any(), "(a) structure files removed");
        ItemSO Baked(string title) => growth.items.FirstOrDefault(i => i != null && i.itemName == title && AssetDatabase.Contains(i));
        ItemSO j = Baked("QA 구조 상점 켬"), s = Baked("QA 구조 세이브만"), inherited = Baked("QA 구조 물려받음");
        Require(j != null && shop.itemPool.Contains(j), "(b) autoJoin:false with shop membership joins both lists");
        Require(s != null && !shop.itemPool.Contains(s), "(c) autoJoin:false without membership joins the save list only");
        Require(inherited != null && shop.itemPool.Contains(inherited), "old definition follows its original's lists");
        Require(string.CompareOrdinal(joined, saveOnly) < 0 == growth.items.IndexOf(j) < growth.items.IndexOf(s), "new entries appended in entry id order");
        Require(Directory.Exists(Path.Combine(ProjectContentStore.Root, Doc(dropped))), "removed variant stays in DATA");
        string folderC = Path.Combine(ProjectContentStore.Root, docC);
        Require(c.maxStack == rawC + 3 && Directory.EnumerateFiles(folderC, "*", SearchOption.AllDirectories).Select(Path.GetFileName).SequenceEqual(new[] { "removed.json" }),
            "(e) removed original bakes its values and keeps only removed.json");
        ProjectParameterBindings.WithPublished(() =>
            Require(!growth.items.Contains(c) && growth.ResolveSavedItem(c.name) == c, "(e) removed original still resolves its save key"));
    }

    // 커밋하지 않은 DATA 변경이 있으면 막고, 커밋하면 연다.
    private static void GitGuard()
    {
        string repo = Path.Combine(Path.GetTempPath(), "NecromanderBakeGuard-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(Path.Combine(repo, "DATA"));
        try
        {
            Git(repo, "init -q");
            Require(ProjectDataBake.GitBlocker(repo) == null, "empty DATA is not blocked");
            File.WriteAllText(Path.Combine(repo, "DATA", "a.json"), "{}\n");
            Require(ProjectDataBake.GitBlocker(repo)?.Contains("커밋하지 않은") == true, "uncommitted DATA blocks the bake");
            Git(repo, "add -A");
            Git(repo, "-c user.name=qa -c user.email=qa@example.invalid commit -q -m qa");
            Require(ProjectDataBake.GitBlocker(repo) == null, "committed DATA is not blocked");
            // 영구 삭제(D12): Git에 한 번도 올리지 않은 새 콘텐츠 폴더만 지울 수 있다.
            string id = System.Guid.NewGuid().ToString("N");
            string variant = Path.Combine(repo, "DATA", "CATALOG", "VARIANTS", id);
            Require(ProjectDataBake.PurgeBlocker(id, repo) != null, "a missing new content folder is not purged");
            Directory.CreateDirectory(Path.Combine(variant, "LISTS", "effects"));
            File.WriteAllText(Path.Combine(variant, "definition.json"), "{}\n");
            File.WriteAllText(Path.Combine(variant, "LISTS", "effects", "0123456789ab.json"), "{}\n");
            Require(ProjectDataBake.PurgeBlocker(id, repo) == null, "untracked new content can be purged");
            Git(repo, "add -A");
            Git(repo, "-c user.name=qa -c user.email=qa@example.invalid commit -q -m qa2");
            Require(ProjectDataBake.PurgeBlocker(id, repo)?.Contains("삭제 표시만") == true, "committed new content is only marked removed");
            File.WriteAllText(Path.Combine(variant, "removed.json"), "{}\n");
            Require(ProjectDataBake.PurgeBlocker(id, repo)?.Contains("삭제 표시만") == true, "new files beside committed ones do not unlock purge");
        }
        finally
        {
            foreach (var f in new DirectoryInfo(repo).GetFiles("*", SearchOption.AllDirectories)) f.Attributes = FileAttributes.Normal;
            Directory.Delete(repo, true);
        }
    }
    private static void Git(string directory, string arguments)
    {
        using var git = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true });
        string error = git.StandardError.ReadToEnd();
        git.WaitForExit();
        Require(git.ExitCode == 0, "git " + arguments + ": " + error);
    }
    private static bool Throws(Action action, string message)
    {
        try { action(); return false; }
        catch (Exception e)
        {
            if (!e.Message.Contains(message)) Debug.LogWarning("[ProjectDataBakeCheck] expected '" + message + "' but got: " + e.Message);
            return e.Message.Contains(message);
        }
    }
    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("[ProjectDataBakeCheck] " + what);
    }
}
