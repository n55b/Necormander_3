#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Entry = ProjectParameterBindings.Entry;

// 몬스터 화면. 옛 Unity 몬스터 편집기(Tools/기획/몬스터 편집기, 루트 Legacy/Editor/Enemy에 보관, 대조는 이관 계획 부록 C)의 목록·능력치·같은 등급 비교·확인 필요·능력치 표·등장 위치를 목록-상세 골격으로 옮겼다.
// 보기 [적 | 군집 | 패턴]은 한 페이지다. 이 파일은 적 보기(하위 탭 능력치·표 보기)와 세 보기가 함께 쓰는 머리 줄·목록·행동 줄이다.
// 고른 항목의 초안은 살아 있는 SO에 바로 적용된다(DraftStore.Live, live는 하나라 보기를 바꾸면 그 보기의 초안을 live로). 그래서 비교·경고가 초안 기준이다.
// 수치는 DATA 덮어쓰기(BALANCE/ENEMY/<guid>/parameters.json)다. 등급의 엘리트 후보 가입은 같은 문서의 MEMBERS(몬스터 등록부)다. 프리팹·소리·색·전용 방은 Unity 인스펙터에 남는다.
// 하위 탭 등장은 RoomWorkshopWindow.Monsters.Uses.cs, AI·미리보기 [도식]·패턴 전용 복제·패턴 보기는 RoomWorkshopWindow.Monsters.Patterns.cs, 군집 보기는 RoomWorkshopWindow.Monsters.Clusters.cs,
// 새로 만들기·복제·삭제·복원·파일까지 지우기는 RoomWorkshopWindow.Monsters.Lifecycle.cs.
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft monsterDraft;
    private int monsterView;                                       // 보기 0 적, 1 군집, 2 패턴. 뒤로가기 기록(Spot.search)이 보기 이름을 담는다
    private static readonly string[] MonsterViews={"적","군집","패턴"};
    private int monsterPage, monsterGroup, monsterTab, monsterPreview;   // 목록 쪽, 표 묶음(0 능력치, 1 파생), 하위 탭(MonsterTabs), 미리보기(0 비교, 1 도식)
    private static readonly string[] MonsterTabs={"능력치","등장","AI"};  // 버튼 이름 "몬스터 탭/<라벨>"은 고정이다(AI 미저장 표시는 따로 그린다)
    private string monsterSearch="", monsterFilter="전체";
    private Entry[] monsterRows;                                   // 검색·필터·정렬을 바꿀 때만 다시 계산한다(값을 고쳐도 행이 움직이지 않게)
    private (string path,string text)? monsterFocus;               // 경고가 고른 필드: 다음 Draw에서 그 줄로 스크롤한다
    private RectTransform monsterList;
    private bool monsterTable, monsterSortDesc; private string monsterSort;   // 표 보기와 머리글 정렬(null = 등급·이름 순, 같은 머리글을 다시 누르면 내림차순)
    private static readonly string[] MonsterFilters={"전체","일반","엘리트","보스","⚠","삭제됨"};   // 삭제됨 밖의 필터는 삭제 표시를 뺀다
    private const int MonsterTabsH=20;                             // 상세 위 하위 탭 줄
    private int MonstersPerPage=>monsterTable ? 9 : ListH/RowH;    // 표 보기는 머리글 줄 아래 9행
    private DraftStore.Draft MonsterViewDraft=>monsterView switch{ 1=>clusterDraft, 2=>patternDraft, _=>monsterDraft };   // 보기에서 고른 항목
    private string MonsterDocument=>MonsterViewDraft?.entry.Document;
    private bool OnPatternTab=>MonsterTabs[monsterTab]=="AI";
    private bool OnUsesTab=>MonsterTabs[monsterTab]=="등장";
    // Ctrl+S·Ctrl+Z·[변경 취소]의 대상: 군집 보기는 군집 문서, 패턴 보기와 AI 탭은 패턴 문서(패턴이 없으면 적), 그 밖과 표 보기는 적 문서.
    private DraftStore.Draft MonsterDraft=>monsterView!=0 ? MonsterViewDraft : !monsterTable && OnPatternTab && patternDraft!=null ? patternDraft : monsterDraft;
    private const string MonsterTitleHelp="이름 · 화면에 보이는 이름입니다. 적·군집·패턴은 저장되지 않아 바꿔도 세이브와 무관합니다.";

    private IEnumerable<Entry> Enemies()=>EnsureCatalog().Where(e=>e.source is EnemyMinionDataSO);
    // 게임에 보이는 이름(minionName·clusterName). 비었으면 에셋 이름, 새 콘텐츠는 title.
    private static string MonsterName(Entry e)=>(e.source switch{ MinionDataSO m=>m.minionName, EnemyClusterSO c=>c.clusterName, _=>null }) is string n &&
        !string.IsNullOrWhiteSpace(n) ? n : e.Title;
    // 선택기·공유 목록 라벨. 같은 이름이 둘 이상이면 " (에셋 이름 또는 새 콘텐츠 title)"을 붙인다(Small Lion·Small Mask는 둘 다 "Enemy Small Slime").
    // Picker 선택지 버튼 이름(<id>/<라벨>)이 겹치지 않게 한다.
    private static string[] MonsterLabels(IEnumerable<Entry> entries)
    {
        var list=entries.ToArray(); var names=list.Select(ContentTitle).ToArray();
        return names.Select((n,i)=>Array.FindAll(names,x=>x==n).Length>1 ? n+" ("+list[i].Title+")" : n).ToArray();
    }
    private static Color MonsterColor(EnemyTier tier)=>tier switch
        { EnemyTier.Boss=>new Color32(255,90,77,255), EnemyTier.Elite=>new Color32(190,115,255,255), _=>new Color32(180,180,180,255) };
    private static string TierName(EnemyTier tier)=>DesignerInspectorLabels.EnumLabel(typeof(EnemyTier),tier.ToString());
    // 프리팹에서 스프라이트가 있는 첫 렌더러(적 프리팹의 DirectionIndicator·Shadow 렌더러는 비어 있다). 목록·표·시험 도구막대 적 패널이 쓴다.
    private static Sprite MonsterPicture(Entry e)=>MonsterPicture((EnemyMinionDataSO)e.source);
    internal static Sprite MonsterPicture(EnemyMinionDataSO m)
    {
        var prefab=m.minionPrefab;
        return prefab!=null ? prefab.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r=>r.sprite!=null)?.sprite : null;
    }
    // 확인 필요(옛 편집기의 경고와 같은 조건). 제목은 Micro 8로 경고 줄 버튼(122px)에 들어간다. field는 누르면 스크롤할 능력치 탭 줄(""은 상세 맨 위).
    // 나오는 곳이 없는 것은 경고가 아니라 목록 요약 '꺼짐'과 경고 줄의 쉬는 문구다(아이템의 등장 꺼짐과 같다).
    // 수치는 MonsterValue(초안 먼저)로 읽는다: 표에서 고친 행은 live가 아니라 SO에 아직 저장값이 있다(X25-2).
    private List<(string field,string title,string text)> MonsterWarnings(Entry e)
    {
        var m=(EnemyMinionDataSO)e.source; var list=new List<(string field,string title,string text)>();
        double V(string path)=>MonsterValue(e,path);
        bool variant=IsItemVariant(e);
        if(!variant && string.IsNullOrWhiteSpace(m.minionName)) list.Add(("minionName","이름이 비어 있음","게임의 엘리트·보스 이름 칸이 비어 보입니다. 목록은 에셋 이름을 씁니다."));
        string missing=PixelText.MissingGlyphs(MonsterName(e));
        if(missing.Length>0) list.Add((variant ? "title" : "minionName","글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
            "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드)."));
        if(m.minionPrefab==null || !m.minionPrefab.TryGetComponent<BaseEntity>(out _))
            list.Add(("","프리팹 없음 · Unity에서 연결","프리팹이 없거나 루트에 BaseEntity가 없어 소환해도 능력치·AI가 들어가지 않습니다. 프리팹은 Unity 인스펙터에서 연결합니다."));
        if(m.aiPattern==null) list.Add(("aiPattern","AI 패턴 없음","게임 기본 패턴(GameManager의 DataManager)으로 움직입니다."));
        if(V("maxHP")<=0) list.Add(("maxHP","최대 체력 0 이하","나오자마자 쓰러집니다."));
        if(V("attackSpeed")<=0) list.Add(("attackSpeed","공격 속도 0 이하","공격하지 않습니다."));
        if(V("attack")<0) list.Add(("attack","공격력이 음수","공격력이 음수입니다."));
        string cap=Num(CharacterStat.MAX_DEF_PERCENT);
        if(V("defense")>CharacterStat.MAX_DEF_PERCENT) list.Add(("defense","방어 "+cap+"%에서 잘림","방어력 "+Num(V("defense"))+"% · 피해 감소는 "+cap+"%에서 잘립니다."));
        if(V("detectRange")<V("attackRange")) list.Add(("detectRange","감지가 사거리보다 짧음","감지 범위가 공격 사거리보다 짧습니다(발견 전에 공격 거리에 들어옵니다)."));
        if(m.baseAccuracy<=0) list.Add(("baseAccuracy","명중률 0","명중률이 0이라 절대 맞히지 못합니다."));
        if(m.tier==EnemyTier.Elite && MonsterClusters(m).Length is int n and >0)
            list.Add(("tier","엘리트가 일반 군집에 있음","군집 "+n+"개에 들어 있어 일반 방 웨이브에도 엘리트 등급으로 나옵니다(피해 갈래·미니맵·도착 연출). 의도가 아니면 군집 보기에서 빼세요."));
        return list;
    }
    private Entry[] MonsterRows()
    {
        if(monsterView==1) return ClusterRows();
        if(monsterView==2) return PatternRows();
        string q=monsterSearch.Trim();
        bool Match(Entry e)
        {
            var pattern=((EnemyMinionDataSO)e.source).aiPattern;
            return q.Length==0 || new[]{MonsterName(e),e.Title,pattern!=null ? pattern.name : null}.Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        }
        static EnemyTier Tier(Entry e)=>((EnemyMinionDataSO)e.source).tier;
        bool Pass(Entry e)=>monsterFilter=="삭제됨" ? Removed(e) : !Removed(e) && monsterFilter switch
        {
            "일반"=>Tier(e)==EnemyTier.Normal, "엘리트"=>Tier(e)==EnemyTier.Elite, "보스"=>Tier(e)==EnemyTier.Boss, "⚠"=>MonsterWarnings(e).Count>0, _=>true,
        };
        // 상세 보기는 등급·2페이즈·이름 순. 표 보기는 고른 머리글 순이고 같으면 이름 순이다(이름이 같은 두 적은 에셋 이름 순).
        string sort=monsterTable ? monsterSort : null; bool desc=monsterTable && monsterSortDesc;
        double Key(Entry e)=>sort switch
        {
            null or "등급"=>(int)Tier(e)*2+(((EnemyMinionDataSO)e.source).isPhaseVariant ? 1 : 0), "이름"=>0, "⚠"=>MonsterWarnings(e).Count, _=>MonsterColumn(e,sort),
        };
        var rows=Enemies().Where(e=>Match(e) && Pass(e));
        var ordered=desc ? rows.OrderByDescending(Key) : rows.OrderBy(Key);
        return (sort=="이름" && desc ? ordered.ThenByDescending(MonsterName,StringComparer.Ordinal) : ordered.ThenBy(MonsterName,StringComparer.Ordinal))
            .ThenBy(e=>e.Title,StringComparer.Ordinal).ToArray();
    }

    // 문서 종류가 보기를 정한다(군집 문서 → 군집 보기, 패턴 문서 → 패턴 보기). document가 없으면 지금 보기의 직전 항목, 그것도 없으면 첫 행. listPage는 시험 복귀·뒤로가기가 넘긴다.
    private void OpenMonsters(string document,int? listPage=null)
    {
        dataCatalog=null; EnsureCatalog();
        var kind=document==null ? null : dataCatalog.FirstOrDefault(e=>e.Document==document)?.source;
        if(kind is EnemyMinionDataSO or EnemyClusterSO or AIPatternSO) SetMonsterView(kind is EnemyClusterSO ? 1 : kind is AIPatternSO ? 2 : 0);
        document ??= MonsterDocument;
        var entries=monsterView switch{ 1=>Clusters(), 2=>Patterns(), _=>Enemies() };
        var entry=entries.FirstOrDefault(e=>e.Document==document);
        monsterRows=MonsterRows();
        if(entry!=null && Array.IndexOf(monsterRows,entry)<0){ monsterFilter=Removed(entry) ? "삭제됨" : "전체"; monsterSearch=""; monsterRows=MonsterRows(); }   // 고른 항목이 보이게
        entry ??= monsterRows.FirstOrDefault() ?? entries.FirstOrDefault() ?? throw new InvalidOperationException("몬스터 원본 에셋을 찾을 수 없습니다.");
        SelectMonsterRow(entry);
        monsterPage=listPage ?? Math.Max(0,Array.IndexOf(monsterRows,entry))/MonstersPerPage;
        Navigate(Page.Monsters);   // Navigate가 상태 줄을 비우므로 안내는 그 뒤에 띄운다
        if(MonsterViewDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
    }
    // 보기를 바꾼다. 검색·필터는 보기마다 달라 비우고, 표 보기는 적 보기에만 있다. 초안 live 전환은 SelectMonsterRow가 한다.
    private void SetMonsterView(int view)
    {
        if(view==monsterView) return;
        monsterView=view; monsterFilter="전체"; monsterSearch=""; monsterRows=null; monsterPage=0;
        if(view!=0) monsterTable=false;
    }
    private void SelectMonsterRow(Entry e){ if(monsterView==1) SelectCluster(e); else if(monsterView==2) SelectPattern(e); else SelectMonster(e); }
    // 항목을 고르면 생성 창·삭제 막힘·파일까지 지우기 대기·층 보스 바꾸기 대기를 닫는다(세 보기 공통).
    private void OpenedMonsterRow(Entry e)
    {
        PlayerPrefs.SetString("Workshop.Opened."+e.Document,DateTime.UtcNow.Ticks.ToString("D19"));
        RememberRecent(Area.Content,e.Document,ContentTitle(e));
        monsterFocus=null; monsterBlockers=null; pendingMonsterPurge=null; creatingMonster=false; pendingBossFloor=null;
    }
    private void SelectMonster(Entry e)
    {
        monsterDraft=DraftStore.Open(e); DraftStore.Live(monsterDraft);
        OpenedMonsterRow(e);
        patternDraft=null;   // 패턴 초안은 그릴 때 그 적의 패턴으로 연다(OpenPattern)
    }
    private void SaveMonster()
    {
        var doc=MonsterDraft;   // 적·군집 또는 패턴(AI 탭·패턴 보기)
        if(doc==null) return;
        CommitPendingInputs();
        string when=DraftStore.Save(doc);
        RememberRecent(Area.Content,doc.entry.Document,ContentTitle(doc.entry));   // 최근 칩은 저장한 새 이름으로
        monsterRows=null; Draw(page);
        // 패턴은 적용 시점 표(Reflect)에 없다. 함께 쓰는 적이 모두 바뀐다는 것을 알린다.
        int users=doc.entry.source is AIPatternSO ? PatternUsers(doc.entry.source).Length : 0;
        Say("DATA 저장됨 · "+ContentTitle(doc.entry)+(doc.entry.source is AIPatternSO ? " · 다음에 나오는 적부터"+(users>1 ? " · 함께 쓰는 "+users+"곳 모두" : "") :
            when!=null ? " · "+when : ""));
    }
    private void ResetMonsters()
    {
        monsterDraft=null; patternDraft=null; clusterDraft=null; monsterView=0; monsterFilter="전체"; monsterSearch=""; monsterRows=null; monsterFocus=null;
        monsterBlockers=null; creatingMonster=false; pendingMonsterPurge=null;
    }
    // 아이템과 같은 조건의 ↑↓(행 이동, 쪽 경계면 쪽 넘김)와 PgUp/PgDn(쪽). 표 보기는 쪽만 넘긴다.
    private void MonsterKeys()
    {
        var keys=Keyboard.current; if(keys==null || monsterRows==null || monsterRows.Length==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0 || monsterTable && flip==0) return;
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if(selected!=null && (monsterList==null || !selected.transform.IsChildOf(monsterList))) return;
        if(flip!=0){ monsterPage=Mathf.Clamp(monsterPage+flip,0,(monsterRows.Length-1)/MonstersPerPage); Draw(page); return; }
        int i=Array.FindIndex(monsterRows,e=>e.Document==MonsterDocument);
        int next=Mathf.Clamp(i<0 ? monsterPage*MonstersPerPage : i+move,0,monsterRows.Length-1);
        SelectMonsterRow(monsterRows[next]); monsterPage=next/MonstersPerPage; Draw(page);
    }

    private void DrawMonsters()
    {
        WorkshopUI.Label(content,"몬스터",12,33,56,20,15);
        var d=MonsterViewDraft;   // 적 보기는 적, 군집 보기는 군집
        if(!ProjectContentStore.Authoring || d==null || d.entry.source==null)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        bool clusters=monsterView==1, patterns=monsterView==2;
        // 보기 전환은 다른 화면이다(뒤로가기 기록). 그 보기의 직전 항목을 연다.
        WorkshopUI.Choice(content,"몬스터 보기",70,33,96,18,MonsterViews,()=>monsterView,
            i=>Safe(()=>{ if(i==monsterView) return; SetMonsterView(i); OpenMonsters(null); }));
        monsterRows ??= MonsterRows();
        SearchBox("몬스터 검색",monsterSearch,170,33,104,18,v=>{ monsterSearch=v; monsterPage=0; monsterRows=null; Draw(page); },"이름 검색",monsterRows.Length);
        var filters=clusters ? ClusterFilters : patterns ? PatternFilters : MonsterFilters;
        WorkshopUI.Choice(content,"몬스터 필터",278,33,240,18,filters,()=>Array.IndexOf(filters,monsterFilter),
            i=>Safe(()=>{ monsterFilter=filters[i]; monsterPage=0; monsterRows=null; Draw(page); }));
        string pin="Workshop.Pinned."+d.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"몬스터/고정");

        int pages=Math.Max(1,(monsterRows.Length+MonstersPerPage-1)/MonstersPerPage);
        monsterPage=Mathf.Clamp(monsterPage,0,pages-1);
        monsterList=null;
        if(monsterTable) DrawMonsterTable(d);
        else
        {
            monsterList=WorkshopUI.Rect(content,"몬스터 목록",ListX,BodyY,ListW,ListH);
            for(int n=monsterPage*MonstersPerPage;n<Math.Min(monsterRows.Length,(monsterPage+1)*MonstersPerPage);n++)
            {
                var e=monsterRows[n];
                void Pick()
                {
                    SelectMonsterRow(e); Draw(page);
                    if(MonsterViewDraft.Blocked is string reason) Say(reason+" · 최신 제작판이면 [판 차이 정리]로 지운 뒤 저장하세요.");
                }
                // 군집 막대: 군집 후보(일반 웨이브 무작위 후보)면 민트, 아니면 회색. 패턴 막대: 쓰는 적이 있으면 회색, 없으면 주황
                if(clusters) ListRow(monsterList,n%MonstersPerPage,"군집/"+e.id,MonsterName(e),()=>ClusterSummary(e),
                    ClusterCandidate((EnemyClusterSO)e.source) ? WorkshopUI.Mint : MonsterColor(EnemyTier.Normal),()=>ItemBadge(e),e.Document==d.entry.Document,Pick);
                else if(patterns) ListRow(monsterList,n%MonstersPerPage,"패턴/"+e.id,ContentTitle(e),()=>PatternSummary(e),
                    PatternUsers(e.source).Length>0 ? MonsterColor(EnemyTier.Normal) : Warn,()=>ItemBadge(e),e.Document==d.entry.Document,Pick);
                else ListRow(monsterList,n%MonstersPerPage,"몬스터/"+e.id,MonsterName(e),()=>MonsterSummary(e),MonsterColor(((EnemyMinionDataSO)e.source).tier),
                    ()=>ItemBadge(e),e.Document==d.entry.Document,Pick,MonsterPicture(e));
            }
        }
        if(monsterRows.Length==0) WorkshopUI.Label(content,clusters ? "맞는 군집이 없습니다" : patterns ? "맞는 패턴이 없습니다" : "맞는 몬스터가 없습니다",
            ListX+4,BodyY+(monsterTable ? 20 : 4),ListW-8,16,8);
        // 새로 만들기·복제(바탕 = 고른 항목). 적은 복제로만 만들고(새 적도 바탕의 몸·패턴), 패턴은 복제만 있다.
        if(clusters)
        {
            HintOn(Btn("새 군집",8,280,52,16,()=>BeginNewMonster(false),false,"새 군집"),"새 군집  ·  빈 군집이나 고른 군집의 복제로 새 군집");
            HintOn(Btn("복제",62,280,40,16,()=>BeginNewMonster(true),false,"군집 복제"),"복제  ·  고른 군집의 저장된 구성으로 새 군집");
        }
        else if(patterns) HintOn(Btn("복제",8,280,40,16,()=>BeginNewMonster(true),false,"패턴 복제"),"복제  ·  고른 패턴의 저장된 값으로 새 패턴(쓰는 적 없음)");
        else
        {
            HintOn(Btn("새 적",8,280,44,16,()=>BeginNewMonster(false),false,"새 적"),"새 적  ·  고른 적을 바탕으로 새 몬스터");
            HintOn(Btn("복제",54,280,40,16,()=>BeginNewMonster(true),false,"몬스터 복제"),"복제  ·  고른 적의 저장된 값으로 새 몬스터");
        }
        string rowKeys=monsterTable ? "" : "  ·  ↑↓ 한 줄씩";   // 표 보기는 쪽만 넘긴다(MonsterKeys)
        var previous=Btn("◀",112,280,16,16,()=>{monsterPage--;Draw(page);},false,"몬스터 이전 쪽");
        previous.interactable=monsterPage>0; HintOn(previous,"이전 쪽  PgUp"+rowKeys);
        WorkshopUI.Label(content,(monsterPage+1)+"/"+pages,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{monsterPage++;Draw(page);},false,"몬스터 다음 쪽");
        next.interactable=monsterPage<pages-1; HintOn(next,"다음 쪽  PgDn"+rowKeys);
        if(monsterTable)
        {
            WorkshopUI.Choice(content,"표 묶음",168,280,100,16,new[]{"능력치","파생"},()=>monsterGroup,i=>{ monsterGroup=i; Draw(page); });
            HintOn(Btn("상세 보기",148,ActionsY,60,22,ToggleMonsterTable,false,"상세 보기"),"상세 보기  ·  고른 몬스터 하나를 편집");
            HintOn(Btn("모두 저장",504,ActionsY,128,22,SaveAllDocuments,true,"몬스터 모두 저장"),"모두 저장  Ctrl+Shift+S  ·  표에서 고친 몬스터 전부");
            return;
        }

        if(creatingMonster)
        {   // 생성 창이 상세 열 자리를 쓴다. 미리보기는 바탕 항목이다.
            DrawMonsterCreate();
            if(clusters) DrawClusterAside(d); else if(patterns) DrawPatternAside(); else { OpenPattern(); DrawMonsterAside(d); }
            HelpBox(); ShowHelp("이름을 정하고 [만들기]를 누르면 DATA에 새 콘텐츠 폴더가 생깁니다.","CATALOG/VARIANTS");
            return;
        }

        RectTransform detail;
        if(clusters)
        {
            detail=Detail("cluster/"+d.entry.Document,"Cluster detail");
            EndDetail(detail,DrawClusterDetail(detail,d));
            DrawClusterAside(d);
        }
        else if(patterns)
        {
            detail=Detail("pattern/"+d.entry.Document,"Pattern detail");
            EndDetail(detail,DrawPatternBody(detail,d,false));
            DrawPatternAside();
        }
        else
        {
            OpenPattern();
            int tabsW=98*MonsterTabs.Length;
            WorkshopUI.Choice(content,"몬스터 탭",168,BodyY,tabsW,18,MonsterTabs,()=>monsterTab,i=>{ monsterTab=i; Draw(page); });
            // 패턴 초안 미저장: 탭 라벨은 그대로 두고 탭 묶음 오른쪽 끝 위에 ●(이름 "AI 미저장")를 켠다. 능력치 탭의 AI 패턴 줄을 바꾸면 그 패턴 기준이다.
            var patternDot=WorkshopUI.Label(content,"●",168+tabsW-10,BodyY,8,18,8); patternDot.name="AI 미저장";
            void PatternDot()=>patternDot.gameObject.SetActive(PatternEntry() is Entry p && DraftStore.Find(p.Document)?.Dirty==true);
            PatternDot(); refreshers.Add(PatternDot);
            detail=Detail((OnPatternTab ? "monster ai/" : OnUsesTab ? "monster uses/" : "monster/")+d.entry.Document,"Monster detail",MonsterTabsH);
            EndDetail(detail,OnPatternTab ? DrawMonsterPattern(detail) : OnUsesTab ? DrawMonsterUses(detail,d) : DrawMonsterStats(detail,d));
            DrawMonsterAside(d);
        }
        if(monsterBlockers is {} blocked) DrawBlockers(blocked.head,blocked.rows);
        else { HelpBox(); ShowHelp("필드에 마우스를 올리면 설명이 보입니다.",""); }
        if(monsterFocus.HasValue)
        {
            var (path,text)=monsterFocus.Value;
            if(ChildNamed(detail,path) is RectTransform target)
            {   // 그 줄이 상세 맨 위에 오게 스크롤한다(정수 y)
                detailScrollY=Mathf.Clamp(Mathf.Round(-target.anchoredPosition.y),0,Mathf.Max(0,detail.rect.height-(DetailH-detailTop)));
                detail.anchoredPosition=new Vector2(0,detailScrollY);
            }
            ShowHelp(text ?? (MonsterDraft.byPath.TryGetValue(path,out var f) ? HelpText(f) : ""),path);
        }
        monsterFocus=null;

        var doc=MonsterDraft;   // 군집 보기는 군집, 패턴 보기와 AI 탭은 패턴 문서
        string what=MonsterViews[monsterView]=="적" ? "몬스터" : MonsterViews[monsterView];   // 버튼 이름 "몬스터 삭제"·"군집 삭제"·"패턴 삭제"
        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>{DraftStore.Revert(doc);monsterBlockers=null;Draw(page);}),RevertHint);
        // 삭제·복원은 보기에서 고른 항목이다(AI 탭에서도 적이라 능력치 탭으로 옮겨 Ctrl+Z가 그 적을 되돌린다). 패턴을 지우려면 패턴 보기에서.
        var shown=MonsterViewDraft;
        if(ProjectStructure.IsRemoved(shown.files))
            HintOn(Btn("복원",84,ActionsY,60,22,()=>{DraftStore.Edit(shown,(f,_)=>f.Remove(ProjectStructure.RemovedFile));if(monsterView==0 && OnPatternTab) monsterTab=0;Draw(page);},false,what+" 복원"),
                "복원  ·  삭제 표시를 걷습니다");
        else HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteMonster(shown),false,what+" 삭제"),"삭제  ·  삭제 표시 · 저장하면 모든 목록에서 빠집니다");
        if(monsterView==0) HintOn(Btn("표 보기",148,ActionsY,60,22,ToggleMonsterTable,false,"표 보기"),"표 보기  ·  몬스터 전체를 한 표에서 비교·편집");
        HintOn(Btn("모든 필드",212,ActionsY,64,22,()=>{OpenParameters();SelectContent(doc.entry);}),FieldsHint);
        if(doc.Blocked!=null) HintOn(Btn("판 차이 정리",348,ActionsY,68,22,()=>{DraftStore.DropUnknown(doc);Draw(page);},false,"이 판에 없는 항목 지우기"),DropHint);
        // 적은 시험장 소환(엘리트·보스는 그 방), 군집은 그 구성 전부를 시험장에 소환한다. 패턴 보기에는 시험이 없다(StartContentTrial).
        if(monsterView!=2) HintOn(Btn("시험 F6",420,ActionsY,80,22,StartContentTrial),
            monsterView==1 ? "시험  F6  ·  이 군집의 적 전부를 시험장에 소환" : "시험  F6  ·  일반 적은 시험장에 소환, 엘리트·보스는 그 방에서");
        var save=Btn("프로젝트에 저장",504,ActionsY,128,22,SaveMonster,true);
        save.interactable=doc.Blocked==null; HintOn(save,SaveHint);
    }
    // 목록 요약 칸(22px)은 한 가지만: ⚠n > 2페(2페이즈 데이터) > 꺼짐(게임 어디에도 나오지 않음) > 새(새 콘텐츠).
    private string MonsterSummary(Entry e)
    {
        int warnings=MonsterWarnings(e).Count;
        if(warnings>0) return "⚠"+warnings;
        var m=(EnemyMinionDataSO)e.source;
        if(m.isPhaseVariant) return "2페";
        if(MonsterUses(m).Off) return "꺼짐";
        return IsItemVariant(e) ? "새" : "";
    }

    // 능력치 탭: 기본 · 능력치 · 연출·소리 · 코드 경로. 다음 y(= 내용 높이)를 돌려준다.
    private int DrawMonsterStats(RectTransform detail,DraftStore.Draft d)
    {
        var e=d.entry; var m=(EnemyMinionDataSO)e.source; bool variant=IsItemVariant(e);
        int y=RemovedBlock(detail,2,d);
        Section(detail,ref y,"기본");
        y=variant ? TitleRow(detail,y,d,null,MonsterTitleHelp) : FieldRow(detail,y,d,"minionName");
        y=TierRow(detail,y,d,m);
        y=FieldRow(detail,y,d,"attackType",choices:new[]{"물리","마법"});
        // 보스 패턴(전용 컨트롤러·모션을 가정한다)을 쓰던 적은 같은 종류(클래스)의 패턴만, 그 밖의 적은 보스 패턴이 아닌 모든 패턴을 고른다.
        bool dedicated=ProjectParameterBindings.Source(ProjectParameters.Original(m,d.byPath["aiPattern"])) is BossAIPatternSO;
        var kind=ProjectParameterBindings.Source(ProjectParameters.Original(m,d.byPath["aiPattern"]))?.GetType();
        y=FieldRow(detail,y,d,"aiPattern",redraw:true,refFilter:dedicated ? (Func<Entry,bool>)(x=>x.source.GetType()==kind) : x=>x.source is not BossAIPatternSO);
        // 외형(몸 프리팹): 일반 패턴 적은 구운 적 몸(Prefabs/Enemy) 중에서 고른다. 보스 패턴 적은 전용 몸이라 읽기 전용이다(FieldRow가 막는다).
        y=FieldRow(detail,y,d,"minionPrefab",label:"외형",redraw:true);
        y=FieldRow(detail,y,d,"isPhaseVariant");
        Section(detail,ref y,"능력치");
        foreach(string path in new[]{"maxHP","attack","attackSpeed","defense","moveSpeed","attackRange","detectRange","baseEvasion","baseAccuracy"})
            y=FieldRow(detail,y,d,path);
        // 평타 적중 감속은 AI 패턴이 아니라 적마다의 값이다(BaseEntity.BasicAttackInfo → CharacterHealth "EnemyHitSlow").
        Section(detail,ref y,"적중 효과");
        y=FieldRow(detail,y,d,"onHitSlow");
        y=FieldRow(detail,y,d,"onHitSlowSeconds");
        Section(detail,ref y,"연출·소리");
        y=FieldRow(detail,y,d,"impactColor");
        y=FieldRow(detail,y,d,"AttackSound");
        y=FieldRow(detail,y,d,"deathSound");
        return Note(detail,y+4,"문서 "+e.Document+" · "+Basis(d)+"\n새 외형은 Unity에서 "+WorkshopCatalog.BodyFolder+"에 프리팹을 만들면 후보에 듭니다 · 전용 방은 Unity 인스펙터")+4;
    }
    // 상세 맨 아래 코드 경로의 바탕: 원본은 에셋 이름, 새 콘텐츠는 복제 원본(definition.json template)의 에셋 이름.
    private static string Basis(DraftStore.Draft d)=>!IsItemVariant(d.entry) ? "에셋 이름 "+d.entry.source.name :
        "새 콘텐츠 · 바탕 "+(d.files.TryGetValue("definition.json",out var json) && ProjectParameterBindings.Source((string)JObject.Parse(json)["template"]) is ScriptableObject origin ? origin.name : "?");
    // 등급은 보이기만 한다. 엘리트 후보 가입과 함께 바꿔야 해서 등장 탭에서 바꾼다. 보스·2페이즈 데이터는 이 화면에서 바꾸지 않는다.
    private int TierRow(RectTransform detail,int y,DraftStore.Draft d,EnemyMinionDataSO m)
    {
        var f=d.byPath["tier"];
        var row=WorkshopUI.Box(detail,"tier",0,y,DetailW-6,24,Color.clear);
        WorkshopUI.Label(row.transform,f.label,0,0,118,22,10).color=d.Changed(f) ? WorkshopUI.Mint : WorkshopUI.Paper;
        string shown=m.tier==EnemyTier.Boss ? "보스 · 바꿀 수 없음" : m.isPhaseVariant ? "2페이즈 데이터 · 바꿀 수 없음" : TierName(m.tier)+" · 등장 탭에서 바꿉니다";
        WorkshopUI.Label(row.transform,shown,120,0,176,22,8).color=MonsterColor(m.tier);
        string help=HelpText(f);
        WorkshopUI.Hover(row,()=>ShowHelp(help,f.path));
        return y+24;
    }

    // ── 비교: 초당 피해·실질 체력과 같은 등급 평균(옛 편집기 EnemyAssets와 같은 공식). ──
    private static double Dps(double attack,double speed)=>Math.Max(0,attack)*Math.Max(0,speed);
    private static double Ehp(double hp,double defense)=>hp/(1-Math.Clamp(defense,0,CharacterStat.MAX_DEF_PERCENT)/100);   // 방어 상한은 런타임 CharacterStat.DEF와 같다
    // 1e6 이상(허수아비 체력 1e+20)은 "1E+20"으로 줄인다.
    private static string Num(double v)=>Math.Abs(v)>=1e6 ? v.ToString("G3",CultureInfo.InvariantCulture) : v.ToString("0.#",CultureInfo.InvariantCulture);
    private static string Relative(double mine,double mean)
    {
        if(mean<=0) return "—";
        double percent=(mine/mean-1)*100;
        return (percent>=0 ? "+" : "")+(Math.Abs(percent)>=1e6 ? percent.ToString("G3",CultureInfo.InvariantCulture) : Math.Round(percent).ToString("0",CultureInfo.InvariantCulture))+"%";
    }
    // 같은 등급 평균의 대상: 같은 등급, 2페이즈 아님, 삭제 표시 아님, 자기 제외, 시험장 허수아비 제외(체력 1e+20이 평균을 망친다).
    // 값은 MonsterValue(초안 먼저, X25-2)로 읽는다. 등급·2페이즈·몸은 표에서 고치지 않으므로 SO 값이다.
    private Entry[] MonsterPeers(Entry self)
    {
        var tier=((EnemyMinionDataSO)self.source).tier; var dummy=catalog.Dummy?.prefab;
        return Enemies().Where(e=>e.Document!=self.Document && !Removed(e) && e.source is EnemyMinionDataSO m &&
            m.tier==tier && !m.isPhaseVariant && !(dummy!=null && m.minionPrefab==dummy)).ToArray();
    }
    private static double PeerDps(Entry p)=>Dps(MonsterValue(p,"attack"),MonsterValue(p,"attackSpeed"));
    private static double PeerEhp(Entry p)=>Ehp(MonsterValue(p,"maxHP"),MonsterValue(p,"defense"));
    private string MonsterComparison(Entry e)
    {
        var m=(EnemyMinionDataSO)e.source;
        double V(string path)=>MonsterValue(e,path);
        double attack=V("attack"), speed=V("attackSpeed");
        double dps=Dps(attack,speed), ehp=Ehp(V("maxHP"),V("defense"));
        var lines=new List<string>{
            "초당 피해 "+Num(attack)+"×"+Num(speed)+" = "+Num(dps),
            "실질 체력 "+Num(ehp)+" (방어 "+Num(Math.Clamp(V("defense"),0,CharacterStat.MAX_DEF_PERCENT))+"%)",
            speed>0 ? "공격 간격 "+(1/speed).ToString("0.##",CultureInfo.InvariantCulture)+"초" : "공격 안 함" };
        var peers=MonsterPeers(e);
        if(peers.Length==0) lines.Add(TierName(m.tier)+" 평균 · 비교할 적 없음");
        else
        {
            double meanDps=peers.Average(PeerDps);
            lines.Add(TierName(m.tier)+" 평균 ("+peers.Length+"종)");
            lines.Add("체력 "+Num(peers.Average(p=>MonsterValue(p,"maxHP")))+" · 공격 "+Num(peers.Average(p=>MonsterValue(p,"attack"))));
            lines.Add("초당 피해 "+Num(meanDps)+" · 이동 "+Num(peers.Average(p=>MonsterValue(p,"moveSpeed"))));
            lines.Add("이 적 체력 "+Relative(ehp,peers.Average(PeerEhp))+" · 피해 "+Relative(dps,meanDps));
        }
        return string.Join("\n",lines);
    }
    // 미리보기 열(158×148): [비교|도식] y2 · 본문 y22(104) · 경고 줄 y130.
    private void DrawMonsterAside(DraftStore.Draft d)
    {
        var aside=Aside();
        WorkshopUI.Choice(aside,"미리보기",4,2,150,16,new[]{"비교","도식"},()=>monsterPreview,i=>{ monsterPreview=i; Draw(page); });
        if(monsterPreview==1) DrawMonsterDiagram(aside);
        else
        {
            var body=WorkshopUI.Label(aside,"",4,22,150,104,8);
            body.name="비교 본문"; body.textWrappingMode=TextWrappingModes.Normal; body.overflowMode=TextOverflowModes.Truncate; body.alignment=TextAlignmentOptions.TopLeft;
            void Show()=>body.text=MonsterComparison(d.entry);
            Show(); refreshers.Add(Show);
        }
        // 경고는 적 칸이라 누르면 능력치 탭으로. 경고가 없고 나오는 곳도 없으면 그것을 알린다.
        WarnLine(aside,()=>MonsterWarnings(d.entry),()=>MonsterUses((EnemyMinionDataSO)d.entry.source).Off ? "나오는 곳 없음 · 등장 탭" : null,w=>{ monsterTab=0; monsterFocus=w; });
    }
    // 미리보기 열 경고 줄(4,130,150×14, 이름 "경고 줄"): "⚠ n"과 첫 경고 버튼(이름 "경고/0", 누르면 focus 뒤 Draw). 경고가 없으면 idle 문구 또는 "확인할 것 없음".
    private void WarnLine(RectTransform aside,Func<List<(string field,string title,string text)>> warnings,Func<string> idle,Action<(string field,string text)> focus)
    {
        var line=WorkshopUI.Box(aside,"경고 줄",4,130,150,14,Color.clear);
        void Warn()
        {
            foreach(Transform child in line.transform){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
            var list=warnings();
            if(list.Count==0){ WorkshopUI.Label(line.transform,idle() ?? "확인할 것 없음",0,0,150,14,8); return; }
            WorkshopUI.Label(line.transform,"⚠ "+list.Count,0,0,26,14,8);
            var first=list[0];
            var button=WorkshopUI.Button(line.transform,first.title,28,0,122,14,()=>Safe(()=>{ focus((first.field,first.text)); Draw(page); }),false,"경고/0");
            var caption=button.GetComponentInChildren<TMP_Text>(); PixelText.Configure(caption,8);
            caption.alignment=TextAlignmentOptions.MidlineLeft; caption.overflowMode=TextOverflowModes.Truncate;
            WorkshopUI.Hover(button,()=>ShowHelp(string.Join("\n",list.Select(w=>"⚠ "+w.title)),"확인할 것"));
        }
        Warn(); refreshers.Add(Warn);
        WorkshopUI.Hover(line,()=>ShowHelp(string.Join("\n",warnings().Select(w=>"⚠ "+w.title)),"확인할 것"));
    }

    // ── 표 보기: 머리글 y56(14) · 9행 y72~270 · 쪽 넘김 y280. 칸 편집은 그 행의 초안에 쓴다(살아 있는 적용은 상세에서 고른 항목만). ──
    // 숫자·파생 값과 정렬은 그 행 초안의 값이다. 숫자 칸은 [−][+] 없는 스테퍼(값을 누르면 같은 자리에 계산식 입력칸).
    private static readonly (string head,int x,int w,string sort)[] MonsterStatColumns=
        {("",8,18,null),("이름",26,86,"이름"),("등급",114,34,"등급"),("체력",150,54,"maxHP"),("공격",206,54,"attack"),("공속",262,54,"attackSpeed"),
         ("방어",318,54,"defense"),("이동",374,54,"moveSpeed"),("사거리",430,54,"attackRange"),("감지",486,54,"detectRange"),("AI 패턴",542,60,null),("⚠",604,22,"⚠")};
    private static readonly (string head,int x,int w,string sort)[] MonsterDerivedColumns=
        {("",8,18,null),("이름",26,86,"이름"),("등급",114,34,"등급"),("초당 피해",150,62,"dps"),("실질 체력",214,62,"ehp"),("공격 간격",278,54,"interval"),
         ("피해 대비",334,70,"dps%"),("체력 대비",406,70,"ehp%"),("⚠",604,22,"⚠")};
    private static readonly string[] MonsterNumbers={"maxHP","attack","attackSpeed","defense","moveSpeed","attackRange","detectRange"};
    // 표의 수치. 초안이 있으면 그 값(표에서 고친 값이 파생 열·정렬에 반영된다), 없으면 SO 값(= 저장값).
    private static double MonsterValue(Entry e,string path)
    {
        if(DraftStore.Find(e.Document) is DraftStore.Draft d && d.byPath.TryGetValue(path,out var f)) return Number(d.Value(f));
        var m=(EnemyMinionDataSO)e.source;
        return path switch{ "maxHP"=>m.maxHP, "attack"=>m.attack, "attackSpeed"=>m.attackSpeed, "defense"=>m.defense, "moveSpeed"=>m.moveSpeed,
            "attackRange"=>m.attackRange, "detectRange"=>m.detectRange, _=>throw new ArgumentException("표에 없는 칸 "+path) };
    }
    // 열 값: 수치 경로, 파생(dps·ehp·interval), 같은 등급 평균 대비(dps%·ehp%, 평균이 없으면 0).
    private double MonsterColumn(Entry e,string key)
    {
        double V(string p)=>MonsterValue(e,p);
        switch(key)
        {
            case "dps": return Dps(V("attack"),V("attackSpeed"));
            case "ehp": return Ehp(V("maxHP"),V("defense"));
            case "interval": return V("attackSpeed")>0 ? 1/V("attackSpeed") : 0;
            case "dps%": case "ehp%":
                var peers=MonsterPeers(e);
                double mean=peers.Length==0 ? 0 : peers.Average(key=="dps%" ? PeerDps : PeerEhp);
                return mean>0 ? MonsterColumn(e,key.TrimEnd('%'))/mean-1 : 0;
            default: return V(key);
        }
    }
    private void ToggleMonsterTable()
    {
        monsterTable=!monsterTable;
        monsterRows=MonsterRows();
        monsterPage=Math.Max(0,Array.FindIndex(monsterRows,e=>e.Document==monsterDraft?.entry.Document))/MonstersPerPage;
        Draw(page);
        if(monsterTable) Say("표에서 고친 몬스터는 모두 저장(Ctrl+Shift+S)으로 저장합니다.");
    }
    private void DrawMonsterTable(DraftStore.Draft selected)
    {
        foreach(var (head,x,w,sort) in monsterGroup==0 ? MonsterStatColumns : MonsterDerivedColumns)
        {
            if(sort==null){ if(head.Length>0) WorkshopUI.Label(content,head,x+2,BodyY,w-4,14,8); continue; }
            string column=sort;
            var b=Btn(head+(monsterSort==sort ? monsterSortDesc ? " ▼" : " ▲" : ""),x,BodyY,w-2,14,()=>{
                monsterSortDesc=monsterSort==column && !monsterSortDesc; monsterSort=column; monsterRows=null; monsterPage=0; Draw(page);
            },monsterSort==sort,"정렬/"+sort);
            PixelText.Configure(b.GetComponentInChildren<TMP_Text>(),8);
            if(sort is "dps%" or "ehp%") HintOn(b,head+"  ·  같은 등급 평균 대비");
        }
        for(int n=monsterPage*MonstersPerPage;n<Math.Min(monsterRows.Length,(monsterPage+1)*MonstersPerPage);n++)
        {
            var e=monsterRows[n]; var m=(EnemyMinionDataSO)e.source; int y=BodyY+16+n%MonstersPerPage*RowH;
            var d=e.Document==selected.entry.Document ? selected : DraftStore.Find(e.Document) ?? DraftStore.Open(e);
            WorkshopUI.FitPicture(content,"Icon",MonsterPicture(e),8,y+2,16);
            var name=Btn(MonsterName(e),26,y,84,20,()=>{
                monsterTable=false; SelectMonster(e); monsterRows=MonsterRows();
                monsterPage=Math.Max(0,Array.FindIndex(monsterRows,r=>r.Document==e.Document))/MonstersPerPage; Draw(page);
            },d==selected,"표/"+e.id);
            var caption=name.GetComponentInChildren<TMP_Text>();
            PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft; caption.overflowMode=TextOverflowModes.Truncate;
            caption.rectTransform.sizeDelta=new Vector2(70,20);
            var dot=WorkshopUI.Label(name.transform,"●",74,0,8,20,8); dot.name="●"; dot.gameObject.SetActive(d.Dirty);
            WorkshopUI.Label(content,TierName(m.tier),116,y,30,20,8).color=MonsterColor(m.tier);
            string Cell(string key){ return "표/"+e.id+"/"+key; }
            if(monsterGroup==0)
            {
                foreach(var (_,x,w,path) in MonsterStatColumns.Where(c=>Array.IndexOf(MonsterNumbers,c.sort)>=0))
                {
                    var f=d.byPath[path];
                    WorkshopUI.Stepper(content,Cell(path),x,y+1,w-2,()=>Number(d.Value(f)),v=>Safe(()=>{ DraftStore.Set(d,f,Format(f,v)); Draw(page); }),
                        Step(f,f.unit),f.min,f.max,f.scale,buttons:false);
                    if(d.Changed(f)) content.GetChild(content.childCount-1).Find("값").GetComponentInChildren<TMP_Text>().color=WorkshopUI.Mint;   // 원본과 다른 칸
                }
                var pattern=WorkshopUI.Label(content,RefTitle(d.Value(d.byPath["aiPattern"])),544,y,56,20,8);
                pattern.name=Cell("aiPattern"); pattern.overflowMode=TextOverflowModes.Truncate;
            }
            else
                foreach(var (_,x,w,key) in MonsterDerivedColumns.Where(c=>c.sort is "dps" or "ehp" or "interval" or "dps%" or "ehp%"))
                {
                    double v=MonsterColumn(e,key);
                    string text=key switch{ "interval"=>v>0 ? v.ToString("0.##",CultureInfo.InvariantCulture)+"초" : "공격 안 함",
                        "dps%" or "ehp%"=>MonsterPeers(e).Length==0 ? "—" : Relative(v+1,1), _=>Num(v) };
                    var cell=WorkshopUI.Label(content,text,x+2,y,w-4,20,8); cell.name=Cell(key); cell.overflowMode=TextOverflowModes.Truncate;
                }
            int warnings=MonsterWarnings(e).Count;
            var warn=WorkshopUI.Label(content,warnings>0 ? warnings.ToString() : "",606,y,18,20,8); warn.alignment=TextAlignmentOptions.Center; warn.name=Cell("⚠");
        }
    }
}
#endif
