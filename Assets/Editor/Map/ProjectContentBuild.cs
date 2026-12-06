using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using System.Linq;
using UnityEngine.SceneManagement;

// Package immutable project documents without creating a second tracked copy under Assets.
public sealed class ProjectContentBuild : BuildPlayerProcessor, IProcessSceneWithReport
{
    int UnityEditor.Build.IOrderedCallback.callbackOrder=>0;
    public void OnProcessScene(Scene scene,BuildReport report)
    {
        if(report==null) return;
        bool creator=scene.name==WorkshopTrial.SceneName;
        var entries=creator ? ProjectParameterBindings.All() : ProjectParameterBindings.Published();
        if(entries.Length==0) return;
        var holder=new UnityEngine.GameObject("Project content bindings");
        SceneManager.MoveGameObjectToScene(holder,scene);
        var bindings=holder.AddComponent<ProjectParameterBindings>();
        bindings.entries=entries;
        // 제작 씬은 원본 카탈로그 전체를 쓴다. 그 밖의 씬은 DATA가 쓰는 그림·음원 키만 담아 카탈로그를 읽지 않게 한다.
        if(!creator) bindings.assets=UsedAssets(AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath));
    }
    // 모든 parameters.json 값(모두 문자열)의 쉼표 토큰 중 카탈로그 키인 것. 제목·미리보기는 비워 미리보기 그림이 빌드에 끌려 들어가지 않게 한다.
    internal static WorkshopCatalog.AssetRef[] UsedAssets(WorkshopCatalog catalog)
    {
        if(catalog==null || !Directory.Exists(ProjectContentStore.Root)) return Array.Empty<WorkshopCatalog.AssetRef>();
        return UsedAssets(catalog,Directory.EnumerateFiles(ProjectContentStore.Root,"parameters.json",SearchOption.AllDirectories).Select(File.ReadAllText));
    }
    internal static WorkshopCatalog.AssetRef[] UsedAssets(WorkshopCatalog catalog,IEnumerable<string> documents)
    {
        var byKey=new Dictionary<string,UnityEngine.Object>(StringComparer.Ordinal);
        foreach(var entry in catalog.assets ?? Array.Empty<WorkshopCatalog.AssetRef>())
            if(entry?.asset!=null && !string.IsNullOrEmpty(entry.key)) byKey.TryAdd(entry.key,entry.asset);
        var used=new SortedDictionary<string,UnityEngine.Object>(StringComparer.Ordinal);
        foreach(string json in documents)
            foreach(var pair in Newtonsoft.Json.Linq.JObject.Parse(json))
                if(pair.Value?.Type==Newtonsoft.Json.Linq.JTokenType.String)
                    foreach(string token in ((string)pair.Value).Split(','))
                        if(byKey.TryGetValue(token,out var asset)) used[token]=asset;
        return used.Select(p=>new WorkshopCatalog.AssetRef{key=p.Key,asset=p.Value}).ToArray();
    }
    public override void PrepareForBuild(BuildPlayerContext context)
    {
        // 세이브 키(에셋 이름·옛 이름) 충돌은 DATA가 없어도 빌드를 막는다. 현재 이름이 먼저 풀리므로 겹치면 옛 세이브가 다른 에셋으로 넘어간다.
        var conflicts=SaveKeyAliases.SaveKeyConflicts(AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>(SaveKeyAliases.GrowthPath));
        if(conflicts.Count>0) throw new InvalidDataException("세이브 키가 겹칩니다. 에셋 이름이나 formerAssetNames를 고치세요:\n"+string.Join("\n",conflicts.Take(20)));
        string root=ProjectContentStore.Root;
        ProjectContentStore.RecoverPending();
        if(!Directory.Exists(root)) return;
        var catalog=AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath);
        ProjectParameterBindings.ValidatePublished();
        ProjectDialogue.ValidatePublished();
        ProjectTranslations.ValidatePublished();
        ProjectWorldValidation.ValidatePublished(catalog);
        // 같은 출력 폴더에 다시 빌드하면 Unity가 지난 빌드의 StreamingAssets 파일을 지우지 않는다.
        // 대사 줄처럼 파일 이름이 바뀌는 문서는 남은 파일 때문에 줄 수 검사에서 거부되므로 DATA를 비우고 다시 넣는다.
        string output=context.BuildPlayerOptions.locationPathName;
        if(!string.IsNullOrEmpty(output))
        {
            string stale=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),Path.GetFileNameWithoutExtension(output)+"_Data","StreamingAssets","DATA");
            if(Directory.Exists(stale)) Directory.Delete(stale,true);
        }
        foreach(string file in Directory.EnumerateFiles(root,"*.json",SearchOption.AllDirectories))
        {
            Newtonsoft.Json.Linq.JToken.Parse(File.ReadAllText(file));
            context.AddAdditionalPathToStreamingAssets(file,"DATA/"+file.Substring(root.Length+1).Replace('\\','/'));
        }
    }
}

internal sealed class ProjectContentAssetSaveFilter : AssetModificationProcessor
{
    // 플레이 중이나 WithPublished 검사 중에는 DATA 값이 적용된 에셋을 저장하지 않는다.
    private static string[] OnWillSaveAssets(string[] paths)=>UnityEngine.Application.isPlaying || ProjectParameterBindings.EditCheck ?
        paths.Where(path=>!ProjectParameterBindings.HasLiveValues(path) &&
            !ProjectTranslations.HasLiveValues(AssetDatabase.LoadAssetAtPath<UnityEngine.Localization.Tables.StringTable>(path)) &&
            !ProjectTranslations.HasLiveKeys(AssetDatabase.LoadAssetAtPath<UnityEngine.Localization.Tables.SharedTableData>(path))).ToArray() : paths;
}
