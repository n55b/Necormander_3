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
        var entries=scene.name==WorkshopTrial.SceneName ? ProjectParameterBindings.All() : ProjectParameterBindings.Published();
        if(entries.Length==0) return;
        var holder=new UnityEngine.GameObject("Project content bindings");
        SceneManager.MoveGameObjectToScene(holder,scene);
        holder.AddComponent<ProjectParameterBindings>().entries=entries;
    }
    public override void PrepareForBuild(BuildPlayerContext context)
    {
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
