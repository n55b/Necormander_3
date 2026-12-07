using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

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
    // id는 "0000"으로 시작해 실제 DATA의 굽지 않은 변형보다 앞선다. 부분 굽기가 레지스트리 순서를 바꾸면 거부되므로(X12-5) 픽스처 굽기가 무작위로 막히지 않게 한다.
    internal string Variant(ScriptableObject template, string title, JObject parameters = null, bool? autoJoin = null, string id = null)
    {
        id ??= "0000" + System.Guid.NewGuid().ToString("N").Substring(4);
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
