#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Entry=ProjectParameterBindings.Entry;

// Tools > DATA 굽기의 본체(창은 Assets/Editor/Map/ProjectDataBakeWindow.cs).
// 원본 수치 문서 <group>/<guid>/parameters.json은 그 .asset에, 새 콘텐츠 CATALOG/VARIANTS/<id>는 원본 옆의 새 .asset에 쓰고
// 그 문서를 지운다. 세이브 키는 에셋 이름이라 새 에셋의 formerAssetNames에 옛 키 content_<id>를 남긴다.
// 구조 문서(LISTS 목록 원소, MEMBERS 레지스트리 가입)도 에셋에 쓴다. 삭제 표시(removed.json)는 세이브 해석으로만 남으므로 굽지 않고 DATA에 둔다.
// 구운 뒤 WithPublished로 다시 적용한 값이 굽기 전 플레이 적용 값과 같은지 비교한다. 굽기 전 DATA는 Git에 커밋돼 있어야 한다.
public static class ProjectDataBake
{
    public sealed class Item
    {
        public string document,title,error;
        public bool variant,selected=true;
        public readonly List<string> changes=new();
        internal Entry entry;   // 원본 수치는 그 에셋, 새 콘텐츠는 복제할 원본
        internal ProjectContentVariants.Definition definition;
        internal JObject values;
        internal Dictionary<string,string> files;   // 문서의 모든 파일(parameters.json·LISTS·MEMBERS·removed.json, 변형은 definition.json까지)
        internal string path;   // 새 콘텐츠의 새 에셋 경로. 미리보기와 굽기가 같은 값을 쓴다(모든 변형 순서로 이름을 예약).
    }

    public static string Blocker(bool requireCleanGit=true)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) return "플레이 모드를 끝낸 뒤 실행하세요.";
        if(!ProjectContentStore.Authoring) return "프로젝트 DATA에 연결한 뒤 실행하세요.";
        return requireCleanGit ? GitBlocker(ProjectDataConnection.Checkout) : null;
    }
    // targets: 굽기가 쓸 .asset 경로(체크아웃 기준). 커밋하지 않은 변경이 섞이면 실패했을 때 Git으로 되돌리며 함께 잃는다.
    public static string GitBlocker(string checkout,IEnumerable<string> targets=null)
    {
        string status;
        string paths=string.Concat((targets ?? Enumerable.Empty<string>()).Select(t=>" \""+t+"\""));   // 경로에 빈칸이 있다(Growth Reward Registry.asset)
        try{ status=ProjectGit.Run("status --porcelain --untracked-files=all -- DATA"+paths,checkout); }
        catch(Exception e) when(e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { return "DATA의 Git 상태를 읽지 못했습니다. Git 체크아웃에서 실행하세요. "+e.Message.Trim(); }
        var lines=status.Split('\n').Select(l=>l.TrimEnd('\r')).Where(l=>l.Length>0).ToArray();
        if(lines.Length==0) return null;
        bool conflict=lines.Any(l=>l.Length>1 && (l[0]=='U' || l[1]=='U' || l.StartsWith("AA",StringComparison.Ordinal) || l.StartsWith("DD",StringComparison.Ordinal)));
        return (conflict ? "DATA나 구울 에셋에 Git 충돌이 있습니다. 해결해 커밋한 뒤 실행하세요." : "DATA나 구울 에셋에 커밋하지 않은 변경이 있습니다. 커밋하거나 되돌린 뒤 실행하세요.")+
            "\n"+string.Join("\n",lines.Take(10))+(lines.Length>10 ? "\n…" : "");
    }

    // 편집기 검사(ProjectDataBakeCheck)가 임시 Git 저장소로 영구 삭제 조건을 확인한다. 본체는 ProjectContentVariants.PurgeBlocker.
    public static string PurgeBlocker(string id,string checkout)=>ProjectContentVariants.PurgeBlocker(id,checkout);

    public static List<Item> Plan()
    {
        var items=new List<Item>();
        string root=ProjectContentStore.Root;
        if(!Directory.Exists(root)) return items;
        var definitions=ProjectContentVariants.Definitions().ToArray();
        // 문서 찾기는 바인딩(Published)과 같다. 삭제 표시(removed.json)는 굽지 않으므로 그것만 있는 문서는 목록에 없다.
        foreach(string document in ProjectParameterBindings.Documents())
        {
            Dictionary<string,string> files=null;
            try{ files=ProjectParameters.Snapshot(document); } catch(Exception e) when(ProjectContentStore.IsDataError(e)){}
            if(files!=null && !files.Keys.Any(Bakes)) continue;
            var item=new Item{document=document,title=document};
            items.Add(item);
            Guard(item,()=>{
                var entry=ProjectParameterBindings.EntryForDocument(document);
                item.entry=entry; item.title=entry.source.name;
                item.files=files ?? ProjectParameters.Snapshot(document);
                item.values=ProjectParameters.Values(item.files);
                Describe(item,entry,definitions);
                if(ProjectStructure.IsRemoved(item.files)) item.changes.Add("삭제 표시는 굽지 않습니다(DATA에 남음)");
                foreach(var d in definitions.Where(d=>d.template==entry.id && ProjectStructure.IsRemoved(d.files)))
                    item.changes.Add("삭제 표시된 새 콘텐츠 "+d.title+"은 구운 원본 값을 물려받습니다(기존 세이브의 그 아이템 수치가 바뀜)");
            });
        }
        var taken=Names();
        var all=ProjectParameterBindings.All();
        foreach(var definition in definitions)
        {
            var item=new Item{document=ProjectContentVariants.Folder+"/"+definition.id,title=definition.title,variant=true,definition=definition};
            items.Add(item);
            Guard(item,()=>{
                // 삭제 표시는 세이브 해석으로만 남는다. 구우면 그 해석(retired)을 잃으므로 고를 수 없다.
                if(ProjectStructure.IsRemoved(definition.files)) throw new InvalidDataException("삭제 표시된 새 콘텐츠는 굽지 않습니다");
                var template=ProjectParameterBindings.EntryFor(definition.template);
                if(template==null || !ProjectContentVariants.CanCreate(template)) throw new InvalidDataException("콘텐츠의 기반 원본을 확인하세요.");
                item.entry=template; item.files=definition.files; item.values=ProjectParameters.Values(definition.files);
                string path=item.path=NewPath(template,definition.title,taken);
                item.changes.Add("새 에셋 "+path+" · 복제 원본 "+template.source.name);
                item.changes.Add("세이브 키 "+Path.GetFileNameWithoutExtension(path)+" · 옛 키 content_"+definition.id+" 별칭");
                // 자동 가입: 옛 정의(autoJoin 없음)는 원본의 모든 목록, autoJoin:false는 세이브 해석 목록(Growth)만. 상점 진열은 MEMBERS 줄이 정한다.
                var members=definition.files.Keys.Where(k=>k.StartsWith("MEMBERS/",StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
                foreach(var m in Memberships(all,template.source))
                    if((definition.autoJoin || m.registry is GrowthRegistrySO) && !members.Contains("MEMBERS/"+AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m.registry))+"/"+m.field+".json"))
                        item.changes.Add("목록 가입 "+m.registry.name+"/"+m.field);
                Describe(item,new Entry{id=definition.id,group=ProjectContentVariants.Folder,source=template.source,title=definition.title},definitions);
                foreach(string referrer in Referrers(definition.id)) item.changes.Add("참조를 새 에셋으로 교체 "+referrer);
            });
        }
        return items;
    }
    private static void Guard(Item item,Action read)
    {
        try{ read(); }
        catch(Exception e) when(ProjectContentStore.IsDataError(e)){ item.error=e.Message; item.selected=false; }
    }
    private static bool Bakes(string file)=>file=="parameters.json" || file.StartsWith("LISTS/",StringComparison.Ordinal) || file.StartsWith("MEMBERS/",StringComparison.Ordinal);
    // 새 원소의 값 키(effects/@<새 id>/value)는 구조를 적용해야 경로가 생긴다. 적용은 이 안에서만 하고 끝에 되돌린다.
    private static void Describe(Item item,Entry entry,ProjectContentVariants.Definition[] definitions)
    {
        ProjectParameterBindings.WithStructure(entry,item.files,()=>{
            var fields=ProjectParameters.Fields(entry.source,labels:true).ToDictionary(f=>f.path,StringComparer.Ordinal);
            foreach(var pair in item.values)
            {
                if(!fields.TryGetValue(pair.Key,out var field)) throw new InvalidDataException("이 판에 없는 항목 "+pair.Key);
                string data=(string)pair.Value, shown=data;
                string Shown(string id)=>Array.Find(definitions,d=>d.id==id) is {} d ? "새 콘텐츠 "+d.title :
                    Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(id)) is {Length:>0} name ? name : id;
                if(field.IsReference) shown=data.Length==0 ? "(없음)" : Shown(data);
                if(field.IsReferenceList) shown=ProjectParameters.ReferenceIds(data) is {Length:>0} ids ? string.Join(",",ids.Select(Shown)) : "(없음)";
                // 음원은 카탈로그 제목(Sound/ 아래 경로), 음원 목록은 원소마다 제목. 표에 없는 키는 그대로 보인다.
                string Sound(string key)=>key.Length==0 ? "(없음)" :
                    Array.Find(WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>(),r=>r?.key==key)?.title ?? key;
                if(field.type==typeof(AudioClip)) shown=Sound(data);
                if(field.IsAssetList) shown=data.Length==0 ? "(없음)" : string.Join(",",data.Split(',').Select(Sound));
                object now=field.read();
                string current=field.IsReference || field.IsAsset ? (now is UnityEngine.Object obj && obj!=null ? obj.name : "(없음)") :
                    field.IsReferenceList || field.IsAssetList ? (now is Array a && a.Length>0 ? string.Join(",",a.Cast<UnityEngine.Object>().Select(o=>o!=null ? o.name : "(없음)")) : "(없음)") :
                    field.type==typeof(Color) ? field.Format(now) :
                    Convert.ToString(now,CultureInfo.InvariantCulture);
                item.changes.Add(field.label+" ("+pair.Key+"): "+current+" → "+shown);
            }
        });
        item.changes.AddRange(ProjectStructure.Describe(entry,item.files,id=>ProjectParameterBindings.EntryFor(id)?.source));
    }
    private static IEnumerable<string> Referrers(string id)
    {
        foreach(string file in Directory.EnumerateFiles(ProjectContentStore.Root,"parameters.json",SearchOption.AllDirectories))
        {
            JObject values;
            try{ values=JObject.Parse(File.ReadAllText(file)); }
            catch(Exception e) when(ProjectContentStore.IsDataError(e)){ continue; }
            foreach(var pair in values)
                if(pair.Value.Type==JTokenType.String && Tokens((string)pair.Value).Contains(id))
                    yield return Path.GetDirectoryName(Path.GetRelativePath(ProjectContentStore.Root,file)).Replace('\\','/')+"/"+pair.Key;
        }
    }
    private static IEnumerable<(ScriptableObject registry,string field,System.Collections.IList list)> Memberships(Entry[] all,ScriptableObject template)
    {
        foreach(var entry in all)
            foreach(var (field,list) in ProjectContentVariants.Lists(entry.source))
                if(list!=null && list.Contains(template)) yield return (entry.source,field,list);
    }
    // 세이브 키 충돌을 피하려고 SOData·Resources 전체의 에셋 이름, 다른 에셋의 옛 키(formerAssetNames), 보물의 이름 키와 겹치지 않게 한다.
    // ResolveSaved*는 현재 이름을 먼저 보므로 겹치면 옛 세이브가 새 에셋으로 넘어간다.
    private static HashSet<string> Names()
    {
        var taken=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string guid in AssetDatabase.FindAssets("t:ScriptableObject",new[]{"Assets/SOData","Assets/Resources"}))
        {
            string path=AssetDatabase.GUIDToAssetPath(guid);
            taken.Add(Path.GetFileNameWithoutExtension(path));
            var type=AssetDatabase.GetMainAssetTypeAtPath(path);
            if(type==null || type.GetField("formerAssetNames")==null) continue;
            var asset=AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if(type.GetField("formerAssetNames").GetValue(asset) is string[] former) taken.UnionWith(former.Where(n=>!string.IsNullOrEmpty(n)));
            if(asset is TreasureSO treasure && !string.IsNullOrEmpty(treasure.itemName)) taken.Add(treasure.itemName);
        }
        return taken;
    }
    private static string NewPath(Entry template,string title,HashSet<string> taken)
    {
        string folder=Path.GetDirectoryName(AssetDatabase.GetAssetPath(template.source)).Replace('\\','/');
        var invalid=Path.GetInvalidFileNameChars();
        string stem=new string(title.Select(c=>Array.IndexOf(invalid,c)>=0 ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if(stem.Length==0) stem="content";
        string name=stem;
        for(int n=2;taken.Contains(name) || File.Exists(folder+"/"+name+".asset");n++) name=stem+" "+n.ToString(CultureInfo.InvariantCulture);
        taken.Add(name);
        return folder+"/"+name+".asset";
    }

    // 값 비교용 표기. 참조는 에셋 GUID, 변형(실행 중 복제본 또는 구운 새 에셋)은 content_<id>.
    private static string Key(UnityEngine.Object o,Dictionary<string,string> baked)
    {
        if(o==null) return "";
        var live=ProjectContentVariants.Entries.FirstOrDefault(e=>e.source==o);
        if(live!=null) return "content_"+live.id;
        if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long _)) return o.name;
        return baked!=null && baked.TryGetValue(guid,out var id) ? "content_"+id : guid;
    }
    private static Dictionary<string,string> Snapshot(ScriptableObject source,Func<UnityEngine.Object,string> key)
    {
        // formerAssetNames는 굽기가 새로 정한다(실행 중 복제본은 원본의 옛 이름을 그대로 들고 있다).
        // 표시 이름 필드는 변형(실행 중 복제본)에는 없고 구운 새 에셋에는 있다. 아래 (표시 이름)이 비교한다.
        string displayName=ProjectParameters.DisplayNameField(source);
        var values=ProjectParameters.Fields(source).Where(f=>!f.path.StartsWith("formerAssetNames/",StringComparison.Ordinal) && f.path!=displayName)
            .ToDictionary(f=>f.path,f=>f.IsReference ? key((UnityEngine.Object)f.read()) :
                f.IsReferenceList || f.IsAssetList ? string.Join(",",((Array)f.read() ?? Array.Empty<object>()).Cast<UnityEngine.Object>().Select(key)) :
                f.type==typeof(Color) ? f.Format(f.read()) :   // 8비트 "#RRGGBBAA"(DATA 값과 같은 정밀도)
                Convert.ToString(f.read(),CultureInfo.InvariantCulture),StringComparer.Ordinal);
        values["(표시 이름)"]=ProjectContentVariants.Title(source) ?? "";
        return values;
    }
    // 순서까지 비교한다(같은 시드의 보상·상점은 목록 순서를 따른다).
    private static List<string> Members(IEnumerable<ScriptableObject> registries,Func<UnityEngine.Object,string> key)=>
        registries.SelectMany(r=>ProjectContentVariants.Lists(r).Select(l=>r.name+"/"+l.field+": "+
            string.Join(",",l.list.Cast<UnityEngine.Object>().Select(key)))).ToList();
    // 검사(ProjectDataBakeCheck)가 저장 직전 실패를 넣어 되돌리기를 확인한다.
    internal static Action BeforeSaveForCheck;

    private static object Parse(ProjectParameters.Field field,string value,Dictionary<string,ScriptableObject> created)
    {
        if(!field.IsReference && !field.IsReferenceList) return field.Parse(value);
        if(field.readOnly) throw new InvalidDataException(field.path+" 은(는) 읽기 전용입니다.");
        ScriptableObject Target(string id,Type type)
        {
            var target=created.TryGetValue(id,out var made) ? made : AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(id));
            if(target==null || !type.IsInstanceOfType(target)) throw new InvalidDataException(field.path+" · 연결할 콘텐츠를 찾을 수 없습니다. "+id);
            return target;
        }
        if(field.IsReference) return value.Length==0 ? null : Target(value,field.type);
        var ids=ProjectParameters.ReferenceIds(value);
        var array=Array.CreateInstance(field.type.GetElementType(),ids.Length);
        for(int i=0;i<ids.Length;i++) array.SetValue(Target(ids[i],field.type.GetElementType()),i);
        return array;
    }
    // 문서 값 안의 참조 id. 참조 칸은 값 하나, 참조 목록 칸은 ","로 이은 id들이다(ProjectParameters.ReferenceIds).
    private static string[] Tokens(string value)=>value.Split(',');
    // 방 굽기(Assets/Editor/Map/ProjectRoomBake.cs)도 이 경로로 문서를 지운다. 비면 폴더까지 지운다.
    public static void Rewrite(string document,Func<Dictionary<string,string>,Dictionary<string,string>> next)
    {
        var files=ProjectParameters.Snapshot(document);
        ProjectContentStore.Save(document,files,next(files),_=>{});
        string folder=Path.Combine(ProjectContentStore.Root,document);
        if(Directory.Exists(folder) && !Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Any()) Directory.Delete(folder,true);
    }

    // 저장 뒤 실패 안내: 되돌릴 파일만 적는다(Git 전체 되돌리기는 다른 작업까지 지운다).
    private static string Undoing(IEnumerable<Item> items,IEnumerable<ScriptableObject> touched,IEnumerable<ScriptableObject> created)=>
        "Git으로 이 파일만 되돌리세요: "+string.Join(", ",items.Select(i=>"DATA/"+i.document).Concat(touched.Select(AssetDatabase.GetAssetPath)))+
        "\n새 에셋 삭제: "+string.Join(", ",created.Select(AssetDatabase.GetAssetPath));
    // documents: Plan()의 Item.document. 계획을 다시 읽어 디스크의 현재 문서를 굽는다.
    public static string Execute(ICollection<string> documents,bool requireCleanGit=true)
    {
        string blocked=Blocker(requireCleanGit:false);
        if(blocked!=null) throw new InvalidOperationException(blocked);
        ProjectContentStore.RecoverPending();
        var items=Plan().Where(i=>documents.Contains(i.document)).ToList();
        if(items.Count==0) return "구울 문서를 고르지 않았습니다.";
        var broken=items.Where(i=>i.error!=null).ToArray();
        if(broken.Length>0) throw new InvalidDataException("오류가 있는 문서는 구울 수 없습니다.\n"+string.Join("\n",broken.Select(i=>i.document+" · "+i.error)));
        var all=ProjectParameterBindings.All();
        var registries=all.Select(e=>e.source).Where(ProjectContentVariants.IsRegistry).ToArray();
        var originals=items.Where(i=>!i.variant).Select(i=>i.entry.source).Distinct().ToArray();
        // 굽기가 쓰는 에셋(원본·레지스트리)도 깨끗해야 실패했을 때 그 파일만 Git으로 되돌릴 수 있다.
        if(requireCleanGit && GitBlocker(ProjectDataConnection.Checkout,originals.Concat(registries).Select(AssetDatabase.GetAssetPath).Distinct()) is string uncommitted)
            throw new InvalidOperationException(uncommitted);
        ProjectParameterBindings.ValidatePublished();
        var definitions=ProjectContentVariants.Definitions(strict:true).ToArray();
        var variantIds=definitions.Select(d=>d.id).ToHashSet(StringComparer.Ordinal);
        var baking=items.Where(i=>i.variant).Select(i=>i.definition.id).ToHashSet(StringComparer.Ordinal);
        foreach(var item in items)
            foreach(var pair in item.values)
                if(pair.Value.Type==JTokenType.String && Tokens((string)pair.Value).FirstOrDefault(t=>variantIds.Contains(t) && !baking.Contains(t)) is string unbaked)
                    throw new InvalidDataException(item.title+"/"+pair.Key+" 이(가) 굽지 않는 새 콘텐츠를 참조합니다. 그 콘텐츠도 함께 고르세요. "+unbaked);
        // 실행 중 새 콘텐츠는 DATA 값이 적용되기 전의 원본 .asset을 복제한다. 원본 수치만 구우면 남은 새 콘텐츠가
        // 자기 parameters에 없는 항목에서 구운 값을 물려받아 바뀌므로 함께 고르게 한다.
        // 원본의 목록 원소(LISTS)·가입(MEMBERS)을 구우면 남은 새 콘텐츠가 원소를 물려받거나 잃고, 자동 가입한 목록도 바뀐다.
        // 삭제 표시된 새 콘텐츠는 고를 수 없으므로 여기서 빼고 미리보기 줄로 알린다.
        foreach(var item in items.Where(i=>!i.variant))
        {
            bool structured=item.files.Keys.Any(k=>k.StartsWith("LISTS/",StringComparison.Ordinal) || k.StartsWith("MEMBERS/",StringComparison.Ordinal));
            foreach(var d in definitions.Where(d=>d.template==item.entry.id && !baking.Contains(d.id) && !ProjectStructure.IsRemoved(d.files)))
            {
                var own=ProjectParameters.Values(d.files);
                if(structured)
                    throw new InvalidDataException(item.title+" 을(를) 원본으로 하는 새 콘텐츠 "+d.title+" 의 목록 원소나 가입이 바뀝니다. 그 콘텐츠도 함께 고르세요. "+d.id);
                // 원본의 표시 이름은 변형이 title로 덮으므로 물려받지 않는다.
                if(item.values.Properties().Any(p=>own[p.Name]==null && p.Name!=ProjectParameters.DisplayNameField(item.entry.source)))
                    throw new InvalidDataException(item.title+" 을(를) 원본으로 하는 새 콘텐츠 "+d.title+" 의 값이 바뀝니다. 그 콘텐츠도 함께 고르세요. "+d.id);
            }
        }

        Dictionary<string,Dictionary<string,string>> expected=null;
        List<string> expectedMembers=null;
        // 새 에셋이 들어갈 목록: 굽기 전 플레이에서 그 변형 복사본이 든 목록(autoJoin·MEMBERS를 반영한 결과).
        var joins=new Dictionary<string,(ScriptableObject registry,string field)[]>(StringComparer.Ordinal);
        ProjectParameterBindings.WithPublished(()=>{
            string LiveKey(UnityEngine.Object o)=>Key(o,null);
            ScriptableObject Copy(Item i)=>ProjectContentVariants.Entries.FirstOrDefault(e=>e.id==i.definition.id)?.source ?? throw new InvalidDataException("새 콘텐츠를 적용하지 못했습니다. "+i.document);
            expected=items.ToDictionary(i=>i.document,i=>Snapshot(i.variant ? Copy(i) : i.entry.source,LiveKey));
            expectedMembers=Members(registries,LiveKey);
            foreach(var item in items.Where(i=>i.variant))
            {
                var copy=Copy(item);
                joins[item.document]=registries.SelectMany(r=>ProjectContentVariants.Lists(r).Where(l=>l.list!=null && l.list.Contains(copy)).Select(l=>(r,l.field))).ToArray();
            }
            // 실행 중 목록은 원래 내용 + 그 밖의 항목(엔트리 id 순)이다. 구운 항목은 원래 내용 끝으로 옮겨지므로 남는 항목보다 id가 앞서야 순서가 같다.
            var bakedIds=new HashSet<string>(baking,StringComparer.Ordinal);
            foreach(var item in items.Where(i=>!i.variant && i.files.Any(p=>p.Key.StartsWith("MEMBERS/",StringComparison.Ordinal) && (bool)JObject.Parse(p.Value)["included"])))
                bakedIds.Add(item.entry.id);
            foreach(var registry in registries)
                foreach(var (field,list) in ProjectContentVariants.Lists(registry))
                {
                    if(list==null) continue;
                    var original=ProjectStructure.Original(list);
                    var others=list.Cast<ScriptableObject>().Where(o=>o!=null && !original.Contains(o)).ToArray();
                    var bakedHere=others.Select(ProjectParameterBindings.Reference).Where(bakedIds.Contains).ToArray();
                    var left=others.Where(o=>!bakedIds.Contains(ProjectParameterBindings.Reference(o)) &&
                        bakedHere.Any(b=>string.CompareOrdinal(ProjectParameterBindings.Reference(o),b)<0)).ToArray();
                    if(left.Length>0)
                        throw new InvalidDataException(registry.name+"/"+field+" 순서가 달라집니다. 함께 고르세요: "+string.Join(", ",left.Select(o=>ProjectContentVariants.Title(o) ?? o.name)));
                }
        });

        // 저장 전에 실패하면 만든 에셋을 지우고 바꾼 에셋을 이 스냅숏으로 되돌린다(Undo 대신: DATA는 되돌아가지 않으므로 Ctrl+Z가 둘을 어긋나게 한다).
        var touched=registries.Concat(originals).Distinct().ToArray();
        var snapshots=touched.Select(t=>(asset:t,json:EditorJsonUtility.ToJson(t),dirty:EditorUtility.IsDirty(t))).ToArray();
        var createdPaths=new List<string>();
        var created=new Dictionary<string,ScriptableObject>(StringComparer.Ordinal);   // 변형 id → 새 에셋
        var baked=new Dictionary<string,string>(StringComparer.Ordinal);              // 새 GUID → 변형 id
        // 레지스트리 끝에 새로 넣는 항목. 실행 중 Rebuild와 같은 엔트리 id 순(원본 GUID와 변형 id를 섞어 Ordinal)으로 넣어야 같은 시드의 보상·상점이 같다.
        var additions=new List<(ScriptableObject registry,string field,string id,ScriptableObject asset)>();
        try
        {
            foreach(var item in items.Where(i=>i.variant))
            {
                // 실행 중 복제본처럼 DATA 값이 적용되지 않은 원본 파일을 복사한다(원본 수치는 아래에서 따로 굽는다).
                // AssetDatabase.CopyAsset은 복사 전에 변경 표시가 있는 에셋을 모두 저장한다(다른 창에서 고치던 에셋까지). 파일을 복사하고 가져온다.
                string path=item.path;
                File.Copy(AssetDatabase.GetAssetPath(item.entry.source),path);
                createdPaths.Add(path);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var asset=AssetDatabase.LoadAssetAtPath<ScriptableObject>(path) ?? throw new IOException("복사한 에셋을 가져오지 못했습니다. "+path);
                asset.name=Path.GetFileNameWithoutExtension(path);   // 파일 복사는 원본의 m_Name을 그대로 둔다(CopyAsset은 파일 이름으로 바꿨다). 세이브 키가 이 이름이다
                ProjectContentVariants.Name(asset,item.definition.title);
                asset.GetType().GetField("formerAssetNames")?.SetValue(asset,new[]{"content_"+item.definition.id});
                EditorUtility.SetDirty(asset);
                foreach(var (registry,field) in joins[item.document]) additions.Add((registry,field,item.definition.id,asset));
                created[item.definition.id]=asset;
                baked[AssetDatabase.AssetPathToGUID(path)]=item.definition.id;
            }
            // 원본의 가입(MEMBERS)을 레지스트리 에셋에 쓴다.
            foreach(var item in items.Where(i=>!i.variant))
                foreach(var pair in item.files.Where(p=>p.Key.StartsWith("MEMBERS/",StringComparison.Ordinal)))
                {
                    var parts=pair.Key.Split('/');
                    var registry=ProjectParameterBindings.EntryFor(parts[1])?.source ?? throw new InvalidDataException(item.document+"/"+pair.Key+" · 가입할 레지스트리를 찾을 수 없습니다.");
                    string field=Path.GetFileNameWithoutExtension(parts[2]);
                    var list=Array.Find(ProjectContentVariants.Lists(registry),l=>l.field==field).list ?? throw new InvalidDataException(item.document+"/"+pair.Key+" · 레지스트리에 없는 목록입니다.");
                    var source=item.entry.source;
                    if((bool)JObject.Parse(pair.Value)["included"]){ if(!list.Contains(source)) additions.Add((registry,field,item.entry.id,source)); continue; }
                    while(list.Contains(source)) list.Remove(source);
                    EditorUtility.SetDirty(registry);
                }
            foreach(var group in additions.GroupBy(a=>(a.registry,a.field)))
            {
                var list=Array.Find(ProjectContentVariants.Lists(group.Key.registry),l=>l.field==group.Key.field).list;
                foreach(var a in group.OrderBy(a=>a.id,StringComparer.Ordinal)) list.Add(a.asset);
                EditorUtility.SetDirty(group.Key.registry);
            }
            // 값을 쓰기 전에 목록 원소(LISTS)를 에셋에 영구 적용한다. 새 원소가 있어야 그 값 경로(effects/@<id>/…)가 Fields에 생긴다.
            foreach(var item in items.Where(i=>i.files.Keys.Any(k=>k.StartsWith("LISTS/",StringComparison.Ordinal))))
            {
                var target=item.variant ? created[item.definition.id] : item.entry.source;
                ProjectStructure.Apply(item.variant ? new Entry{id=item.definition.id,group=ProjectContentVariants.Folder,source=target,title=item.definition.title} : item.entry,item.files);
                ProjectStructure.Commit(target);
                EditorUtility.SetDirty(target);
            }
            // 모두 해석한 뒤에 쓴다. 해석이나 쓰기가 실패하면 아래 catch가 스냅숏으로 되돌린다(저장 전까지는 원자적이다).
            var writes=new List<(ScriptableObject target,ProjectParameters.Field field,object value)>();
            foreach(var item in items)
            {
                var target=item.variant ? created[item.definition.id] : item.entry.source;
                var fields=ProjectParameters.Fields(target).ToDictionary(f=>f.path,StringComparer.Ordinal);
                foreach(var pair in item.values)
                {
                    if(!fields.TryGetValue(pair.Key,out var field)) throw new InvalidDataException(item.document+" · 이 판에 없는 항목 "+pair.Key);
                    writes.Add((target,field,Parse(field,(string)pair.Value,created)));
                }
            }
            foreach(var w in writes){ w.field.write(w.value); EditorUtility.SetDirty(w.target); }
            BeforeSaveForCheck?.Invoke();
        }
        catch
        {
            foreach(string path in createdPaths) AssetDatabase.DeleteAsset(path);
            foreach(var (asset,json,dirty) in snapshots)
            {
                EditorJsonUtility.FromJsonOverwrite(json,asset);
                ProjectStructure.Commit(asset);   // 적용해 둔 LISTS 추적을 버린다(되돌린 목록이 기준이다)
                if(!dirty) EditorUtility.ClearDirty(asset);
            }
            throw;
        }
        // 굽기가 바꾼 에셋만 저장한다. 다른 창에서 고치던 에셋을 함께 저장하지 않는다.
        foreach(var asset in created.Values.Concat(touched)) AssetDatabase.SaveAssetIfDirty(asset);

        // 원본은 구운 파일(parameters·LISTS·MEMBERS)만 지우고 삭제 표시는 남긴다. 변형은 폴더 전체.
        try
        {
            foreach(var item in items)
                Rewrite(item.document,files=>item.variant ? new Dictionary<string,string>() : files.Where(p=>!Bakes(p.Key)).ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal));
            // 남은 문서가 구운 변형을 가리키면 새 에셋 GUID로 바꾼다.
            var guids=created.ToDictionary(p=>p.Key,p=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(p.Value)),StringComparer.Ordinal);
            foreach(string file in Directory.EnumerateFiles(ProjectContentStore.Root,"parameters.json",SearchOption.AllDirectories).ToArray())
            {
                string document=Path.GetDirectoryName(Path.GetRelativePath(ProjectContentStore.Root,file)).Replace('\\','/');
                var values=JObject.Parse(File.ReadAllText(file));
                bool changed=false;
                foreach(var pair in values.Properties().ToArray())
                {
                    if(pair.Value.Type!=JTokenType.String) continue;
                    var tokens=Tokens((string)pair.Value);
                    if(!tokens.Any(guids.ContainsKey)) continue;
                    pair.Value=string.Join(",",tokens.Select(t=>guids.TryGetValue(t,out var guid) ? guid : t)); changed=true;
                }
                if(changed) Rewrite(document,files=>new Dictionary<string,string>(files){["parameters.json"]=ProjectContentStore.Json(values)});
            }
        }
        catch(Exception e) when(ProjectContentStore.IsDataError(e))
        { throw new IOException("구운 에셋은 저장했지만 DATA 문서를 정리하지 못했습니다. "+e.Message+"\n"+Undoing(items,touched,created.Values),e); }

        Dictionary<string,Dictionary<string,string>> actual=null;
        List<string> actualMembers=null;
        ProjectParameterBindings.WithPublished(()=>{
            string BakedKey(UnityEngine.Object o)=>Key(o,baked);
            actual=items.ToDictionary(i=>i.document,i=>Snapshot(i.variant ? created[i.definition.id] : i.entry.source,BakedKey));
            actualMembers=Members(registries,BakedKey);
        });
        var differences=new List<string>();
        foreach(var item in items)
            foreach(string path in expected[item.document].Keys.Union(actual[item.document].Keys))
            {
                expected[item.document].TryGetValue(path,out var before); actual[item.document].TryGetValue(path,out var after);
                if(before!=after) differences.Add(item.title+"/"+path+": 굽기 전 "+before+" · 구운 뒤 "+after);
            }
        differences.AddRange(expectedMembers.Except(actualMembers).Select(m=>"목록이 달라짐 "+m));
        foreach(var item in items.Where(i=>i.variant))
        {
            string alias="content_"+item.definition.id;
            foreach(var growth in registries.OfType<GrowthRegistrySO>())
            {
                var asset=created[item.definition.id];
                UnityEngine.Object resolved=asset switch {ItemSO=>growth.ResolveSavedItem(alias),EquipmentSO=>growth.ResolveSavedEquipment(alias),
                    TreasureSO=>growth.ResolveSavedTreasure(alias),MinionDataSO=>growth.ResolveSavedMinion(alias),_=>asset};
                bool member=ProjectContentVariants.Lists(growth).Any(l=>l.list.Contains(asset));
                if(member && resolved!=asset) differences.Add(item.title+" · 옛 세이브 키 "+alias+" 를 새 에셋으로 해석하지 못함");
            }
        }
        if(differences.Count>0)
            throw new InvalidDataException("구운 값이 굽기 전 플레이 값과 다릅니다.\n"+string.Join("\n",differences.Take(20))+"\n"+Undoing(items,touched,created.Values));
        string summary=$"원본 수치 {items.Count(i=>!i.variant)}개, 새 콘텐츠 {created.Count}개를 구웠습니다. 굽기 전 플레이 값과 같습니다.";
        foreach(var asset in created.Values) summary+="\n새 에셋 "+AssetDatabase.GetAssetPath(asset);
        Debug.Log("[DATA 굽기] "+summary);
        return summary;
    }
}
#endif
