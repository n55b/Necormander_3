#if UNITY_EDITOR || LEVEL_WORKSHOP
// 초안 쓰기·복구 파일·종료 훅은 제작실 전용이다. 배포판에는 체크아웃이 없어(Authoring=false) 닿지 않으므로 컴파일하지 않는다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 문서 경로(entry.Document)마다 basis·초안·실행 취소 스택 하나. 화면을 오가거나 시험을 다녀와도 남는다.
// 미저장 초안은 체크아웃 Library/ProjectContent/Drafts/<URI 인코딩 문서>.json에도 둔다(자동 점검은 TestFolder). 바뀌면 Tick이 0.5초 안에 쓰고 깨끗해지면 바로 지운다.
// 창 시작의 Recover가 지난 실행의 파일을 live가 아닌 미저장 초안으로 되살린다. Clear는 메모리만 비운다(프로젝트 연결·검사). '저장 안 함'은 파일까지 지우는 Discard다.
// 초안 = parameters.json 값(values) + 그 밖의 파일(files: definition.json·LISTS·MEMBERS·removed.json).
// live 초안은 바뀔 때마다 살아 있는 SO에 적용한다(구조 → 값 → 변형 이름 → 레지스트리 목록 → 필드 목록).
internal static class DraftStore
{
    internal sealed class Draft
    {
        internal Entry entry;                            // ReloadCheckout이 변형 SO를 새로 만들면 Open이 새 엔트리로 바꾼다
        internal Dictionary<string,string> basis;        // 마지막으로 읽거나 저장한 문서 파일들
        internal JObject published;                      // basis의 parameters.json
        internal JObject values;                         // 초안 = 저장할 parameters.json 전체
        internal Dictionary<string,string> files;        // 초안의 parameters.json 밖 파일
        internal bool live;                              // 화면이 연 초안: 바뀔 때마다 살아 있는 SO에 바로 적용한다
        internal List<ProjectParameters.Field> fields;   // 구조가 바뀌면 Refields가 다시 만든다
        internal Dictionary<string,ProjectParameters.Field> byPath;
        internal readonly Stack<string> undo=new(), redo=new();
        internal string lastPath;                        // 같은 필드를 연달아 고치면 실행 취소 한 번으로 묶는다
        // 파일 비교는 JSON 값으로 한다. 손으로 고친 파일의 들여쓰기만 달라도 미저장으로 보이지 않게.
        internal bool Dirty=>!JToken.DeepEquals(values,published) || !Same(files,Others(basis));
        internal bool StructureChanged=>files.Keys.Any(ProjectStructure.IsStructure);
        internal string Title=>files.TryGetValue("definition.json",out var json) ? (string)JObject.Parse(json)["title"] : null;
        // 이 판의 SO에 없는 키: 새 판에서 만든 문서이거나 이 판에서 지운 필드가 남은 문서다. 매번 계산하므로 정리·Rebase 뒤 바로 풀린다.
        // 초안 LISTS의 새 원소 값은 그 원소가 아직 SO에 없어도(live가 아닌 미저장 초안) 이 판의 키다. 실제 검증은 저장이 구조를 적용한 뒤 한다.
        internal string[] Unknown
        {
            get
            {
                var added=new HashSet<string>(StringComparer.Ordinal);
                foreach(var pair in files)
                {
                    var parts=pair.Key.Split('/');
                    if(parts.Length!=3 || parts[0]!="LISTS" || !parts[2].EndsWith(".json",StringComparison.Ordinal)) continue;
                    try{ if(JObject.Parse(pair.Value) is var data && data["type"]!=null && data["removed"]?.Value<bool>()!=true) added.Add(parts[1]+"/@"+Uri.EscapeDataString(parts[2].Substring(0,parts[2].Length-5))+"/"); }
                    catch(Exception e) when(ProjectContentStore.IsDataError(e)){}
                }
                return values.Properties().Select(p=>p.Name).Where(k=>!byPath.ContainsKey(k) && !added.Any(a=>k.StartsWith(a,StringComparison.Ordinal))).ToArray();
            }
        }
        // 이 판이 모르는 파일: 변형의 definition.json과 구조 파일 밖의 것.
        internal string[] UnknownFiles=>files.Keys.Where(k=>!(k=="definition.json" && entry.group==ProjectContentVariants.Folder) && !ProjectStructure.IsStructure(k))
            .OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        internal string Blocked
        {
            get
            {
                var u=Unknown;
                if(u.Length>0) return "이 판에 없는 항목 "+u.Length+"개 ("+u[0]+") · 제작판을 갱신하세요";
                var f=UnknownFiles;
                return f.Length==0 ? null : "이 판에 없는 파일 "+f.Length+"개 ("+f[0]+") · 제작판을 갱신하세요";
            }
        }
        internal string Value(ProjectParameters.Field f)=>values.TryGetValue(f.path,out var v) ? (string)v : ProjectParameters.Original(entry.source,f);
        internal bool Changed(ProjectParameters.Field f)=>values.ContainsKey(f.path);
        internal bool Unsaved(ProjectParameters.Field f)=>!JToken.DeepEquals(values[f.path],published[f.path]);
        internal Draft(Entry entry,Dictionary<string,string> basis){ this.entry=entry; Refields(this); Rebase(basis); }
        internal void Rebase(Dictionary<string,string> files)
        { basis=files; published=ProjectParameters.Values(files); values=(JObject)published.DeepClone(); this.files=Others(files); lastPath=null; }
    }
    private static readonly Dictionary<string,Draft> drafts=new(StringComparer.Ordinal);
    private static readonly List<Draft> previewed=new();
    internal static bool Previewing=>previewed.Count>0;
    // 최근에 고친 칸(문서, 경로), 맨 앞이 가장 최근, 최대 8개. 시험 중 F7 '최근' 탭이 앞 4개를 보인다(이관 계획 P6 명세 5.1·5.2).
    internal static readonly List<(string document,string path)> Recent=new();
    internal static IEnumerable<Draft> All=>drafts.Values;
    internal static IEnumerable<Draft> Unsaved=>drafts.Values.Where(d=>d.Dirty);
    private static readonly HashSet<Draft> pending=new();   // 더러워졌고 아직 쓰지 않은 초안
    private static float next;                              // 다음 Tick 쓰기 시각(realtimeSinceStartup)
    private static bool recovered;                          // 이 메모리로 복구 파일을 읽었다. Clear·Reset이 끈다
    private static readonly HashSet<string> kept=new(StringComparer.Ordinal);   // Recover가 되살리지 못한 문서: 다음 Recover까지 그 파일을 쓰지도 지우지도 않는다
    internal static string TestFolder;                      // 자동 점검만(WorkshopSelfCheck.Awake)
    internal static string UserFolder=>ProjectDataConnection.Checkout is string c ? Path.Combine(c,"Library","ProjectContent","Drafts") : null;
    internal static string RecoveryPath(string document)=>Path.Combine(TestFolder ?? UserFolder,Uri.EscapeDataString(document)+".json");

    private static Dictionary<string,string> Others(Dictionary<string,string> f)=>
        f.Where(p=>p.Key!="parameters.json").ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
    private static bool Same(Dictionary<string,string> a,Dictionary<string,string> b)=>
        a.Count==b.Count && a.All(p=>b.TryGetValue(p.Key,out var other) && (p.Value==other || JToken.DeepEquals(Parse(p.Value),Parse(other))));
    private static JToken Parse(string json){ try{ return JToken.Parse(json); } catch(Newtonsoft.Json.JsonException){ return json; } }
    private static void Refields(Draft d)
    {
        d.fields=ProjectParameters.Fields(d.entry.source,labels:true);
        d.byPath=d.fields.ToDictionary(f=>f.path,StringComparer.Ordinal);
    }

    internal static Draft Open(Entry entry)
    {
        // ReloadCheckout(새 콘텐츠 생성·파일까지 지우기·전용 복제 롤백)은 변형 SO를 새로 만든다. 같은 문서의 초안(값·실행 취소·●·복구 파일)은 버리지 않는다:
        // 옛 SO가 파괴됐으면 새 엔트리에 다시 묶고(화면이 연 초안이면 새 SO에 다시 적용), 화면이 든 옛 엔트리(파괴된 SO)로 열면 지금 묶인 초안을 그대로 준다.
        if(drafts.TryGetValue(entry.Document,out var d) && (d.entry.source==entry.source || d.entry.source==null || entry.source==null))
        {   // 깨끗하면 팀원이 pull한 최신을 다시 읽는다. 화면이 연 초안이면 그 최신을 바로 적용한다.
            bool moved=d.entry.source==null && entry.source!=null;
            if(moved){ d.entry=entry; Refields(d); }
            if(!d.Dirty){ d.Rebase(ProjectParameters.Snapshot(entry.Document)); if(d.live) Apply(d); }
            else if(moved && d.live) Apply(d);
            return d;
        }
        return drafts[entry.Document]=new Draft(entry,ProjectParameters.Snapshot(entry.Document));
    }
    // 열지 않고 찾는다(목록의 미저장·삭제 표시).
    internal static Draft Find(string document)=>drafts.TryGetValue(document,out var d) ? d : null;
    // 초안 먼저 읽기(X25-1): 이 문서에 초안이 있으면 그 칸의 초안 값(Draft.Value: 바꾼 값, 아니면 원본값), 없으면 null(호출자는 살아 있는 SO를 읽는다).
    // live가 아닌 미저장 초안은 SO에 없으므로 목록 요약·경고·트리는 이 값을 먼저 본다. 묶이지 않은 원본 참조는 "(기존 연결)"이라 참조 해석은 호출자가 막는다.
    internal static string Pending(string document,string path)=>Find(document) is Draft d && d.byPath.TryGetValue(path,out var f) ? d.Value(f) : null;
    // 영구 삭제한 변형처럼 SO가 사라진 초안을 되돌리지 않고 버린다.
    internal static void Forget(string document){ if(drafts.Remove(document,out var d)){ previewed.Remove(d); pending.Remove(d); } Write(document,null); }

    // value가 null이거나 원본값과 같으면 키를 지운다(= 원본값으로). 파싱 실패는 예외로 화면에 알린다.
    internal static void Set(Draft d,ProjectParameters.Field f,string value)
    {
        if(value!=null && value!=ProjectParameters.Original(d.entry.source,f)) f.Parse(value); else value=null;
        if(d.lastPath!=f.path){ Push(d); d.lastPath=f.path; }   // Push가 lastPath를 비우므로 그 뒤에 넣는다
        // 쓸 때마다 맨 앞으로: 다른 문서를 고친 뒤 같은 칸으로 돌아와도(lastPath는 그대로) 가장 최근이 앞이다.
        var key=(d.entry.Document,f.path);
        Recent.Remove(key); Recent.Insert(0,key);
        if(Recent.Count>8) Recent.RemoveAt(8);
        if(value==null) d.values.Remove(f.path); else d.values[f.path]=value;
        AfterEdit(d,valuesOnly:true);
    }
    // 시험 중 F7: 미저장 초안을 시험 세계에 바로 적용한다. live가 아닌 초안은 시험이 끝나면 Preview(false)가 저장값으로 되돌리고(초안 ●는 남는다),
    // live 초안은 Set이 이미 적용했고 돌아오면 Preview(false)가 다시 적용한다.
    // 값 한 칸이라 구조가 그대로다: Set의 live 쓰기처럼 칸 목록을 다시 만들지 않는다(연출 카탈로그 슬라이더가 끊기지 않게).
    internal static void Tune(Draft d,ProjectParameters.Field f,string value)
    {
        Set(d,f,value);
        if(d.live) return;
        Apply(d,valuesOnly:true);
        if(!previewed.Contains(d)) previewed.Add(d);
    }
    // 구조 편집(ProjectStructure.AddElement 등)과 여러 값을 한 번에 바꾸는 편집. 실행 취소 한 번이다.
    internal static void Edit(Draft d,Action<Dictionary<string,string>,JObject> change)
    {
        Push(d);
        try{ change(d.files,d.values); }
        catch{ Restore(d,d.undo.Pop()); throw; }   // 도우미가 중간에 실패하면 초안을 편집 전으로(빈 실행 취소 칸도 남기지 않는다)
        AfterEdit(d);
    }
    // 변형 이름(definition.json title). 입력칸의 연속 편집은 실행 취소 한 번으로 묶는다.
    internal static void SetTitle(Draft d,string title)
    {
        title=title?.Trim() ?? "";
        if(title.Length is 0 or >64) throw new InvalidDataException("콘텐츠 이름을 1~64자로 입력하세요.");
        if(!d.files.TryGetValue("definition.json",out var json)) throw new InvalidOperationException("이름은 새 콘텐츠에서만 바꿉니다.");
        const string path="definition.json/title";
        if(d.lastPath!=path){ Push(d); d.lastPath=path; }
        var data=JObject.Parse(json); data["title"]=title;
        d.files["definition.json"]=ProjectContentStore.Json(data);
        AfterEdit(d);
    }
    internal static void ResetFields(Draft d,IEnumerable<ProjectParameters.Field> fields)
    { Push(d); foreach(var f in fields) d.values.Remove(f.path); AfterEdit(d); }
    internal static void Replace(Draft d,JObject values){ Push(d); d.values=values; AfterEdit(d); }
    internal static void Revert(Draft d)
    { Push(d); d.values=(JObject)d.published.DeepClone(); d.files=Others(d.basis); AfterEdit(d); }
    // [판 차이 정리]: 이 판에 없는 키와 파일을 초안에서 뺀다. 저장하면 3자 병합이 디스크에서도 지운다. 최신 제작판에서만 쓴다(문구로 알린다).
    internal static void DropUnknown(Draft d)
    {
        Push(d);
        foreach(var k in d.Unknown) d.values.Remove(k);
        foreach(var k in d.UnknownFiles) d.files.Remove(k);
        AfterEdit(d);
    }
    internal static bool Undo(Draft d)=>Swap(d,d.undo,d.redo);
    internal static bool Redo(Draft d)=>Swap(d,d.redo,d.undo);
    internal static string Save(Draft d)
    {
        if(d.Blocked is string reason) throw new InvalidOperationException(reason);
        try{ d.Rebase(ProjectParameters.Save(d.entry,d.basis,d.values,d.files)); }   // 저장 직후 살아 있는 SO에 적용
        catch{ if(d.live) Apply(d); throw; }   // 저장 검증이 저장값으로 되돌렸다. 화면의 초안은 그대로 보인다
        Persist(d);
        if(d.entry.group==ProjectContentVariants.Folder && d.Title is string title) ProjectContentVariants.Retitle(d.entry,title);
        previewed.Remove(d);
        Refields(d);
        return ProjectParameters.When(d.entry.source);
    }
    // 막히거나 저장에 실패한 문서(충돌 포함)는 건너뛰고 "제목 · 까닭"을 돌려준다. 하나 때문에 [모두 저장]·[모두 저장 후 계속]이 통째로 멈추지 않게 한다.
    internal static List<string> SaveAll()
    {
        var skipped=new List<string>();
        foreach(var d in Unsaved.ToArray())
        {
            if(d.Blocked is string reason){ skipped.Add(d.entry.Title+" · "+reason); continue; }
            try{ Save(d); }
            catch(Exception e) when(ProjectContentStore.IsDataError(e)){ skipped.Add(d.entry.Title+" · "+e.Message); }
        }
        return skipped;
    }
    // 화면이 연 초안 하나만 live다. 다른 초안은 저장값으로 돌아간다.
    internal static void Live(Draft d)
    {
        foreach(var other in drafts.Values.Where(o=>o.live && o!=d).ToArray()) Unlive(other);
        d.live=true; Apply(d);
    }
    internal static void Unlive(Draft d){ d.live=false; Apply(d,d.basis,d.published); }
    // 시험 동안 미저장 초안을 살아 있는 SO에 적용한다(구조 포함). 끄면 저장값으로 되돌리고 화면이 연 초안은 다시 적용한다.
    internal static void Preview(bool on)
    {
        if(on)
        {
            foreach(var d in Unsaved.ToArray()){ Apply(d); previewed.Add(d); }
            return;
        }
        foreach(var d in previewed) Apply(d,d.basis,d.published);
        previewed.Clear();
        foreach(var d in drafts.Values.Where(o=>o.live)) Apply(d);
    }
    internal static void Clear()
    {
        foreach(var d in drafts.Values.Where(o=>o.live).ToArray()) Unlive(d);
        Preview(false); drafts.Clear(); Recent.Clear();
        pending.Clear(); recovered=false; kept.Clear();   // 메모리만: 복구 파일은 그대로. 다음 Recover가 남긴 파일을 다시 읽는다
    }
    // '저장 안 함': 메모리의 초안과 그 복구 파일을 버린다. 되살리지 못해 남긴 파일은 둔다.
    internal static void Discard(){ foreach(var document in drafts.Keys) Write(document,null); Clear(); }
    // 내용이 바뀐 뒤: 더러우면 Tick이 쓰고, 깨끗해지면(저장·변경 취소·되돌리기) 바로 지운다.
    private static void AfterEdit(Draft d,bool valuesOnly=false){ if(d.live) Apply(d,valuesOnly); Persist(d); }
    private static void Persist(Draft d)
    {
        if(!ProjectContentStore.Authoring) return;
        if(d.Dirty){ pending.Add(d); return; }
        pending.Remove(d); Write(d.entry.Document,null);
    }
    // 제작실 창·시험 도구막대의 Update. 슬라이더·입력의 매 프레임 fsync를 막는다.
    // ponytail: 강제 종료 직전 0.5초의 편집은 잃는다. 줄이려면 간격을 줄인다.
    internal static void Tick(){ if(pending.Count>0 && Time.realtimeSinceStartup>=next) Flush(); }
    // 남은 쓰기를 지금: Tick, Application.quitting(편집기 Play 종료·제작판 종료), 검사.
    internal static void Flush()
    {
        next=Time.realtimeSinceStartup+.5f;
        foreach(var d in pending) if(Find(d.entry.Document)==d) Store(d);   // Forget·Open 교체로 빠진 초안은 쓰지 않는다
        pending.Clear();
    }
    private static void Store(Draft d)=>Write(d.entry.Document,ProjectContentStore.Json(new JObject
        {["basis"]=JObject.FromObject(d.basis),["values"]=d.values.DeepClone(),["files"]=JObject.FromObject(d.files)}));
    private static void Write(string document,string json)   // null = 지운다. 디스크 문제는 경고만, 편집은 막지 않는다
    {
        if(!ProjectContentStore.Authoring || kept.Contains(document)) return;
        try
        {
            string path=RecoveryPath(document);
            if(json!=null) ProjectContentStore.ReplaceFile(path,json); else if(File.Exists(path)) File.Delete(path);
        }
        catch(Exception e) when(ProjectContentStore.IsDataError(e) || e is UnauthorizedAccessException)
        { Debug.LogWarning("[Workshop] 초안 복구 파일을 쓰지 못했습니다 · "+document+" · "+e.Message); }
    }
    // 지난 실행의 복구 파일을 live가 아닌 미저장 초안으로 되살린다. 창 시작·연결이 화면을 그리기 전에 부르고 Clear 뒤 한 번만 읽는다.
    // 내 변경(저장된 basis→초안)을 지금 디스크 위에 다시 얹는다(저장의 3자 병합, 양쪽이 바꾼 칸은 내 값). 그래서 basis는 늘 지금 디스크다.
    // 이 판에 없는 문서(다른 브랜치의 새 콘텐츠)·읽지 못한 파일은 지우지 않는다. 메모리에 있는 문서는 메모리가 이긴다.
    internal static (int restored,int overlapped) Recover(Func<string,Entry> resolve)
    {
        if(recovered || !ProjectContentStore.Authoring) return default;
        recovered=true;
        string folder=TestFolder ?? UserFolder;
        if(!Directory.Exists(folder)) return default;
        int restored=0, overlapped=0;
        foreach(string path in Directory.GetFiles(folder,"*.json"))
        {
            string document=Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(path));
            if(drafts.ContainsKey(document)) continue;
            try
            {
                var saved=JObject.Parse(File.ReadAllText(path));
                var entry=resolve(document) ?? throw new InvalidDataException("이 판에 없는 문서");
                var basis=Strings(saved["basis"]); var mine=Strings(saved["files"]);
                mine["parameters.json"]=saved["values"].ToString();
                var disk=ProjectParameters.Snapshot(document);
                var merged=new Dictionary<string,string>(disk,StringComparer.Ordinal);
                var overlaps=new List<string>();
                foreach(string key in basis.Keys.Union(mine.Keys))
                {
                    string none=key=="parameters.json" ? "{}" : null;   // 값 파일은 없음 = 빈 값: 칸 단위로 합친다
                    var b=Token(basis.GetValueOrDefault(key,none)); var m=Token(mine.GetValueOrDefault(key,none));
                    if(JToken.DeepEquals(b,m)) continue;
                    var now=Onto(b,m,Token(merged.GetValueOrDefault(key,none)),document+"/"+key,overlaps);
                    if(now==null) merged.Remove(key); else merged[key]=ProjectContentStore.Json(now);
                }
                var d=new Draft(entry,disk);
                Push(d);   // 실행 취소 한 번 = 저장된 상태
                d.values=ProjectParameters.Values(merged); d.files=Others(merged);
                if(!d.Dirty){ Write(document,null); continue; }
                drafts[document]=d; restored++;
                if(overlaps.Count>0){ overlapped++; Debug.Log("[Workshop] 그사이 바뀐 칸을 내 값으로 둡니다: "+string.Join(", ",overlaps)); }
            }
            catch(Exception e)
            {   // 같은 문서를 이번 실행에서 고쳐도 이 파일을 덮거나 지우지 않는다(git 충돌 표시·잠금처럼 고친 뒤 다음 Recover가 다시 읽는다)
                kept.Add(document);
                Debug.LogWarning("[Workshop] 초안 복구 파일을 되살리지 못해 남겨 둡니다(이번 실행은 이 문서의 복구 파일을 쓰지 않습니다): "+path+" · "+e.Message);
            }
        }
        return (restored,overlapped);
    }
    private static JToken Token(string json)=>json==null ? null : JToken.Parse(json);   // 깨진 디스크 파일은 예외 → 복구 파일을 남긴다(DraftStore.Parse의 문자열 대체를 쓰지 않는다)
    private static Dictionary<string,string> Strings(JToken t)=>((JObject)t).Properties().ToDictionary(p=>p.Name,p=>(string)p.Value,StringComparer.Ordinal);
    // 저장의 3자 병합. 양쪽이 다르게 바꾼 칸은 내 값으로 고르고 경로를 모은다(Merge는 같은 basis·mine·disk의 choices를 따른다).
    private static JToken Onto(JToken basis,JToken mine,JToken disk,string path,List<string> overlaps)
    {
        var choices=new Dictionary<string,ProjectContentStore.Conflict>(StringComparer.Ordinal);
        while(true)
            try{ return ProjectContentStore.Merge(basis,mine,disk,path,choices); }
            catch(ProjectContentStore.Conflict c){ c.useMine=true; choices[c.field]=c; overlaps.Add(c.field); }
    }

    private static void Apply(Draft d,bool valuesOnly=false)=>Apply(d,d.files,d.values,valuesOnly);
    // 구조 → 값 → 변형 이름 → 레지스트리 목록 → 필드 목록. 시험 씬의 바인딩이 되덮지 않게 적용됨으로 표시한다.
    // valuesOnly: 값 한 칸 쓰기(Set). 구조 파일이 그대로라 칸 목록이 같으므로 d.byPath로 적용하고 다시 만들지 않는다(값은 칸 목록을 바꾸지 않는다).
    // ponytail: 연출 카탈로그(칸 약 2,800)의 live 쓰기 한 번이 칸 목록을 두 번 만들어 85ms였다(P6-2 측정). 그래도 끊기면 Fields를 소스·구조 판별로 캐시한다.
    private static void Apply(Draft d,Dictionary<string,string> files,JObject values,bool valuesOnly=false)
    {
        var source=d.entry.source;
        if(source==null) return;
        try{ ProjectStructure.Apply(d.entry,files); }
        catch(Exception e) when(ProjectContentStore.IsDataError(e))
        {   // 다른 판의 구조 파일: 구조 없이 값만 적용한다(바인딩 Load와 같다). 저장 검증은 그대로 막는다.
            Debug.LogWarning("[DATA] "+d.entry.Document+" · "+e.Message+" · 구조를 적용하지 않습니다.");
            ProjectStructure.Apply(d.entry,ProjectStructure.None);
        }
        ProjectParameters.Apply(source,values,valuesOnly ? d.byPath : null);
        if(d.entry.group==ProjectContentVariants.Folder && files.TryGetValue("definition.json",out var json) &&
            (string)JObject.Parse(json)["title"] is string title) ProjectContentVariants.Name(source,title);
        ProjectParameterBindings.Rebuild();
        ProjectParameterBindings.MarkLoaded(source);
        if(!valuesOnly) Refields(d);
    }
    private static string Snapshot(Draft d)=>new JObject{["v"]=d.values.DeepClone(),["f"]=JObject.FromObject(d.files)}.ToString(Newtonsoft.Json.Formatting.None);
    private static void Push(Draft d){ d.undo.Push(Snapshot(d)); d.redo.Clear(); d.lastPath=null; }
    private static bool Swap(Draft d,Stack<string> from,Stack<string> to)
    {
        if(from.Count==0) return false;
        to.Push(Snapshot(d));
        Restore(d,from.Pop());
        AfterEdit(d);
        return true;
    }
    private static void Restore(Draft d,string snapshot)
    {
        var state=JObject.Parse(snapshot);
        d.values=(JObject)state["v"];
        d.files=((JObject)state["f"]).Properties().ToDictionary(p=>p.Name,p=>(string)p.Value,StringComparer.Ordinal);
        d.lastPath=null;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        drafts.Clear(); previewed.Clear(); Recent.Clear(); pending.Clear(); recovered=false; kept.Clear();
        Application.quitting-=Flush; Application.quitting+=Flush;
    }
}
#endif
