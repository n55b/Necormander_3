#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Entry = ProjectParameterBindings.Entry;

// 소환수 화면. 옛 Unity 소환수 관리 창(Tools/기획/소환수 관리, 대조는 이관 계획 부록 D)의 목록·수치 비교표·상세를 목록-상세 골격으로 옮겼다.
// 보기 [소환수 | 스킬]은 한 페이지다. 이 파일은 머리 줄·목록(진화 트리)·행동 줄·표 보기·키이고,
// 소환수 하위 탭 [기본 | 스킬 | 자동 공격 | 대쉬 | 대기 효과]의 줄·요약·경고는 RoomWorkshopWindow.Minions.Detail.cs, 스킬 탭·스킬 보기는 .Skills.cs, 대기 효과 탭·일괄은 .Standby.cs,
// 새 소환수·삭제·파일까지 지우기와 시험 짝은 .Lifecycle.cs다.
// 고른 항목의 초안은 살아 있는 SO에 바로 적용된다(DraftStore.Live). 스킬 탭의 스킬 초안은 live가 아니다(값은 d.Value, 저장하면 살아 있는 스킬에 들어간다).
// 수치는 DATA 덮어쓰기(BALANCE/MINION/<guid>, 스킬은 BALANCE/SKILLS/<guid>)다. 프리팹·연출 배선·색·소리는 Unity 인스펙터에 남는다.
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft minionDraft, skillDraft;              // skillDraft: 스킬 탭(고른 소환수의 스킬, live 아님) 또는 스킬 보기에서 고른 스킬(live)
    private int minionView, minionTab, minionPage, minionGroup;   // 보기 0 소환수 1 스킬, 하위 탭(MinionTabs), 목록 쪽, 표 묶음(0 스킬 1 자동 공격 2 대쉬)
    private static readonly string[] MinionViews={"소환수","스킬"};   // 버튼 이름 "소환수 보기/<라벨>". 뒤로가기 기록(Spot.search)이 보기 이름을 담는다
    private static readonly string[] MinionTabs={"기본","스킬","자동 공격","대쉬","대기 효과"};   // 버튼 이름 "소환수 탭/<라벨>"은 고정이다
    private static readonly string[] MinionFilters={"전체","기본형","진화형","⚠","삭제됨"}, SkillFilters={"전체","안 씀","공유","삭제됨"};   // 삭제됨 밖은 삭제 표시를 뺀다
    private static readonly string[] MinionGroups={"스킬","자동 공격","대쉬"};
    private string minionSearch="", minionFilter="전체";
    private Entry[] minionRows;                                    // 검색·필터·정렬을 바꿀 때만 다시 계산한다(값을 고쳐도 행이 움직이지 않게)
    private readonly Dictionary<Entry,int> minionDepth=new();      // 진화 트리 깊이(MinionRows가 채운다). 없으면 0
    private (string path,string text)? minionFocus;                // 경고가 고른 필드: 다음 Draw에서 그 탭·줄로 스크롤한다
    private RectTransform minionList;
    private (string head,(string caption,string document,string path)[] rows)? minionBlockers;   // 삭제를 막은 곳(설명 칸 자리, DrawBlockers)
    private string pendingMinionPurge;                             // 파일까지 지우기: 첫 클릭에 문서를 기억하고 두 번째에 지운다
    private bool minionTable, minionSortDesc; private string minionSort;   // 표 보기와 머리글 정렬(null = 진화 트리 순)
    private const int MinionTabsH=20;
    private int MinionsPerPage=>minionTable ? 9 : ListH/RowH;
    private DraftStore.Draft MinionViewDraft=>minionView==1 ? skillDraft : minionDraft;   // 보기에서 고른 항목
    private string MinionDocument=>MinionViewDraft?.entry.Document;
    private bool OnSkillTab=>MinionTabs[minionTab]=="스킬";
    // Ctrl+S·Ctrl+Z·[변경 취소]의 대상: 스킬 보기와 스킬 탭은 스킬 문서, 그 밖과 표 보기는 소환수 문서.
    private DraftStore.Draft MinionDraft=>minionView==1 ? skillDraft : !minionTable && OnSkillTab && skillDraft!=null ? skillDraft : minionDraft;

    private IEnumerable<Entry> Minions()=>EnsureCatalog().Where(e=>e.source is MainMinionDataSO);
    private IEnumerable<Entry> Skills()=>EnsureCatalog().Where(e=>e.source is MinionSkillSO);
    private static MainMinionDataSO Main(Entry e)=>(MainMinionDataSO)e.source;

    // 소환수 보기 목록. 기본은 옛 창과 같은 진화 트리 순(다른 소환수의 진화 형태가 아닌 것이 뿌리, 이름 순, 깊이 우선으로 evolutions 순서대로 자식,
    // 순환·고아는 끝). 검색·필터가 걸리면 깊이 없이 이름 순, 표 보기 머리글 정렬은 그 열 순이다.
    private Entry[] MinionRows()
    {
        minionDepth.Clear();
        if(minionView==1) return SkillRows();
        string q=minionSearch.Trim();
        bool Match(Entry e)=>q.Length==0 || new[]{MonsterName(e),e.Title,Main(e).minionSkill!=null ? Main(e).minionSkill.skillName : null}
            .Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        bool Pass(Entry e)=>minionFilter=="삭제됨" ? Removed(e) : !Removed(e) && minionFilter switch
        {
            "기본형"=>!Main(e).isEvolvedForm, "진화형"=>Main(e).isEvolvedForm, "⚠"=>MinionWarnings(e).Count>0, _=>true,
        };
        var rows=Minions().Where(e=>Match(e) && Pass(e)).ToArray();
        static IOrderedEnumerable<Entry> ByName(IEnumerable<Entry> list)=>list.OrderBy(MonsterName,StringComparer.Ordinal).ThenBy(e=>e.Title,StringComparer.Ordinal);
        string sort=minionTable ? minionSort : null;
        if(sort!=null)
        {
            var ordered=minionSortDesc ? rows.OrderByDescending(e=>MinionColumn(e,sort)) : rows.OrderBy(e=>MinionColumn(e,sort));
            return (sort=="이름" && minionSortDesc ? ordered.ThenByDescending(MonsterName,StringComparer.Ordinal) : ordered.ThenBy(MonsterName,StringComparer.Ordinal))
                .ThenBy(e=>e.Title,StringComparer.Ordinal).ToArray();
        }
        if(q.Length>0 || minionFilter!="전체") return ByName(rows).ToArray();
        var bySource=rows.ToDictionary(e=>(ScriptableObject)e.source);
        var children=new HashSet<ScriptableObject>(rows.SelectMany(e=>(Main(e).evolutions ?? Array.Empty<MainMinionDataSO>()).Where(c=>c!=null && c!=e.source)));
        var tree=new List<Entry>();
        void Add(Entry e,int depth)
        {
            if(minionDepth.ContainsKey(e)) return;
            tree.Add(e); minionDepth[e]=depth;
            foreach(var c in Main(e).evolutions ?? Array.Empty<MainMinionDataSO>()) if(c!=null && bySource.TryGetValue(c,out var child)) Add(child,depth+1);
        }
        foreach(var root in ByName(rows.Where(e=>!children.Contains(e.source)))) Add(root,0);
        foreach(var rest in ByName(rows.Where(e=>!minionDepth.ContainsKey(e)))) Add(rest,0);
        return tree.ToArray();
    }
    // 트리 행 제목: 깊이 1 "└ 이름", 깊이 2 "  └ 이름"(옛 창과 같은 들여쓰기).
    private string MinionRowTitle(Entry e)=>minionDepth.TryGetValue(e,out int depth) && depth>0 ? new string(' ',2*(depth-1))+"└ "+MonsterName(e) : MonsterName(e);

    // 문서 종류가 보기를 정한다(스킬 문서 → 스킬 보기). document가 없으면 지금 보기의 직전 항목, 그것도 없으면 첫 행. listPage는 뒤로가기가 넘긴다.
    private void OpenMinions(string document,int? listPage=null)
    {
        dataCatalog=null; EnsureCatalog();
        var kind=document==null ? null : dataCatalog.FirstOrDefault(e=>e.Document==document)?.source;
        if(kind is MainMinionDataSO or MinionSkillSO) SetMinionView(kind is MinionSkillSO ? 1 : 0);
        document ??= MinionDocument;
        var entries=minionView==1 ? Skills() : Minions();
        var entry=entries.FirstOrDefault(e=>e.Document==document);
        minionRows=MinionRows();
        if(entry!=null && Array.IndexOf(minionRows,entry)<0){ minionFilter=Removed(entry) ? "삭제됨" : "전체"; minionSearch=""; minionRows=MinionRows(); }   // 고른 항목이 보이게
        entry ??= minionRows.FirstOrDefault() ?? entries.FirstOrDefault() ?? throw new InvalidOperationException("소환수 원본 에셋을 찾을 수 없습니다.");
        SelectMinionRow(entry);
        minionPage=listPage ?? Math.Max(0,Array.IndexOf(minionRows,entry))/MinionsPerPage;
        Navigate(Page.Minions);   // Navigate가 상태 줄을 비우므로 안내는 그 뒤에 띄운다
        if(MinionViewDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
    }
    // 보기를 바꾼다. 검색·필터는 보기마다 달라 비우고, 표 보기는 소환수 보기에만 있다. 초안 live 전환은 SelectMinionRow가 한다.
    private void SetMinionView(int view)
    {
        if(view==minionView) return;
        minionView=view; minionFilter="전체"; minionSearch=""; minionRows=null; minionPage=0;
        if(view!=0) minionTable=false;
    }
    private void SelectMinionRow(Entry e){ if(minionView==1) SelectSkill(e); else SelectMinion(e); }
    private void OpenedMinionRow(Entry e)
    {
        PlayerPrefs.SetString("Workshop.Opened."+e.Document,DateTime.UtcNow.Ticks.ToString("D19"));
        RememberRecent(Area.Content,e.Document,ContentTitle(e));
        minionFocus=null; minionBlockers=null; pendingMinionPurge=null; standbyBulk=null; creatingMinion=false;
    }
    private void SelectMinion(Entry e)
    {
        minionDraft=DraftStore.Open(e); DraftStore.Live(minionDraft);
        OpenedMinionRow(e);
        skillDraft=null;   // 스킬 초안은 그릴 때 그 소환수의 스킬로 연다(OpenSkill)
    }
    private void SaveMinion()
    {
        var doc=MinionDraft;   // 소환수 또는 스킬(스킬 탭·스킬 보기)
        if(doc==null) return;
        CommitPendingInputs();
        string when=DraftStore.Save(doc);
        RememberRecent(Area.Content,doc.entry.Document,ContentTitle(doc.entry));   // 최근 칩은 저장한 새 이름으로
        minionRows=null; Draw(page);
        int users=doc.entry.source is MinionSkillSO skill ? SkillUsers(skill).Length : 0;   // 함께 쓰는 소환수가 모두 바뀐다는 것을 알린다
        Say("DATA 저장됨 · "+ContentTitle(doc.entry)+(when!=null ? " · "+when : "")+(users>1 ? " · 함께 쓰는 "+users+"곳 모두" : ""));
    }
    private void ResetMinions()
    {
        minionDraft=null; skillDraft=null; minionView=0; minionFilter="전체"; minionSearch=""; minionRows=null; minionFocus=null; minionTable=false;
        minionBlockers=null; pendingMinionPurge=null; standbyBulk=null; creatingMinion=false; trialPairOpen=false;
    }
    // 몬스터와 같은 조건의 ↑↓(행 이동, 쪽 경계면 쪽 넘김)와 PgUp/PgDn(쪽). 표 보기는 쪽만 넘긴다.
    private void MinionKeys()
    {
        var keys=Keyboard.current; if(keys==null || minionRows==null || minionRows.Length==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0 || minionTable && flip==0) return;
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if(selected!=null && (minionList==null || !selected.transform.IsChildOf(minionList))) return;
        if(flip!=0){ minionPage=Mathf.Clamp(minionPage+flip,0,(minionRows.Length-1)/MinionsPerPage); Draw(page); return; }
        int i=Array.FindIndex(minionRows,e=>e.Document==MinionDocument);
        int next=Mathf.Clamp(i<0 ? minionPage*MinionsPerPage : i+move,0,minionRows.Length-1);
        SelectMinionRow(minionRows[next]); minionPage=next/MinionsPerPage; Draw(page);
    }

    private void DrawMinions()
    {
        WorkshopUI.Label(content,"소환수",12,33,56,20,15);
        var d=MinionViewDraft;
        if(!ProjectContentStore.Authoring || d==null || d.entry.source==null)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        bool skills=minionView==1;
        // 보기 전환은 다른 화면이다(뒤로가기 기록). 그 보기의 직전 항목을 연다(소환수 보기에서 스킬 보기로 가면 고른 소환수의 스킬).
        WorkshopUI.Choice(content,"소환수 보기",70,33,96,18,MinionViews,()=>minionView,
            i=>Safe(()=>{ if(i==minionView) return; SetMinionView(i); OpenMinions(null); }));
        minionRows ??= MinionRows();
        SearchBox("소환수 검색",minionSearch,170,33,104,18,v=>{ minionSearch=v; minionPage=0; minionRows=null; Draw(page); },"이름 검색",minionRows.Length);
        var filters=skills ? SkillFilters : MinionFilters;
        WorkshopUI.Choice(content,"소환수 필터",278,33,240,18,filters,()=>Array.IndexOf(filters,minionFilter),
            i=>Safe(()=>{ minionFilter=filters[i]; minionPage=0; minionRows=null; Draw(page); }));
        string pin="Workshop.Pinned."+d.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"소환수/고정");

        int pages=Math.Max(1,(minionRows.Length+MinionsPerPage-1)/MinionsPerPage);
        minionPage=Mathf.Clamp(minionPage,0,pages-1);
        minionList=null;
        if(minionTable) DrawMinionTable(d);
        else
        {
            minionList=WorkshopUI.Rect(content,"소환수 목록",ListX,BodyY,ListW,ListH);
            for(int n=minionPage*MinionsPerPage;n<Math.Min(minionRows.Length,(minionPage+1)*MinionsPerPage);n++)
            {
                var e=minionRows[n];
                void Pick()
                {
                    SelectMinionRow(e); Draw(page);
                    if(MinionViewDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
                }
                // 소환수 막대: 기본형 민트, 진화형 흰색. 스킬 막대: 쓰는 소환수가 있으면 회색, 없으면 주황
                if(skills) ListRow(minionList,n%MinionsPerPage,"스킬/"+e.id,ContentTitle(e),()=>SkillSummary(e),
                    SkillUsers(e.source).Length>0 ? MonsterColor(EnemyTier.Normal) : Warn,()=>ItemBadge(e),e.Document==d.entry.Document,Pick,((SkillSO)e.source).icon);
                else ListRow(minionList,n%MinionsPerPage,"소환수/"+e.id,MinionRowTitle(e),()=>MinionSummary(e),Main(e).isEvolvedForm ? WorkshopUI.Paper : WorkshopUI.Mint,
                    ()=>ItemBadge(e),e.Document==d.entry.Document,Pick,Main(e).minionIcon);
            }
        }
        if(minionRows.Length==0) WorkshopUI.Label(content,skills ? "맞는 스킬이 없습니다" : "맞는 소환수가 없습니다",ListX+4,BodyY+(minionTable ? 20 : 4),ListW-8,16,8);
        // 스킬은 복제만 있다(바탕 = 고른 스킬, 쓰는 소환수 없음). 소환수는 [새 소환수] 하나가 고른 소환수를 바탕으로 생성 창을 연다(D11).
        if(skills) HintOn(Btn("복제",8,280,40,16,DuplicateSkill,false,"스킬 복제"),"복제  ·  고른 스킬의 저장된 값으로 새 스킬(쓰는 소환수 없음)");
        else HintOn(Btn("새 소환수",8,280,60,16,BeginNewMinion,false,"새 소환수"),"새 소환수  ·  고른 소환수를 바탕으로 새로 만듭니다");
        string rowKeys=minionTable ? "" : "  ·  ↑↓ 한 줄씩";   // 표 보기는 쪽만 넘긴다(MinionKeys)
        var previous=Btn("◀",112,280,16,16,()=>{minionPage--;Draw(page);},false,"소환수 이전 쪽");
        previous.interactable=minionPage>0; HintOn(previous,"이전 쪽  PgUp"+rowKeys);
        WorkshopUI.Label(content,(minionPage+1)+"/"+pages,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{minionPage++;Draw(page);},false,"소환수 다음 쪽");
        next.interactable=minionPage<pages-1; HintOn(next,"다음 쪽  PgDn"+rowKeys);
        if(minionTable)
        {
            WorkshopUI.Choice(content,"표 묶음",168,280,180,16,MinionGroups,()=>minionGroup,i=>{ minionGroup=i; minionSort=null; minionRows=null; Draw(page); });
            if(minionGroup==0) WorkshopUI.Label(content,"노란 스킬 = 여러 소환수가 함께 씀 · 고치면 함께 바뀝니다",352,280,280,16,8).color=Warn;
            HintOn(Btn("상세 보기",148,ActionsY,60,22,ToggleMinionTable,false,"상세 보기"),"상세 보기  ·  고른 소환수 하나를 편집");
            HintOn(Btn("모두 저장",504,ActionsY,128,22,SaveAllDocuments,true,"소환수 모두 저장"),"모두 저장  Ctrl+Shift+S  ·  표에서 고친 소환수·스킬 전부");
            return;
        }

        RectTransform detail;
        if(skills)
        {
            detail=Detail("skill/"+d.entry.Document,"Skill detail");
            EndDetail(detail,DrawSkillBody(detail,d,false));
            DrawSkillAside(d);
        }
        else
        {
            OpenSkill();
            if(creatingMinion)
            {   // 생성 창이 상세 열 자리를 쓴다(몬스터 생성 창과 같다). 미리보기는 바탕 소환수다.
                DrawMinionCreate(); DrawMinionAside(d);
                HelpBox(); ShowHelp("이름을 정하고 [만들기]를 누르면 DATA에 새 콘텐츠 폴더가 생깁니다.","CATALOG/VARIANTS");
                return;
            }
            if(standbyBulk is double bulk)
            {   // 일괄 미리보기가 상세 열 자리를 쓴다(몬스터 생성 창과 같다). 행동 줄은 미리보기의 [적용][취소]뿐이다.
                DrawStandbyBulk(bulk); DrawMinionAside(d);
                HelpBox(); ShowHelp("[적용]은 대기 효과 행이 있는 소환수의 초안에만 씁니다(행이 없는 소환수는 그대로). 저장은 모두 저장 Ctrl+Shift+S.","standbyInfusions");
                return;
            }
            int tabsW=60*MinionTabs.Length;
            WorkshopUI.Choice(content,"소환수 탭",168,BodyY,tabsW,18,MinionTabs,()=>minionTab,i=>{ minionTab=i; Draw(page); });
            // 스킬 초안 미저장: 탭 라벨은 그대로 두고 스킬 탭 오른쪽 끝 위에 ●(이름 "스킬 미저장")를 켠다.
            var skillDot=WorkshopUI.Label(content,"●",168+2*60-10,BodyY,8,18,8); skillDot.name="스킬 미저장";
            void SkillDot()=>skillDot.gameObject.SetActive(SkillEntry() is Entry s && DraftStore.Find(s.Document)?.Dirty==true);
            SkillDot(); refreshers.Add(SkillDot);
            detail=Detail("minion "+minionTab+"/"+d.entry.Document,"Minion detail",MinionTabsH);
            EndDetail(detail,MinionTabs[minionTab] switch
            {
                "스킬"=>DrawMinionSkill(detail), "자동 공격"=>DrawMinionAuto(detail,d), "대쉬"=>DrawMinionDash(detail,d), "대기 효과"=>DrawMinionStandby(detail,d),
                _=>DrawMinionBasics(detail,d),
            });
            DrawMinionAside(d);
        }
        if(minionBlockers is {} blocked) DrawBlockers(blocked.head,blocked.rows);
        else { HelpBox(); ShowHelp("필드에 마우스를 올리면 설명이 보입니다.",""); }
        if(trialPairOpen && !skills) DrawTrialPair();
        if(minionFocus.HasValue)
        {
            var (path,text)=minionFocus.Value;
            if(ChildNamed(detail,path) is RectTransform target)
            {   // 그 줄이 상세 맨 위에 오게 스크롤한다(정수 y)
                detailScrollY=Mathf.Clamp(Mathf.Round(-target.anchoredPosition.y),0,Mathf.Max(0,detail.rect.height-(DetailH-detailTop)));
                detail.anchoredPosition=new Vector2(0,detailScrollY);
            }
            ShowHelp(text ?? (MinionDraft.byPath.TryGetValue(path,out var f) ? HelpText(f) : ""),path);
        }
        minionFocus=null;

        var doc=MinionDraft;   // 스킬 보기·스킬 탭은 스킬 문서
        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>{DraftStore.Revert(doc);minionBlockers=null;Draw(page);}),RevertHint);
        // 삭제·복원은 보기에서 고른 항목이다(스킬 탭에서도 소환수라 DeleteMinion이 기본 탭으로 옮긴다). 쓰는 곳이 있으면 막는 곳을 보인다.
        string what=skills ? "스킬" : "소환수";   // 버튼 이름 "스킬 삭제"·"소환수 삭제"·"… 복원"
        if(ProjectStructure.IsRemoved(d.files))
            HintOn(Btn("복원",84,ActionsY,60,22,()=>{DraftStore.Edit(d,(f,_)=>f.Remove(ProjectStructure.RemovedFile));if(!skills) minionTab=0;Draw(page);},false,what+" 복원"),"복원  ·  삭제 표시를 걷습니다");
        else if(skills) HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteSkill(d),false,"스킬 삭제"),"삭제  ·  삭제 표시 · 저장하면 스킬 선택기와 스킬 목록에서 빠집니다");
        else HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteMinion(d),false,"소환수 삭제"),"삭제  ·  삭제 표시 · 저장하면 마을·보상·진화 목록에서 빠집니다(세이브는 그대로)");
        if(!skills) HintOn(Btn("표 보기",148,ActionsY,60,22,ToggleMinionTable,false,"표 보기"),"표 보기  ·  소환수 전체를 한 표에서 비교·편집");
        HintOn(Btn("모든 필드",212,ActionsY,64,22,()=>{OpenParameters();SelectContent(doc.entry);}),FieldsHint);
        if(doc.Blocked!=null) HintOn(Btn("판 차이 정리",348,ActionsY,68,22,()=>{DraftStore.DropUnknown(doc);Draw(page);},false,"이 판에 없는 항목 지우기"),DropHint);
        // 시험장에 시험 소환수 두 칸(칸 1 활성)을 장착한다. 두 칸은 [시험 짝]에서 고른다(Lifecycle.cs). 스킬 보기는 안내만 한다(StartContentTrial).
        if(!skills)
        {
            HintOn(Btn("시험 짝",280,ActionsY,64,22,()=>{trialPairOpen=!trialPairOpen;Draw(page);},trialPairOpen,"시험 짝"),
                "시험 짝  ·  F6 시험에 넣을 두 소환수(칸 1이 처음 활성) · 시험 중에는 도구막대 소환수 패널에서 바꿉니다");
            HintOn(Btn("시험 F6",420,ActionsY,80,22,StartContentTrial),"시험  F6  ·  시험장에서 시험 짝 두 칸으로(칸 1 활성)");
        }
        var save=Btn("프로젝트에 저장",504,ActionsY,128,22,SaveMinion,true);
        save.interactable=doc.Blocked==null; HintOn(save,SaveHint);
    }

    // ── 표 보기: 머리글 y56(14) · 9행 y72~270 · 쪽 넘김 y280. 칸 편집은 그 행의 초안에 쓴다(살아 있는 적용은 상세에서 고른 소환수만). ──
    // 스킬 열은 그 행 소환수의 스킬 초안이다. 공유 스킬은 두 행이 같은 초안을 보여 함께 바뀐다(노란 글자). 숫자 칸은 [−][+] 없는 스테퍼다.
    private static readonly (string head,int x,int w,string sort)[][] MinionColumns=
    {
        new[]{("",8,18,(string)null),("이름",26,86,"이름"),("스킬",114,70,null),("쿨타임",186,48,"skill:cooldownTime"),("배율",236,48,"skill:damageMultiplier"),
            ("타수",286,40,"skill:hits"),("총배율",328,48,"total"),("상태이상",378,58,null),("강화",438,48,"enhanceSteps/0/skillDamageMultiplier"),("⚠",604,22,"⚠")},
        new[]{("",8,18,(string)null),("이름",26,86,"이름"),("배율",114,48,"finisher/damageMultiplier"),("타수",164,40,"finisher/hitCount"),("1타 피해",206,56,"basic"),
            ("상태이상",264,58,null),("속성",324,40,null),("거리",366,48,"finisher/summonAttackDistance"),("강화",416,48,"enhanceSteps/0/basicAttackMultiplier"),("⚠",604,22,"⚠")},
        new[]{("",8,18,(string)null),("이름",26,86,"이름"),("판정",114,40,null),("배율",156,48,"dashModifier/damageMultiplier"),("타수",206,40,"dashModifier/hitCount"),
            ("폭·반지름",248,56,null),("상태이상",306,58,null),("밀침",366,34,null),("상태",402,70,null),("강화",490,48,"enhanceSteps/0/dashDamageMultiplier"),("⚠",604,22,"⚠")},
    };
    // 칸의 글: 초안이 있으면 그 값(표에서 고친 값이 파생 열·정렬에 반영된다), 없으면 SO 값(= 저장값).
    private static string Raw(Entry e,string path)=>DraftStore.Find(e.Document) is DraftStore.Draft d && d.byPath.TryGetValue(path,out var f) ? d.Value(f) :
        ProjectParameters.Fields(e.source).FirstOrDefault(x=>x.path==path)?.Text();
    // 구역 충격파: 런타임 MinionActionSkillSO.UsesZones와 같은 조건(판정 프리팹·박스 크기는 Unity 값).
    private static bool SkillZones(Entry skill)=>skill?.source is MinionActionSkillSO a && On(Raw(skill,"useHitBox")) && a.hitBoxPrefab!=null &&
        Number(Raw(skill,"zoneCount"))>1 && Number(Raw(skill,"hitBoxSize/x"))>0 && Number(Raw(skill,"hitBoxSize/y"))>0;
    // 한 번 시전으로 한 대상이 받는 배율(옛 창 총배율). 구역 충격파는 구역마다 1타라 대상당 배율 그대로다.
    private static double SkillTotal(Entry skill)=>skill==null ? 0 :
        Number(Raw(skill,"damageMultiplier"))*(SkillZones(skill) ? 1 : Math.Max(1,Number(Raw(skill,"hitCount"))));
    private double MinionColumn(Entry e,string key)
    {
        var skill=SkillEntryOf(Main(e));
        return key switch
        {
            "이름"=>0, "⚠"=>MinionWarnings(e).Count,
            "basic"=>Number(Raw(e,"finisher/damageMultiplier"))*PlayerRule("autoAttackDamageMultiplier"),
            "total"=>SkillTotal(skill),
            "skill:hits"=>skill==null ? 0 : Number(Raw(skill,SkillZones(skill) ? "zoneCount" : "hitCount")),
            _ when key.StartsWith("skill:",StringComparison.Ordinal)=>skill==null ? 0 : Number(Raw(skill,key.Substring(6))),
            _=>Number(Raw(e,key)),
        };
    }
    private void ToggleMinionTable()
    {
        minionTable=!minionTable;
        minionRows=MinionRows();
        minionPage=Math.Max(0,Array.FindIndex(minionRows,e=>e.Document==minionDraft?.entry.Document))/MinionsPerPage;
        Draw(page);
        if(minionTable) Say("표에서 고친 소환수·스킬은 모두 저장(Ctrl+Shift+S)으로 저장합니다.");
    }
    private void DrawMinionTable(DraftStore.Draft selected)
    {
        foreach(var (head,x,w,sort) in MinionColumns[minionGroup])
        {
            if(sort==null){ if(head.Length>0) WorkshopUI.Label(content,head,x+2,BodyY,w-4,14,8); continue; }
            string column=sort;
            var b=Btn(head+(minionSort==sort ? minionSortDesc ? " ▼" : " ▲" : ""),x,BodyY,w-2,14,()=>{
                minionSortDesc=minionSort==column && !minionSortDesc; minionSort=column; minionRows=null; minionPage=0; Draw(page);
            },minionSort==sort,"정렬/"+sort);
            PixelText.Configure(b.GetComponentInChildren<TMP_Text>(),8);
            if(sort=="total") HintOn(b,"총배율  ·  배율 × 타수, 구역 충격파는 대상당 배율 그대로(*)");
            if(sort=="basic") HintOn(b,"1타 피해  ·  공격력 배수 = 소환수 배율 × 자동 공격 공통 배율(플레이어 화면)");
        }
        for(int n=minionPage*MinionsPerPage;n<Math.Min(minionRows.Length,(minionPage+1)*MinionsPerPage);n++)
        {
            var e=minionRows[n]; var m=Main(e); int y=BodyY+16+n%MinionsPerPage*RowH;
            var d=e.Document==selected.entry.Document ? selected : DraftStore.Find(e.Document) ?? DraftStore.Open(e);
            WorkshopUI.FitPicture(content,"Icon",m.minionIcon,8,y+2,16);
            var name=Btn(MonsterName(e),26,y,84,20,()=>{
                minionTable=false; SelectMinion(e); minionRows=MinionRows();
                minionPage=Math.Max(0,Array.FindIndex(minionRows,r=>r.Document==e.Document))/MinionsPerPage; Draw(page);
            },d==selected,"표/"+e.id);
            var caption=name.GetComponentInChildren<TMP_Text>();
            PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft; caption.overflowMode=TextOverflowModes.Truncate;
            caption.rectTransform.sizeDelta=new Vector2(70,20);
            var dot=WorkshopUI.Label(name.transform,"●",74,0,8,20,8); dot.name="●"; dot.gameObject.SetActive(d.Dirty);
            string Cell(string key)=>"표/"+e.id+"/"+key;
            void TextCell(string key,string text,int x,int w,Color? color=null)
            {
                var label=WorkshopUI.Label(content,text,x+2,y,w-4,20,8); label.name=Cell(key); label.overflowMode=TextOverflowModes.Truncate;
                if(color.HasValue) label.color=color.Value;
            }
            // 숫자 칸: dd는 그 행의 소환수 초안 또는 스킬 초안. 공유 스킬 칸은 노란 글자, 원본과 다른 칸은 민트.
            void NumberCell(DraftStore.Draft dd,string path,string key,int x,int w,bool shared=false)
            {
                if(dd==null || !dd.byPath.TryGetValue(path,out var f)){ TextCell(key,"—",x,w); return; }
                WorkshopUI.Stepper(content,Cell(key),x,y+1,w-2,()=>Number(dd.Value(f)),v=>Safe(()=>{ DraftStore.Set(dd,f,Format(f,v)); Draw(page); }),
                    Step(f,f.unit),f.min,f.max,f.scale,buttons:false);
                var shown=content.GetChild(content.childCount-1).Find("값").GetComponentInChildren<TMP_Text>();
                if(shared) shown.color=Warn; else if(dd.Changed(f)) shown.color=WorkshopUI.Mint;
            }
            string EnumText(DraftStore.Draft dd,string path)=>dd!=null && dd.byPath.TryGetValue(path,out var f) && f.type.IsEnum ? DesignerInspectorLabels.EnumLabel(f.type,dd.Value(f)) : "—";
            if(minionGroup==0)
            {
                var skill=SkillEntryOf(m);
                var sd=skill==null ? null : DraftStore.Find(skill.Document) ?? DraftStore.Open(skill);
                bool shared=skill!=null && SkillUsers(skill.source).Length>1;
                TextCell("skill",skill==null ? "(없음)" : ContentTitle(skill),114,70,shared ? Warn : null);
                NumberCell(sd,"cooldownTime","skill:cooldownTime",186,48,shared);
                NumberCell(sd,"damageMultiplier","skill:damageMultiplier",236,48,shared);
                NumberCell(sd,SkillZones(skill) ? "zoneCount" : "hitCount","skill:hits",286,40,shared);
                TextCell("total",skill==null ? "—" : "×"+WorkshopUI.Shown(SkillTotal(skill))+(SkillZones(skill) ? "*" : ""),328,48);
                TextCell("skill:onHitStatus",EnumText(sd,"onHitStatus"),378,58);
                NumberCell(d,"enhanceSteps/0/skillDamageMultiplier","enhanceSteps/0/skillDamageMultiplier",438,48);
            }
            else if(minionGroup==1)
            {
                NumberCell(d,"finisher/damageMultiplier","finisher/damageMultiplier",114,48);
                NumberCell(d,"finisher/hitCount","finisher/hitCount",164,40);
                TextCell("basic","×"+WorkshopUI.Shown(MinionColumn(e,"basic")),206,56);
                TextCell("finisher/onHitStatus",EnumText(d,"finisher/onHitStatus"),264,58);
                TextCell("finisher/element",EnumText(d,"finisher/element"),324,40);
                NumberCell(d,"finisher/summonAttackDistance","finisher/summonAttackDistance",366,48);
                NumberCell(d,"enhanceSteps/0/basicAttackMultiplier","enhanceSteps/0/basicAttackMultiplier",416,48);
            }
            else
            {
                bool origin=On(d.byPath.TryGetValue("dashModifier/hitAtOrigin",out var at) ? d.Value(at) : null);
                TextCell("dashModifier/hitAtOrigin",origin ? "출발점" : "경로",114,40);
                NumberCell(d,"dashModifier/damageMultiplier","dashModifier/damageMultiplier",156,48);
                NumberCell(d,"dashModifier/hitCount","dashModifier/hitCount",206,40);
                string reach=origin ? "dashModifier/originRadius" : "dashModifier/width";   // 판정에 맞는 칸 하나
                NumberCell(d,reach,reach,248,56);
                TextCell("dashModifier/onHitStatus",EnumText(d,"dashModifier/onHitStatus"),306,58);
                TextCell("dashModifier/pushesEnemies",d.byPath.TryGetValue("dashModifier/pushesEnemies",out var push) && On(d.Value(push)) ? "밀침" : "—",366,34);
                string state=DashBadge(e);   // 그 행 초안 값(살아 있지 않은 행도)
                TextCell("상태",state,402,70,DashColor(state));
                NumberCell(d,"enhanceSteps/0/dashDamageMultiplier","enhanceSteps/0/dashDamageMultiplier",490,48);
            }
            int warnings=MinionWarnings(e).Count;
            WorkshopUI.Label(content,warnings>0 ? warnings.ToString() : "",606,y,18,20,8).alignment=TextAlignmentOptions.Center;
        }
    }
}
#endif
