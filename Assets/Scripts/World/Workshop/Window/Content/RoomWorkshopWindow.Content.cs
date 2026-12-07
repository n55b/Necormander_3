#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 게임 콘텐츠 허브: 도메인 타일, 최근·고정 칩(찾기는 첫 화면, Home.cs). 타일 id는 검사가 누르는 고정 이름이다(옛 작업대 버튼 이름 포함).
// 대사·번역·아트 타일은 글·아트 영역의 화면을 연다(헤더가 그 영역으로 바뀐다). 플레이테스트 타일은 튜토리얼 완료 기록 카드(DATA를 쓰지 않아 비연결에서도 열린다).
public sealed partial class RoomWorkshopWindow
{
    // group은 걸러 낼 DATA 영역 접두. 소유 화면이 생기기 전까지 그 영역만 걸러 낸 모든 수치를 연다.
    // 전용 화면(소환수·몬스터·아이템·장비·상태이상·화면·연출·사운드·식당)은 등록표의 Open으로 연다.
    private static readonly (string caption,string id,string group,Page open)[] contentTiles=
    {
        ("플레이어","플레이어 수치",null,Page.Balance),("소환수","소환수","BALANCE/MINION",Page.Minions),
        ("몬스터","몬스터","BALANCE/ENEMY",Page.Monsters),("아이템","아이템","BALANCE/ITEMS",Page.Items),
        ("장비","장비","BALANCE/EQUIPMENT",Page.Equipment),("상태이상","상태이상","BALANCE/STATUS",Page.Status),
        ("화면·연출","화면·연출","PRESENTATION/",Page.Presentation),("사운드","사운드","AUDIO/",Page.Sound),("식당","식당","BALANCE/RESTAURANT",Page.Restaurant),
        ("대사","대사 편집",null,Page.Dialogue),("번역","UI·보상 번역",null,Page.Translations),("아트","아트 원본",null,Page.Art),
        ("플레이테스트","플레이테스트",null,Page.Content),("모든 수치","콘텐츠 수치",null,Page.Parameters),
    };
    private const string PlaytestTile="플레이테스트";

    // 캐시가 있으면 그대로, 없으면 만들고 바인딩한다. OpenParameters는 dataCatalog=null 뒤 불러 새 변형을 잡는다.
    private Entry[] EnsureCatalog()
    {
        if(dataCatalog!=null) return dataCatalog;
#if UNITY_EDITOR
        var sources=ProjectParameterBindings.All();
#else
        var sources=ProjectParameterBindings.CreatorCatalog ?? Array.Empty<Entry>();
#endif
        ProjectParameterBindings.Bind(sources);
        // ReloadCheckout이 변형 SO를 새로 만들었으면 남은 초안을 새 SO에 다시 묶는다(DraftStore.Open). 화면이 든 초안·목록의 ●·[모두 저장]·시험 미리 적용이 파괴된 SO를 쓰지 않게.
        foreach(var e in ProjectContentVariants.Entries) if(DraftStore.Find(e.Document) is DraftStore.Draft d && d.entry.source==null) DraftStore.Open(e);
        return dataCatalog=sources.Concat(ProjectContentVariants.Entries).ToArray();
    }
    // 칩·미저장 목록 제목. 싱글턴 화면의 에셋 파일 이름("StatusBalance")이 한글 화면에 뜨지 않게 타일 이름을 쓴다. 적·소환수는 게임에 보이는 이름(DisplayName),
    // 원본 소환수 스킬은 skillName(비면 에셋 이름), 새 콘텐츠 스킬은 title. 장비는 equipmentName(새 장비는 변형 이름이 그 칸에 들어간다). 설정 SO는 SettingTitles.
    // UI 소리·플레이어 소리·소리 프로필은 원본 = 에셋 이름(프로필은 그림 프리팹 이름), 새 프로필 = title이다(e.Title, 명세 7.1).
    internal static string ContentTitle(Entry e)=>e.source is StatusBalanceSO ? "상태이상" : e.source!=null && SettingTitles.TryGetValue(e.source.GetType(),out var setting) ? setting :
        e.source!=null && RestaurantTitles.TryGetValue(e.source.GetType(),out var restaurantTitle) ? restaurantTitle :
        e.source is FoodSO food && !string.IsNullOrWhiteSpace(food.foodName) ? food.foodName :
        e.source is SpecialIngredientSO ingredient && !string.IsNullOrWhiteSpace(ingredient.ingredientName) ? ingredient.ingredientName :
        e.source is EnemyMinionDataSO or EnemyClusterSO or MainMinionDataSO ? DisplayName(e) :
        e.source is MinionSkillSO skill && !IsVariant(e) && !string.IsNullOrWhiteSpace(skill.skillName) ? skill.skillName :
        e.source is EquipmentSO eq && !string.IsNullOrWhiteSpace(eq.equipmentName) ? eq.equipmentName : e.Title;
    // 몬스터 타일은 적·군집·AI 패턴(Minion 폴더 패턴과 새 콘텐츠 포함)을, 소환수 타일은 메인 소환수와 소환수 스킬을 센다(Minion 폴더 패턴은 몬스터가 먼저).
    // 사운드 타일은 UI 소리·플레이어 소리·소리 프로필(새 프로필 포함). 연출 카탈로그는 화면·연출 소속이다(소리 칸도 같은 문서).
    private static string TileOf(Entry e)=>e.source is ItemSO ? "아이템" : e.source is EnemyMinionDataSO or EnemyClusterSO or AIPatternSO ? "몬스터" :
        e.source is MainMinionDataSO or MinionSkillSO ? "소환수" : e.source is EquipmentSO ? "장비" : IsSetting(e) ? "화면·연출" : IsSound(e) ? "사운드" : IsRestaurant(e) ? "식당" :
        contentTiles.FirstOrDefault(t=>t.group!=null && e.group.StartsWith(t.group,StringComparison.Ordinal)).id ?? "콘텐츠 수치";
    private void OpenTile((string caption,string id,string group,Page open) tile)
    {
        if(tile.id==PlaytestTile){ OpenPlaytest(); return; }
        if(pages[(int)tile.open].Open is Action open){ open(); return; }   // 전용 화면(상태이상·아이템·몬스터·소환수·장비)
        if(tile.open!=Page.Parameters){ Navigate(tile.open); return; }
        OpenParameters(tile.group ?? "");   // 수치 타일은 늘 그 영역(모든 수치는 전체)의 에셋 목록을 연다. 하던 항목은 최근 칩·뒤로가기로 연다
    }
    // 소유 화면으로 연다: 상태이상 원본은 상태이상 화면, 아이템·적·군집·AI 패턴(변형 포함)은 그 화면(군집·패턴은 몬스터 화면의 그 보기),
    // 메인 소환수·소환수 스킬은 소환수 화면(스킬은 스킬 보기), 장비(변형 포함)는 장비 화면, 설정 SO는 화면·연출(그 문서의 첫 묶음),
    // UI 소리·플레이어 소리·소리 프로필(변형 포함)은 사운드 화면(그 보기), 식당 문서(요리·특산 재료·선호·규칙)는 식당 화면, 그 밖은 모든 수치.
    private void OpenContent(string document)
    {
        var entry=Array.Find(EnsureCatalog(),e=>e.Document==document);   // 문서 하나에 엔트리 하나
        if(entry!=null && IsSetting(entry)) OpenPresentation(document);
        else if(entry!=null && IsRestaurant(entry)) OpenRestaurant(document);
        else if(entry!=null && IsSound(entry)) OpenSound(document);
        else switch(entry?.source)
        {
            case StatusBalanceSO: OpenStatus(null); break;
            case ItemSO: OpenItems(document); break;
            case EnemyMinionDataSO or EnemyClusterSO or AIPatternSO: OpenMonsters(document); break;
            case MainMinionDataSO or MinionSkillSO: OpenMinions(document); break;
            case EquipmentSO: OpenEquipment(document); break;
            default: OpenParameters(); if(entry!=null) SelectContent(entry); break;
        }
    }
    private static bool IsSound(Entry e)=>e.source is UISoundSettings or PlayerAttackSoundData or EntitySoundProfile;
    private IEnumerable<Entry> Documents()=>EnsureCatalog().GroupBy(e=>e.Document).Select(g=>g.First());
    private IEnumerable<Entry> RecentContent()=>Documents()
        .Select(e=>(e,at:PlayerPrefs.GetString("Workshop.Opened."+e.Document,""))).Where(x=>x.at.Length>0)
        .OrderByDescending(x=>x.at,StringComparer.Ordinal).Select(x=>x.e).Take(3);
    private IEnumerable<Entry> PinnedContent()=>Documents().Where(e=>PlayerPrefs.GetInt("Workshop.Pinned."+e.Document)!=0).Take(3);
    private void ContentChip(string kind,Entry e,int x,int y,int w,int h)=>
        WorkshopTip.Clipped(Btn(ContentTitle(e),x,y,w,h,()=>OpenContent(e.Document),false,kind+"/"+e.Document));   // 잘린 제목은 이름표로

    private void DrawContent()
    {
        bool authoring=ProjectContentStore.Authoring;
        WorkshopUI.Label(content,"게임 콘텐츠",12,36,200,22,15);
        if(authoring) WorkshopUI.Label(content,"찾기는 처음 화면 · Ctrl+F",432,36,196,20,8).alignment=TextAlignmentOptions.MidlineRight;
        for(int i=0;i<contentTiles.Length;i++)
        {
            var tile=contentTiles[i];
            // 6×2 격자 뒤의 타일(플레이테스트·모든 수치)은 마지막 줄이다. 모든 수치는 늘 맨 왼쪽(12,152), 나머지는 그 오른쪽부터.
            bool last=i==contentTiles.Length-1;
            int x=last ? 12 : i<12 ? 12+i%6*103 : 12+(i-11)*103, y=last || i>=12 ? 152 : 62+i/6*44;
            var button=Btn(tile.caption,x,y,98,40,()=>OpenTile(tile),false,tile.id);
            button.interactable=authoring || tile.id==PlaytestTile;
            int unsaved=authoring ? UnsavedIn(tile.id) : 0;
            string badge=unsaved>0 ? "● "+unsaved : null;
            if(badge!=null){ var mark=WorkshopUI.Label(button.transform,badge,60,1,36,12,8); mark.alignment=TextAlignmentOptions.TopRight; }
            // 상태이상 경고 수. 이번 세션에 연 상태이상 초안이 있을 때만 센다(세션 첫 허브·시험 복귀 직후에는 그리지 않는다).
            var status=authoring && tile.open==Page.Status ? DraftStore.All.FirstOrDefault(d=>d.entry.source is StatusBalanceSO) : null;
            int warnings=status!=null ? StatusWarnings(status).Count() : 0;
            if(warnings>0){ var warn=WorkshopUI.Label(button.transform,"⚠ "+warnings,60,27,36,12,8); warn.alignment=TextAlignmentOptions.BottomRight; }
        }
        if(authoring)
        {
            int chips=12+(Math.Max(1,contentTiles.Length-12))*103-1;   // 마지막 줄 타일 오른쪽(타일 2개면 x220)
            WorkshopUI.Label(content,"최근",chips,152,34,24);
            WorkshopUI.Label(content,"고정",chips,180,34,24);
            int k=0; foreach(var e in RecentContent()) ContentChip("최근",e,chips+36+k++*118,152,114,24);
            k=0; foreach(var e in PinnedContent()) ContentChip("고정",e,chips+36+k++*118,180,114,24);
            return;
        }
        WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,214,612,22,12);
#if LEVEL_WORKSHOP && !UNITY_EDITOR
        Btn("프로젝트 연결",12,240,110,24,OpenConnection);
#endif
    }
    // 그 타일이 소유한 미저장 문서 수: DraftStore 초안 + 같은 이름의 Title 페이지(플레이어·대사·번역·아트).
    private int UnsavedIn(string tile)=>DraftStore.Unsaved.Count(d=>TileOf(d.entry)==tile)+pages.Count(p=>p.Title==tile && p.Dirty());

    // 플레이테스트 카드(옛 Tools/기획/플레이테스트 튜토리얼 메뉴 둘): 지금 실행 중인 판의 PlayerPrefs 튜토리얼 완료 기록을 보이고 바꾼다.
    // 허브에만 있어 시험 중에는 열 수 없다(TutorialFlow도 시험 중 쓰기를 막는다).
    private void OpenPlaytest()
    {
        var box=WorkshopUI.Frame(WorkshopUI.Overlay(content,"플레이테스트 카드"),"Playtest",170,90,300,170).rectTransform;
        WorkshopUI.Label(box,"플레이테스트",8,6,200,18,12);
        var state=WorkshopUI.Label(box,"",8,30,284,28);
        state.name="튜토리얼 상태"; state.textWrappingMode=TextWrappingModes.Normal;
        void Show()=>state.text="튜토리얼 완료 기록: "+(TutorialFlow.Completed ? "있음 · 새 게임은 마을부터" : "없음 · 새 게임은 튜토리얼부터");
        WorkshopUI.Button(box,"튜토리얼 다시 보기",8,62,140,20,()=>{ TutorialFlow.ResetProgress(); Show(); },false,"플레이테스트/다시 보기");
        WorkshopUI.Button(box,"튜토리얼 건너뛰기",152,62,140,20,()=>{
            bool running=TutorialFlow.IsRunning;   // 기록만 남긴다. 진행 중인 튜토리얼 런이 일반 던전으로 바뀌지 않게 진행 여부는 되돌린다
            TutorialFlow.Complete(); TutorialFlow.IsRunning=running; Show();
        },false,"플레이테스트/건너뛰기");
        var note=WorkshopUI.Label(box,"이 기록은 지금 실행 중인 판(에디터·제작판·일반 게임이 따로)의 저장값이고 새 게임의 행선지만 정합니다. 소환수 공격 범위 표시는 플레이 중 Alt+Shift+H(에디터).",8,88,284,54,8);
        note.textWrappingMode=TextWrappingModes.Normal; note.alignment=TextAlignmentOptions.TopLeft;
        WorkshopUI.Button(box,"닫기",232,144,60,18,()=>WorkshopUI.CloseOverlay(),false,"플레이테스트/닫기");
        Show();
    }
}
#endif
