#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Entry = ProjectParameterBindings.Entry;

// 묶음 화면(화면·연출·사운드 공용 골격, 이관 계획 P6 명세 D4·4.2): 보기 = 문서 몇 개(타입 순) + 칸 거름. 목록 행 = 묶음 하나, 상세 = 그 묶음의 칸(FieldRow).
// 묶음 = 목록 원소 하나("a/@id"·"a/0") · 최상위 중첩 칸 하나("a") · 같은 Header 아래 최상위 원시·색·벡터·원시 목록 칸("#Header", Header가 없으면 "#기본").
// 보기가 묶음 키(key)·순서(rank)를 바꿀 수 있고, byDocument 보기는 문서 하나가 한 행(키 "", 사운드 오브젝트 보기: 새 콘텐츠 포함, 삭제 표시는 GroupScreen.removed일 때만)이다.
// 설정 SO는 칸이 수천 개(연출 카탈로그 약 2,400)라 손으로 배치하지 않는다. 고른 묶음 문서의 초안은 살아 있는 SO에 바로 적용된다(DraftStore.Live).
// 목록 행(제목·순서)은 보기·검색을 바꾸거나 저장할 때만 다시 만든다(값을 고쳐도 행이 움직이지 않게, 장비 목록과 같다).
public sealed partial class RoomWorkshopWindow
{
    internal sealed class GroupView
    {
        internal string name,note; internal Type[] docs; internal Func<ProjectParameters.Field,bool> include=_=>true;
        internal bool byDocument;                                   // 문서 하나 = 행 하나
        internal Func<ProjectParameters.Field,string> key;          // 묶음 키(null = GroupKey)
        internal Func<DraftStore.Draft,string,int> rank;            // 행 순서(작을수록 앞, 같으면 처음 나온 순). 인자 = 그 문서 초안·묶음 키
    }
    private sealed class Group
    {
        internal Entry entry; internal string key,title,head; internal int doc;   // head: 줄 라벨에서 뗄 목록·중첩 칸 라벨(Header 묶음은 null)
        internal readonly List<string> paths=new();
        internal string Id=>entry.Document+"|"+key;
    }
    private sealed class GroupScreen
    {
        internal readonly string prefix; internal readonly GroupView[] views;
        internal int view,listPage; internal string search="";
        internal bool removed;                                     // byDocument 보기: 삭제 표시한 문서만 보인다('삭제됨' 거름)
        internal Group group; internal DraftStore.Draft draft;    // 고른 묶음과 그 문서의 live 초안
        internal List<Group> rows;                                 // 지금 보기·검색의 목록. null이면 다음 Draw가 만든다
        internal RectTransform list;
        internal readonly Dictionary<int,string> last=new();       // 보기마다 직전 묶음(보기를 바꾸면 그 보기의 직전 묶음을 연다)
        internal GroupScreen(string prefix,GroupView[] views){ this.prefix=prefix; this.views=views; }
    }
    private int GroupsPerPage=>ListH/RowH;

    // 칸 경로의 묶음 키. 원소의 칸("a/@id/b")은 원소 하나, 최상위 중첩 칸("a/b", b가 벡터 축이 아님)은 그 칸, 나머지는 Header 묶음.
    private static string GroupKey(ProjectParameters.Field f)
    {
        var p=f.path.Split('/');
        bool element=p.Length>1 && (p[1][0]=='@' || char.IsDigit(p[1][0]));
        if(element && p.Length>2) return p[0]+"/"+p[1];
        if(p.Length>1 && !element && p[1] is not ("x" or "y" or "z" or "w")) return p[0];
        return "#"+(string.IsNullOrEmpty(f.group) ? "기본" : f.group);
    }
    // 지금 보기의 묶음 목록(문서 = 보기 타입 순 → 제목 순, 묶음 = 처음 나온 순). 검색은 묶음 제목·문서 제목·칸 라벨·경로.
    private List<Group> GroupRows(GroupScreen s)
    {
        var view=s.views[s.view];
        var docs=EnsureCatalog().Where(e=>e.source!=null && Array.IndexOf(view.docs,e.source.GetType())>=0 &&
                (view.byDocument ? Removed(e)==s.removed : e.group!=ProjectContentVariants.Folder))
            .OrderBy(e=>Array.IndexOf(view.docs,e.source.GetType())).ThenBy(ContentTitle,StringComparer.Ordinal).ToArray();
        bool Has(string text)=>s.search.Length==0 || text!=null && text.IndexOf(s.search,StringComparison.OrdinalIgnoreCase)>=0;
        Func<ProjectParameters.Field,string> keyOf=view.key ?? GroupKey;
        var rows=new List<Group>();
        for(int n=0;n<docs.Length;n++)
        {
            var d=DraftStore.Find(docs[n].Document) ?? DraftStore.Open(docs[n]);   // 이미 연 초안은 다시 읽지 않는다(live 초안을 다시 적용하지 않게)
            if(view.byDocument)
            {   // 문서 한 행: 검색은 문서 제목과 원소 이름 칸(소리 이름)
                var whole=new Group{entry=docs[n],key="",doc=n,title=ContentTitle(docs[n])};
                whole.paths.AddRange(d.fields.Select(f=>f.path));
                if(Has(whole.title) || d.fields.Any(f=>f.path.EndsWith("/name",StringComparison.Ordinal) && Has(d.Value(f)))) rows.Add(whole);
                continue;
            }
            var groups=new List<Group>(); var byKey=new Dictionary<string,Group>(StringComparer.Ordinal);
            foreach(var f in d.fields.Where(view.include))
            {
                string key=keyOf(f);
                if(!byKey.TryGetValue(key,out var g)){ byKey[key]=g=new Group{entry=docs[n],key=key,doc=n}; groups.Add(g); }
                g.paths.Add(f.path);
            }
            foreach(var g in groups) (g.title,g.head)=GroupTitle(d,g);
            rows.AddRange(groups.Where(g=>Has(g.title) || Has(ContentTitle(g.entry)) || g.paths.Any(p=>Has(p) || Has(d.byPath[p].label))));
        }
        return view.rank==null ? rows : rows.OrderBy(g=>view.rank(DraftStore.Find(g.entry.Document),g.key)).ToList();   // OrderBy는 안정 정렬이다
    }
    // 묶음 제목(명세 4.2 검토의 짧은 규칙): 원소는 title·label·name·uiName 문자열 → 목록 키(@ 뒤) → 첫 enum 칸 이름 → "n번째".
    // 연출 효과(cue가 있는 원소)는 번호를 앞에 붙인다("01 타격 방향 파편", 9장 2). 중첩 칸은 그 칸 라벨, Header 묶음은 Header다.
    private static (string title,string head) GroupTitle(DraftStore.Draft d,Group g)
    {
        if(g.key[0]=='#') return (g.key.Substring(1),null);
        var parts=g.key.Split('/');
        string head=TopLabel(d.entry.source.GetType(),parts[0]);
        if(parts.Length==1) return (head,head);
        string Value(string name)=>d.byPath.TryGetValue(g.key+"/"+name,out var f) && f.type==typeof(string) ? d.Value(f) : null;
        string title=new[]{"title","label","name","uiName"}.Select(Value).FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v));
        if(title!=null && d.byPath.TryGetValue(g.key+"/cue",out var cue) && cue.type==typeof(FeedbackCue) && Enum.TryParse(d.Value(cue),out FeedbackCue number))
            title=((int)number).ToString("00")+" "+title;
        title ??= parts[1][0]=='@' ? Uri.UnescapeDataString(parts[1].Substring(1)) : null;
        title ??= g.paths.Select(p=>d.byPath[p]).Where(f=>f.type.IsEnum && f.path.Count(c=>c=='/')==2).Select(f=>DesignerInspectorLabels.EnumLabel(f.type,d.Value(f))).FirstOrDefault();
        return (title ?? (int.Parse(parts[1])+1)+"번째",head);
    }
    // 최상위 칸의 한글 라벨(DesignerInspectorLabels). 목록 원소 줄 라벨은 이 라벨 + " n"으로 시작한다.
    private static string TopLabel(Type type,string name)
    {
        for(var t=type;t!=null && t!=typeof(ScriptableObject);t=t.BaseType)
            if(t.GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.DeclaredOnly) is {} f)
                return DesignerInspectorLabels.Describe(f).label;
        return name;
    }
    // 줄 라벨: 묶음 라벨(head, 원소면 head + " n")을 떼고 " · " 마지막 두 단계까지(벡터 축은 "시작 위치 차이 · X").
    internal static string LineLabel(string label,string head)
    {
        if(head!=null && label.StartsWith(head,StringComparison.Ordinal))
        {
            int cut=label.IndexOf(" · ",head.Length,StringComparison.Ordinal);
            if(cut>=0) label=label.Substring(cut+3);
        }
        var parts=label.Split(new[]{" · "},StringSplitOptions.None);
        return string.Join(" · ",parts.Skip(Math.Max(0,parts.Length-2)));
    }

    // item: "<문서>|<묶음 키>"(시험 복귀·뒤로가기), "<문서>"(찾기·미저장 목록: 그 문서의 첫 묶음), null(그 보기의 직전 묶음). view≥0이면 그 보기부터 연다.
    // 고른 문서가 지금 보기에 없으면 그 문서가 든 보기로 바꾼다. 카탈로그를 다시 만들어 팀원이 받은 DATA를 잡는다.
    private void OpenGroups(GroupScreen s,Page target,string item,int? listPage=null,int view=-1)
    {
        dataCatalog=null; EnsureCatalog();
        if(view>=0 && view!=s.view){ s.view=view; s.search=""; }
        item ??= s.last.TryGetValue(s.view,out var previous) ? previous : null;
        var entry=item==null ? null : dataCatalog.FirstOrDefault(e=>e.Document==item.Split('|')[0]);
        if(entry?.source!=null && Array.IndexOf(s.views[s.view].docs,entry.source.GetType())<0)
        {
            int found=Array.FindIndex(s.views,v=>Array.IndexOf(v.docs,entry.source.GetType())>=0);
            if(found>=0){ s.view=found; s.search=""; }
        }
        Group Pick()=>s.rows.FirstOrDefault(r=>r.Id==item) ?? (entry!=null ? s.rows.FirstOrDefault(r=>r.entry.Document==entry.Document) : null);
        s.rows=GroupRows(s);
        var g=Pick();
        if(g==null && entry!=null && s.search.Length>0){ s.search=""; s.rows=GroupRows(s); g=Pick(); }   // 고른 묶음이 보이게
        g ??= s.rows.FirstOrDefault() ?? throw new InvalidOperationException("이 보기에 고칠 칸이 없습니다.");
        SelectGroup(s,g);
        s.listPage=listPage ?? Math.Max(0,s.rows.IndexOf(g))/GroupsPerPage;
        Navigate(target);   // Navigate가 상태 줄을 비우므로 안내는 그 뒤에 띄운다
        if(s.draft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
    }
    // 같은 문서의 묶음 사이에서는 초안을 다시 열지 않는다(연출 카탈로그를 다시 적용하지 않게). 다른 문서면 그 초안이 live가 된다.
    private void SelectGroup(GroupScreen s,Group g)
    {
        if(s.draft==null || s.draft.entry.Document!=g.entry.Document || !s.draft.live)
        {
            s.draft=DraftStore.Open(g.entry); DraftStore.Live(s.draft);
            PlayerPrefs.SetString("Workshop.Opened."+g.entry.Document,DateTime.UtcNow.Ticks.ToString("D19"));
            RememberRecent(Area.Content,g.entry.Document,ContentTitle(g.entry));
        }
        s.group=g; s.last[s.view]=g.Id;
    }
    private void SaveGroup(GroupScreen s)
    {
        if(s.draft==null) return;
        CommitPendingInputs();
        string when=DraftStore.Save(s.draft);
        s.rows=null; Draw(page);
        Say("DATA 저장됨 · "+ContentTitle(s.draft.entry)+(when!=null ? " · "+when : ""));
    }
    private static void ResetGroups(GroupScreen s){ s.group=null; s.draft=null; s.rows=null; s.search=""; s.listPage=0; s.last.Clear(); }
    // 장비와 같은 조건의 ↑↓(행 이동, 쪽 경계면 쪽 넘김)와 PgUp/PgDn(쪽).
    private void GroupKeys(GroupScreen s)
    {
        var keys=Keyboard.current; if(keys==null || s.rows==null || s.rows.Count==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0) return;
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if(selected!=null && (s.list==null || !selected.transform.IsChildOf(s.list))) return;
        if(flip!=0){ s.listPage=Mathf.Clamp(s.listPage+flip,0,(s.rows.Count-1)/GroupsPerPage); Draw(page); return; }
        int i=s.rows.FindIndex(g=>g.Id==s.group?.Id);
        int next=Mathf.Clamp(i<0 ? s.listPage*GroupsPerPage : i+move,0,s.rows.Count-1);
        SelectGroup(s,s.rows[next]); s.listPage=next/GroupsPerPage; Draw(page);
    }
    // 목록 행 표시: 요약 = 원본과 다른 칸 수, ● = 저장하지 않은 칸이 있음. 문서 한 행(키 "")은 문서 전체(원소 추가·삭제 포함)다.
    private static (bool unsaved,bool changed) GroupBadge(Group g)
    {
        var d=DraftStore.Find(g.entry.Document);
        if(d!=null && g.key.Length==0) return (d.Dirty,d.values.Count>0 || d.StructureChanged);
        return d==null ? (false,false) : (g.paths.Any(p=>!JToken.DeepEquals(d.values[p],d.published[p])),g.paths.Any(d.values.ContainsKey));
    }

    // 머리 줄(제목·보기·검색·고정)은 화면이 그린다. 이 함수는 목록 · 상세 · 미리보기 열(aside) · 설명 칸 · 행동 줄이다.
    // aside(열, 묶음): 미리보기 열 안쪽(158×148)을 그린다. note(상세, y, 묶음): Section 아래 화면 전용 줄(UI 스타일의 '쓰는 곳')을 그리고 다음 y를 돌려준다.
    private void DrawGroups(GroupScreen s,Action<RectTransform,Group> aside,Func<RectTransform,int,Group,int> note=null)
    {
        DrawGroupList(s);
        DrawGroupDetail(s,aside,note);
    }
    // 목록(10행)과 쪽 넘김(y280). 사운드 화면은 그 사이에 [새 프로필]·생성 창을 끼우므로 따로 부른다.
    private void DrawGroupList(GroupScreen s)
    {
        var g=s.group;
        s.rows ??= GroupRows(s);
        int per=GroupsPerPage, count=Math.Max(1,(s.rows.Count+per-1)/per);
        s.listPage=Mathf.Clamp(s.listPage,0,count-1);
        s.list=WorkshopUI.Rect(content,"묶음 목록",ListX,BodyY,ListW,ListH);
        Color[] stripes={WorkshopUI.Mint,WorkshopUI.Paper,Warn};
        for(int n=s.listPage*per;n<Math.Min(s.rows.Count,(s.listPage+1)*per);n++)
        {
            var row=s.rows[n];
            ListRow(s.list,n%per,s.prefix+"/"+row.Id,row.title,()=>ChangedCount(row) is int k && k>0 ? k.ToString() : "",
                stripes[row.doc%stripes.Length],()=>GroupBadge(row),row.Id==g?.Id,()=>{ SelectGroup(s,row); Draw(page); });
        }
        if(s.rows.Count==0) WorkshopUI.Label(content,"맞는 묶음이 없습니다",ListX+4,BodyY+4,ListW-8,16,8);
        var previous=Btn("◀",112,280,16,16,()=>{s.listPage--;Draw(page);},false,s.prefix+" 이전 쪽");
        previous.interactable=s.listPage>0; HintOn(previous,"이전 쪽  PgUp  ·  ↑↓ 한 줄씩");
        WorkshopUI.Label(content,(s.listPage+1)+"/"+count,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{s.listPage++;Draw(page);},false,s.prefix+" 다음 쪽");
        next.interactable=s.listPage<count-1; HintOn(next,"다음 쪽  PgDn  ·  ↑↓ 한 줄씩");
    }
    // 상세 · 미리보기 열 · 설명 칸 · 행동 줄. body(상세, y, 묶음): 칸 줄 대신 화면 전용 상세(사운드의 소리 카드)를 그리고 다음 y를 돌려준다.
    // help=false면 설명 칸을 그리지 않는다(그 자리에 삭제를 막은 곳을 그리는 화면).
    private void DrawGroupDetail(GroupScreen s,Action<RectTransform,Group> aside,Func<RectTransform,int,Group,int> note=null,Func<RectTransform,int,Group,int> body=null,bool help=true)
    {
        var d=s.draft; var g=s.group;
        if(g==null || d==null) return;

        var detail=Detail(s.prefix+"/"+g.Id,"묶음 상세");
        int y=2;
        var title=WorkshopUI.Label(detail,g.key.Length==0 ? g.title : ContentTitle(g.entry)+" › "+g.title,2,y,DetailW-6,14,12);
        title.GetComponent<PixelText>().PrepareForRender();   // 긴 효과 이름은 Micro 8로 줄인다(FieldRow 라벨과 같다)
        if(title.GetPreferredValues(title.text).x>DetailW-6) PixelText.Configure(title,8);
        y+=16;
        if(note!=null) y=note(detail,y,g);
        if(body!=null) y=body(detail,y,g);
        else foreach(var path in g.paths)
            y=FieldRow(detail,y,d,path,label:d.byPath.TryGetValue(path,out var f) ? LineLabel(f.label,g.head) : null,lines:path.EndsWith("/description",StringComparison.Ordinal) ? 3 : 1);
        EndDetail(detail,Note(detail,y+4,"문서 "+g.entry.Document+" · 에셋 이름 "+g.entry.source.name)+4);
        aside(Aside(),g);
        if(help){ HelpBox(); ShowHelp("필드에 마우스를 올리면 설명이 보입니다.",""); }

        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>{DraftStore.Revert(d);Draw(page);}),RevertHint);
        HintOn(Btn("모든 필드",212,ActionsY,64,22,()=>{OpenParameters();SelectContent(g.entry);}),FieldsHint);
        if(d.Blocked!=null) HintOn(Btn("판 차이 정리",348,ActionsY,68,22,()=>{DraftStore.DropUnknown(d);Draw(page);},false,"이 판에 없는 항목 지우기"),DropHint);
        HintOn(Btn("시험 F6",420,ActionsY,80,22,StartContentTrial),"시험  F6  ·  저장하지 않은 값 그대로 시험장에서 확인");
        var save=Btn("프로젝트에 저장",504,ActionsY,128,22,()=>SaveGroup(s),true);
        save.interactable=d.Blocked==null; HintOn(save,SaveHint);
    }
    private static int ChangedCount(Group g)=>DraftStore.Find(g.entry.Document) is {} d ? (g.key.Length==0 ? d.values.Count : g.paths.Count(d.values.ContainsKey)) : 0;
}
#endif
