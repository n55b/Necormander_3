#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;

public sealed partial class RoomWorkshopWindow
{
    // 새 페이지는 Page에 값을 더하고 RegisterPages에 한 줄을 넣는다. 상태는 자기 partial 파일에 둔다.
    // 한 줄로 끝나지 않는다: 뒤로가기·시험 왕복이 같은 항목으로 돌아오려면 Session.cs의 위치 기억(Here의 item·listPage, Restore·Location의 case Page.)에,
    // 시험 전에 경고를 보이려면 StartContentTrial의 경고 줄에도 각각 한 줄씩 더한다. 빠뜨리면 그 페이지는 목록 첫 화면으로 돌아오고 헤더 위치 표시는 영역 이름만 보이며 F6이 경고 없이 시작한다.
    private struct PageEntry
    {
        public Action Draw;      // content를 처음부터 만든다
        public Action Save;      // Ctrl+S: 지금 보는 항목만. Map은 UpdateMap이 직접 처리한다
        public Func<bool> Dirty; // Title이 있는 페이지만 모두 저장에 센다
        public string Title;     // 미저장 목록에 보이는 이름
        public Action Reset;     // 프로젝트 연결 때 상태 비우기
        public Func<DraftStore.Draft> Draft; // Ctrl+Z/Y의 대상 문서
        public Action Trial;     // F6: 시험장에서 시험
        public Action Keys;      // 페이지 전용 키·포인터. Map은 기존 지도 입력 전체
        public Area? Area;       // 소속 작업 영역. null은 첫 화면이다. 헤더는 이 영역의 탭만 보인다(게임 콘텐츠는 [화면 고르기] 목록)
        public (string caption,int width,string id) Tab;   // 헤더 탭(caption이 null이면 탭 없음). id는 검사가 누르는 고정 이름(null이면 caption). 게임 콘텐츠 탭은 목록 행이라 width를 쓰지 않는다
        public Action Open;      // 탭·허브 타일이 이 화면을 여는 방법(초안 준비 뒤 Navigate). null이면 Navigate만. 있으면 탭은 프로젝트 DATA에 연결했을 때만 누른다
    }
    private PageEntry[] pages;
    private string deskControl;

    // 배열 인덱스 = (int)Page라서 모두 저장 순서와 헤더 탭 순서가 고정된다. 영역의 첫 탭이 카드·영역 전환으로 여는 화면이다.
    private void RegisterPages()
    {
        pages=new PageEntry[Enum.GetValues(typeof(Page)).Length];
        // 레벨 영역은 main의 방 제작실이다: 방 목록(에디터는 프리팹 방, 제작용 exe는 안내)과 지도. 지도는 Draw가 두 층으로 따로 그린다.
        pages[(int)Page.Desk]        =new PageEntry{Draw=()=>DrawLibrary(deskControl),Keys=DeskKeys,Area=Area.Level,Tab=("방 목록",56,"내 작업")};
        pages[(int)Page.Map]         =new PageEntry{Keys=UpdateMap,Area=Area.Level};
        pages[(int)Page.Compare]     =new PageEntry{Draw=DrawComparison,Keys=ComparisonKeys,Area=Area.Level};
        pages[(int)Page.Passage]     =new PageEntry{Draw=DrawPassage,Keys=PassageKeys,Area=Area.Level};
        // 층 설정(floorSettings·openFloors)은 개인 폴더(WorkshopWorkspace.Home)에 맡겨 두므로 Reset이 없다. 연결 때만 Connection.cs가 비운다.
        pages[(int)Page.Game]        =new PageEntry{Draw=DrawFloor,Save=SaveFloorShortcut,Area=Area.Level,Tab=("게임 설정",62,null)};
        pages[(int)Page.Balance]     =new PageEntry{Draw=DrawBalance,Save=SaveBalance,Title="플레이어 수치",Dirty=()=>balance?.Dirty==true,Reset=()=>balance=null,Area=Area.Content,
            Tab=("플레이어",0,"탭/플레이어"),Open=()=>Navigate(Page.Balance)};
        pages[(int)Page.Parameters]  =new PageEntry{Draw=DrawParameters,Save=SaveParameters,Reset=ResetParameters,Draft=()=>paramDraft,Trial=StartContentTrial,Area=Area.Content};
        pages[(int)Page.Dialogue]    =new PageEntry{Draw=DrawDialogue,Save=SaveDialogue,Title="대사 편집",Dirty=()=>conversation!=null&&dialogueDirty,
            Reset=()=>{conversation=null;dialogueDirty=false;catalog.dialogueTable.Invalidate();},Area=Area.Text,Tab=("대사 편집",62,null)};
        pages[(int)Page.Translations]=new PageEntry{Draw=DrawTranslations,Save=SaveTranslation,Title="UI·보상 번역",
            Dirty=()=>creatingTranslation||translation!=null&&translationDraft!=translation.Value,
            Reset=()=>{translation=null;translationTable=null;creatingTranslation=false;},Area=Area.Text,Tab=("UI·보상 번역",76,null)};
        pages[(int)Page.Art]         =new PageEntry{Draw=DrawArt,Save=SaveArt,Title="아트 원본",Dirty=()=>art!=null&&nextArt!=null,
            Reset=()=>{artEntries=null;art=null;nextArt=null;DisposeArt();},Area=Area.Art,Tab=("아트 원본",62,null)};
        // 허브 탭 캡션은 '전체'다(영역 버튼이 '게임 콘텐츠 ▼'를 이미 보인다). id는 그대로라 검사·카드가 "게임 콘텐츠"로 누른다.
        pages[(int)Page.Content]     =new PageEntry{Draw=DrawContent,Area=Area.Content,Tab=("전체",32,"게임 콘텐츠")};
        pages[(int)Page.Status]      =new PageEntry{Draw=DrawStatus,Save=SaveStatus,Draft=()=>statusDraft,Trial=StartContentTrial,Keys=StatusKeys,
            Reset=()=>{statusDraft=null;statusFocus=null;},Area=Area.Content,Tab=("상태이상",52,"탭/상태이상"),Open=()=>OpenStatus(null)};
        pages[(int)Page.Home]        =new PageEntry{Draw=DrawHome,Reset=()=>findQuery=""};
        // 게임 콘텐츠 탭은 전용 화면이 있는 도메인만 둔다(허브 타일과 id가 겹치지 않게 "탭/"). 전용 화면이 생기면 Tab·Open을 더한다.
        pages[(int)Page.Items]       =new PageEntry{Draw=DrawItems,Save=SaveItem,Draft=()=>itemDraft,Trial=StartContentTrial,Keys=ItemKeys,Reset=ResetItems,Area=Area.Content,
            Tab=("아이템",44,"탭/아이템"),Open=()=>OpenItems(null)};
        pages[(int)Page.Monsters]    =new PageEntry{Draw=DrawMonsters,Save=SaveMonster,Draft=()=>MonsterDraft,Trial=StartContentTrial,Keys=MonsterKeys,Reset=ResetMonsters,
            Area=Area.Content,Tab=("몬스터",44,"탭/몬스터"),Open=()=>OpenMonsters(null)};
        pages[(int)Page.Minions]     =new PageEntry{Draw=DrawMinions,Save=SaveMinion,Draft=()=>MinionDraft,Trial=StartContentTrial,Keys=MinionKeys,Reset=ResetMinions,
            Area=Area.Content,Tab=("소환수",44,"탭/소환수"),Open=()=>OpenMinions(null)};
        // F6(Trial): 고른 장비를 그 단계로 장착해 시험한다(WorkshopReturn.Give, 강화 ±는 도구막대 장비 패널).
        pages[(int)Page.Equipment]   =new PageEntry{Draw=DrawEquipment,Save=SaveEquipment,Draft=()=>equipDraft,Trial=StartContentTrial,Keys=EquipmentKeys,Reset=ResetEquipment,
            Area=Area.Content,Tab=("장비",32,"탭/장비"),Open=()=>OpenEquipment(null)};
        // 화면·연출(묶음 화면, Groups.cs·Presentation.cs). F6은 빈 시험장이다(월드 연출을 직접 보며 다듬는다).
        pages[(int)Page.Presentation]=new PageEntry{Draw=DrawPresentation,Save=()=>SaveGroup(presentation),Draft=()=>presentation.draft,Trial=StartContentTrial,
            Keys=()=>GroupKeys(presentation),Reset=()=>ResetGroups(presentation),Area=Area.Content,Tab=("화면·연출",58,"탭/화면·연출"),Open=()=>OpenPresentation(null)};
        // 사운드(묶음 화면 + 전체 음원, Sound.cs). F6은 오브젝트 보기면 그 프로필을 쓰는 첫 소환수를 칸 1에 장착한다.
        pages[(int)Page.Sound]       =new PageEntry{Draw=DrawSound,Save=SaveSound,Draft=()=>SoundDraft,Trial=StartContentTrial,Keys=SoundKeys,Reset=ResetSound,
            Area=Area.Content,Tab=("사운드",44,"탭/사운드"),Open=()=>OpenSound(null)};
        // 식당(묶음 화면, Restaurant.cs): 요리·특산 재료·선호 음식·식당 규칙·마을 성장·방 배치. F6은 빈 시험장이다.
        pages[(int)Page.Restaurant]  =new PageEntry{Draw=DrawRestaurant,Save=()=>SaveGroup(restaurant),Draft=()=>restaurant.draft,Trial=StartContentTrial,
            Keys=()=>GroupKeys(restaurant),Reset=()=>ResetGroups(restaurant),Area=Area.Content,Tab=("식당",32,"탭/식당"),Open=()=>OpenRestaurant(null)};
    }
    // 편집 중인 튜토리얼 방 순서는 [순서 적용]·[모두 저장]과 같이 적용한 뒤 저장한다(출구가 맞지 않으면 예외로 순서 편집이 남는다).
    private void SaveFloorShortcut()
    {
        bool route=routeDraft!=null;
        if(route) floorSettings.ApplyTutorialOrder(routeDraft,catalog);
        floorSettings.Save(); routeDraft=null;
        if(route) Draw(page);
        Say(route ? "출구 연결을 확인하고 순서를 저장했습니다." : "층 설정을 저장했습니다.");
    }
    private void ResetParameters(){ dataEntry=null; dataField=null; dataCatalog=null; paramDraft=null; }
    private void ResetPages(){ foreach(var entry in pages) entry.Reset?.Invoke(); ForgetHistory(); }
}
#endif
