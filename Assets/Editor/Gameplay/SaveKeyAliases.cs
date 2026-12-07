using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 세이브 키는 에셋 파일 이름이다(GrowthRegistrySO.ResolveSaved*). 이름을 바꾸면 옛 이름을 formerAssetNames에 남기고(SaveKeyRenameRecorder),
// 빌드 전에 이름·옛 이름이 다른 항목으로 풀리는 충돌을 거부한다(ProjectContentBuild.PrepareForBuild).
internal static class SaveKeyAliases
{
    internal const string GrowthPath = "Assets/SOData/Registry/Growth Reward Registry.asset";
    // 아이템·장비·메인 소환수·보물이 같은 이름의 string[] 필드를 든다(ProjectDataBake.Names와 같은 탐색). 타입 목록을 두지 않는다.
    internal static string[] Former(UnityEngine.Object asset) => asset?.GetType().GetField("formerAssetNames")?.GetValue(asset) as string[];

    // 각 항목의 키(이름 ∪ 옛 이름, 보물은 itemName도)가 같은 해석 함수로 그 항목 자신에게 돌아오는지. 현재 이름이 먼저 풀리므로 겹치면 옛 세이브가 다른 에셋으로 넘어간다.
    internal static List<string> SaveKeyConflicts(GrowthRegistrySO growth)
    {
        var conflicts = new List<string>();
        if (growth == null) { conflicts.Add(GrowthPath + " · 성장 레지스트리를 찾을 수 없습니다"); return conflicts; }
        void Check<T>(IEnumerable<T> entries, Func<string, UnityEngine.Object> resolve, Func<T, string> extra = null) where T : ScriptableObject
        {
            foreach (var entry in (entries ?? Enumerable.Empty<T>()).Where(e => e != null).Distinct())
                foreach (string key in new[] { entry.name, extra?.Invoke(entry) }.Concat(Former(entry) ?? Array.Empty<string>()).Where(k => !string.IsNullOrEmpty(k)).Distinct())
                    if (resolve(key) is var other && other != entry)
                        conflicts.Add(entry.GetType().Name + " " + entry.name + " · 키 " + key + " → " + (other != null ? other.name : "(풀리지 않음)"));
        }
        Check(growth.items, growth.ResolveSavedItem);
        Check(growth.equipments, growth.ResolveSavedEquipment);
        Check(growth.minionDatas, growth.ResolveSavedMinion);
        Check(growth.treasures, growth.ResolveSavedTreasure, t => t.itemName);
        return conflicts;
    }
}

// 에셋 이름(= 세이브 키)이 바뀌면 옛 이름을 별칭으로 남긴다. 폴더만 옮기면 키가 그대로라 아무것도 하지 않는다. 이동 자체는 Unity가 한다.
internal sealed class SaveKeyRenameRecorder : AssetModificationProcessor
{
    private static AssetMoveResult OnWillMoveAsset(string from, string to)
    {
        string old = Path.GetFileNameWithoutExtension(from);
        if (!from.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) || old == Path.GetFileNameWithoutExtension(to)) return AssetMoveResult.DidNotMove;
        var asset = AssetDatabase.LoadMainAssetAtPath(from);
        var field = asset != null ? asset.GetType().GetField("formerAssetNames") : null;
        if (field == null || field.FieldType != typeof(string[])) return AssetMoveResult.DidNotMove;
        var former = (string[])field.GetValue(asset) ?? Array.Empty<string>();
        if (Array.IndexOf(former, old) >= 0) return AssetMoveResult.DidNotMove;
        field.SetValue(asset, former.Append(old).ToArray());
        EditorUtility.SetDirty(asset);
        // 이동 중에는 저장할 수 없다. 이동이 끝난 다음 틱에 이 에셋만 저장한다.
        EditorApplication.delayCall += () => { if (asset != null) AssetDatabase.SaveAssetIfDirty(asset); };
        return AssetMoveResult.DidNotMove;
    }
}
