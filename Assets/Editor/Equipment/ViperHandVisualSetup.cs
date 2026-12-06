using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit, non-destructive setup. Never runs automatically on import.</summary>
public sealed class ViperHandVisualSetup : EditorWindow
{
    private sealed class VisualTarget
    {
        public readonly string Name, SourcePath;
        public readonly int[][] Ranges;
        public VisualTarget(string name, string source, int[][] ranges)
        {
            Name = name;
            SourcePath = "Assets/Resources/Sprites/Player/" + source + ".aseprite";
            Ranges = ranges;
        }
        public string EquipmentPath => "Assets/SOData/Equipment/Weapons/" + Name + ".asset";
        public string OutputFolder => "Assets/Animations/Player/Weapons/" + Name;
        public string OverridePath => OutputFolder + "/ViperHand.overrideController";
        public int FrameCount => Ranges[2][1] + 1;
    }

    private static readonly VisualTarget[] Targets =
    {
        new VisualTarget("Viper", "Weapon_Viper_Prototype", new[] { new[] { 1, 7, 4 }, new[] { 8, 15, 11 }, new[] { 16, 23, 20 } }),
        new VisualTarget("ViperSC", "Weapon_Viper", new[] { new[] { 1, 6, 3 }, new[] { 7, 11, 9 }, new[] { 12, 18, 14 } }),
        // Claw has no source hit events yet: inspected contact poses, not additional gameplay events.
        new VisualTarget("ViperAS", "Weapon_Viper_Claw", new[] { new[] { 1, 5, 3 }, new[] { 6, 10, 8 }, new[] { 11, 18, 13 } })
    };
    [SerializeField] private int selectedVariant;
    private const string PrefabPath = "Assets/Prefabs/Player Melee.prefab";
    private const string ControllerPath = "Assets/Animations/Player/Player_Animator.controller";

    [Serializable]
    private sealed class SetupRecord
    {
        public string sourceDependencyHash;
        public float pixelsPerUnit;
        public Vector2 pivotOffsetPixels;
    }

    // Zero keeps the importer's PPU; zero offset keeps its original pivot.
    [SerializeField] private float pixelsPerUnit = 32f;
    [SerializeField] private Vector2 pivotOffsetPixels = new Vector2(8f, 105f);
    [SerializeField] private bool alignmentReviewed;

    [MenuItem("Tools/Necromander/Set Up Viper Hand Visuals")]
    private static void Open() => GetWindow<ViperHandVisualSetup>("Viper Hand Setup");

    private void OnGUI()
    {
        selectedVariant = EditorGUILayout.Popup("Equipment", selectedVariant, Targets.Select(t => t.Name).ToArray());
        var target = Targets[selectedVariant];
        EditorGUILayout.HelpBox("Creates six Body clip copies with Viper Hand sprites. Body animation, hit events, parry and death behavior are retained. Existing generated assets are never overwritten.", MessageType.Info);
        pixelsPerUnit = EditorGUILayout.FloatField("Output PPU (0 = imported)", pixelsPerUnit);
        pivotOffsetPixels = EditorGUILayout.Vector2Field("Pivot offset in pixels", pivotOffsetPixels);
        EditorGUILayout.HelpBox("The current Viper family uses 32 PPU / (+8,+105), checked in a player-sprite preview. Sources import at 100 PPU with a canvas-bottom pivot. Offset is added to each imported sprite's pivot in pixel coordinates (positive Y = up). Nonzero settings create sprite copies referencing the imported texture; source art/importer remain unchanged. Inspect in Unity before accepting placement.", MessageType.Warning);
        alignmentReviewed = EditorGUILayout.Toggle("Alignment reviewed for this setup", alignmentReviewed);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("Inspect Imported Viper Assets")) Inspect();
            if (GUILayout.Button("Generate and Wire Viper"))
            {
                try
                {
                    if (!alignmentReviewed) throw new InvalidOperationException("Review imported sprite alignment and enter deliberate settings first. Setup has not changed anything.");
                    Generate(target, pixelsPerUnit, pivotOffsetPixels);
                }
                catch (Exception ex) { Debug.LogException(ex); }
            }
        }
    }

    [MenuItem("Tools/Necromander/Inspect Viper Hand Assets")]
    public static void Inspect()
    {
        foreach (var target in Targets)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(target.SourcePath);
            foreach (var clip in assets.OfType<AnimationClip>())
                Debug.Log($"[Viper] {target.Name}/{clip.name}: length={clip.length}, events=" +
                    string.Join(", ", AnimationUtility.GetAnimationEvents(clip).Select(e => e.time + ":" + e.functionName)), clip);
            Debug.Log($"[Viper] {target.Name}: {assets.OfType<Sprite>().Count()} sprites from {target.SourcePath}");
        }
    }

    /// <summary>Explicit batch entry point: -executeMethod ViperHandVisualSetup.SetupBatch.
    /// Uses the reviewed pixel-preview calibration; never invoked automatically.</summary>
    public static void SetupBatch()
    {
        ApplyFamily();
    }

    [MenuItem("Tools/Necromander/Apply Viper Family Visuals")]
    public static void ApplyFamily()
    {
        foreach (var target in Targets)
        {
            if (AssetDatabase.IsValidFolder(target.OutputFolder)) RefreshSpritesFromSource(target);
            else Generate(target, 32f, new Vector2(8f, 105f));
        }
        ValidateGenerated();
        ViperHandBindingSmokeTest.Run();
    }

    /// <summary>Explicit refresh preserves sprite/clip GUIDs and non-hand curves/events.</summary>
    [MenuItem("Tools/Necromander/Refresh Viper Sprites From Source")]
    public static void RefreshSpritesFromSource()
    {
        foreach (var target in Targets) RefreshSpritesFromSource(target);
        ViperHandBindingSmokeTest.Run();
    }

    private static void RefreshSpritesFromSource(VisualTarget target)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        var record = JsonUtility.FromJson<SetupRecord>(
            RequireAsset<TextAsset>(target.OutputFolder + "/ViperSetupRecord.json").text);
        if (record == null) throw new InvalidOperationException("Missing Viper calibration record.");
        var imported = AssetDatabase.LoadAllAssetsAtPath(target.SourcePath);
        var sources = Enumerable.Range(0, target.FrameCount).ToDictionary(i => i,
            i => imported.OfType<Sprite>().Single(s => s.name == "Frame_" + i));
        var tags = Enumerable.Range(1, 3).Select(i => imported.OfType<AnimationClip>().Single(c => c.name == "Attack_" + i)).ToArray();
        var curves = Enumerable.Range(0, 3).Select(i => ReadTag(tags[i], sources, target.Ranges[i][0], target.Ranges[i][1])).ToArray();
        string path = target.OutputFolder + "/ViperAlignedSprites.asset";
        var existing = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        var main = RequireAsset<Sprite>(path);
        var mapped = new Dictionary<int, Sprite> { { 0, main } };
        for (int i = 1; i < existing.Length; i++)
            mapped.Add(i, existing.Single(s => s != main && s.name == "Viper_Frame_" + i));
        if (existing.Length > target.FrameCount) throw new InvalidOperationException("Source lost frames; review existing references before refreshing.");
        var controller = RequireAsset<AnimatorOverrideController>(target.OverridePath);
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        controller.GetOverrides(overrides);
        var names = new[] { "Idle", "Run", "Dashf", "Attack_Light1", "Attack_Light2", "Attack_Medium" };
        var pairs = names.Select(n => overrides.Single(p => p.Key.name == "Player_AnimClip_" + n)).ToArray();
        foreach (var pair in pairs) ValidateClipCopy(pair.Key, pair.Value);
        for (int i = 0; i < 3; i++)
            RetargetAttack(pairs[i + 3].Key, tags[i], curves[i], sources, sources, target.Ranges[i][2]);

        Undo.RegisterCompleteObjectUndo(existing, "Refresh Viper sprites");
        for (int i = 0; i < target.FrameCount; i++)
        {
            var source = sources[i];
            Vector2 pivot = source.pivot + record.pivotOffsetPixels;
            var replacement = Sprite.Create(source.texture, source.rect,
                new Vector2(pivot.x / source.rect.width, pivot.y / source.rect.height),
                record.pixelsPerUnit > 0 ? record.pixelsPerUnit : source.pixelsPerUnit,
                0, SpriteMeshType.FullRect, source.border, false);
            replacement.name = mapped.TryGetValue(i, out var previous) ? previous.name : "Viper_Frame_" + i;
            if (previous != null)
            {
                EditorUtility.CopySerialized(replacement, previous);
                EditorUtility.SetDirty(previous);
                DestroyImmediate(replacement);
            }
            else
            {
                AssetDatabase.AddObjectToAsset(replacement, path);
                mapped.Add(i, replacement);
            }
        }
        for (int i = 0; i < pairs.Length; i++)
        {
            var pair = pairs[i];
            Undo.RecordObject(pair.Value, "Refresh Viper hand curve");
            var keys = i < 3
                ? new[] { new ObjectReferenceKeyframe { time = 0, value = mapped[0] },
                    new ObjectReferenceKeyframe { time = LastSample(pair.Key), value = mapped[0] } }
                : RetargetAttack(pair.Key, tags[i - 3], curves[i - 3], sources, mapped, target.Ranges[i - 3][2]);
            AnimationUtility.SetObjectReferenceCurve(pair.Value, RequireHandBinding(pair.Value), keys);
            AnimationUtility.SetAnimationClipSettings(pair.Value, AnimationUtility.GetAnimationClipSettings(pair.Key));
            AnimationUtility.SetAnimationEvents(pair.Value, AnimationUtility.GetAnimationEvents(pair.Key));
            ValidateClipCopy(pair.Key, pair.Value);
            EditorUtility.SetDirty(pair.Value);
            AssetDatabase.SaveAssetIfDirty(pair.Value);
        }
        EditorUtility.SetDirty(main);
        AssetDatabase.SaveAssetIfDirty(main);
        record.sourceDependencyHash = AssetDatabase.GetAssetDependencyHash(target.SourcePath).ToString();
        string recordPath = target.OutputFolder + "/ViperSetupRecord.json";
        File.WriteAllText(recordPath, JsonUtility.ToJson(record, true));
        AssetDatabase.ImportAsset(recordPath);
        ValidateGenerated(target);
        Debug.Log($"[Viper] Refreshed {target.Name}: {target.FrameCount} sprites; original body curves/events/duration preserved.");
    }

    [MenuItem("Tools/Necromander/Validate Generated Viper Hand Visuals")]
    public static void ValidateGenerated()
    {
        foreach (var target in Targets) ValidateGenerated(target);
    }

    private static void ValidateGenerated(VisualTarget target)
    {
        var recordAsset = RequireAsset<TextAsset>(target.OutputFolder + "/ViperSetupRecord.json");
        var record = JsonUtility.FromJson<SetupRecord>(recordAsset.text);
        if (record == null) throw new InvalidOperationException("Viper setup record is unreadable: " + target.Name);
        // 의존 해시는 .meta 저장·임포터 버전(PixelSpriteImportPolicy.GetVersion)·Unity 버전만 바뀌어도 달라져 스위트에서 늘 실패했다(2026-11-25 .meta 저장 뒤).
        // 오래된 사각형 여부는 아래에서 파생 스프라이트의 rect·pivot·PPU를 원본과 직접 비교해 판정하므로, 해시는 경고로만 남긴다.
        if (record.sourceDependencyHash != AssetDatabase.GetAssetDependencyHash(target.SourcePath).ToString())
            Debug.LogWarning($"[Viper] {target.Name}: source/importer changed after generation. Checking derived sprites against the current source.");
        var controller = RequireAsset<AnimatorOverrideController>(target.OverridePath);
        if (controller.runtimeAnimatorController != RequireAsset<RuntimeAnimatorController>(ControllerPath))
            throw new InvalidOperationException("Generated override uses a different base controller.");
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        controller.GetOverrides(overrides);
        var expectedNames = new[] { "Idle", "Run", "Dashf", "Attack_Light1", "Attack_Light2", "Attack_Medium" };
        var sourceObjects = AssetDatabase.LoadAllAssetsAtPath(target.SourcePath);
        var originals = new Dictionary<int, Sprite>();
        var aligned = new Dictionary<int, Sprite>();
        string derivedPath = target.OutputFolder + "/ViperAlignedSprites.asset";
        var derived = AssetDatabase.LoadAllAssetsAtPath(derivedPath).OfType<Sprite>().ToArray();
        bool usesDerived = record.pixelsPerUnit != 0 || record.pivotOffsetPixels != Vector2.zero;
        // Unity may give the main sprite the asset filename as its display name.
        // Frame zero is identified by its main-asset role, never by that name.
        var mainSprite = usesDerived ? AssetDatabase.LoadMainAssetAtPath(derivedPath) as Sprite : null;
        if (usesDerived && (derived.Length != target.FrameCount || derived.Distinct().Count() != target.FrameCount ||
            mainSprite == null || !AssetDatabase.IsMainAsset(mainSprite) || !derived.Contains(mainSprite)))
            throw new InvalidOperationException("Expected one main frame-zero sprite and distinct subasset sprites for all source frames.");
        var resolved = new HashSet<Sprite>();
        for (int i = 0; i < target.FrameCount; i++)
        {
            originals[i] = sourceObjects.OfType<Sprite>().Single(s => s.name == "Frame_" + i);
            aligned[i] = usesDerived
                ? (i == 0 ? mainSprite : derived.Single(s => s != mainSprite && AssetDatabase.IsSubAsset(s) && s.name == "Viper_Frame_" + i))
                : originals[i];
            if (!resolved.Add(aligned[i]))
                throw new InvalidOperationException("Multiple Viper frame indices resolved to the same sprite.");
            var a = originals[i]; var b = aligned[i];
            float expectedPpu = record.pixelsPerUnit > 0 ? record.pixelsPerUnit : a.pixelsPerUnit;
            if (b.texture != a.texture || b.rect != a.rect || Mathf.Abs(b.pixelsPerUnit - expectedPpu) > 0.001f ||
                Vector2.Distance(b.pivot, a.pivot + record.pivotOffsetPixels) > 0.001f)
                throw new InvalidOperationException("Generated sprite calibration differs from recorded settings: " + b.name);
        }
        int changed = 0;
        foreach (var pair in overrides)
        {
            if (pair.Value == null || pair.Value == pair.Key) continue;
            changed++;
            int slot = Array.IndexOf(expectedNames, pair.Key.name.Replace("Player_AnimClip_", ""));
            if (slot < 0 || AssetDatabase.GetAssetPath(pair.Key) != "Assets/Animations/Player/Player_AnimClip_" + expectedNames[slot] + ".anim")
                throw new InvalidOperationException("Unexpected override slot: " + pair.Key.name);
            ValidateClipCopy(pair.Key, pair.Value);
            ObjectReferenceKeyframe[] expected;
            if (slot < 3) expected = new[] { new ObjectReferenceKeyframe { time = 0, value = aligned[0] },
                new ObjectReferenceKeyframe { time = LastSample(pair.Key), value = aligned[0] } };
            else
            {
                int attack = slot - 3;
                var ranges = target.Ranges;
                var tag = sourceObjects.OfType<AnimationClip>().Single(c => c.name == "Attack_" + (attack + 1));
                var keys = ReadTag(tag, originals, ranges[attack][0], ranges[attack][1]);
                expected = RetargetAttack(pair.Key, tag, keys, originals, aligned, ranges[attack][2]);
            }
            var actual = AnimationUtility.GetObjectReferenceCurve(pair.Value, RequireHandBinding(pair.Value));
            if (actual.Length != expected.Length || actual.Where((k, i) => Mathf.Abs(k.time - expected[i].time) > 0.0001f || k.value != expected[i].value).Any())
                throw new InvalidOperationException(pair.Value.name + " hand sprite mapping/timing differs from the intended setup.");
        }
        if (changed != 6) throw new InvalidOperationException("Expected exactly six override clips, found " + changed);
        var equipment = RequireAsset<EquipmentSO>(target.EquipmentPath);
        if (equipment.handAnimationOverride != controller) throw new InvalidOperationException("Viper binding is missing.");
        var body = RequireAsset<GameObject>(PrefabPath).transform.Find("Body");
        if (body == null || body.GetComponent<PlayerEquipmentVisualController>() == null)
            throw new InvalidOperationException("Prefab runtime binding is missing.");
        Debug.Log("[Viper] Structural validation passed: six clips, preserved original body curves/events/duration, equipment and prefab references. Visual placement and gameplay still require Play Mode.");
    }

    private static void ValidateClipCopy(AnimationClip original, AnimationClip copy)
    {
        if (Mathf.Abs(original.length - copy.length) > 0.0001f || original.frameRate != copy.frameRate)
            throw new InvalidOperationException(copy.name + " changed original clip duration/frame rate.");
        if (JsonUtility.ToJson(AnimationUtility.GetAnimationClipSettings(original)) !=
            JsonUtility.ToJson(AnimationUtility.GetAnimationClipSettings(copy)))
            throw new InvalidOperationException(copy.name + " changed clip settings.");
        var originalEvents = AnimationUtility.GetAnimationEvents(original);
        var copiedEvents = AnimationUtility.GetAnimationEvents(copy);
        if (originalEvents.Length != copiedEvents.Length) throw new InvalidOperationException(copy.name + " changed event count.");
        for (int i = 0; i < originalEvents.Length; i++)
        {
            var a = originalEvents[i]; var b = copiedEvents[i];
            if (a.time != b.time || a.functionName != b.functionName || a.stringParameter != b.stringParameter ||
                a.floatParameter != b.floatParameter || a.intParameter != b.intParameter ||
                a.objectReferenceParameter != b.objectReferenceParameter || a.messageOptions != b.messageOptions)
                throw new InvalidOperationException(copy.name + " changed an original animation event.");
        }
        var floatBindings = AnimationUtility.GetCurveBindings(original);
        if (floatBindings.Length != AnimationUtility.GetCurveBindings(copy).Length)
            throw new InvalidOperationException(copy.name + " changed float bindings.");
        foreach (var binding in floatBindings)
        {
            var a = AnimationUtility.GetEditorCurve(original, binding); var b = AnimationUtility.GetEditorCurve(copy, binding);
            if (b == null || a.preWrapMode != b.preWrapMode || a.postWrapMode != b.postWrapMode || !a.keys.SequenceEqual(b.keys))
                throw new InvalidOperationException(copy.name + " changed a float curve.");
        }
        var objectBindings = AnimationUtility.GetObjectReferenceCurveBindings(original);
        if (objectBindings.Length != AnimationUtility.GetObjectReferenceCurveBindings(copy).Length)
            throw new InvalidOperationException(copy.name + " changed object bindings.");
        foreach (var binding in objectBindings)
        {
            if (binding.path == "Hand" && binding.type == typeof(SpriteRenderer) && binding.propertyName == "m_Sprite") continue;
            var a = AnimationUtility.GetObjectReferenceCurve(original, binding); var b = AnimationUtility.GetObjectReferenceCurve(copy, binding);
            if (b == null || a.Length != b.Length || a.Where((k, i) => k.time != b[i].time || k.value != b[i].value).Any())
                throw new InvalidOperationException(copy.name + " changed a non-hand object curve.");
        }
    }

    /// <summary>Called deliberately from the window or a reviewed Editor validation script.</summary>
    public static void Generate(float outputPixelsPerUnit, Vector2 pivotOffset)
        => Generate(Targets[0], outputPixelsPerUnit, pivotOffset);

    private static void Generate(VisualTarget target, float outputPixelsPerUnit, Vector2 pivotOffset)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before setup.");
        if (!Finite(outputPixelsPerUnit) || outputPixelsPerUnit < 0 || !Finite(pivotOffset.x) || !Finite(pivotOffset.y))
            throw new ArgumentException("PPU must be zero or positive; all alignment values must be finite.");
        var equipment = RequireAsset<EquipmentSO>(target.EquipmentPath);
        var controller = RequireAsset<RuntimeAnimatorController>(ControllerPath);
        var prefab = RequireAsset<GameObject>(PrefabPath);
        var prefabBody = prefab.transform.Find("Body");
        if (prefabBody == null || prefabBody.Find("Hand") == null) throw new InvalidOperationException("Expected Body/Hand hierarchy is missing; nothing changed.");
        var animator = prefabBody.GetComponent<Animator>();
        if (animator == null || animator.runtimeAnimatorController != controller)
            throw new InvalidOperationException("Prefab Body controller differs from the expected base. Preserve that customization and review manually.");

        // A repeated invocation is a true no-op, including any user edits to generated clips.
        // Do not silently regenerate assets or replace a user's equipment override.
        if (AssetDatabase.IsValidFolder(target.OutputFolder))
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(target.OverridePath);
            if (existing != null && equipment.handAnimationOverride == existing &&
                prefabBody.GetComponent<PlayerEquipmentVisualController>() != null)
            {
                ValidateGenerated(target);
                Debug.LogWarning("[Viper] Already wired. Existing assets, alignment and user edits were left untouched. Validate them; regeneration is deliberately not automatic.", existing);
                return;
            }
            throw new InvalidOperationException("Generated output folder already exists but setup is not fully wired. Nothing overwritten. Inspect/recover the prior output before retrying.");
        }
        if (equipment.handAnimationOverride != null)
            throw new InvalidOperationException("Viper already has an override assigned. Nothing replaced; review that binding first.");

        var imported = AssetDatabase.LoadAllAssetsAtPath(target.SourcePath);
        var sprites = new Dictionary<int, Sprite>();
        for (int i = 0; i < target.FrameCount; i++)
        {
            var matches = imported.OfType<Sprite>().Where(s => s.name == "Frame_" + i).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException($"Expected exactly one imported Frame_{i}, found {matches.Length}. Inspect importer output; do not guess subasset IDs or merge layers automatically.");
            if (matches[0].packed) throw new InvalidOperationException("Packed SpriteAtlas input is not supported; inspect unpacked imported Viper sprites before setup.");
            sprites.Add(i, matches[0]);
        }
        var importedClips = new AnimationClip[3];
        for (int i = 0; i < 3; i++)
        {
            var matches = imported.OfType<AnimationClip>().Where(c => c.name == "Attack_" + (i + 1)).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("Expected one generated Attack_" + (i + 1) + " clip. Inspect imported subassets before setup.");
            importedClips[i] = matches[0];
        }

        var names = new[] { "Idle", "Run", "Dashf", "Attack_Light1", "Attack_Light2", "Attack_Medium" };
        var bases = names.Select(n => RequireAsset<AnimationClip>("Assets/Animations/Player/Player_AnimClip_" + n + ".anim")).ToArray();
        foreach (var clip in bases)
        {
            if (!controller.animationClips.Contains(clip)) throw new InvalidOperationException("Base controller no longer uses " + clip.name);
            RequireHandBinding(clip);
        }
        // Validate source tag curves against the known source frame ranges before creating any output.
        var ranges = target.Ranges;
        var sourceCurves = new ObjectReferenceKeyframe[3][];
        for (int i = 0; i < 3; i++) sourceCurves[i] = ReadTag(importedClips[i], sprites, ranges[i][0], ranges[i][1]);
        for (int i = 3; i < 6; i++)
        {
            EventTime(bases[i], "OnAttackHitFrame");
            EventTime(bases[i], "CanChangeAnimState");
        }

        // Validate retiming before creating any assets, using original sprite references.
        for (int i = 0; i < 3; i++)
            RetargetAttack(bases[i + 3], importedClips[i], sourceCurves[i], sprites, sprites, ranges[i][2]);

        // All input validation is complete. Creation is isolated; no existing output is overwritten.
        if (!AssetDatabase.IsValidFolder("Assets/Animations/Player/Weapons"))
            AssetDatabase.CreateFolder("Assets/Animations/Player", "Weapons");
        AssetDatabase.CreateFolder("Assets/Animations/Player/Weapons", target.Name);
        GameObject contents = null;
        try
        {
            var mapped = CreateAlignedSprites(target, sprites, outputPixelsPerUnit, pivotOffset);
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            for (int i = 0; i < bases.Length; i++)
            {
                var copy = Instantiate(bases[i]);
                copy.name = target.Name + "_" + names[i];
                var binding = RequireHandBinding(copy);
                ObjectReferenceKeyframe[] keys;
                if (i < 3)
                {
                    keys = new[] { new ObjectReferenceKeyframe { time = 0, value = mapped[0] },
                        new ObjectReferenceKeyframe { time = LastSample(bases[i]), value = mapped[0] } };
                }
                else
                {
                    int attack = i - 3;
                    keys = RetargetAttack(bases[i], importedClips[attack], sourceCurves[attack], sprites, mapped, ranges[attack][2]);
                }
                AnimationUtility.SetObjectReferenceCurve(copy, binding, keys);
                // Reapply the original explicit settings/events after setting curves; no gameplay retiming.
                AnimationUtility.SetAnimationClipSettings(copy, AnimationUtility.GetAnimationClipSettings(bases[i]));
                AnimationUtility.SetAnimationEvents(copy, AnimationUtility.GetAnimationEvents(bases[i]));
                ValidateClipCopy(bases[i], copy);
                AssetDatabase.CreateAsset(copy, target.OutputFolder + "/" + copy.name + ".anim");
                overrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(bases[i], copy));
            }
            var replacement = new AnimatorOverrideController(controller) { name = target.Name + "Hand" };
            replacement.ApplyOverrides(overrides);
            AssetDatabase.CreateAsset(replacement, target.OverridePath);
            string recordPath = target.OutputFolder + "/ViperSetupRecord.json";
            File.WriteAllText(recordPath, JsonUtility.ToJson(new SetupRecord
            {
                sourceDependencyHash = AssetDatabase.GetAssetDependencyHash(target.SourcePath).ToString(),
                pixelsPerUnit = outputPixelsPerUnit,
                pivotOffsetPixels = pivotOffset
            }, true));
            AssetDatabase.ImportAsset(recordPath);
            EditorUtility.SetDirty(mapped[0]);
            AssetDatabase.SaveAssetIfDirty(mapped[0]);
            foreach (var sprite in mapped.Values)
                if (!EditorUtility.IsPersistent(sprite) || sprite.texture == null || !EditorUtility.IsPersistent(sprite.texture))
                    throw new InvalidOperationException("Generated sprite or texture is not persistent; wiring stopped.");
            foreach (var pair in overrides) ValidateClipCopy(pair.Key, pair.Value);

            contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            var body = contents.transform.Find("Body");
            if (body.GetComponent<PlayerEquipmentVisualController>() == null)
            {
                body.gameObject.AddComponent<PlayerEquipmentVisualController>();
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Prefab save failed. Generated files remain for inspection; equipment was not changed.");
            }
            Undo.RecordObject(equipment, "Assign Viper hand animations");
            equipment.handAnimationOverride = replacement;
            EditorUtility.SetDirty(equipment);
            AssetDatabase.SaveAssetIfDirty(equipment);
            ValidateGenerated(target);
            Debug.Log("[Viper] Generated and wired. Source/importer untouched. Validate alignment, contact poses, parry/death, switching away, loading and respawning in Play Mode. Re-running setup will not overwrite this output.", replacement);
        }
        catch
        {
            Debug.LogError("[Viper] Setup stopped. Created output is retained for inspection; do not delete user assets or blindly retry. Check prefab/equipment wiring and resolve the reported failure.");
            throw;
        }
        finally { if (contents != null) PrefabUtility.UnloadPrefabContents(contents); }
    }

    private static Dictionary<int, Sprite> CreateAlignedSprites(VisualTarget target, Dictionary<int, Sprite> sources, float ppu, Vector2 offset)
    {
        if (ppu == 0 && offset == Vector2.zero) return sources;
        var result = new Dictionary<int, Sprite>();
        string path = target.OutputFolder + "/ViperAlignedSprites.asset";
        for (int frame = 0; frame < target.FrameCount; frame++)
        {
            var source = sources[frame];
            Vector2 pivot = source.pivot + offset;
            pivot = new Vector2(pivot.x / source.rect.width, pivot.y / source.rect.height);
            var sprite = Sprite.Create(source.texture, source.rect, pivot, ppu > 0 ? ppu : source.pixelsPerUnit,
                0, SpriteMeshType.FullRect, source.border, false);
            sprite.name = "Viper_Frame_" + frame;
            if (frame == 0) AssetDatabase.CreateAsset(sprite, path);
            else AssetDatabase.AddObjectToAsset(sprite, path);
            result.Add(frame, sprite);
        }
        return result;
    }

    private static ObjectReferenceKeyframe[] ReadTag(AnimationClip clip, Dictionary<int, Sprite> sprites, int first, int last)
    {
        var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip)
            .Where(b => b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite").ToArray();
        if (bindings.Length != 1) throw new InvalidOperationException(clip.name + " must have one merged SpriteRenderer track. Current importer output needs review.");
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]);
        var expected = Enumerable.Range(first, last - first + 1).Select(i => sprites[i]).ToArray();
        if (keys.Length != expected.Length && keys.Length != expected.Length + 1)
            throw new InvalidOperationException(clip.name + " frame count differs from inspected tag (only a final hold duplicate is permitted).");
        for (int i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            if (!Finite(key.time) || key.time < 0 || (i == 0 && Mathf.Abs(key.time) > 0.00001f) ||
                (i > 0 && key.time <= keys[i - 1].time) || key.value != expected[Mathf.Min(i, expected.Length - 1)])
                throw new InvalidOperationException(clip.name + " has unexpected frame order, missing/null sprites, or invalid key timing.");
        }
        if (!Finite(clip.length) || clip.length <= 0 || keys[keys.Length - 1].time > clip.length + 0.001f)
            throw new InvalidOperationException(clip.name + " has invalid frame timing.");
        return keys;
    }

    private static ObjectReferenceKeyframe[] RetargetAttack(AnimationClip target, AnimationClip source,
        ObjectReferenceKeyframe[] sourceKeys, Dictionary<int, Sprite> original, Dictionary<int, Sprite> mapped, int contactFrame)
    {
        float contactSource = sourceKeys.First(k => k.value == original[contactFrame]).time;
        var hitEvents = AnimationUtility.GetAnimationEvents(source).Where(e => e.functionName == "OnHitEvent").ToArray();
        if (hitEvents.Length > 0 && (hitEvents.Length != 1 || Mathf.Abs(hitEvents[0].time - contactSource) > 0.001f))
            throw new InvalidOperationException(source.name + " contact pose no longer matches its source event; review the mapping.");
        float contactTarget = EventTime(target, "OnAttackHitFrame");
        float endTarget = Mathf.Min(EventTime(target, "CanChangeAnimState"), LastSample(target));
        if (contactSource <= 0 || contactSource >= source.length || contactTarget <= 0 || contactTarget >= endTarget || endTarget > target.length + 0.001f)
            throw new InvalidOperationException("Invalid contact/recovery timing in " + target.name);
        var result = new List<ObjectReferenceKeyframe>();
        foreach (var key in sourceKeys)
        {
            float time = key.time <= contactSource
                ? key.time / contactSource * contactTarget
                : contactTarget + (key.time - contactSource) / (source.length - contactSource) * (endTarget - contactTarget);
            int frame = original.First(p => p.Value == key.value).Key;
            result.Add(new ObjectReferenceKeyframe { time = time, value = mapped[frame] });
        }
        // Explicit final hold maintains the original clip length even if Hand formerly supplied its last key.
        result.Add(new ObjectReferenceKeyframe { time = LastSample(target), value = result[result.Count - 1].value });
        return result.GroupBy(k => k.time).Select(g => g.Last()).OrderBy(k => k.time).ToArray();
    }

    private static float LastSample(AnimationClip clip) => Mathf.Max(0, clip.length - 1f / clip.frameRate);

    private static EditorCurveBinding RequireHandBinding(AnimationClip clip)
    {
        var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip)
            .Where(b => b.path == "Hand" && b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite").ToArray();
        if (bindings.Length != 1) throw new InvalidOperationException("Expected one Hand sprite binding in " + clip.name);
        return bindings[0];
    }
    private static float EventTime(AnimationClip clip, string name)
    {
        var matches = AnimationUtility.GetAnimationEvents(clip).Where(e => e.functionName == name).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Expected one " + name + " event in " + clip.name);
        return matches[0].time;
    }
    private static T RequireAsset<T>(string path) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) throw new InvalidOperationException("Missing " + typeof(T).Name + ": " + path);
        return asset;
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
