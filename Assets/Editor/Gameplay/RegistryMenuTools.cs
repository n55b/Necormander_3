#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 레지스트리 정리 도구. Unity에서 새 원본 에셋을 만든 뒤 목록 상태를 확인할 때 쓴다.
///  · MinionRegistrySO: 알리기만 한다(쓰지 않음). 적 세 목록의 가입은 제작실 MEMBERS가 정하므로(ProjectContentVariants.IsRegistry)
///    여기서 비우고 다시 채우면 기획자가 뺀 적이 되살아나고 순서가 GUID 순으로 바뀐다(D2-069·074).
///    어느 목록에도 없는 일반·보스 등급 적과, 엘리트 목록에 없는 스폰 가능 엘리트를 보고한다. 넣는 곳은 제작실 > 게임 콘텐츠 > 몬스터의 등장 탭
///    (일반·엘리트 후보)이고, 보스 목록은 제작실에 가입 길이 없어 인스펙터에서 넣는다.
///  · GrowthRegistrySO.minionDatas·items·equipments: 아직 없는 에셋만 맨 뒤에 붙인다(기존 순서 유지, 지우지 않음).
///    마을 소환수 카드 순서와 보상 대체 경로가 소환수 순서를 쓰므로 목록을 비우고 다시 만들지 않는다.
///    아이템·장비는 Assets/SOData 안의 에셋만 본다.
///  · 상점 목록(ShopRegistrySO.itemPool)은 건드리지 않는다. 상점 진열은 제작실 > 게임 콘텐츠 > 아이템의 '상점 진열'이 맡는다.
/// </summary>
public class RegistryMenuTools
{
    private const string ContentFolder = "Assets/SOData";

    [MenuItem("Tools/기획/레지스트리 새로고침 (새 소환수·아이템·장비 등록)", priority = 22)]
    public static void RefreshAllRegistries()
    {
        // 플레이 중에는 제작실 초안·MEMBERS가 레지스트리 목록을 바꿔 둔 상태라, 그 목록을 디스크에 쓰면 실행 중 값이 원본에 남는다.
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("레지스트리 새로고침", "플레이 모드를 끈 뒤 실행해 주세요.", "확인");
            return;
        }
        var report = new StringBuilder();

        // 1. MinionRegistrySO: 목록에 없는 적만 알린다.
        string[] minionRegGuids = AssetDatabase.FindAssets("t:MinionRegistrySO");
        MinionRegistrySO minionReg = minionRegGuids.Length > 0
            ? AssetDatabase.LoadAssetAtPath<MinionRegistrySO>(AssetDatabase.GUIDToAssetPath(minionRegGuids[0])) : null;
        if (minionReg != null)
        {
            var unlisted = new List<string>();
            var missingElites = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:EnemyMinionDataSO"))
            {
                string minionPath = AssetDatabase.GUIDToAssetPath(guid);
                if (minionPath.Contains("/Deprecated/")) continue;
                var enemy = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(minionPath);
                // 2페이즈 데이터(isPhaseVariant)는 본체가 부르므로 목록에 넣지 않는다.
                if (enemy == null || enemy.isPhaseVariant) continue;
                bool listed = minionReg.enemyMinionData.Contains(enemy) || minionReg.eliteMinionData.Contains(enemy) || minionReg.bossMinionData.Contains(enemy);
                if (enemy.tier == EnemyTier.Elite)
                {
                    // 엘리트 목록은 층 엘리트 추첨 풀이다(일반 목록에 든 엘리트도 풀에 들어가지만 등장 탭은 엘리트 목록을 본다).
                    if (enemy.IsSpawnableElite && !minionReg.eliteMinionData.Contains(enemy)) missingElites.Add(enemy.name);
                }
                else if (!listed) unlisted.Add((enemy.tier == EnemyTier.Boss ? "보스 " : "일반 ") + enemy.name);
            }

            report.AppendLine($"[{minionReg.name}] 알림만 · 목록은 바꾸지 않습니다");
            report.AppendLine($"· 일반 적 {minionReg.enemyMinionData.Count} / 엘리트 {minionReg.eliteMinionData.Count} / 보스 {minionReg.bossMinionData.Count}");
            if (unlisted.Count > 0)
            {
                string line = $"어느 목록에도 없는 적 {unlisted.Count}개: {string.Join(", ", unlisted)}";
                Debug.LogWarning($"[MinionRegistry] {line}\n일반 적은 제작실 > 게임 콘텐츠 > 몬스터의 등장 탭에서, 보스는 이 레지스트리 인스펙터의 보스 목록에서 넣으세요. " +
                                 "제작실에서 삭제 표시한 적도 여기 보일 수 있습니다.", minionReg);
                report.AppendLine($"· {line}");
                report.AppendLine("  → 일반: 제작실 > 게임 콘텐츠 > 몬스터 등장 탭 / 보스: 인스펙터의 보스 목록");
            }
            else report.AppendLine("· 목록에 없는 일반·보스 적 없음");
            if (missingElites.Count > 0)
            {
                Debug.LogWarning($"[MinionRegistry] 엘리트 목록에 없는 스폰 가능 엘리트 {missingElites.Count}개: {string.Join(", ", missingElites)}\n" +
                                 $"층 엘리트로 나오게 하려면 제작실 > 게임 콘텐츠 > 몬스터의 등장 탭에서 '엘리트 후보'를 켜세요(DATA에 저장되므로 Tools > DATA 굽기 전까지는 이 경고가 남습니다).", minionReg);
                report.AppendLine($"· 엘리트 목록에 없는 스폰 가능 엘리트 {missingElites.Count}개: {string.Join(", ", missingElites)}");
                report.AppendLine("  → 제작실 > 게임 콘텐츠 > 몬스터 등장 탭의 '엘리트 후보'");
            }
        }
        else
        {
            Debug.LogWarning("[MinionRegistry] 프로젝트 내에서 MinionRegistrySO 에셋을 찾을 수 없습니다.");
            report.AppendLine("MinionRegistrySO 에셋을 찾지 못했습니다.");
        }

        // 2. GrowthRegistrySO: 빠진 메인 소환수·아이템·장비만 맨 뒤에 붙인다. 목록을 비우고 다시 만들면
        //    손으로 맞춘 순서(마을 카드 순서, InventoryManager 의 minionType 대체 검색)가 바뀌므로 그렇게 하지 않는다.
        string[] growthGuids = AssetDatabase.FindAssets("t:GrowthRegistrySO");
        GrowthRegistrySO growth = growthGuids.Length > 0
            ? AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>(AssetDatabase.GUIDToAssetPath(growthGuids[0])) : null;
        if (growth != null)
        {
            Undo.RecordObject(growth, "레지스트리 새로고침");
            report.AppendLine($"\n[{growth.name}]");
            int added = AppendMissing(growth.minionDatas, "t:MainMinionDataSO", "Assets", "소환수", report)
                      + AppendMissing(growth.items, "t:ItemSO", ContentFolder, "아이템", report)
                      + AppendMissing(growth.equipments, "t:EquipmentSO", ContentFolder, "장비", report);
            if (added > 0)
            {
                EditorUtility.SetDirty(growth);
                AssetDatabase.SaveAssetIfDirty(growth);
            }
            report.AppendLine("· 상점 아이템 목록은 바꾸지 않습니다(제작실 > 게임 콘텐츠 > 아이템의 상점 진열).");
        }
        else
        {
            report.AppendLine("\nGrowthRegistrySO 에셋을 찾지 못했습니다.");
        }

        EditorUtility.DisplayDialog("레지스트리 새로고침", report.ToString(), "확인");
    }

    /// <summary>folder 안의 filter 에셋 중 list 에 없는 것을 찾은 순서대로 맨 뒤에 붙이고 붙인 개수를 돌려준다.</summary>
    private static int AppendMissing<T>(List<T> list, string filter, string folder, string label, StringBuilder report) where T : Object
    {
        var added = new List<string>();
        foreach (var guid in AssetDatabase.FindAssets(filter, new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/Deprecated/")) continue;
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null || list.Contains(asset)) continue;
            list.Add(asset);
            added.Add(asset.name);
        }
        if (added.Count > 0)
        {
            Debug.Log($"<color=green>[GrowthRegistry]</color> 새 {label} {added.Count}개를 맨 뒤에 등록: {string.Join(", ", added)}");
            report.AppendLine($"· 새 {label} {added.Count}개를 맨 뒤에 등록: {string.Join(", ", added)}");
        }
        else report.AppendLine($"· 새로 등록할 {label} 없음");
        return added.Count;
    }
}
#endif
