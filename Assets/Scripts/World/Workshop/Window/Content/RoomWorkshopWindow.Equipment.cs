#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Entry = ProjectParameterBindings.Entry;

// 장비 화면. 옛 Unity 장비 편집기(Tools/기획/장비 편집기, 대조는 이관 계획 부록 E)의 목록·상세·패시브·미리보기를 목록-상세 골격으로 옮겼다.
// 한 페이지에 하위 탭이 없다. 상세는 한 스크롤의 묶음 기본·강화·패시브·기본 공격·세렌디피티이고, 줄을 합치면 장비 문서의 편집 칸 전부다(WorkshopEquipmentCheck 2).
// 이 파일은 머리 줄·목록(강화 트리, 막대 = 시작 장비에서 닿음)·상세(강화 묶음의 얻는 길·[시작 장비로])·요약(다음 강화)·경고(얻을 수 없음·선택지)·행동 줄·키다.
// 패시브 카드·추가 창·종류 표는 .Passives.cs, 새 장비·삭제·복원·파일까지 지우기는 .Lifecycle.cs다.
// 고른 장비의 초안은 살아 있는 EquipmentSO에 바로 적용된다(DraftStore.Live). 그래서 요약·경고·카드 문구가 모두 초안 기준이다.
// 장비는 강화로만 얻는다(시작 장비 → upgradeOptions). 강화 레벨은 장비의 upgradeStage다(EquipmentInstance.Roll).
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft equipDraft;
    private int equipPage;
    private static readonly string[] EquipFilters={"전체","⚠","삭제됨"};   // 삭제됨 밖은 삭제 표시를 뺀다
    private string equipSearch="", equipFilter="전체";
    private Entry[] equipRows;                                    // 검색·필터를 바꿀 때만 다시 계산한다(값을 고쳐도 행이 움직이지 않게)
    private readonly Dictionary<Entry,int> equipDepth=new();      // 강화 트리 깊이(EquipmentRows가 채운다). 없으면 0
    private (string path,string text)? equipFocus;                // 경고가 고른 필드: 다음 Draw에서 그 줄로 스크롤한다
    private RectTransform equipList;
    private int EquipPerPage=>ListH/RowH;

    private IEnumerable<Entry> Equipment()=>EnsureCatalog().Where(e=>e.source is EquipmentSO);
    private static EquipmentSO Equip(Entry e)=>(EquipmentSO)e.source;
    // 강화 선택지(초안 먼저, X25-3). 다른 장비를 고르면 그 초안은 live가 아니어서 SO는 저장값이다. 트리·얻는 길·'얻을 수 없음'은 초안 값으로 본다.
    private static EquipmentSO[] Options(Entry e)=>Refs(e,"upgradeOptions",Equip(e).upgradeOptions);

    // 목록: 시작 장비부터 강화 선택지(upgradeOptions) 순서대로 깊이 우선(이미 넣은 항목은 건너뜀 — 부모가 둘이거나 순환이어도 안전),
    // 그다음 어느 장비의 선택지에도 들지 않은 장비를 이름 순 뿌리로, 남은 것 이름 순. 검색·필터가 걸리면 깊이 없이 이름 순.
    private Entry[] EquipmentRows()
    {
        equipDepth.Clear();
        string q=equipSearch.Trim();
        bool Match(Entry e)
        {
            if(q.Length==0) return true;
            var eq=Equip(e);
            return new[]{ContentTitle(e),eq.name,eq.description}.Concat((eq.passives ?? new List<EquipmentPassive>()).Where(p=>p!=null).Select(p=>p.Describe(eq.upgradeStage)))
                .Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        }
        bool Pass(Entry e)=>equipFilter=="삭제됨" ? Removed(e) : !Removed(e) && (equipFilter!="⚠" || EquipmentWarnings(e).Count>0);
        var rows=Equipment().Where(e=>Match(e) && Pass(e)).ToArray();
        static IOrderedEnumerable<Entry> ByName(IEnumerable<Entry> list)=>list.OrderBy(ContentTitle,StringComparer.Ordinal).ThenBy(e=>e.Title,StringComparer.Ordinal);
        if(q.Length>0 || equipFilter!="전체") return ByName(rows).ToArray();
        var bySource=rows.ToDictionary(e=>(ScriptableObject)e.source);
        var tree=new List<Entry>();
        void Add(Entry e,int depth)
        {
            if(equipDepth.ContainsKey(e)) return;
            tree.Add(e); equipDepth[e]=depth;
            foreach(var c in Options(e)) if(c!=null && bySource.TryGetValue(c,out var child)) Add(child,depth+1);
        }
        if(ItemGrowth?.startingEquipment is EquipmentSO start && bySource.TryGetValue(start,out var first)) Add(first,0);
        var children=new HashSet<ScriptableObject>(rows.SelectMany(e=>Options(e).Where(c=>c!=null && c!=e.source)));
        foreach(var root in ByName(rows.Where(e=>!equipDepth.ContainsKey(e) && !children.Contains(e.source)))) Add(root,0);
        foreach(var rest in ByName(rows.Where(e=>!equipDepth.ContainsKey(e)))) Add(rest,0);
        return tree.ToArray();
    }
    // 트리 행 제목: 깊이 1 "└ 이름", 깊이 2 "  └ 이름"(소환수 진화 트리와 같다).
    private string EquipRowTitle(Entry e)=>equipDepth.TryGetValue(e,out int depth) && depth>0 ? new string(' ',2*(depth-1))+"└ "+ContentTitle(e) : ContentTitle(e);

    // document가 없으면 직전 항목, 그것도 없으면 첫 행. listPage는 시험 복귀·뒤로가기가 넘긴다. 카탈로그를 다시 만들어 새 장비(변형)를 잡는다.
    private void OpenEquipment(string document,int? listPage=null)
    {
        dataCatalog=null; EnsureCatalog();
        document ??= equipDraft?.entry.Document;
        var entry=Equipment().FirstOrDefault(e=>e.Document==document);
        equipRows=EquipmentRows();
        if(entry!=null && Array.IndexOf(equipRows,entry)<0){ equipFilter=Removed(entry) ? "삭제됨" : "전체"; equipSearch=""; equipRows=EquipmentRows(); }   // 고른 항목이 보이게
        entry ??= equipRows.FirstOrDefault() ?? Equipment().FirstOrDefault() ?? throw new InvalidOperationException("장비 원본 에셋을 찾을 수 없습니다.");
        SelectEquipment(entry);
        equipPage=listPage ?? Math.Max(0,Array.IndexOf(equipRows,entry))/EquipPerPage;
        Navigate(Page.Equipment);   // Navigate가 상태 줄을 비우므로 안내는 그 뒤에 띄운다
        if(equipDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
    }
    private void SelectEquipment(Entry e)
    {
        equipDraft=DraftStore.Open(e); DraftStore.Live(equipDraft);
        PlayerPrefs.SetString("Workshop.Opened."+e.Document,DateTime.UtcNow.Ticks.ToString("D19"));
        RememberRecent(Area.Content,e.Document,ContentTitle(e));
        equipFocus=null; creatingEquipment=false; pendingEquipPurge=null; equipBlockers=null;
    }
    private void SaveEquipment()
    {
        if(equipDraft==null) return;
        CommitPendingInputs();
        string when=DraftStore.Save(equipDraft);
        RememberRecent(Area.Content,equipDraft.entry.Document,ContentTitle(equipDraft.entry));   // 최근 칩은 저장한 새 이름으로
        equipRows=null; Draw(page);
        Say("DATA 저장됨 · "+ContentTitle(equipDraft.entry)+(when!=null ? " · "+when : ""));
    }
    private void ResetEquipment(){ equipDraft=null; equipRows=null; equipFocus=null; creatingEquipment=false; pendingEquipPurge=null; equipBlockers=null; }
    // 아이템과 같은 조건의 ↑↓(행 이동, 쪽 경계면 쪽 넘김)와 PgUp/PgDn(쪽).
    private void EquipmentKeys()
    {
        var keys=Keyboard.current; if(keys==null || equipRows==null || equipRows.Length==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0) return;
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if(selected!=null && (equipList==null || !selected.transform.IsChildOf(equipList))) return;
        if(flip!=0){ equipPage=Mathf.Clamp(equipPage+flip,0,(equipRows.Length-1)/EquipPerPage); Draw(page); return; }
        int i=Array.FindIndex(equipRows,e=>e.Document==equipDraft?.entry.Document);
        int next=Mathf.Clamp(i<0 ? equipPage*EquipPerPage : i+move,0,equipRows.Length-1);
        SelectEquipment(equipRows[next]); equipPage=next/EquipPerPage; Draw(page);
    }

    private void DrawEquipment()
    {
        WorkshopUI.Label(content,"장비",12,33,44,20,15);
        if(!ProjectContentStore.Authoring || equipDraft==null || equipDraft.entry.source==null)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        var d=equipDraft; var eq=Equip(d.entry);
        equipRows ??= EquipmentRows();
        SearchBox("장비 검색",equipSearch,60,33,120,18,v=>{ equipSearch=v; equipPage=0; equipRows=null; Draw(page); },"이름·패시브 검색",equipRows.Length);
        WorkshopUI.Choice(content,"장비 필터",184,33,120,18,EquipFilters,()=>Array.IndexOf(EquipFilters,equipFilter),
            i=>Safe(()=>{ equipFilter=EquipFilters[i]; equipPage=0; equipRows=null; Draw(page); }));
        string pin="Workshop.Pinned."+d.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"장비/고정");

        int pages=Math.Max(1,(equipRows.Length+EquipPerPage-1)/EquipPerPage);
        equipPage=Mathf.Clamp(equipPage,0,pages-1);
        equipList=WorkshopUI.Rect(content,"장비 목록",ListX,BodyY,ListW,ListH);
        var reach=ReachableEquipment();
        for(int n=equipPage*EquipPerPage;n<Math.Min(equipRows.Length,(equipPage+1)*EquipPerPage);n++)
        {
            var e=equipRows[n];
            // 막대: 시작 장비에서 닿음 민트 · 얻을 수 없음 주황. 강화 선택지·시작 장비를 바꾸는 편집은 다시 그리므로 그때 맞춰진다.
            ListRow(equipList,n%EquipPerPage,"장비/"+e.id,EquipRowTitle(e),()=>EquipmentSummary(e),reach.Contains(Equip(e)) ? WorkshopUI.Mint : Warn,()=>ItemBadge(e),e.Document==d.entry.Document,()=>{
                SelectEquipment(e); Draw(page);
                if(equipDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
            },Equip(e).icon);
        }
        if(equipRows.Length==0) WorkshopUI.Label(content,"맞는 장비가 없습니다",ListX+4,BodyY+4,ListW-8,16,8);
        HintOn(Btn("새 장비",8,280,60,16,BeginNewEquipment,false,"새 장비"),"새 장비  ·  고른 장비를 바탕으로 새로 만듭니다");
        var previous=Btn("◀",112,280,16,16,()=>{equipPage--;Draw(page);},false,"장비 이전 쪽");
        previous.interactable=equipPage>0; HintOn(previous,"이전 쪽  PgUp  ·  ↑↓ 한 줄씩");
        WorkshopUI.Label(content,(equipPage+1)+"/"+pages,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{equipPage++;Draw(page);},false,"장비 다음 쪽");
        next.interactable=equipPage<pages-1; HintOn(next,"다음 쪽  PgDn  ·  ↑↓ 한 줄씩");
        if(creatingEquipment)
        {   // 생성 창이 상세 열 자리를 쓴다(아이템 생성 창과 같다). 미리보기는 바탕 장비다.
            DrawEquipmentCreate(); DrawEquipmentAside(d);
            HelpBox(); ShowHelp("이름·시작 방식을 고르고 [만들기]를 누르면 DATA에 새 장비 폴더가 생깁니다.","CATALOG/VARIANTS");
            return;
        }

        var detail=Detail("equipment/"+d.entry.Document,"Equipment detail");
        EndDetail(detail,DrawEquipmentDetail(detail,d,eq));
        DrawEquipmentAside(d);
        if(equipBlockers is {} blocked) DrawBlockers(blocked.head,blocked.rows);
        else { HelpBox(); ShowHelp("필드에 마우스를 올리면 설명이 보입니다.",""); }
        if(equipFocus.HasValue)
        {
            var (path,text)=equipFocus.Value;
            if(ChildNamed(detail,path) is RectTransform target)
            {   // 그 줄이 상세 맨 위에 오게 스크롤한다(정수 y)
                detailScrollY=Mathf.Clamp(Mathf.Round(-target.anchoredPosition.y),0,Mathf.Max(0,detail.rect.height-DetailH));
                detail.anchoredPosition=new Vector2(0,detailScrollY);
            }
            if(equipBlockers==null) ShowHelp(text ?? (d.byPath.TryGetValue(path,out var f) ? HelpText(f) : ""),path);
        }
        equipFocus=null;

        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>{DraftStore.Revert(d);equipBlockers=null;Draw(page);}),RevertHint);
        if(ProjectStructure.IsRemoved(d.files)) HintOn(Btn("복원",84,ActionsY,60,22,()=>{DraftStore.Edit(d,(f,_)=>f.Remove(ProjectStructure.RemovedFile));Draw(page);},false,"장비 복원"),"복원  ·  삭제 표시를 걷습니다");
        else HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteEquipment(d),false,"장비 삭제"),"삭제  ·  삭제 표시 · 저장하면 강화 트리·장비 목록에서 빠집니다(세이브는 그대로)");
        HintOn(Btn("모든 필드",212,ActionsY,64,22,()=>{OpenParameters();SelectContent(d.entry);}),FieldsHint);
        if(d.Blocked!=null) HintOn(Btn("판 차이 정리",348,ActionsY,68,22,()=>{DraftStore.DropUnknown(d);Draw(page);},false,"이 판에 없는 항목 지우기"),DropHint);
        HintOn(Btn("시험 F6",420,ActionsY,80,22,StartContentTrial),"시험  F6  ·  시험장에서 이 장비를 그 단계로 장착(도구막대 장비 패널에서 강화 ±)");
        var save=Btn("프로젝트에 저장",504,ActionsY,128,22,SaveEquipment,true);
        save.interactable=d.Blocked==null; HintOn(save,SaveHint);
    }

    // 상세 열: 기본 · 강화 · 패시브 · 기본 공격 · 세렌디피티 · 코드 경로. 다음 y(= 내용 높이)를 돌려준다.
    private int DrawEquipmentDetail(RectTransform detail,DraftStore.Draft d,EquipmentSO eq)
    {
        var e=d.entry; bool variant=IsItemVariant(e);
        int y=RemovedBlock(detail,2,d);
        Section(detail,ref y,"기본");
        y=variant ? TitleRow(detail,y,d,"새 콘텐츠 · 세이브 키 content_"+e.id,
            "이름 · 세이브는 에셋 이름(새 장비는 content_<id>)으로 저장하므로 바꿔도 세이브가 깨지지 않습니다.") : FieldRow(detail,y,d,"equipmentName");
        y=FieldRow(detail,y,d,"icon");
        y=FieldRow(detail,y,d,"description",lines:3);
        y=FieldRow(detail,y,d,"handAnimationOverride");
        Section(detail,ref y,"강화");
        y=ObtainRow(detail,y,e);
        y=FieldRow(detail,y,d,"upgradeStage",note:"강화 레벨 = 이 값. 패시브의 단계당 값과 다음 강화 비용이 씁니다");
        y=Note(detail,FieldRow(detail,y,d,"upgradeOptions",refFilter:x=>UpgradeCandidate(eq,x)),"비우면 최종 장비 · 강화 상점은 이 중 하나를 카드로 고르게 합니다(카드 "+RewardSelectionUI.CardCount+"장, 상점당 1회)");
        if(ItemGrowth is GrowthRegistrySO growth && !Removed(e))
        {   // '시작 장비' 줄: 시작 장비면 안내, 아니면 [시작 장비로](성장 레지스트리 문서를 바로 저장). 삭제 표시된 장비는 숨긴다.
            var row=WorkshopUI.Box(detail,"시작 장비",0,y,DetailW-6,24,Color.clear);
            WorkshopUI.Label(row.transform,"시작 장비",0,0,118,22,10);
            if(growth.startingEquipment==eq) WorkshopUI.Label(row.transform,"새 게임에 이 장비로 시작",120,0,176,22,8);
            else WorkshopUI.Button(row.transform,"시작 장비로",120,1,110,20,()=>Safe(()=>MakeStartingEquipment(e)),false,"시작 장비");
            y+=24;
        }
        Section(detail,ref y,"패시브");
        var passives=eq.passives ?? new List<EquipmentPassive>();
        if(passives.Count==0) y=Note(detail,y,"패시브가 없습니다. 이 장비는 능력치를 주지 않습니다.");
        for(int n=0;n<passives.Count;n++) y=PassiveCard(detail,y,d,eq,n);
        WorkshopUI.Button(detail,"+ 패시브 추가",2,y,100,18,()=>Safe(()=>OpenPassiveKinds(d,eq)),false,"패시브 추가");
        y+=24;
        Section(detail,ref y,"기본 공격");
        string[] combo={"1타 배율","2타 배율","3타 배율"};
        for(int i=0;i<3;i++) y=FieldRow(detail,y,d,"comboMultipliers/"+"xyz"[i],label:combo[i]);
        y=FieldRow(detail,y,d,"basicHitsPerContact");
        y=FieldRow(detail,y,d,"basicRepeatHitInterval",note:"접촉당 타격이 2 이상일 때만");
        y=FieldRow(detail,y,d,"basicDamagePerHit");
        y=FieldRow(detail,y,d,"minionDashDamageMultiplier");
        Section(detail,ref y,"세렌디피티");
        y=FieldRow(detail,y,d,"serendipity",redraw:true,
            note:eq.serendipity ? "평타 첫 적중마다 초기화 확률(행운 더함), 확정 시간이 지나면 반드시 발동" : "꺼져 있어 아래 값은 쓰지 않습니다");
        foreach(string path in new[]{"resetChance","guaranteedProcSeconds","moveBuffSeconds","moveBuffPercent"}) y=FieldRow(detail,y,d,path);
        string code="문서 "+e.Document+" · "+(variant ? "세이브 키 content_"+e.id : "에셋 이름 "+eq.name+"(세이브 키)");
        if(eq.formerAssetNames?.Length>0) code+="\n옛 세이브 이름: "+string.Join(", ",eq.formerAssetNames);
        return Note(detail,y+4,code+"\n새 손 애니메이션·아이콘 그림은 Unity에서 만듭니다(HandPoseImporter·Viper 손 설정)")+4;
    }
    // '얻는 길' 줄(이름 "강화 전", 강화 묶음 맨 위, 18×줄 수 + 4): 시작 장비 · 강화 전 장비마다 [<이름> 열기](id "강화 전/<문서>") · 둘 다 아니면 얻을 수 없음(주황).
    private int ObtainRow(RectTransform detail,int y,Entry e)
    {
        bool start=ItemGrowth?.startingEquipment==e.source;
        var parents=UpgradeParents(e);
        int lines=(start ? 1 : 0)+parents.Length, height=Math.Max(1,lines)*18+4, line=0;
        var row=WorkshopUI.Box(detail,"강화 전",0,y,DetailW-6,height,Color.clear);
        WorkshopUI.Label(row.transform,"얻는 길",0,0,118,18,10);
        if(start) WorkshopUI.Label(row.transform,"시작 장비 · 새 게임에 지급",120,18*line++,176,18,8);
        foreach(var parent in parents)
            WorkshopTip.Clipped(WorkshopUI.Button(row.transform,ContentTitle(parent)+" 열기",120,18*line++,176,16,()=>Safe(()=>OpenEquipment(parent.Document)),false,"강화 전/"+parent.Document));
        if(lines==0) WorkshopUI.Label(row.transform,"얻을 수 없음 · 강화 선택지에 넣으세요",120,0,176,18,8).color=Warn;
        return y+height;
    }
    // 성장 레지스트리의 시작 장비를 바꾸고 바로 저장한다(아이템 [시작 아이템으로]와 같다).
    private void MakeStartingEquipment(Entry e)
    {
        SaveGrowthStart("startingEquipment",e);
        equipRows=null; Draw(page);
        Say("시작 장비를 바꿨습니다 · 다음 새 게임부터");
    }
    // 시작 장비(바인딩된 성장 레지스트리)에서 강화 선택지(Options, 초안 먼저)를 따라 닿는 장비. 삭제 표시된 장비는 건너뛴다.
    private HashSet<EquipmentSO> ReachableEquipment()
    {
        var all=Equipment().ToDictionary(Equip);
        var removed=all.Values.Where(Removed).Select(Equip).ToHashSet();
        var found=new HashSet<EquipmentSO>(); var queue=new Queue<EquipmentSO>();
        void Visit(EquipmentSO x){ if(x!=null && !removed.Contains(x) && found.Add(x)) queue.Enqueue(x); }
        Visit(ItemGrowth?.startingEquipment);
        while(queue.Count>0){ var x=queue.Dequeue(); foreach(var c in all.TryGetValue(x,out var xe) ? Options(xe) : x.upgradeOptions ?? Array.Empty<EquipmentSO>()) Visit(c); }
        return found;
    }
    // 이 장비를 강화 선택지로 가진 장비(삭제 표시 제외, 초안 먼저). 소환수 Parents와 같다.
    private Entry[] UpgradeParents(Entry e)=>Equipment().Where(p=>p.source!=e.source && !Removed(p) && Options(p).Contains(Equip(e))).ToArray();
    private HashSet<EquipmentSO> UpgradeAncestors(EquipmentSO eq)
    {
        var all=Equipment().Select(p=>(so:Equip(p),options:Options(p))).ToArray();
        var found=new HashSet<EquipmentSO>(); var queue=new Queue<EquipmentSO>(); queue.Enqueue(eq);
        while(queue.Count>0){ var x=queue.Dequeue(); foreach(var p in all) if(p.options.Contains(x) && found.Add(p.so)) queue.Enqueue(p.so); }
        return found;
    }
    // 강화 선택지 후보: 다른 장비이고 자기 조상(순환)이 아닌 것. 삭제 표시·이미 든 것은 RefListRow가 뺀다. 부모가 둘이어도 게임 동작은 같다(상점은 착용 장비의 선택지만 본다).
    private bool UpgradeCandidate(EquipmentSO eq,Entry x)=>x.source is EquipmentSO c && c!=eq && !UpgradeAncestors(eq).Contains(c);
    private static string EquipName(EquipmentSO eq)=>string.IsNullOrWhiteSpace(eq.equipmentName) ? eq.name : eq.equipmentName;

    // 목록 요약 칸(22px)은 한 가지만: ⚠n > 시작(시작 장비) > 새(새 콘텐츠).
    private string EquipmentSummary(Entry e)
    {
        int warnings=EquipmentWarnings(e).Count;
        return warnings>0 ? "⚠"+warnings : ItemGrowth?.startingEquipment==e.source ? "시작" : IsItemVariant(e) ? "새" : "";
    }
    // 미리보기 열(158×148): "요약" y2 · 본문 y22(104, 넘치면 자름) · 경고 줄 y130.
    private void DrawEquipmentAside(DraftStore.Draft d)
    {
        var aside=Aside();
        WorkshopUI.Label(aside,"요약",4,2,60,16,10);
        var body=WorkshopUI.Label(aside,"",4,22,150,104,8);
        body.name="요약 본문"; body.textWrappingMode=TextWrappingModes.Normal; body.overflowMode=TextOverflowModes.Truncate; body.alignment=TextAlignmentOptions.TopLeft;
        void Show()=>body.text=EquipmentBrief(Equip(d.entry));
        Show(); refreshers.Add(Show);
        WarnLine(aside,()=>EquipmentWarnings(d.entry),()=>null,w=>equipFocus=w);
    }
    // 이 장비 단계의 패시브 문구 · 평타 · 소환수 대쉬 · 세렌디피티 · 손. 패시브 문구는 카드의 '지금 단계' 줄과 같다(EquipmentPassive.Describe).
    private static string EquipmentBrief(EquipmentSO eq)
    {
        static string N(double v)=>WorkshopUI.Shown(v);
        int stage=eq.upgradeStage; var c=eq.comboMultipliers;
        var lines=new List<string>{"단계 "+stage};
        foreach(var p in eq.passives ?? new List<EquipmentPassive>()) if(p!=null) lines.Add("· "+p.Describe(stage));
        string basic="평타 ×"+N(c.x)+"/×"+N(c.y)+"/×"+N(c.z)+" · 접촉당 "+eq.basicHitsPerContact+"회";
        if(eq.basicHitsPerContact>1) basic+=" · 간격 "+N(eq.basicRepeatHitInterval)+"초 · 타격당 ×"+N(eq.basicDamagePerHit);
        lines.Add(basic);
        if(eq.minionDashDamageMultiplier!=1f) lines.Add("소환수 대쉬 ×"+N(eq.minionDashDamageMultiplier));
        if(eq.serendipity) lines.Add("세렌디피티 "+N(eq.resetChance*100)+"% · 확정 "+N(eq.guaranteedProcSeconds)+"초 · 이동 +"+N(eq.moveBuffPercent*100)+"% "+N(eq.moveBuffSeconds)+"초");
        var hand=eq.handAnimationOverride;
        var row=hand==null ? null : Array.Find(WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>(),a=>a?.asset==hand);
        lines.Add("손 "+(hand==null ? "기본" : row!=null ? AssetTitle(row) : hand.name));
        // 다음 강화 비용은 EnhanceShopNPC.CurrentCost와 같은 ShopRegistrySO.EnhanceCost(착용 강화 레벨 = 단계). 상점 레지스트리가 없으면 뺀다.
        var next=(eq.upgradeOptions ?? Array.Empty<EquipmentSO>()).Where(o=>o!=null).Select(EquipName).ToArray();
        var shop=ItemShop;
        lines.Add(next.Length==0 ? "최종 장비" :
            "다음 강화: "+string.Join(", ",next)+(shop!=null ? " · "+shop.EnhanceCost(stage)+" G" : "")+" (상점당 1회)");
        return string.Join("\n",lines);
    }

    // 확인 필요. 제목은 경고 줄 버튼(122px, Micro 8)에 들어간다. field는 누르면 스크롤할 상세 줄 이름이다.
    private List<(string field,string title,string text)> EquipmentWarnings(Entry e)
    {
        var eq=Equip(e); var list=new List<(string field,string title,string text)>();
        bool variant=IsItemVariant(e);
        // 강화 트리: 얻을 수 없음이 맨 앞(목록 요약 ⚠의 첫 경고)이고 선택지 경고가 잇는다.
        if(ItemGrowth!=null && !Removed(e) && !ReachableEquipment().Contains(eq))
            list.Add(("강화 전","얻을 수 없음","시작 장비가 아니고 어느 장비의 강화 선택지에도 닿지 않아 게임에서 얻을 수 없습니다. 다른 장비의 '강화 선택지'에 넣거나 [시작 장비로]를 누르세요."));
        var options=Options(e);
        if(options.Contains(eq)) list.Add(("upgradeOptions","강화 선택지에 자기 자신","강화 선택지에 이 장비 자신이 들어 있습니다. 골라도 같은 장비입니다."));
        // 초안 글자는 빈 칸을 적지 않으므로(Refs가 null을 돌려주지 않는다) 빈 칸은 저장된 배열에서도 본다.
        if(options.Any(o=>o==null) || (eq.upgradeOptions ?? Array.Empty<EquipmentSO>()).Any(o=>o==null)) list.Add(("upgradeOptions","강화 선택지에 빈 칸","빈 강화 선택지 칸은 강화 카드에 나오지 않습니다."));
        var low=options.Where(o=>o!=null && o!=eq && o.upgradeStage<=eq.upgradeStage).Select(o=>"'"+EquipName(o)+"' 단계 "+o.upgradeStage).ToArray();
        if(low.Length>0) list.Add(("upgradeOptions","선택지 단계가 높지 않음",string.Join(", ",low)+"이(가) 이 장비 단계 "+eq.upgradeStage+"보다 높지 않습니다 · 설명창 단계·강화 비용·강화 연출이 거꾸로 갑니다."));
        int cards=RewardSelectionUI.CardCount;   // 강화 상점도 보상창 프리팹을 쓴다
        if(options.Count(o=>o!=null)>cards) list.Add(("upgradeOptions","선택지 "+(cards+1)+"개 이상","강화 카드는 "+cards+"장이라 "+(cards+1)+"번째부터 상점에 나오지 않습니다."));
        if(!variant && string.IsNullOrWhiteSpace(eq.equipmentName)) list.Add(("equipmentName","이름이 비어 있음","강화 상점 카드·설명창의 이름이 비어 보입니다. 목록은 에셋 이름을 씁니다."));
        void Glyphs(string field,string text)
        {
            string missing=PixelText.MissingGlyphs(text);
            if(missing.Length>0) list.Add((field,"글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
                "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드)."));
        }
        Glyphs(variant ? "title" : "equipmentName",ContentTitle(e)); Glyphs("description",eq.description);
        if(string.IsNullOrWhiteSpace(eq.description)) list.Add(("description","설명 없음","강화 상점 카드와 설명창(V)의 설명이 비어 보입니다."));
        if(eq.icon==null) list.Add(("icon","아이콘 없음","강화 상점 카드·설명창·포탈 아이템 줄의 그림이 비어 보입니다."));
        var passives=eq.passives ?? new List<EquipmentPassive>();
        if(passives.Count==0) list.Add(("패시브 추가","패시브 없음","장비가 아무 효과도 주지 않습니다. [+ 패시브 추가]로 넣으세요."));
        if(passives.Any(p=>p==null)) list.Add(("패시브 추가","빈 패시브 칸","종류가 없는 패시브 칸은 게임에서 무시됩니다. Unity 인스펙터에서 정리합니다."));
        void Stat(string path,StatEffect s)
        {
            if(ItemAuthoring.StatReason(s.statType,s.isPercent) is string reason) list.Add((path+"/statType","게임이 읽지 않는 능력치 조합",reason));
            if(s.isPercent && Math.Abs(s.value)>=3) list.Add((path+"/value","비율 수치가 큼","비율 보정 "+WorkshopUI.Shown(s.value*100)+"%입니다. 0.1 = +10%라 3 이상은 대개 고정치를 비율로 적은 실수입니다."));
        }
        foreach(var p in passives.Where(p=>p!=null))
        {
            string path=PassivePath(p);
            switch(p)
            {
                case EquipmentStatPassive stat when stat.effect!=null: Stat(path+"/effect",stat.effect); break;
                case EquipmentStatusPassive status:
                    list.Add((path+"/status","상태이상형 · 원칙 위반",StatusPassiveRule));
                    list.Add((path+"/status","상태이상형이 발동하지 않음",StatusPassiveIdle));
                    if(status.status==StatusType.None) list.Add((path+"/status","상태이상 없음","상태이상형 패시브의 상태이상이 비어 있습니다."));
                    break;
                case EquipmentConditionBuffPassive buff:
                    if(buff.effects==null || !buff.effects.Any(x=>x!=null)) list.Add((path+"/condition","조건형 버프 능력치 없음","조건이 성립해도 올릴 능력치가 없습니다."));
                    else for(int i=0;i<buff.effects.Count;i++) if(buff.effects[i]!=null) Stat(path+"/effects/"+i,buff.effects[i]);
                    break;
                case EquipmentEventBuffPassive ev:
                    if(ev.buffDuration<=0f) list.Add((path+"/buffDuration","유지 시간 0","계기가 일어나도 버프가 바로 끝납니다."));
                    if(ev.effects==null || !ev.effects.Any(x=>x!=null)) list.Add((path+"/buffDuration","이벤트 버프 능력치 없음","계기가 일어나도 올릴 능력치가 없습니다."));
                    else for(int i=0;i<ev.effects.Count;i++) if(ev.effects[i]!=null) Stat(path+"/effects/"+i,ev.effects[i]);
                    break;
            }
        }
        var c=eq.comboMultipliers;
        if(c.x<=0 || c.y<=0 || c.z<=0) list.Add(("comboMultipliers/x","콤보 배율 0 이하","0 이하인 타는 피해가 없습니다."));
        return list;
    }
}
#endif
