#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

// 제작실 첫 화면: 작업 종류 카드, 최근 작업, 찾기(Ctrl+F). 영역 소속과 헤더 탭은 등록표(Pages.cs)의 Area·Tab 칸이 정한다.
// 카드 id는 영역 이름이다(검사가 누르는 고정 이름). 게임 콘텐츠·공유 카드는 그 영역의 탭과 이름이 같지만 한 화면에 함께 나오지 않는다.
public sealed partial class RoomWorkshopWindow
{
    private enum Area { Level, Content, Text, Art }
    private static readonly (string caption,string summary)[] areas=
    {
        ("레벨","방 목록 · 방 편집 · 층 · 튜토리얼 · 마을"),
        ("게임 콘텐츠","플레이어 · 소환수 · 몬스터 · 아이템 · 장비 · 상태이상 · 화면·연출 · 사운드"),
        ("글","대사 편집 · UI·보상 번역"),
        ("아트","ARTIST 원본 · 기준 팔레트"),
    };
    private bool areaMenuOpen, tabMenuOpen;
    private Page[] tabMenu=Array.Empty<Page>();   // 넘침 메뉴의 탭(DrawHeader가 채운다, 등록 순서)
    private int tabMenuRight;                     // [탭 더 보기] 오른쪽 끝. 메뉴는 그 아래 오른쪽 맞춤이다
    private string findQuery="";
    private TMP_InputField findInput;

    // 글·아트는 DATA·ARTIST에 바로 저장하므로 체크아웃에 연결했을 때(Authoring)만 연다. 게임 콘텐츠 허브는 비연결 안내를 스스로 띄운다.
    private static bool AreaOpen(Area area)=>area is not (Area.Text or Area.Art) || ProjectContentStore.Authoring;
    private Page FirstPage(Area area)=>(Page)Array.FindIndex(pages,p=>p.Area==area && p.Tab.caption!=null);
    private void OpenArea(Area area)
    {
        if(!AreaOpen(area)) throw new InvalidOperationException("체크아웃에 연결한 프로젝트 DATA에서 편집합니다.");
        Navigate(FirstPage(area));
    }

    // 헤더: 첫 화면은 저장 위치·프로젝트 연결, 영역 화면은 [처음 화면]·영역 전환·그 영역의 탭. 돌려주는 값은 위치 표시가 시작할 x다.
    private int DrawHeader()
    {
        var area=pages[(int)page].Area;
        if(area==null)
        {
            Btn(ProjectContentStore.Authoring ? "DATA 제작실" : "로컬 제작실",7,5,86,20,()=>
                Say(ProjectContentStore.Authoring ? ProjectContentStore.Root : WorkshopWorkspace.Home));
#if LEVEL_WORKSHOP && !UNITY_EDITOR
            Btn("프로젝트 연결",99,5,95,20,OpenConnection);
#endif
            return 200;
        }
        HintOn(Btn("처음 화면",7,5,58,20,()=>Navigate(Page.Home)),"처음 화면  ·  작업 종류 카드 · 최근 작업 · 찾기 Ctrl+F");
        Btn(areas[(int)area.Value].caption+" ▼",68,5,76,20,()=>{areaMenuOpen=!areaMenuOpen;Draw(page);},areaMenuOpen,"영역");
        // 탭이 없는 화면(모든 수치·방 편집·Git 등)은 그 영역의 첫 탭을 켜 둔다. 옛 헤더가 콘텐츠 하위 화면에서 '게임 콘텐츠'를 켠 것과 같다.
        var lit=pages[(int)page].Tab.caption!=null ? page : FirstPage(area.Value);
        // 탭 줄(이관 계획 P6 명세 D3): 등록 순서로 놓다가 끝이 ? 앞(x439)을 넘는 탭부터 넘침 메뉴로 보낸다. 넘침이 있으면 […](20)+간격 3을 남긴다.
        // 켜진 탭이 넘침이면 허브 탭을 빼고 뒤에서부터 보이는 탭을 넘침으로 옮겨 자리를 만든 뒤 켜진 탭을 보이는 줄 끝에 둔다. 넘침 목록은 등록 순서다.
        const int Start=148,Gap=3,More=20; int room=BackX-89-4-Start;
        int Width(IEnumerable<Page> list)=>list.Sum(p=>pages[(int)p].Tab.width+Gap)-Gap;
        var shown=new List<Page>(); var hidden=new List<Page>();
        for(int i=0;i<pages.Length;i++)
            if(pages[i].Area==area && pages[i].Tab.caption!=null) (hidden.Count==0 && Width(shown.Append((Page)i))<=room ? shown : hidden).Add((Page)i);
        void Spill(int need){ while(shown.Count>1 && Width(shown)+need>room){ hidden.Add(shown[^1]); shown.RemoveAt(shown.Count-1); } }
        if(hidden.Count>0) Spill(Gap+More);
        if(hidden.Remove(lit)){ Spill(Gap+pages[(int)lit].Tab.width+Gap+More); shown.Add(lit); }
        hidden.Sort();
        int x=Start;
        foreach(var target in shown)
        {
            var tab=pages[(int)target].Tab;
            var button=Btn(tab.caption,x,5,tab.width,20,TabAction(target),lit==target,tab.id);
            // 켜진 탭 이름표 = 위치 전체(탭 여섯이면 위치 표시가 자리 없어 숨는다. 가리키면 보인다). 검사는 이 이름표를 CheckLocation과 비교한다.
            if(lit==target) WorkshopTip.On(button,()=>string.Join(" › ",Location()));
            if(pages[(int)target].Open!=null) button.interactable=ProjectContentStore.Authoring;   // 허브 타일과 같다
            x+=tab.width+Gap;
        }
        tabMenu=hidden.ToArray();
        if(hidden.Count>0)
        {
            string names=string.Join(" · ",hidden.Select(p=>pages[(int)p].Tab.caption));
            var more=Btn("…",x,5,More,20,()=>{tabMenuOpen=!tabMenuOpen;Draw(page);},tabMenuOpen,"탭 더 보기");
            WorkshopTip.On(more,()=>names); HintOn(more,"다른 화면  ·  "+names);
            tabMenuRight=x+More; x+=More+Gap;
        }
        return x+3;
    }
    // 탭이 여는 동작(헤더 탭과 넘침 메뉴 행 공용). 전용 화면 탭(Open)은 DraftStore 초안을 다시 잡으므로 도메인 사이를 오가도 미저장 초안이 남는다.
    // 보고 있는 화면의 탭을 다시 누르면 그 목록으로 간다(대사·아트·번역의 옛 [목록] 버튼 자리). 다른 화면에서 누르면 하던 항목이 그대로 열린다.
    private Action TabAction(Page target)=>pages[(int)target].Open ?? (page==target ? (Action)(()=>Restore(new Spot{page=target})) : ()=>Navigate(target));
    // 넘침 메뉴: [탭 더 보기] 아래 오른쪽 맞춤 목록. 행 id = 그 탭 id. Frame 자식이라 헤더 탭 검사(CheckHeaderTabs)에 걸리지 않는다.
    private void DrawTabMenu()
    {
        WorkshopUI.Blocker(content,Color.clear,()=>{tabMenuOpen=false;Draw(page);});
        var box=WorkshopUI.Frame(content,"Tab menu",tabMenuRight-120,28,120,8+tabMenu.Length*22).rectTransform;
        for(int i=0;i<tabMenu.Length;i++)
        {
            var target=tabMenu[i]; var tab=pages[(int)target].Tab; var go=TabAction(target);
            var item=WorkshopUI.Button(box,tab.caption,4,4+i*22,112,20,()=>Safe(()=>{tabMenuOpen=false;Draw(page);go();}),false,tab.id ?? tab.caption);
            if(pages[(int)target].Open!=null) item.interactable=ProjectContentStore.Authoring;
        }
    }
    // 영역 전환 목록. 그리는 순서는 미저장 목록과 같은 자리(페이지 위)다.
    private void DrawAreaMenu()
    {
        WorkshopUI.Blocker(content,Color.clear,()=>{areaMenuOpen=false;Draw(page);});
        var box=WorkshopUI.Frame(content,"Area menu",68,28,140,8+areas.Length*22).rectTransform;
        for(int i=0;i<areas.Length;i++)
        {
            var area=(Area)i;
            var item=WorkshopUI.Button(box,areas[i].caption,4,4+i*22,132,20,()=>Safe(()=>{areaMenuOpen=false;OpenArea(area);}),
                pages[(int)page].Area==area,"영역/"+areas[i].caption);
            item.interactable=AreaOpen(area);
        }
    }

    private void DrawHome()
    {
        bool authoring=ProjectContentStore.Authoring;
        WorkshopUI.Label(content,"무엇을 만들까요?",12,36,300,22,15);
        WorkshopUI.Label(content,"찾기",360,37,30,20);
        int hits=findQuery.Length>0 ? DrawFindResults() : -1;
        findInput=SearchBox("콘텐츠 찾기",findQuery,392,37,180,20,value=>{ findQuery=value; Draw(page); },"영역·방·콘텐츠 이름",hits);
        HintOn(findInput,"찾기  Ctrl+F  ·  영역·방·콘텐츠 이름, 상태이상 필드");
        WorkshopUI.Label(content,"Ctrl+F",578,37,50,20,8);
        if(findQuery.Length>0) return;
        var recent=RecentLog().ToArray();
        UnityEngine.UI.Button first=null;
        for(int i=0;i<areas.Length;i++)
        {
            var area=(Area)i; int x=8+i*156;
            WorkshopUI.Frame(content,"Card",x,62,150,184);
            var card=Btn(areas[i].caption,x+4,66,142,76,()=>OpenArea(area),false,areas[i].caption);
            card.interactable=AreaOpen(area);
            first??=card;
            var title=card.GetComponentInChildren<TMP_Text>();
            title.rectTransform.anchoredPosition=new Vector2(6,-4); title.rectTransform.sizeDelta=new Vector2(130,22);
            title.alignment=TextAlignmentOptions.MidlineLeft; PixelText.Configure(title,15);
            var summary=WorkshopUI.Label(card.transform,AreaOpen(area) ? areas[i].summary : "프로젝트 연결 필요",6,28,130,44,8);
            summary.textWrappingMode=TextWrappingModes.Normal; summary.alignment=TextAlignmentOptions.TopLeft;
            int unsaved=UnsavedInArea(area);
            if(unsaved>0){ var mark=WorkshopUI.Label(card.transform,"● "+unsaved,100,4,38,14,8); mark.alignment=TextAlignmentOptions.TopRight; }
            WorkshopUI.Label(content,"최근",x+6,148,130,18,8).color=WorkshopUI.Mint;
            var items=recent.Where(r=>r.area==area).Take(2).ToArray();
            for(int k=0;k<items.Length;k++)
            {
                var item=items[k];
                var open=Btn(item.title,x+4,168+k*24,142,22,()=>OpenRecent(item.area,item.key),false,areas[i].caption+"/최근/"+item.key);
                PixelText.Configure(open.GetComponentInChildren<TMP_Text>(),8);
                open.interactable=area==Area.Level || authoring;
                WorkshopTip.Clipped(open);
            }
            if(items.Length==0)
                WorkshopUI.Label(content,"아직 연 항목이 없습니다.",x+6,170,138,18,8);
        }
        WorkshopUI.Label(content,"최근 작업",12,256,60,24);
        int n=0;
        foreach(var item in recent.Take(4))
        {
            var open=Btn(item.title,76+n++*139,256,135,24,()=>OpenRecent(item.area,item.key),false,"최근 작업/"+item.key);
            PixelText.Configure(open.GetComponentInChildren<TMP_Text>(),8);
            open.interactable=item.area==Area.Level || authoring;
            WorkshopTip.Clipped(open);
        }
        if(n==0) WorkshopUI.Label(content,"카드를 골라 작업을 시작하면 여기에 이어서 할 항목이 나타납니다.",76,256,548,24,8);
        if(!authoring)
            WorkshopUI.Label(content,"게임 콘텐츠·글·아트는 체크아웃에 연결한 프로젝트 DATA에 저장합니다.",12,288,612,22,8);
        // 키보드 시작점은 레벨 카드. 찾기 칸의 onEndEdit(선택 해제 중)에서 다시 그리면 중첩 선택이 막히므로 건너뛴다.
        var events=UnityEngine.EventSystems.EventSystem.current;
        if(events!=null && !events.alreadySelecting) first.Select();
    }
    // 영역의 미저장 문서 수: Title 페이지(대사·번역·아트·플레이어 수치) + 게임 콘텐츠의 DraftStore 초안.
    private int UnsavedInArea(Area area)=>pages.Count(p=>p.Area==area && p.Title!=null && p.Dirty())+(area==Area.Content ? DraftStore.Unsaved.Count() : 0);

    // 최근 작업: 한 줄 = 영역 번호 \t 키 \t 제목. 앞이 최근이고 같은 항목은 한 줄만 둔다. 개인 화면 기록이라 PlayerPrefs에 둔다.
    internal const string RecentWorkKey="Workshop.Recent";   // 자동 점검이 시작 전 값을 되돌린다
    private static void RememberRecent(Area area,string key,string title)
    {
        string head=(int)area+"\t"+key+"\t";
        var rest=PlayerPrefs.GetString(RecentWorkKey,"").Split('\n').Where(l=>l.Length>0 && !l.StartsWith(head,StringComparison.Ordinal));
        PlayerPrefs.SetString(RecentWorkKey,string.Join("\n",rest.Prepend(head+title.Replace('\t',' ').Replace('\n',' ')).Take(16)));
    }
    private static void ForgetRecent(Area area,string key)
    {
        string head=(int)area+"\t"+key+"\t";
        PlayerPrefs.SetString(RecentWorkKey,string.Join("\n",PlayerPrefs.GetString(RecentWorkKey,"").Split('\n').Where(l=>l.Length>0 && !l.StartsWith(head,StringComparison.Ordinal))));
    }
    private static IEnumerable<(Area area,string key,string title)> RecentLog()=>PlayerPrefs.GetString(RecentWorkKey,"").Split('\n')
        .Select(l=>l.Split('\t')).Where(p=>p.Length==3 && int.TryParse(p[0],out int a) && Enum.IsDefined(typeof(Area),a))
        .Select(p=>((Area)int.Parse(p[0]),p[1],p[2]));
    // 사라진 항목(지운 방·콘텐츠, 저장하지 않은 새 대화, 옮긴 아트 원본, 자동 점검의 임시 방)은 최근 목록에서 빼고 알린 뒤 false다.
    private bool OpenRecent(Area area,string key)
    {
        // 뒤로가기(Restore) 중이면 지금 화면을 사라진 자리의 스크롤(restoreScroll)로 다시 그리지 않게 끈다. 다음 자리는 Restore가 다시 켠다.
        bool Missing(string what){ ForgetRecent(area,key); restoringScroll=false; Draw(page); Say(what+" 찾을 수 없어 최근 목록에서 뺐습니다."); return false; }
        switch(area)
        {
            case Area.Level:
                // 방은 프리팹(에디터 전용)이다. 제작용 exe에서는 레벨 영역의 안내를 연다.
                if(!PrefabMode){ Navigate(Page.Desk); return true; }
                var row=RoomRows().FirstOrDefault(r=>r.key==key && !r.broken);
                if(row==null) return Missing("이 방을");
                row.open(); return true;
            case Area.Content:
                // 새 콘텐츠는 폴더로 본다. 화면 밖(검사·Git)에서 지운 폴더가 카탈로그 캐시에 남아 있을 수 있고, 다시 묶으면 살아 있는 초안 값을 덮는다.
                bool exists=key.StartsWith(ProjectContentVariants.Folder+"/",StringComparison.Ordinal)
                    ? System.IO.Directory.Exists(System.IO.Path.Combine(ProjectContentStore.Root,key)) : EnsureCatalog().Any(e=>e.Document==key);
                if(!exists) return Missing("이 콘텐츠를");
                OpenContent(key); return true;
            case Area.Text:
                if(conversation!=null && dialogueDirty) throw new InvalidOperationException("대사를 저장하거나 변경 취소를 눌러 주세요.");
                if(!catalog.dialogueTable.AllIds.Union(ProjectDialogue.Ids()).Contains(key)) return Missing("이 대화를");
                Navigate(Page.Dialogue); OpenDialogue(key); return true;
            case Area.Art:
                if(art!=null && nextArt!=null) throw new InvalidOperationException("아트 원본을 저장하거나 비교를 취소해 주세요.");
                artEntries??=WorkshopArtSource.Entries();
                var entry=Array.Find(artEntries,e=>e.source==key);
                if(entry==null) return Missing("이 아트 원본을");
                Navigate(Page.Art); OpenArt(entry); return true;
        }
        return false;
    }
    private void OpenFind()
    {
        Navigate(Page.Home);
        if(findInput!=null){ findInput.Select(); findInput.ActivateInputField(); }
    }

    // 찾기: 영역·방 이름은 언제나, 게임 콘텐츠(화면·문서·상태이상 필드)는 프로젝트 DATA에 연결했을 때만. 찾은 개수를 돌려준다(검색칸 건수).
    private int DrawFindResults()
    {
        string q=findQuery;
        bool Has(string text)=>text!=null && text.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
        var hits=new List<(string key,string caption,Action open)>();
        for(int i=0;i<areas.Length;i++)
        {
            var area=(Area)i;
            if(AreaOpen(area) && (Has(areas[i].caption) || Has(areas[i].summary))) hits.Add(("영역/"+areas[i].caption,areas[i].caption+"   영역",()=>OpenArea(area)));
        }
        if(PrefabMode)
            foreach(var row in RoomRows().Where(r=>!r.broken && Has(r.title))) hits.Add(("방/"+row.key,row.title+"   방",row.open));
        if(ProjectContentStore.Authoring)
        {
            foreach(var tile in contentTiles.Where(t=>t.id!=PlaytestTile && (Has(t.caption) || Has(t.id))))
                hits.Add((tile.id,tile.caption+"   화면",()=>OpenTile(tile)));
            foreach(var e in Documents().Where(e=>Has(e.Title) || Has(e.source.name) || Has(e.group) || Has(ContentTitle(e))))
                hits.Add((e.Document,ContentTitle(e)+"   "+e.group,()=>OpenContent(e.Document)));
            // 소유 화면의 필드(상태이상): 그 필드가 든 행을 열고 그 줄로 스크롤한다. 모든 SO의 필드 찾기는 P2에서 색인과 함께 한다.
            var balance=Documents().FirstOrDefault(e=>e.source is StatusBalanceSO);
            if(balance!=null)
                foreach(var f in ProjectParameters.Fields(balance.source,labels:true).Where(f=>Has(f.label) || Has(f.path)))
                    hits.Add(("상태이상/"+f.path,f.label+"   상태이상",()=>FocusStatusField(f.path)));
        }
        if(hits.Count==0) WorkshopUI.Label(content,"일치하는 항목이 없습니다.",12,66,612,22,12);
        for(int i=0;i<Math.Min(10,hits.Count);i++)
        {
            var hit=hits[i];
            Btn(hit.caption,12,62+i*23,612,21,hit.open,false,"찾기/"+hit.key).GetComponentInChildren<TMP_Text>().alignment=TextAlignmentOptions.MidlineLeft;
        }
        if(hits.Count>10) WorkshopUI.Label(content,"외 "+(hits.Count-10)+"개 · 검색어를 더 입력하세요.",12,295,400,18,8);
        return hits.Count;
    }
}
#endif
