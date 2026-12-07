#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Entry = ProjectParameterBindings.Entry;

// 아이템 화면. 옛 Unity 아이템 편집기(2026-11-28 Legacy/Editor/Items, 대조는 이관 계획 부록 B)의 목록·상세·효과 칸·미리보기·확인 필요를 목록-상세 골격으로 옮겼다.
// 고른 항목의 초안은 살아 있는 ItemSO에 바로 적용된다(DraftStore.Live). 그래서 미리보기·경고·효과 카드가 모두 초안 기준이다.
// 효과 추가·순서·삭제는 LISTS, 상점 진열은 MEMBERS, 삭제는 removed.json이다(ProjectStructure). 규칙은 ItemAuthoring에 있다.
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft itemDraft;
    private string itemSearch="", itemFilter="전체";
    private int itemPage, itemPreview, itemCount=1;           // 미리보기 탭(0 툴팁, 1 상점, 2 주머니), 주머니 보유 개수
    private (string path,string text)? itemFocus;              // 경고가 고른 필드: 다음 Draw에서 그 줄로 스크롤한다
    private RectTransform itemList;
    private Entry[] itemRows;                                  // 검색·필터를 바꿀 때만 다시 계산한다(값을 고쳐도 행이 사라지지 않게)
    private (string owner,string label,string document,string path)[] itemBlockers;   // 삭제를 막은 참조
    private bool itemTable, itemSortDesc; private string itemSort;   // 표 보기와 머리글 정렬(null = 등급·이름 순, 같은 머리글을 다시 누르면 내림차순)
    private bool creatingItem, newItemBlank, newItemReward; private string newItemTitle=""; private Entry newItemSource;   // 생성 창
    private string pendingPurge;                               // 파일까지 지우기: 첫 클릭에 문서를 기억하고 두 번째에 지운다
    private int itemBig;                                       // 크게 보기 탭(0 주머니, 1 상점)
    private static readonly string[] ItemFilters={"전체","1","2","3","4","⚠","삭제됨"};
    private int ItemsPerPage=>itemTable ? 9 : ListH/RowH;      // 표 보기는 머리글 줄 아래 9행

    private IEnumerable<Entry> Items()=>EnsureCatalog().Where(e=>e.source is ItemSO);
    private static GrowthRegistrySO ItemGrowth=>ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().FirstOrDefault();
    private static ShopRegistrySO ItemShop=>ProjectParameterBindings.Registries().OfType<ShopRegistrySO>().FirstOrDefault();
    private static bool IsItemVariant(Entry e)=>e.group==ProjectContentVariants.Folder;
    // 삭제 표시: 연 초안이 있으면 초안, 없으면 디스크.
    private static bool Removed(Entry e)=>DraftStore.Find(e.Document) is DraftStore.Draft d ? ProjectStructure.IsRemoved(d.files) :
        File.Exists(Path.Combine(ProjectContentStore.Root,e.Document,ProjectStructure.RemovedFile));
    // ItemAuthoring의 경고 + 화면 글꼴(정적 아틀라스)에 없는 글자.
    private static List<ItemAuthoring.Warning> ItemWarnings(Entry e)
    {
        var item=(ItemSO)e.source;
        var list=ItemAuthoring.Warnings(item,ItemGrowth,ItemShop);
        void Glyphs(string field,string text)
        {
            string missing=PixelText.MissingGlyphs(text);
            if(missing.Length>0) list.Add(new ItemAuthoring.Warning(field,"글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
                "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드)."));
        }
        Glyphs(IsItemVariant(e) ? "title" : "itemName",item.DisplayName);
        Glyphs("description",item.description); Glyphs("shopDescription",item.shopDescription);
        foreach(var effect in item.effects ?? new List<ItemEffect>()) if(effect!=null) Glyphs(ItemAuthoring.EffectPath(effect)+"/displayText",effect.displayText);
        return list;
    }
    private Entry[] ItemRows()
    {
        string q=itemSearch.Trim();
        bool Match(ItemSO i)=>q.Length==0 || new[]{i.DisplayName,i.name,i.description,i.shopDescription,i.EffectSummary(1)}
            .Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        bool Pass(Entry e)
        {
            var i=(ItemSO)e.source; bool removed=Removed(e);
            return itemFilter switch
            {
                "삭제됨"=>removed, "전체"=>!removed, "⚠"=>!removed && ItemWarnings(e).Count>0,
                _=>!removed && ((int)i.tier).ToString()==itemFilter,
            };
        }
        // 상세 보기는 등급·이름 순. 표 보기는 고른 머리글 순이고 같으면 이름 순이다.
        string sort=itemTable ? itemSort : null; bool desc=itemTable && itemSortDesc;
        int Key(Entry e)=>sort switch
        {
            "이름"=>0, "최대"=>((ItemSO)e.source).MaxStack, "⚠"=>ItemWarnings(e).Count, _=>(int)((ItemSO)e.source).tier,
        };
        static string Name(Entry e)=>((ItemSO)e.source).DisplayName;
        var rows=Items().Where(e=>Match((ItemSO)e.source) && Pass(e));
        var ordered=desc ? rows.OrderByDescending(Key) : rows.OrderBy(Key);
        return (sort=="이름" && desc ? ordered.ThenByDescending(Name,StringComparer.Ordinal) : ordered.ThenBy(Name,StringComparer.Ordinal)).ToArray();
    }

    // document가 없으면 직전 항목, 그것도 없으면 첫 행. listPage는 시험 복귀가 넘긴다.
    private void OpenItems(string document,int? listPage=null)
    {
        dataCatalog=null; EnsureCatalog(); itemRows=null; creatingItem=false;
        document ??= itemDraft?.entry.Document;
        var entry=Items().FirstOrDefault(e=>e.Document==document);
        if(entry!=null && Removed(entry)!=(itemFilter=="삭제됨")) itemFilter=Removed(entry) ? "삭제됨" : "전체";
        itemRows=ItemRows();
        entry ??= itemRows.FirstOrDefault() ?? Items().FirstOrDefault() ?? throw new InvalidOperationException("아이템 원본 에셋을 찾을 수 없습니다.");
        SelectItem(entry);
        int index=Array.FindIndex(itemRows,e=>e.Document==entry.Document);
        itemPage=listPage ?? Math.Max(0,index)/ItemsPerPage;
        Navigate(Page.Items);   // Navigate가 상태 줄을 비우므로 안내는 그 뒤에 띄운다
        if(itemDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
    }
    private void SelectItem(Entry e)
    {
        itemDraft=DraftStore.Open(e); DraftStore.Live(itemDraft);
        PlayerPrefs.SetString("Workshop.Opened."+e.Document,DateTime.UtcNow.Ticks.ToString("D19"));
        RememberRecent(Area.Content,e.Document,ContentTitle(e));
        itemFocus=null; itemBlockers=null; pendingPurge=null; creatingItem=false;
    }
    private void SaveItem()
    {
        if(itemDraft==null) return;
        CommitPendingInputs();
        string when=DraftStore.Save(itemDraft);
        RememberRecent(Area.Content,itemDraft.entry.Document,ContentTitle(itemDraft.entry));   // 최근 칩은 저장한 새 이름으로
        itemRows=null; Draw(page);
        Say("DATA 저장됨 · "+((ItemSO)itemDraft.entry.source).DisplayName+(when!=null ? " · "+when : ""));
    }
    private void ResetItems(){ itemDraft=null; itemRows=null; itemFocus=null; itemBlockers=null; creatingItem=false; pendingPurge=null; }
    // 상태이상과 같은 조건의 ↑↓(행 이동, 쪽 경계면 쪽 넘김)와 PgUp/PgDn(쪽).
    private void ItemKeys()
    {
        var keys=Keyboard.current; if(keys==null || itemRows==null || itemRows.Length==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0 || itemTable && flip==0) return;   // 표 보기는 쪽만 넘긴다
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if(selected!=null && (itemList==null || !selected.transform.IsChildOf(itemList))) return;
        if(flip!=0){ itemPage=Mathf.Clamp(itemPage+flip,0,(itemRows.Length-1)/ItemsPerPage); Draw(page); return; }
        int i=Array.FindIndex(itemRows,e=>e.Document==itemDraft?.entry.Document);
        int next=Mathf.Clamp(i<0 ? itemPage*ItemsPerPage : i+move,0,itemRows.Length-1);
        SelectItem(itemRows[next]); itemPage=next/ItemsPerPage; Draw(page);
    }

    private void DrawItems()
    {
        WorkshopUI.Label(content,"아이템",12,33,60,20,15);
        if(!ProjectContentStore.Authoring || itemDraft==null || itemDraft.entry.source==null)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        var d=itemDraft; var item=(ItemSO)d.entry.source;
        itemRows ??= ItemRows();
        SearchBox("아이템 검색",itemSearch,76,33,128,18,v=>{ itemSearch=v; itemPage=0; itemRows=null; Draw(page); },"이름·설명 검색",itemRows.Length);
        WorkshopUI.Choice(content,"아이템 필터",208,33,300,18,ItemFilters,()=>Array.IndexOf(ItemFilters,itemFilter),
            i=>Safe(()=>{ itemFilter=ItemFilters[i]; itemPage=0; itemRows=null; Draw(page); }));
        string pin="Workshop.Pinned."+d.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"아이템/고정");

        int pages=Math.Max(1,(itemRows.Length+ItemsPerPage-1)/ItemsPerPage);
        itemPage=Mathf.Clamp(itemPage,0,pages-1);
        itemList=null;
        if(itemTable) DrawItemTable(d);
        else
        {
            itemList=WorkshopUI.Rect(content,"아이템 목록",ListX,BodyY,ListW,ListH);
            for(int n=itemPage*ItemsPerPage;n<Math.Min(itemRows.Length,(itemPage+1)*ItemsPerPage);n++)
            {
                var e=itemRows[n]; var i=(ItemSO)e.source;
                ListRow(itemList,n%ItemsPerPage,"아이템/"+e.id,i.DisplayName,()=>ItemSummary(e),i.TierColor,()=>ItemBadge(e),e.Document==d.entry.Document,()=>{
                    SelectItem(e); Draw(page);
                    if(itemDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
                },i.icon);
            }
        }
        if(itemRows.Length==0) WorkshopUI.Label(content,"맞는 아이템이 없습니다",ListX+4,BodyY+(itemTable ? 20 : 4),ListW-8,16,8);
        HintOn(Btn("새 아이템",8,280,58,16,()=>BeginNewItem(false),false,"새 아이템"),"새 아이템  ·  DATA에 새 아이템 폴더를 만듭니다");
        HintOn(Btn("복제",68,280,40,16,()=>BeginNewItem(true),false,"아이템 복제"),"복제  ·  고른 아이템의 저장된 값으로 새 아이템");
        string rowKeys=itemTable ? "" : "  ·  ↑↓ 한 줄씩";   // 표 보기는 쪽만 넘긴다(ItemKeys)
        var previous=Btn("◀",112,280,16,16,()=>{itemPage--;Draw(page);},false,"아이템 이전 쪽");
        previous.interactable=itemPage>0; HintOn(previous,"이전 쪽  PgUp"+rowKeys);
        WorkshopUI.Label(content,(itemPage+1)+"/"+pages,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{itemPage++;Draw(page);},false,"아이템 다음 쪽");
        next.interactable=itemPage<pages-1; HintOn(next,"다음 쪽  PgDn"+rowKeys);
        if(itemTable)
        {
            HintOn(Btn("상세 보기",148,ActionsY,60,22,ToggleItemTable,false,"상세 보기"),"상세 보기  ·  고른 아이템 하나를 편집");
            HintOn(Btn("모두 저장",504,ActionsY,128,22,SaveAllDocuments,true,"아이템 모두 저장"),"모두 저장  Ctrl+Shift+S  ·  표에서 고친 아이템 전부");
            return;
        }
        if(creatingItem)
        {   // 생성 창이 상세 열 자리를 쓴다. 미리보기는 바탕 항목이다.
            DrawItemCreate();
            DrawItemAside(d); HelpBox(); ShowHelp("이름·시작 방식·등장을 고르고 [만들기]를 누르면 DATA에 새 아이템 폴더가 생깁니다.","CATALOG/VARIANTS");
            return;
        }

        var detail=Detail("item/"+d.entry.Document,"Item detail");
        EndDetail(detail,DrawItemDetail(detail,d,item));
        DrawItemAside(d);
        if(itemBlockers!=null) DrawItemBlockers();
        else { HelpBox(); ShowHelp("필드에 마우스를 올리면 설명이 보입니다.",""); }
        if(itemFocus.HasValue)
        {
            var (path,text)=itemFocus.Value;
            if(ChildNamed(detail,path) is RectTransform target)
            {   // 그 줄이 상세 맨 위에 오게 스크롤한다(정수 y)
                detailScrollY=Mathf.Clamp(Mathf.Round(-target.anchoredPosition.y),0,Mathf.Max(0,detail.rect.height-DetailH));
                detail.anchoredPosition=new Vector2(0,detailScrollY);
            }
            if(itemBlockers==null) ShowHelp(text ?? (d.byPath.TryGetValue(path,out var f) ? HelpText(f) : ""),path);
        }
        itemFocus=null;

        bool removed=ProjectStructure.IsRemoved(d.files);
        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>{DraftStore.Revert(d);itemBlockers=null;Draw(page);}),RevertHint);
        if(removed) HintOn(Btn("복원",84,ActionsY,60,22,()=>{DraftStore.Edit(d,(f,_)=>f.Remove(ProjectStructure.RemovedFile));Draw(page);},false,"아이템 복원"),"복원  ·  삭제 표시를 걷습니다");
        else HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteItem(d),false,"아이템 삭제"),"삭제  ·  삭제 표시 · 저장하면 목록·보상·상점에서 빠집니다");
        HintOn(Btn("표 보기",148,ActionsY,60,22,ToggleItemTable,false,"표 보기"),"표 보기  ·  아이템 전체를 한 표에서 비교·편집");
        HintOn(Btn("모든 필드",212,ActionsY,64,22,()=>{OpenParameters();SelectContent(d.entry);}),FieldsHint);
        HintOn(Btn("크게 보기",280,ActionsY,64,22,()=>OpenItemPreview(item),false,"미리보기 크게"),"크게 보기  ·  주머니 실물 미리보기");
        if(d.Blocked!=null) HintOn(Btn("판 차이 정리",348,ActionsY,68,22,()=>{DraftStore.DropUnknown(d);Draw(page);},false,"이 판에 없는 항목 지우기"),DropHint);
        HintOn(Btn("시험 F6",420,ActionsY,80,22,StartContentTrial),TrialHint);
        var save=Btn("프로젝트에 저장",504,ActionsY,128,22,SaveItem,true);
        save.interactable=d.Blocked==null; HintOn(save,SaveHint);
    }
    // 목록 요약 칸(22px)은 한 가지만: ⚠n > 시작 > 꺼짐(보상·상점 모두 없음) > 새(새 콘텐츠).
    private static string ItemSummary(Entry e)
    {
        var i=(ItemSO)e.source; var shop=ItemShop;
        int warnings=ItemWarnings(e).Count;
        if(warnings>0) return "⚠"+warnings;
        if(ItemGrowth?.startingItem==i) return "시작";
        if(!i.availableAsReward && (shop==null || !shop.itemPool.Contains(i))) return "꺼짐";
        return IsItemVariant(e) ? "새" : "";
    }
    private static (bool,bool) ItemBadge(Entry e)
    {
        var d=DraftStore.Find(e.Document);
        return (d?.Dirty==true,d!=null && (d.values.Count>0 || d.StructureChanged));
    }
    private static RectTransform ChildNamed(Transform parent,string name)
    {
        foreach(Transform t in parent) if(t.name==name) return (RectTransform)t;
        return null;
    }
    // 참조가 있으면 막고 설명 칸 자리에 그 목록을 보인다. 없으면 삭제 표시(저장하면 목록·보상·상점에서 빠지고 세이브 해석은 남는다).
    private void DeleteItem(DraftStore.Draft d)
    {
        itemBlockers=ProjectStructure.References(d.entry.source,EnsureCatalog()).ToArray();
        if(itemBlockers.Length>0){ Draw(page); Say("삭제할 수 없습니다 · 이 아이템을 쓰는 곳을 먼저 바꾸세요."); return; }
        itemBlockers=null;
        DraftStore.Edit(d,(f,_)=>f[ProjectStructure.RemovedFile]=ProjectContentStore.Json(new JObject{["removed"]=true}));
        Draw(page);
        ShowHelp(UnlinkedNote,"removed.json");
        Say("삭제 표시 · 저장하면 목록·보상·상점에서 빠집니다. 기존 세이브는 유지됩니다(Ctrl+Z로 되돌림).");
    }
    // 참조 검사는 DATA로 묶인 SO만 본다. 프리팹·씬의 직접 연결(ItemPouch 디버그 지급 등)은 플레이어에서 찾을 수 없다.
    private const string UnlinkedNote="Unity 프리팹의 직접 연결은 검사하지 않습니다(그 연결은 계속 지급됨).";
    private void DrawItemBlockers()=>DrawBlockers("삭제할 수 없습니다 · 이 아이템을 쓰는 곳",itemBlockers.Select(b=>(b.owner+" · "+b.label,b.document,b.path)).ToArray());
    // 삭제를 막은 곳을 설명 칸 자리에 보인다(아이템·몬스터·소환수·소환수 스킬·장비). document가 있으면 버튼 "참조/<문서>/<경로>": 그 문서의 화면으로 가고
    // 모든 수치면 그 경로로 찾고, 몬스터 적 보기면 능력치 탭, 소환수 보기면 그 칸의 탭·줄이다. document가 없으면 글(방 프리팹·층 조절표처럼 Unity가 정하는 곳).
    private void DrawBlockers(string head,(string caption,string document,string path)[] rows)
    {
        var box=WorkshopUI.Frame(content,"Help",AsideX,HelpY,AsideW,88).rectTransform;
        var title=WorkshopUI.Label(box,head,4,3,AsideW-8,22,8);
        title.textWrappingMode=TextWrappingModes.Normal; title.alignment=TextAlignmentOptions.TopLeft;
        for(int k=0;k<Math.Min(3,rows.Length);k++)
        {
            var (caption,document,path)=rows[k];
            var text=document==null ? WorkshopUI.Label(box,caption,4,28+k*16,AsideW-8,14,8) :
                WorkshopUI.Button(box,caption,4,28+k*16,AsideW-8,14,()=>Safe(()=>{
                    OpenContent(document);
                    if(page==Page.Parameters){ dataSearch=path; dataPage=0; } else if(page==Page.Monsters && monsterView==0) monsterTab=0;
                    else if(page==Page.Minions && minionView==0){ minionTab=MinionTabOf(path); minionFocus=(path,null); }   // 소환수는 그 칸의 탭·줄
                    else if(page==Page.Equipment) equipFocus=(path,null);   // 장비는 그 줄(강화 선택지)
                    Draw(page);
                }),false,"참조/"+document+"/"+path).GetComponentInChildren<TMP_Text>();
            PixelText.Configure(text,8); text.overflowMode=TextOverflowModes.Truncate;
        }
        if(rows.Length>3) WorkshopUI.Label(box,"외 "+(rows.Length-3)+"곳",4,76,AsideW-8,12,8);
    }

    // 상세 열: 기본 · 등장 · 효과 · 코드 경로. 다음 y(= 내용 높이)를 돌려준다.
    private int DrawItemDetail(RectTransform detail,DraftStore.Draft d,ItemSO item)
    {
        var e=d.entry; var growth=ItemGrowth; var shop=ItemShop;
        bool variant=IsItemVariant(e), removed=ProjectStructure.IsRemoved(d.files);
        int y=2;
        Section(detail,ref y,"기본");
        y=variant ? TitleRow(detail,y,d,"새 콘텐츠 · 세이브 키 content_"+e.id,
            "이름 · 화면에 보이는 이름입니다. 세이브는 content_"+e.id+"로 저장하므로 바꿔도 세이브가 깨지지 않습니다.") : FieldRow(detail,y,d,"itemName");
        y=FieldRow(detail,y,d,"icon");
        y=FieldRow(detail,y,d,"tier",choices:new[]{"1","2","3","4"},redraw:true);
        if(ChildNamed(detail,"tier") is RectTransform tierRow)
        {
            var price=WorkshopUI.Label(tierRow,item.Price+" G",212,0,26,22,8);
            price.color=item.TierColor; price.overflowMode=TextOverflowModes.Overflow;
        }
        y=FieldRow(detail,y,d,"priceOverride",note:item.priceOverride>=0 ? null : "등급 가격 "+item.Price+" G");
        y=FieldRow(detail,y,d,"maxStack");
        y=FieldWarnings(detail,y,d,"maxStack");
        y=FieldRow(detail,y,d,"description",lines:3);
        y=FieldWarnings(detail,y,d,"description");
        y=FieldRow(detail,y,d,"shopDescription",lines:2);
        y=FieldWarnings(detail,y,d,"shopDescription");

        Section(detail,ref y,"등장");
        if(removed)
        {   // 복원은 행동 줄의 [복원] 하나다. 새 콘텐츠는 Git에 올린 적이 없을 때만 폴더까지 지운다.
            y=Note(detail,y,"삭제됨 · 목록·보상·상점에서 빠졌습니다. 기존 세이브는 이 아이템을 계속 불러옵니다. 되돌리려면 아래 [복원]을 누르세요. "+UnlinkedNote);
            if(variant) y=PurgeRow(detail,y,d,pendingPurge==e.Document,"아이템 영구 삭제",()=>PurgeItem(d),"지우면 되돌릴 수 없고 이 아이템의 세이브도 풀리지 않습니다.");
        }
        else
        {
            bool InShop()=>shop!=null && shop.itemPool.Contains(item);
            string result=!item.availableAsReward ? "보상·상점에 나오지 않습니다(등장 꺼짐)" : InShop() ? "방 보상과 상점에 나옵니다" : "방 보상에 나옵니다";
            y=FieldRow(detail,y,d,"availableAsReward",note:result,redraw:true);
            y=FieldWarnings(detail,y,d,"availableAsReward");
            y=FieldRow(detail,y,d,"consumable",note:item.consumable ? "방 보상 등급 추첨에서 빠집니다(식권은 식당 규칙 확률)" : null,redraw:true);
            if(shop!=null)
            {
                var row=WorkshopUI.Box(detail,"상점 진열",0,y,DetailW-6,24,Color.clear);
                var label=WorkshopUI.Label(row.transform,"상점 진열",2,0,116,22,10);
                if(d.files.Keys.Any(k=>k.StartsWith("MEMBERS/",StringComparison.Ordinal))) label.color=WorkshopUI.Mint;
                WorkshopUI.Toggle(row.transform,"값",120,1,90,InShop,on=>Safe(()=>{
                    DraftStore.Edit(d,(files,_)=>ProjectStructure.SetMember(files,item,shop,"itemPool",on)); Draw(page);
                }));
                const string help="상점 진열 · 던전 상점에 진열될 수 있는 후보입니다. 보상·상점 등장이 꺼져 있으면 진열되지 않습니다.";
                WorkshopUI.Hover(row,()=>ShowHelp(help,"MEMBERS/"+shop.name+"/itemPool"));
                foreach(var s in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(s,()=>ShowHelp(help,"MEMBERS/"+shop.name+"/itemPool"));
                y+=24;
                if(!item.availableAsReward) y=Note(detail,y,"보상·상점 등장이 꺼져 있어 진열되지 않습니다");
            }
            if(growth!=null)
            {
                var row=WorkshopUI.Box(detail,"시작 아이템",0,y,DetailW-6,24,Color.clear);
                WorkshopUI.Label(row.transform,"시작 아이템",2,0,116,22,10);
                if(growth.startingItem==item)
                {
                    // 잘못 지정했을 때 되돌릴 수 있게 [해제]를 둔다. 해제하면 새 게임은 시작 아이템 없이 시작한다. 장비에는 해제가 없다(시작 장비는 늘 있어야 한다).
                    WorkshopUI.Label(row.transform,"새 게임에 1개 지급",120,0,110,22,8);
                    WorkshopUI.Button(row.transform,"해제",234,1,62,20,()=>Safe(ClearStartingItem),false,"시작 아이템 해제");
                }
                else WorkshopUI.Button(row.transform,"시작 아이템으로",120,1,110,20,()=>Safe(()=>MakeStartingItem(e)),false,"시작 아이템");
                y+=24;
            }
        }

        Section(detail,ref y,"효과");
        var effects=item.effects ?? new List<ItemEffect>();
        if(effects.Count==0) y=Note(detail,y,"효과가 없습니다. 주머니에 넣어도 아무 일도 일어나지 않습니다.");
        else y=FieldWarnings(detail,y,d,"effects");
        for(int n=0;n<effects.Count;n++) y=EffectCard(detail,y,d,item,n);
        WorkshopUI.Button(detail,"+ 효과 추가",2,y,100,18,()=>Safe(()=>OpenEffectTypes(d,item)),false,"효과 추가");
        y+=24;
        string code="문서 "+e.Document+" · "+(variant ? "세이브 키 content_"+e.id : "에셋 이름 "+item.name);
        if(item.formerAssetNames?.Length>0) code+="\n옛 세이브 이름: "+string.Join(", ",item.formerAssetNames);
        return Note(detail,y,code)+4;
    }
    // 효과 카드: 배경 틀을 먼저 두고 행은 상세 열에 그린 뒤 틀 높이를 맞춘다(행 폭이 상세 열 폭이라 틀 안에 넣으면 넘친다).
    private int EffectCard(RectTransform detail,int y,DraftStore.Draft d,ItemSO item,int n)=>EffectCard(detail,y,d,item,"effects",()=>item.effects,n);
    // 효과 카드 일반판: owner의 최상위 목록 list(ItemEffect 원소, LISTS/<list>). 요리 버프(FoodSO.buffEffects)도 같은 카드를 쓴다.
    // effects는 매번 다시 읽는다(값을 적용할 때마다 새 원소가 다시 만들어진다).
    // hide: 이 화면에서 쓰지 않는 칸(요리 보호막은 늘 방 입장이라 계기·재사용 대기를 숨긴다).
    // allow: 이 화면에서 고를 수 있는 효과 종류(행동 바꾸기 목록도 이것으로 거른다, null = 전부).
    private int EffectCard(RectTransform detail,int y,DraftStore.Draft d,ScriptableObject owner,string list,Func<List<ItemEffect>> effects,int n,Func<string,bool> hide=null,Func<Type,bool> allow=null)
    {
        var effect=effects()[n];
        if(effect==null) return Note(detail,y,(n+1)+". 빈 효과 칸 · 게임에서 무시됩니다(Unity에서 정리)");
        string id=effect.id, prefix=list+"/@"+Uri.EscapeDataString(effect.id ?? "");
        ItemEffect Live()=>effects()?.FirstOrDefault(x=>x!=null && x.id==id);
        string V(string leaf)=>d.byPath.TryGetValue(prefix+"/"+leaf,out var f) ? d.Value(f) : null;
        var info=ItemAuthoring.EffectTypes.FirstOrDefault(t=>t.type==effect.GetType());
        int top=y;
        var card=WorkshopUI.Frame(detail,"효과/"+id,0,y,DetailW-6,20).rectTransform;
        WorkshopUI.Label(card,(n+1)+". "+(info.name ?? effect.GetType().Name),4,2,234,16,10);
        void Structure(Action<Dictionary<string,string>,JObject> change)=>Safe(()=>{ DraftStore.Edit(d,change); Draw(page); });
        WorkshopUI.Button(card,"▲",244,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,owner,list,id,-1)),false,"효과/"+id+"/위").interactable=n>0;
        WorkshopUI.Button(card,"▼",262,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,owner,list,id,1)),false,"효과/"+id+"/아래").interactable=n<effects().Count-1;
        WorkshopUI.Button(card,"×",280,2,16,16,()=>Structure((f,v)=>ProjectStructure.RemoveElement(f,v,owner,list,id)),false,"효과/"+id+"/삭제");
        y+=22;
        if(!string.IsNullOrEmpty(info.help)) y=Note(detail,y,info.help.Split(new[]{". "},StringSplitOptions.None)[0].TrimEnd('.')+".");
        if(effect is ItemProcEffect) y=ActionRow(detail,y,d,owner,list,id,prefix,effect.GetType(),allow);
        static string Short(string label)=>label.Contains(" · ") ? label.Substring(label.LastIndexOf(" · ",StringComparison.Ordinal)+3) : label;
        // 계기·재사용 대기 칸을 맨 위에: 계기 효과는 두 칸이 바탕 클래스에 있어 반사 순서로는 행동 칸 뒤에 온다.
        foreach(var f in d.fields.Where(f=>f.path.StartsWith(prefix+"/",StringComparison.Ordinal)).OrderBy(f=>f.path==prefix+"/trigger" ? 0 : f.path==prefix+"/cooldown" ? 1 : 2).ToArray())
        {
            string leaf=f.path.Substring(prefix.Length+1);
            if(leaf is "label" or "displayText" || hide?.Invoke(leaf)==true) continue;
            Func<(float,string)> unit=null; Func<int,string> blocked=null;
            if(effect is ItemStatEffect && leaf=="value") unit=()=>Live() is ItemStatEffect s ? ItemAuthoring.StatUnit(s) : (1f,null);
            if(effect is ItemHealProcEffect && leaf=="value") unit=()=>On(V("isPercent")) ? (100f,"%") : (1f,null);
            // 계기: 능력치 버프: 수치 칸은 능력치 보정과 같은 단위, 능력치 칸은 시간제로 쓰지 않는 능력치(최대 체력 등)와 보정 방식이 맞지 않는 능력치를 막는다.
            if(effect is ItemTriggerBuffEffect && leaf=="value") unit=()=>Live() is ItemTriggerBuffEffect tb ? ItemAuthoring.StatUnit(tb) : (1f,null);
            if(effect is ItemTriggerBuffEffect && leaf=="statType")
            {
                var statNames=Enum.GetNames(typeof(StatType));
                blocked=i=>ItemAuthoring.TriggerStatReason((StatType)Enum.Parse(typeof(StatType),statNames[i]),On(V("isPercent")));
            }
            if(effect is ItemStatEffect && leaf=="statType")
            {
                var names=Enum.GetNames(typeof(StatType));
                blocked=i=>ItemAuthoring.StatReason((StatType)Enum.Parse(typeof(StatType),names[i]),On(V("isPercent")));
            }
            y=FieldRow(detail,y,d,f.path,label:Short(f.label),unitOf:unit,redraw:leaf is "statType" or "isPercent" or "trigger" or "cooldown" or "rechargeAfterBlock",disabledReason:blocked);
            y=FieldWarnings(detail,y,d,f.path);
        }
        y=FieldRow(detail,y,d,prefix+"/label",label:"메모");
        y=FieldRow(detail,y,d,prefix+"/displayText",label:"표시 문구",lines:2);
        y=FieldWarnings(detail,y,d,prefix+"/displayText");
        // 치환어 칩: 누르면 표시 문구 입력칸의 커서 자리에 넣는다.
        var display=ChildNamed(detail,prefix+"/displayText")?.GetComponentInChildren<TMP_InputField>();
        int x=2;
        foreach(string token in Regex.Matches(effect.TokenHelp,@"\{[^{}]+\}").Cast<Match>().Select(m=>m.Value).Distinct())
        {
            int w=6+token.Sum(c=>c<128 ? 5 : 9);
            if(x+w>DetailW-6){ x=2; y+=16; }
            var chip=WorkshopUI.Button(detail,token,x,y,w,14,()=>Safe(()=>{
                if(display==null) return;
                int at=Mathf.Clamp(display.stringPosition,0,display.text.Length);
                display.text=display.text.Insert(at,token); display.stringPosition=at+token.Length;
            }),false,"효과/"+id+"/치환어/"+token);
            var caption=chip.GetComponentInChildren<TMP_Text>(); PixelText.Configure(caption,8); caption.overflowMode=TextOverflowModes.Overflow;
            x+=w+2;
        }
        y+=18;
        var shown=WorkshopUI.Label(detail,"",2,y,DetailW-8,12,8);
        shown.overflowMode=TextOverflowModes.Truncate;
        void Show()=>shown.text="게임 표시(1개): "+(Live()?.Describe(1) ?? "");
        Show(); refreshers.Add(Show);
        y+=14;
        card.sizeDelta=new Vector2(DetailW-6,y-top+2);
        return y+6;
    }
    // 계기 효과 카드의 '행동' 줄(26/12/06): 계기·재사용 대기·메모·표시 문구는 그대로 두고 행동(효과 종류)만 바꾼다.
    // 새로 고른 행동의 칸은 그 행동의 기본값으로 시작한다. 고를 수 있는 행동이 하나뿐이면(요리 보호막) 줄을 두지 않는다.
    private static readonly string[] CarriedLeaves={"trigger","cooldown","label","displayText"};
    internal static (Type type,string name)[] ActionTypes(Func<Type,bool> allow)=>ItemAuthoring.EffectTypes
        .Where(t=>typeof(ItemProcEffect).IsAssignableFrom(t.type) && (allow==null || allow(t.type)))
        .Select(t=>(t.type,t.name.StartsWith("계기: ",StringComparison.Ordinal) ? t.name.Substring(4) : t.name)).ToArray();
    private int ActionRow(RectTransform detail,int y,DraftStore.Draft d,ScriptableObject owner,string list,string id,string prefix,Type now,Func<Type,bool> allow)
    {
        var actions=ActionTypes(allow);
        if(actions.Length<2) return y;
        // 이름이 "효과/"로 시작하면 카드 틀로 읽힌다(자체 검사 Cards). 행동 줄은 "행동/<id>"다.
        var row=WorkshopUI.Box(detail,"행동/"+id,0,y,DetailW-6,24,Color.clear);
        WorkshopUI.Label(row.transform,"행동",2,0,116,22,10);
        int current=Array.FindIndex(actions,a=>a.type==now);
        refreshers.Add(WorkshopUI.Picker(row.transform,content,"값",120,1,90,actions.Select(a=>a.name).ToArray(),()=>current,i=>Safe(()=>{
            if(i==current) return;
            // 새 행동의 기본값과 같은 값은 옮기지 않는다(옮기면 '바뀐 칸'으로 보이고 [원본으로]가 생긴다).
            var fresh=Activator.CreateInstance(actions[i].type);
            string Default(string leaf)=>actions[i].type.GetField(leaf)?.GetValue(fresh) switch
            {
                null=>"", float v=>v.ToString(System.Globalization.CultureInfo.InvariantCulture), var v=>v.ToString()
            };
            static bool Same(string a,string b2)=>a==b2 || float.TryParse(a,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var x) &&
                float.TryParse(b2,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var y2) && Mathf.Approximately(x,y2);
            var carry=CarriedLeaves.Select(leaf=>new KeyValuePair<string,string>(leaf,d.byPath.TryGetValue(prefix+"/"+leaf,out var f) ? d.Value(f) : null))
                .Where(pair=>pair.Value!=null && !Same(pair.Value,Default(pair.Key))).ToList();
            DraftStore.Edit(d,(files,values)=>ProjectStructure.ReplaceElement(files,values,owner,list,id,actions[i].type,carry));
            Draw(page);
        }),null));
        const string help="행동 · 계기가 일어났을 때 하는 일입니다. 바꾸면 계기·재사용 대기·메모·표시 문구는 그대로 두고, 행동 칸은 새 행동의 기본값으로 시작합니다. 되돌리려면 Ctrl+Z 또는 [변경 취소].";
        WorkshopUI.Hover(row,()=>ShowHelp(help,"행동/"+id));
        foreach(var sel in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(sel,()=>ShowHelp(help,"행동/"+id));
        return y+24;
    }
    // 칸 아래 경고(26/12/06): 오른쪽 아래 경고 줄만으로는 놓치기 쉬워, 그 칸 바로 아래에 주황 글씨로 경고 내용을 띄운다(아이템 화면만).
    // 칸을 고쳐 경고가 풀리면 다음 갱신에 글이 지워진다. 새로 생긴 경고는 다시 그릴 때 나온다(계기·재사용 대기 등은 바꾸면 다시 그린다).
    private int FieldWarnings(RectTransform detail,int y,DraftStore.Draft d,string path)
    {
        if(d.entry.source is not ItemSO) return y;
        var found=ItemWarnings(d.entry).Where(w=>w.field==path).ToList();
        if(found.Count==0) return y;
        string Text(IEnumerable<ItemAuthoring.Warning> list)=>string.Join("\n",list.Select(w=>"⚠ "+w.text.Split('\n')[0]));
        var label=WorkshopUI.Label(detail,Text(found),2,y,DetailW-8,0,8);
        label.name="칸 경고/"+path; label.color=Warn;
        label.textWrappingMode=TextWrappingModes.Normal; label.overflowMode=TextOverflowModes.Overflow; label.alignment=TextAlignmentOptions.TopLeft;
        label.GetComponent<PixelText>().PrepareForRender();
        int height=Mathf.CeilToInt(label.GetPreferredValues(label.text,DetailW-8,0).y);
        label.rectTransform.sizeDelta=new Vector2(DetailW-8,height);
        refreshers.Add(()=>{ var now=ItemWarnings(d.entry).Where(w=>w.field==path).ToList(); label.text=now.Count==0 ? "" : Text(now); });
        return y+height+2;
    }
    // 효과 종류 고르기(26/12/07 2열 타일). 상자는 화면(360) 안 가운데에 두고 최대 높이 320, 넘치면 안쪽 목록이 세로로 스크롤된다(휠 한 칸 = 22px).
    // 분류 머리줄(두 열 폭, id "효과 분류/<분류>") 아래에 이름 타일(18, id "효과 종류/<이름>")을 두 열로 놓는다. 분류가 바뀌면 새 줄에서 시작한다.
    // 계기 효과는 행동마다 한 칸(이름에서 "계기: "를 뗀다)이고 누르면 그 행동으로 바로 추가된다. 행동은 카드의 [행동 ▼]에서도 바꿀 수 있다.
    // 한 줄 요약은 타일 대신 상자 맨 아래 설명 줄(id "효과 설명")에 나온다: 타일에 마우스를 올리거나 키보드로 고르면 바뀐다.
    // 설명 줄 높이는 가장 긴 요약에 맞춰 두어 마우스를 옮겨도 상자가 출렁이지 않는다.
    private const int EffectMenuW=320, EffectMenuMaxH=320, EffectMenuPad=4, EffectGroupH=16, EffectTileH=18, EffectTileStep=20, EffectColumnGap=4;
    internal const string EffectHelpIdle="칸에 마우스를 올리면 설명이 나옵니다.";
    private void OpenEffectTypes(DraftStore.Draft d,ItemSO item)=>OpenEffectTypes(d,item,"effects",null);
    // allow: 고를 수 있는 효과 종류(null = 전부). 요리 버프는 게임이 적용하는 종류(능력치 보정·계기: 보호막)만 보인다.
    private void OpenEffectTypes(DraftStore.Draft d,ScriptableObject owner,string list,Func<Type,bool> allow)
    {
        var actions=ActionTypes(allow);
        // 메뉴 칸: (분류, 이름, 요약, 추가할 종류). 분류 순서는 ItemAuthoring.Groups, 분류 안은 이름순(EffectTypes).
        var rows=new List<(string group,string name,string brief,Type type)>();
        foreach(string group in ItemAuthoring.Groups)
            foreach(var t in ItemAuthoring.EffectTypes.Where(t=>(allow==null || allow(t.type)) && ItemAuthoring.EffectGroup(t.type)==group))
                rows.Add((group,actions.FirstOrDefault(a=>a.type==t.type).name ?? t.name,ItemAuthoring.Brief(t.help),t.type));
        var overlay=WorkshopUI.Overlay(content,"효과 종류 선택");
        int viewW=EffectMenuW-EffectMenuPad*2, tileW=(viewW-6-EffectColumnGap)/2, helpW=viewW-8;
        // 설명 줄 높이를 먼저 잰다(비트맵 글꼴 크기는 그리기 직전에 정해지므로 재기 전에 적용한다).
        var probe=WorkshopUI.Label(overlay,"",0,0,helpW,0,8);
        probe.textWrappingMode=TextWrappingModes.Normal;
        probe.GetComponent<PixelText>().PrepareForRender();
        int helpH=rows.Select(r=>r.brief).Append(EffectHelpIdle).Where(b=>!string.IsNullOrEmpty(b)).Max(b=>Mathf.CeilToInt(probe.GetPreferredValues(b,helpW,0).y));
        probe.gameObject.SetActive(false); UnityEngine.Object.Destroy(probe.gameObject);
        // 칸 자리: 분류마다 왼쪽 열에서 새로 시작한다.
        var at=new Vector2Int[rows.Count];
        var heads=new List<(string group,int y)>();
        int y=2, column=0;
        for(int i=0;i<rows.Count;i++)
        {
            if(i==0 || rows[i].group!=rows[i-1].group)
            {
                if(column==1){ y+=EffectTileStep; column=0; }
                heads.Add((rows[i].group,y)); y+=EffectGroupH;
            }
            at[i]=new Vector2Int(2+column*(tileW+EffectColumnGap),y);
            if(column==1) y+=EffectTileStep;
            column^=1;
        }
        if(column==1) y+=EffectTileStep;
        int footH=helpH+6;
        int boxH=Mathf.Min(EffectMenuMaxH,y+footH+EffectMenuPad*2);
        int boxY=Mathf.Max(20,(PixelViewport.Height-boxH)/2);
        var box=WorkshopUI.Frame(overlay,"효과 종류",160,boxY,EffectMenuW,boxH).rectTransform;
        var scroll=WorkshopUI.Scroll(box,"효과 종류 목록",EffectMenuPad,EffectMenuPad,viewW,boxH-EffectMenuPad*2-footH,null,out _);
        foreach(var (group,headY) in heads)
        {
            var head=WorkshopUI.Label(scroll,group,2,headY,viewW-6,EffectGroupH-2,10);
            head.name="효과 분류/"+group; head.color=WorkshopUI.Mint;
        }
        var help=WorkshopUI.Label(box,EffectHelpIdle,EffectMenuPad+4,boxH-EffectMenuPad-helpH,helpW,helpH,8);
        help.name="효과 설명";
        help.textWrappingMode=TextWrappingModes.Normal; help.overflowMode=TextOverflowModes.Overflow; help.alignment=TextAlignmentOptions.TopLeft;
        for(int i=0;i<rows.Count;i++)
        {
            var r=rows[i];
            var tile=WorkshopUI.Button(scroll,r.name,at[i].x,at[i].y,tileW,EffectTileH,()=>Safe(()=>{
                WorkshopUI.CloseOverlay();
                DraftStore.Edit(d,(f,_)=>ProjectStructure.AddElement(f,owner,list,r.type));
                Draw(page);
            }),false,"효과 종류/"+r.name);
            string brief=string.IsNullOrEmpty(r.brief) ? EffectHelpIdle : r.brief;
            WorkshopUI.Hover(tile,()=>help.text=brief);
        }
        WorkshopUI.SetContentHeight(scroll,y);
    }
    // 성장 레지스트리의 시작 칸(startingItem·startingEquipment)을 e로 바꾸고 바로 저장한다(e가 null이면 비운다). 그 문서에 다른 미저장 변경이 있으면 함께 저장되지 않게 막는다.
    private void SaveGrowthStart(string path,Entry e)
    {
        var growth=ItemGrowth;
        var entry=EnsureCatalog().FirstOrDefault(x=>x.source==growth) ?? throw new InvalidOperationException("성장 레지스트리를 찾을 수 없습니다.");
        var g=DraftStore.Open(entry);
        if(g.Dirty) throw new InvalidOperationException("성장 레지스트리에 저장하지 않은 변경이 있습니다 · 모든 수치에서 정리하세요");
        DraftStore.Set(g,g.byPath[path],e?.id ?? "");
        DraftStore.Save(g);
    }
    private void MakeStartingItem(Entry e)
    {
        SaveGrowthStart("startingItem",e);
        itemRows=null; Draw(page);
        Say("시작 아이템을 바꿨습니다 · 다음 새 게임부터");
    }
    private void ClearStartingItem()
    {
        SaveGrowthStart("startingItem",null);
        itemRows=null; Draw(page);
        Say("시작 아이템을 해제했습니다 · 다음 새 게임부터 시작 아이템 없이 시작합니다");
    }

    // 미리보기 열(158×148): 탭 y2 · 본문 y22(82) · 주머니 보유 개수 y106 · 경고 줄 y130.
    private void DrawItemAside(DraftStore.Draft d)
    {
        var item=(ItemSO)d.entry.source;
        var aside=Aside();
        WorkshopUI.Choice(aside,"미리보기",4,2,150,16,new[]{"툴팁","상점","주머니"},()=>itemPreview,i=>{ itemPreview=i; Draw(page); });
        var body=WorkshopUI.Label(aside,"",4,22,150,82,8);
        body.textWrappingMode=TextWrappingModes.Normal; body.overflowMode=TextOverflowModes.Truncate; body.alignment=TextAlignmentOptions.TopLeft;
        int Count()=>Mathf.Clamp(itemCount,1,item.MaxStack);
        string Text()
        {
            if(itemPreview==1) return item.DisplayName+"\n"+item.ShopBody+"\n"+item.Price+" G";
            if(itemPreview!=2) return item.TooltipBody;
            int n=Count();   // PouchUI.Select와 같은 문구
            return "개당 효과\n"+item.EffectSummary(1)+"\n현재 총 효과(×"+n+")\n"+item.EffectSummary(n)+
                "\n"+(n>=item.MaxStack ? "최대 중첩 도달" : "1개 더 획득 시\n"+item.EffectSummary(n+1));
        }
        void Show()=>body.text=Text();
        Show(); refreshers.Add(Show);
        if(itemPreview==2)
            refreshers.Add(WorkshopUI.Stepper(aside,"보유 개수",4,106,96,()=>Count(),v=>{ itemCount=(int)v; Refresh(); },1,1,999));
        var line=WorkshopUI.Box(aside,"경고 줄",4,130,150,14,Color.clear);
        void Warn()
        {
            foreach(Transform child in line.transform){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
            var list=ItemWarnings(d.entry);
            if(list.Count==0){ WorkshopUI.Label(line.transform,"확인할 것 없음",0,0,150,14,8); return; }
            WorkshopUI.Label(line.transform,"⚠ "+list.Count,0,0,26,14,8);
            var first=list[0];
            var button=WorkshopUI.Button(line.transform,first.title,28,0,122,14,()=>Safe(()=>{ itemFocus=(first.field,first.text); Draw(page); }),false,"경고/0");
            var caption=button.GetComponentInChildren<TMP_Text>(); PixelText.Configure(caption,8);
            caption.alignment=TextAlignmentOptions.MidlineLeft; caption.overflowMode=TextOverflowModes.Truncate;
            WorkshopUI.Hover(button,()=>ShowHelp(string.Join("\n",list.Select(w=>"⚠ "+w.title)),"확인할 것"));
        }
        Warn(); refreshers.Add(Warn);
        WorkshopUI.Hover(line,()=>ShowHelp(string.Join("\n",ItemWarnings(d.entry).Select(w=>"⚠ "+w.title)),"확인할 것"));
    }

    // ── 새 아이템·복제. 바탕은 고른 항목이다(변형이면 Create가 그 원본을 template으로 쓴다). ──
    private void BeginNewItem(bool duplicate)
    {
        if(duplicate && itemDraft.Dirty) throw new InvalidOperationException("변경값을 저장한 뒤 복제하세요");
        newItemSource=itemDraft?.entry ?? Items().First(e=>!IsItemVariant(e));
        newItemBlank=!duplicate; newItemReward=false;
        newItemTitle=duplicate ? ((ItemSO)newItemSource.source).DisplayName+" (사본)" : "새 아이템";
        if(itemTable){ itemTable=false; itemRows=null; }
        creatingItem=true;
        Draw(page);
    }
    private void DrawItemCreate()
    {
        var box=WorkshopUI.Frame(content,"Item create",DetailX,BodyY,DetailW,DetailH).rectTransform;
        string basis=((ItemSO)newItemSource.source).DisplayName;
        WorkshopUI.Label(box,"새 아이템 · "+basis+" 바탕",8,6,DetailW-16,16,12);
        WorkshopUI.Label(box,"이름",8,30,70,20,10);
        Input(box,"새 아이템 이름",newItemTitle,82,30,DetailW-90,20).onValueChanged.AddListener(v=>newItemTitle=v);
        WorkshopUI.Label(box,"시작",8,56,70,20,10);
        WorkshopUI.Choice(box,"시작",82,56,160,20,new[]{"복제","빈 아이템"},()=>newItemBlank ? 1 : 0,i=>{ newItemBlank=i==1; Draw(page); });
        WorkshopUI.Label(box,"만들 때 등장",8,82,70,20,10);
        WorkshopUI.Toggle(box,"만들 때 등장",82,82,90,()=>newItemReward,on=>{ newItemReward=on; Draw(page); });
        int y=Note(box,110,newItemBlank ? "빈 아이템: 효과·설명·아이콘 없이 기본값으로 시작합니다." : "복제: "+basis+"의 값·효과·아이콘을 물려받습니다(저장된 값).");
        y=Note(box,y+2,newItemReward ? "켜짐: 방 보상과 상점에 바로 나옵니다." : "꺼짐: 보상·상점에 나오지 않는 초안으로 만듭니다. 나중에 등장을 켜세요.");
        Note(box,y+2,"세이브 키는 content_<새 ID>라 이름을 바꿔도 세이브가 깨지지 않습니다.");
        WorkshopUI.Button(box,"만들기",8,DetailH-30,80,22,()=>Safe(CreateItem),true,"만들기");
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ creatingItem=false; Draw(page); },false,"새 아이템 취소");
    }
    private void CreateItem()
    {
        if(!newItemBlank && DraftStore.Find(newItemSource.Document)?.Dirty==true) throw new InvalidOperationException("변경값을 저장한 뒤 복제하세요");
        var shop=ItemShop;
        string id=ProjectContentVariants.Create(newItemSource,newItemTitle,newItemBlank,newItemReward,
            newItemReward && shop!=null ? new[]{((ScriptableObject)shop,"itemPool")} : null);
        itemFilter="전체"; itemSearch="";
        OpenItems(ProjectContentVariants.Folder+"/"+id);
        Say("DATA에 만들었습니다 · "+newItemTitle.Trim()+(newItemReward ? " · 방 보상과 상점에 나옵니다" : " · 등장 꺼짐(초안)"));
    }
    // 삭제 표시한 새 콘텐츠의 [파일까지 지우기](아이템·몬스터, 두 번 누르기). 삭제를 저장하지 않았거나 Git에 올린 적 있으면 막고 이유를 보인다. 다음 y.
    private int PurgeRow(RectTransform detail,int y,DraftStore.Draft d,bool armed,string id,Action purge,string warning)
    {
        string reason=!ProjectStructure.IsRemoved(d.basis) ? "삭제를 저장한 뒤 파일까지 지울 수 있습니다." : ProjectContentVariants.PurgeBlocker(d.entry.id);
        WorkshopUI.Button(detail,armed ? "한 번 더 누르면 지움" : "파일까지 지우기",2,y,120,18,()=>Safe(purge),armed,id).interactable=reason==null;
        return Note(detail,y+20,reason ?? "Git에 올린 적 없는 새 콘텐츠라 폴더를 지울 수 있습니다. "+warning);
    }
    // 두 번 누르기. 지운 뒤 초안과 최근 작업 줄을 버리고(SO가 사라졌다) 카탈로그를 다시 만든다.
    private void PurgeItem(DraftStore.Draft d)
    {
        string title=d.Title ?? d.entry.Title;
        if(pendingPurge!=d.entry.Document){ pendingPurge=d.entry.Document; Draw(page); Say("한 번 더 누르면 "+title+" 폴더를 지웁니다. 되돌릴 수 없습니다."); return; }
        ProjectContentVariants.Purge(d.entry);
        DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
        itemDraft=null; pendingPurge=null; itemFilter="전체";
        OpenItems(null);
        Say("파일까지 지웠습니다 · "+title);
    }

    // ── 표 보기: 머리글 y56(14) · 9행 y72~270 · 쪽 넘김은 목록과 같은 y280. 칸 편집은 그 항목의 초안에 쓴다(살아 있는 적용은 상세에서 고른 항목만). ──
    private static readonly (string head,int x,int w,string sort)[] ItemColumns=
        {("",8,18,null),("이름",26,110,"이름"),("등급",136,92,"등급"),("가격",228,40,null),("최대",268,70,"최대"),
         ("보상",338,44,null),("상점",382,44,null),("효과 요약",426,168,null),("⚠",594,26,"⚠")};
    private void ToggleItemTable()
    {
        itemTable=!itemTable; creatingItem=false;
        itemRows=ItemRows();
        itemPage=Math.Max(0,Array.FindIndex(itemRows,e=>e.Document==itemDraft?.entry.Document))/ItemsPerPage;
        Draw(page);
        if(itemTable) Say("표에서 고친 항목은 모두 저장(Ctrl+Shift+S)으로 저장합니다.");
    }
    private void DrawItemTable(DraftStore.Draft selected)
    {
        foreach(var (head,x,w,sort) in ItemColumns)
        {
            if(sort==null){ if(head.Length>0) WorkshopUI.Label(content,head,x+2,BodyY,w-4,14,8); continue; }
            string column=sort;
            var b=Btn(head+(itemSort==sort ? itemSortDesc ? " ▼" : " ▲" : ""),x,BodyY,w-2,14,()=>{
                itemSortDesc=itemSort==column && !itemSortDesc; itemSort=column; itemRows=null; itemPage=0; Draw(page);
            },itemSort==sort,"정렬/"+sort);
            PixelText.Configure(b.GetComponentInChildren<TMP_Text>(),8);
        }
        var shop=ItemShop; var tiers=Enum.GetNames(typeof(ItemTier));
        for(int n=itemPage*ItemsPerPage;n<Math.Min(itemRows.Length,(itemPage+1)*ItemsPerPage);n++)
        {
            var e=itemRows[n]; var item=(ItemSO)e.source; int y=BodyY+16+n%ItemsPerPage*RowH;
            var d=e.Document==selected.entry.Document ? selected : DraftStore.Find(e.Document) ?? DraftStore.Open(e);
            void Write(string path,string value)=>Safe(()=>{ DraftStore.Set(d,d.byPath[path],value); Draw(page); });
            WorkshopUI.FitPicture(content,"Icon",item.icon,8,y+2,16);
            var name=Btn(item.DisplayName,26,y,108,20,()=>{
                itemTable=false; SelectItem(e); itemRows=ItemRows();
                itemPage=Math.Max(0,Array.FindIndex(itemRows,r=>r.Document==e.Document))/ItemsPerPage; Draw(page);
            },d==selected,"표/"+e.id);
            var caption=name.GetComponentInChildren<TMP_Text>();
            PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft; caption.overflowMode=TextOverflowModes.Truncate;
            caption.rectTransform.sizeDelta=new Vector2(92,20);
            var dot=WorkshopUI.Label(name.transform,"●",98,0,8,20,8); dot.name="●"; dot.gameObject.SetActive(d.Dirty);
            var tier=(ItemTier)Enum.Parse(typeof(ItemTier),d.Value(d.byPath["tier"]));
            WorkshopUI.Choice(content,"표/"+e.id+"/tier",136,y+1,90,18,new[]{"1","2","3","4"},()=>Array.IndexOf(tiers,tier.ToString()),i=>Write("tier",tiers[i]));
            var group=content.GetChild(content.childCount-1);   // 방금 만든 묶음(이름에 '/'가 있어 Find로 찾지 않는다). 고르지 않은 칸은 등급 색 글자
            for(int t=0;t<group.childCount;t++)
                if(tiers[t]!=tier.ToString()) group.GetChild(t).GetComponentInChildren<TMP_Text>().color=ItemTierRules.TierColor((ItemTier)Enum.Parse(typeof(ItemTier),tiers[t]));
            WorkshopUI.Label(content,ItemTierRules.Price(tier)+" G",230,y,36,20,8);
            var max=d.byPath["maxStack"];
            WorkshopUI.Stepper(content,"표/"+e.id+"/maxStack",268,y+1,68,()=>Number(d.Value(max)),v=>Write("maxStack",Format(max,v)),1,max.min,max.max);
            WorkshopUI.Toggle(content,"표/"+e.id+"/availableAsReward",338,y+1,42,()=>On(d.Value(d.byPath["availableAsReward"])),on=>Write("availableAsReward",on.ToString()));
            if(shop!=null)
                WorkshopUI.Toggle(content,"표/"+e.id+"/상점 진열",382,y+1,42,()=>ProjectStructure.IsMember(d.files,item,shop,"itemPool"),on=>Safe(()=>{
                    DraftStore.Edit(d,(files,_)=>ProjectStructure.SetMember(files,item,shop,"itemPool",on)); Draw(page);
                }));
            WorkshopUI.Label(content,item.EffectSummary(1).Replace("\n"," · "),428,y,164,20,8).overflowMode=TextOverflowModes.Truncate;
            int warnings=ItemWarnings(e).Count;
            WorkshopUI.Label(content,warnings>0 ? warnings.ToString() : "",596,y,22,20,8).alignment=TextAlignmentOptions.Center;
        }
    }

    // ── 크게 보기: 주머니 상세(PouchUI 실물, 전체 화면)와 상점 카드(ShopPopupSlot 실물)를 한 장씩. Esc·바깥 클릭·[닫기]로 닫는다. ──
    private void OpenItemPreview(ItemSO item)
    {
        if(catalog.pouchPreview==null) throw new InvalidOperationException("주머니 미리보기가 카탈로그에 없습니다. Tools > 제작실 > 원본 카탈로그 다시 굽기를 실행하세요.");
        var root=WorkshopUI.Overlay(content,"아이템 미리보기",.7f);
        var stage=WorkshopUI.Rect(root,"Stage",0,0,PixelViewport.Width,PixelViewport.Height);
        int count=Mathf.Clamp(itemCount,1,item.MaxStack);
        void Fill()
        {
            foreach(Transform child in stage){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
            GameObject shown;
            if(itemBig==0)
            {
                // 게임의 주머니는 960×540 캔버스(BattleScene Canvas)에 저작됐다. 같은 크기로 두고 640×360에 맞게 2/3로 줄인다.
                var host=WorkshopUI.Rect(stage,"Pouch host",0,0,960,540); host.localScale=Vector3.one*(PixelViewport.Height/540f);
                var pouch=Instantiate(catalog.pouchPreview,host).GetComponent<PouchUI>();
                pouch.ShowPreview(item,count); shown=host.gameObject;
            }
            else
            {
                var template=Resources.Load<GameObject>("UI/ShopPopupUI")?.GetComponentInChildren<ShopPopupSlot>(true)
                    ?? throw new InvalidOperationException("상점 카드 원본(Resources/UI/ShopPopupUI)을 찾을 수 없습니다.");
                shown=Instantiate(template.gameObject,stage); shown.SetActive(true);
                var rect=(RectTransform)shown.transform;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f); rect.anchoredPosition=Vector2.zero;
                var slot=shown.GetComponent<ShopPopupSlot>();
                slot.Setup(new ShopOffer(new RewardCandidate{displayData=RewardProcessor.BuildItemDisplayData(item),rawData=item,category=RewardCategory.Item,goldAmount=item.Price}),null);
                slot.Refresh(999999);
            }
            foreach(var s in shown.GetComponentsInChildren<Selectable>(true)) s.interactable=false;   // 주인 창이 없다(구매·정렬을 누르면 예외나 빈 화면)
        }
        Fill();
        WorkshopUI.Choice(root,"크게 보기",220,6,200,18,new[]{"주머니","상점"},()=>itemBig,i=>{ itemBig=i; Fill(); });
        WorkshopUI.Button(root,"닫기",572,6,60,18,()=>WorkshopUI.CloseOverlay(),false,"미리보기 닫기");
    }
}
#endif
