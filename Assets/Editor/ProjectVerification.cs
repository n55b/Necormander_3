using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ProjectVerification
{
    private const string WindowsProfile = "Assets/Settings/Build Profiles/New Windows Profile.asset";
    internal const string Output = "Logs/Verification";

    private static readonly HashSet<string> SerializedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".unity", ".prefab", ".asset", ".controller", ".overrideController", ".anim", ".playable"
    };

    private static readonly Regex ExternalReference = new(
        @"\{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: \d+\}", RegexOptions.Compiled);
    private static readonly Regex EventMethod = new(
        @"^\s*(?:m_MethodName|functionName): ([^\r\n]+)", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex ManagedType = new(
        @"^\s*type: \{class: .+, ns: .*, asm: .+\}", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex Lookup = new(
        @"\b(?:Resources\.Load\w*|Addressables\.\w+|PlayerPrefs\.\w+|Application\.persistentDataPath)\b",
        RegexOptions.Compiled);
    // 가짜 null: 에디터에서 없는 컴포넌트의 GetComponent는 '없음' 객체를 돌려줘 ??·?.가 걸러내지 못하고, 빌드에서는 진짜 null이라 동작이 갈린다.
    // GetComponentInParent/InChildren은 진짜 null을 돌려주므로 대상이 아니다.
    private static readonly Regex FakeNullLookup = new(@"GetComponent<[\w.]+>\(\)\s*(\?\?|\?\.)", RegexOptions.Compiled);
    private static readonly Regex FakeNullLineEnd = new(@"GetComponent<[\w.]+>\(\)\s*$", RegexOptions.Compiled);
    // 파일별로 이미 있던 가짜 null 자리 수(2026-12-06, 59곳). 이 수를 넘는 새 자리만 실패로 본다.
    // ponytail: 줄 번호가 아니라 개수로 묶은 래칫이라 한 파일 안에서 고친 자리와 새 자리가 맞바뀌면 못 잡는다. X10(Phase 1 wave 3)이 자리를 고치면 그 파일 줄을 줄이거나 지운다.
    private static readonly Dictionary<string, int> KnownFakeNull = new(StringComparer.Ordinal)
    {
        ["Assets/Editor/Art/ArtistSourceSync.cs"] = 2,
        ["Assets/Editor/Feedback/FeedbackSetup.cs"] = 1,
        ["Assets/Editor/Map/DungeonLayoutCheck.cs"] = 1,
        ["Assets/Editor/UI/PresentationRegressionCheck.cs"] = 2,
        ["Assets/Scripts/Combat/BaseHitBox.cs"] = 3,
        ["Assets/Scripts/Combat/Projectile.cs"] = 1,
        ["Assets/Scripts/Entities/CharacterHealth.cs"] = 2,
        ["Assets/Scripts/Entities/CharacterStatus.cs"] = 2,
        ["Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs"] = 1,
        ["Assets/Scripts/Entities/Minion/MinionSkillCaster.cs"] = 1,
        ["Assets/Scripts/Entities/Minion/SummonFieldAgent.cs"] = 1,
        ["Assets/Scripts/NPC/VillageDebugLoadout.cs"] = 1,
        ["Assets/Scripts/Player/PlayerController.Input.cs"] = 3,
        ["Assets/Scripts/Player/PlayerSkillController.cs"] = 2,
        ["Assets/Scripts/Rendering/PixelRenderBenchmark.cs"] = 1,
        ["Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs"] = 1,
        ["Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs"] = 3,
        ["Assets/Scripts/SOData/Define/Skill/ConcreteSkills/MinionActionSkillSO.cs"] = 2,
        ["Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs"] = 4,
        ["Assets/Scripts/Systems/Growth/ActiveAugment.cs"] = 1,
        ["Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs"] = 1,
        ["Assets/Scripts/Systems/Growth/ItemReactionDriver.cs"] = 2,
        ["Assets/Scripts/Systems/MapGeneration/BossRoomEvent.cs"] = 1,
        ["Assets/Scripts/Systems/MapGeneration/DoorController.cs"] = 2,
        ["Assets/Scripts/Systems/MapGeneration/EliteRoomEvent.cs"] = 1,
        ["Assets/Scripts/Systems/MapGeneration/MapGenerator.cs"] = 3,
        ["Assets/Scripts/Systems/MapGeneration/RoomInstance.cs"] = 1,
        ["Assets/Scripts/UI/State/HudMotionElement.cs"] = 1,
        ["Assets/Scripts/UI/State/PlayerStateUI.cs"] = 1,
        ["Assets/Scripts/World/AmbientBirdFlock.cs"] = 1,
        ["Assets/Scripts/World/GroundItem.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Preview/WorkshopPreview.Exits.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Preview/WorkshopPreview.Passage.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Window/RoomWorkshopWindow.Rooms.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Window/WorkshopEquipmentCheck.cs"] = 2,
        ["Assets/Scripts/World/Workshop/Window/WorkshopItemCheck.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Window/WorkshopMinionCheck.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Window/WorkshopMonsterCheck.cs"] = 1,
        ["Assets/Scripts/World/Workshop/Window/WorkshopPresentationCheck.cs"] = 1,
    };
    // 직렬화 객체 하나(--- 머리줄 다음)의 최상위 칸. 같은 키가 두 번이면 어느 값이 읽힐지 로더에 달리고 다음 저장 때 한쪽이 사라진다.
    private static readonly Regex TopLevelKey = new(@"^  (\w+):", RegexOptions.Compiled);
    // 프리팹·모델 인스턴스의 m_SourcePrefab이 가리키는 프리팹 에셋 자체의 local ID. LoadAllAssetsAtPath에는 나오지 않는다.
    private const long PrefabAssetLocalId = 100100000;

    [Serializable]
    private sealed class Inventory
    {
        public string editorVersion;
        public string windowsBuildProfile;
        public string[] windowsDefines;
        public string[] enabledScenes;
        public string[] files;
        public string[] objectReferences;
        public string[] missingGuids;
        public string[] eventMethods;
        public string[] managedTypes;
        public string[] runtimeLookups;
        // 대상 에셋에 없는 하위 객체(fileID)를 가리키는 참조: path | guid | fileID | target. .aseprite 재가져오기로 스프라이트 fileID가 끊긴 경우가 여기 걸린다.
        public string[] brokenSubAssets;
    }

    public static void CaptureAssets()
    {
        var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(WindowsProfile);
        if (profile == null) throw new FileNotFoundException(WindowsProfile);
        foreach (var scene in EditorBuildSettings.scenes)
            if (!File.Exists(scene.path))
                throw new FileNotFoundException("A scene in Build Settings no longer exists.", scene.path);

        var references = new SortedSet<string>(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var methods = new SortedSet<string>(StringComparer.Ordinal);
        var managed = new SortedSet<string>(StringComparer.Ordinal);
        var lookups = new SortedSet<string>(StringComparer.Ordinal);
        var fakeNull = new List<string>();
        var duplicateKeys = new List<string>();
        var subAssetUsers = new List<(string path, string guid, long fileId)>();
        var paths = AssetDatabase.GetAllAssetPaths()
            .Where(IsGameAsset)
            .Where(File.Exists)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string path in paths)
        {
            string extension = Path.GetExtension(path);
            if (extension == ".cs")
            {
                int number = 0;
                bool previousEndsWithLookup = false;
                foreach (string line in File.ReadLines(path))
                {
                    number++;
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
                    if (Lookup.IsMatch(line)) lookups.Add(path + " | " + trimmed);
                    // 여러 줄 식: 앞 줄이 GetComponent<T>()로 끝나고 이 줄이 ??·?.로 시작한다.
                    if (FakeNullLookup.IsMatch(line) ||
                        previousEndsWithLookup && (trimmed.StartsWith("??", StringComparison.Ordinal) || trimmed.StartsWith("?.", StringComparison.Ordinal)))
                        fakeNull.Add(path + ":" + number);
                    previousEndsWithLookup = FakeNullLineEnd.IsMatch(line);
                }
                continue;
            }
            if (!SerializedExtensions.Contains(extension)) continue;
            using var reader = File.OpenText(path);
            if (reader.ReadLine() != "%YAML 1.1") continue;
            string yaml = reader.ReadToEnd();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            using (var lines = new StringReader(yaml))
                for (string line; (line = lines.ReadLine()) != null;)
                {
                    if (line.StartsWith("--- ", StringComparison.Ordinal)) { keys.Clear(); continue; }
                    var key = TopLevelKey.Match(line);
                    if (key.Success && !keys.Add(key.Groups[1].Value)) duplicateKeys.Add(path + " | " + key.Groups[1].Value);
                }
            foreach (Match match in ExternalReference.Matches(yaml))
            {
                string guid = match.Groups[2].Value;
                if (guid.StartsWith("0000000000000000", StringComparison.Ordinal)) continue;
                if (!resolved.TryGetValue(guid, out string target))
                {
                    target = AssetDatabase.GUIDToAssetPath(guid);
                    resolved.Add(guid, target);
                }
                references.Add(path + " | " + guid + " | " + match.Groups[1].Value + " | " + target);
                if (string.IsNullOrEmpty(target)) missing.Add(path + " | " + guid);
                // 프리팹 인스턴스의 덮어쓰기 대상(m_Modifications의 target:)은 원본 프리팹에서 지운 객체를 가리킨 채 남을 수 있고 Unity가 무시한다(쓰지 않는 덮어쓰기).
                // 값 쪽(objectReference: 등)은 그대로 본다.
                else if (!IsOverrideTarget(yaml, match.Index) && !IsPrefabBookkeeping(yaml, match.Index) && long.TryParse(match.Groups[1].Value, out long fileId) && fileId != 0 &&
                    !target.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) && !AssetDatabase.IsValidFolder(target))
                    subAssetUsers.Add((path, guid, fileId));
            }
            foreach (Match match in EventMethod.Matches(yaml))
                methods.Add(path + " | " + match.Groups[1].Value.Trim());
            foreach (Match match in ManagedType.Matches(yaml))
                managed.Add(path + " | " + match.Value.Trim());
        }

        foreach (string path in AssetDatabase.FindAssets("t:AnimationClip").Select(AssetDatabase.GUIDToAssetPath).Distinct().Where(IsGameAsset))
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                foreach (var callback in AnimationUtility.GetAnimationEvents(clip))
                    methods.Add(FormattableString.Invariant($"{path} | {clip.name} | {callback.time:R} | {callback.functionName}"));

        // 대상 에셋마다 한 번만 열어 유효한 local ID를 모은다(약 1,400개). 시간은 로그로 남긴다.
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var broken = new SortedSet<string>(StringComparer.Ordinal);
        var validIds = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        foreach (var (user, guid, fileId) in subAssetUsers)
        {
            string target = resolved[guid];
            if (!validIds.TryGetValue(guid, out var ids))
            {
                ids = new HashSet<long>();
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(target))
                    if (asset != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long id)) ids.Add(id);
                if (AssetDatabase.GetMainAssetTypeAtPath(target) == typeof(GameObject)) ids.Add(PrefabAssetLocalId);
                validIds.Add(guid, ids);
            }
            if (!ids.Contains(fileId)) broken.Add(user + " | " + guid + " | " + fileId + " | " + target);
        }
        timer.Stop();
        Debug.Log($"[ProjectVerification] Sub-asset references: {subAssetUsers.Count} checked in {validIds.Count} targets, {broken.Count} broken, {timer.ElapsedMilliseconds} ms.");

        Directory.CreateDirectory(Output);
        var inventory = new Inventory
        {
            editorVersion = Application.unityVersion,
            windowsBuildProfile = WindowsProfile,
            windowsDefines = profile.scriptingDefines,
            enabledScenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            files = paths.Select(path => AssetDatabase.AssetPathToGUID(path) + " | " + path).ToArray(),
            objectReferences = references.ToArray(),
            missingGuids = missing.ToArray(),
            eventMethods = methods.ToArray(),
            managedTypes = managed.ToArray(),
            runtimeLookups = lookups.ToArray(),
            brokenSubAssets = broken.ToArray()
        };
        File.WriteAllText(Path.Combine(Output, "asset-inventory.json"), JsonUtility.ToJson(inventory, true));
        Debug.Log($"[ProjectVerification] {paths.Length} assets, {references.Count} object references, {missing.Count} unresolved GUIDs.");

        // 문제 종류를 모두 모아 한 번에 던진다. 하나가 먼저 던지면 나머지 목록이 로그에 남지 않는다.
        var problems = new List<string>();
        string[] executableExtensions = { ".cs", ".dll", ".asmdef", ".asmref", ".shader", ".shadergraph", ".compute" };
        if (paths.Any(path => path.Contains("/Legacy/", StringComparison.OrdinalIgnoreCase) &&
                executableExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)))
            problems.Add("An executable asset is inside an Assets/…/Legacy folder.");
        var newFakeNull = fakeNull.GroupBy(site => site.Substring(0, site.LastIndexOf(':')))
            .Where(file => file.Count() > KnownFakeNull.GetValueOrDefault(file.Key)).SelectMany(file => file).ToList();
        if (newFakeNull.Count > 0)
            problems.Add($"GetComponent<T>() followed by ?? or ?. in more files or places than KnownFakeNull allows ({newFakeNull.Count} sites listed). Use TryGetComponent or an explicit == null check:\n" + string.Join("\n", newFakeNull));
        Debug.Log($"[ProjectVerification] Fake-null sites: {fakeNull.Count} (known ceiling {KnownFakeNull.Values.Sum()}).");
        if (duplicateKeys.Count > 0)
            problems.Add($"Duplicate serialized keys ({duplicateKeys.Count}):\n" + string.Join("\n", duplicateKeys));
        // 정당한 예외만 'path | guid | fileID' 앞부분으로 더한다(2026-12-06 첫 실행: unresolved GUID 0, 끊긴 하위 에셋 25 중 아래 묶음만 남김).
        string[] allowedBroken =
        {
            // 빌드 밖 설계 씬 MapDesign.unity와 그 씬만 쓰는 옛 0820 타일. 원본 PNG를 다시 자르며 Field_Tilemap_16px_0820_* 스프라이트 이름이 사라졌다.
            // 다시 연결할지 씬·타일을 지울지는 아트 결정이라 여기서 고치지 않는다.
            "Assets/Resources/Sprites/Tile/Field_Tilemap/Field_Tilemap_16px_0820_",
            "Assets/Resources/Sprites/Tile/Field_Tilemap/WallWaterTile_Center_0.asset | ",
            "Assets/Scenes/MapDesign.unity | 04030aa565f7030428cf18dc523d4981 | ",
        };
        var unexpectedBroken = broken.Where(b => !allowedBroken.Any(b.StartsWith)).ToArray();
        if (missing.Count + unexpectedBroken.Length > 0)
            problems.Add($"Broken references ({missing.Count} unresolved GUIDs, {unexpectedBroken.Length} missing sub-assets):\n" +
                string.Join("\n", missing.Concat(unexpectedBroken)));
        if (problems.Count > 0) throw new InvalidDataException(string.Join("\n\n", problems));
    }

    public static void CheckWorldAssets()
    {
        const string trapPath = "Assets/Prefabs/Traps/TrapArrow.prefab";
        var trap = AssetDatabase.LoadAssetAtPath<GameObject>(trapPath) ?? throw new InvalidDataException(trapPath);
        var renderer = trap.GetComponentInChildren<SpriteRenderer>(true) ?? throw new InvalidDataException(trapPath + " has no SpriteRenderer.");
        var controller = (trap.GetComponentInChildren<Animator>(true) ?? throw new InvalidDataException(trapPath + " has no Animator.")).runtimeAnimatorController
            ?? throw new InvalidDataException(trapPath + " has no animator controller.");
        if (renderer.sprite == null) throw new InvalidDataException("Arrow trap has no resting sprite.");
        foreach (var state in new[] { "On", "Off" })
        {
            var clip = controller.animationClips.Single(c => c.name == "ArrowTrap_Clip_" + state);
            var curve = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single(b => b.propertyName == "m_Sprite");
            var frames = AnimationUtility.GetObjectReferenceCurve(clip, curve);
            if (frames.Length != 3 || frames.Any(f => !(f.value is Sprite)) || frames.Select(f => f.value).Distinct().Count() != 3)
                throw new InvalidDataException("Arrow trap has missing frames in " + clip.name);
        }
        RoomPrefabCheck.Run();
        RoomTilemapCheck.Run();
        MapColliderCheck.Run();
        PortalColliderSmokeTest.Run();
        DebugStartFloorCheck.Run();
        WorldSortingCheck.Run();
        MiniMapCheck.Run();
        HudLayoutChecks.Validate();
    }

    public static void BuildWindows()
    {
        CheckReleaseConfig();
        var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(WindowsProfile);
        if (profile == null) throw new FileNotFoundException(WindowsProfile);
        var result = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
        {
            buildProfile = profile,
            locationPathName = Path.GetFullPath("Builds/Verification/Necromander.exe")
        });
        if (result == null || result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("The Windows profile build failed.");
        // 배포판에 원본 TTF(제작판 입력용)와 퇴역한 DOTween이 다시 들어오지 않았는지 빌드 보고서로 본다. 카탈로그를 다시 구우면 조용히 돌아올 수 있다.
        var forbidden = result.packedAssets.SelectMany(p => p.contents).Select(c => c.sourceAssetPath)
            .Concat(result.GetFiles().Select(f => f.path))
            .Where(p => !string.IsNullOrEmpty(p))
            .Select(p => p.Replace('\\', '/'))
            .Where(p => Regex.IsMatch(p, @"/Galmuri[^/]*\.ttf$", RegexOptions.IgnoreCase) ||
                p.IndexOf("DOTween", StringComparison.OrdinalIgnoreCase) >= 0 || p.IndexOf("Demigiant", StringComparison.OrdinalIgnoreCase) >= 0)
            .Distinct().OrderBy(p => p, StringComparer.Ordinal).ToArray();
        if (forbidden.Length > 0)
            throw new InvalidOperationException("The release build contains authoring-only or retired files:\n" + string.Join("\n", forbidden));
        Debug.Log($"[ProjectVerification] Windows build passed ({result.summary.totalSize} bytes).");
    }

    /// <summary>
    /// 배포·제작판·벤치 정의 조합으로 플레이어 스크립트(Assets/Editor 제외)를 컴파일한다.
    /// 에디터는 UNITY_EDITOR로만 컴파일되므로 #if 경계가 깨진 코드는 요청 빌드 때에야 드러난다. 그 전에 Baseline에서 잡는다.
    /// </summary>
    public static void CompilePlayerScripts()
    {
        var shipping = AssetDatabase.LoadAssetAtPath<BuildProfile>(WindowsProfile) ?? throw new FileNotFoundException(WindowsProfile);
        // 제작판 빌드(WorkshopBuild.BuildWindows)가 쓰는 프로필 그대로의 정의.
        var workshop = (AssetDatabase.LoadAssetAtPath<BuildProfile>(WorkshopBuild.WorkshopProfilePath)
            ?? throw new FileNotFoundException(WorkshopBuild.WorkshopProfilePath)).scriptingDefines;
        var sets = new (string name, string[] defines)[]
        {
            ("shipping", shipping.scriptingDefines),
            ("workshop", workshop),
            ("bench", new[] { "NECRO_RENDER_BENCH", "PIXEL_GPU_TIMER" }),
        };
        string common = PlayerSettings.GetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.Standalone);
        foreach (var (name, defines) in sets)
        {
            Debug.Log($"[ProjectVerification] Compiling player scripts '{name}': extra [{string.Join(";", defines)}], player settings [{common}].");
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
            {
                target = BuildTarget.StandaloneWindows64,
                group = BuildTargetGroup.Standalone,
                extraScriptingDefines = defines
            }, "Temp/PlayerScripts/" + name);
            if (result.assemblies == null || !result.assemblies.Contains("Assembly-CSharp.dll"))
                throw new InvalidOperationException($"Player scripts failed to compile for the '{name}' define set [{string.Join(";", defines)}]. See the compiler errors above.");
        }
        Debug.Log("[ProjectVerification] Player scripts PASS: shipping, workshop and bench define sets.");
    }

    /// <summary>
    /// 배포 빌드 전에 디버그·테스트 값이 꺼져 있는지 본다. 프리팹과, 씬 덮어쓰기까지 적용된 빌드 씬의 실제 컴포넌트를 읽는다.
    /// 개발 중에는 켜 둘 수 있도록 빌드 때만 부른다.
    /// </summary>
    internal static void CheckReleaseConfig()
    {
        var problems = new List<string>();
        void Inspect(string source, GameObject root)
        {
            foreach (var game in root.GetComponentsInChildren<GameManager>(true))
            {
                if (game.debugStartFloor != 0) problems.Add($"{source}: GameManager.debugStartFloor = {game.debugStartFloor}");
                if (game.debugEliteArena) problems.Add($"{source}: GameManager.debugEliteArena");
                if (game.testMode_UnlimitedShopEnhancements) problems.Add($"{source}: GameManager.testMode_UnlimitedShopEnhancements");
                if (game.testMode_DisableAutoBattle) problems.Add($"{source}: GameManager.testMode_DisableAutoBattle");
            }
            foreach (var inventory in root.GetComponentsInChildren<InventoryManager>(true))
                if (new SerializedObject(inventory).FindProperty("useDebugStartingInventory").boolValue)
                    problems.Add($"{source}: InventoryManager.useDebugStartingInventory");
            foreach (var menu in root.GetComponentsInChildren<MainMenuManager>(true))
                if (new SerializedObject(menu).FindProperty("debugForceTutorial").boolValue)
                    problems.Add($"{source}: MainMenuManager.debugForceTutorial");
        }

        const string gameManager = "Assets/Prefabs/GameManager.prefab";
        Inspect(gameManager, AssetDatabase.LoadAssetAtPath<GameObject>(gameManager));
        foreach (var entry in EditorBuildSettings.scenes.Where(scene => scene.enabled))
        {
            var scene = EditorSceneManager.OpenPreviewScene(entry.path);
            try { foreach (var root in scene.GetRootGameObjects()) Inspect(entry.path, root); }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        if (problems.Count > 0)
            throw new InvalidOperationException("Release configuration still has debug values:\n" + string.Join("\n", problems));
        Debug.Log("[ProjectVerification] Release configuration PASS: debug start floor, arena, shop and starting-inventory flags are off.");
    }

    private static bool IsOverrideTarget(string yaml, int index) =>
        index >= 8 && string.CompareOrdinal(yaml, index - 8, "target: ", 0, 8) == 0;

    // 프리팹 인스턴스의 장부 칸. m_SourcePrefab의 fileID는 모델·Aseprite 임포터가 만든 원본 프리팹 ID라 LoadAllAssetsAtPath에 나오지 않고(GUID 끊김은 위 missing이 본다),
    // m_RemovedComponents·m_RemovedGameObjects는 원본에서 이미 지운 객체를 가리킨 채 남아도 Unity가 무시한다.
    private static bool IsPrefabBookkeeping(string yaml, int index)
    {
        int start = yaml.LastIndexOf('\n', index) + 1;
        string line = yaml.Substring(start, index - start);
        if (line.Contains("m_SourcePrefab: ")) return true;
        if (!line.TrimStart().StartsWith("- ", StringComparison.Ordinal)) return false;
        // 목록 항목이면 위로 올라가 목록의 칸 이름을 찾는다.
        for (int end = start - 1; end > 0; end = start - 1)
        {
            start = yaml.LastIndexOf('\n', end - 1) + 1;
            string owner = yaml.Substring(start, end - start).TrimStart();
            if (owner.StartsWith("- ", StringComparison.Ordinal)) continue;
            return owner.StartsWith("m_RemovedComponents:", StringComparison.Ordinal) || owner.StartsWith("m_RemovedGameObjects:", StringComparison.Ordinal);
        }
        return false;
    }

    private static bool IsGameAsset(string path) => path.StartsWith("Assets/", StringComparison.Ordinal) &&
        !path.StartsWith("Assets/BuyAssets/", StringComparison.Ordinal) &&
        !path.StartsWith("Assets/Plugins/", StringComparison.Ordinal);
}
