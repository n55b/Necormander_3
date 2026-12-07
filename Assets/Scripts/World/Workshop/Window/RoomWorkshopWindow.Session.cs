#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class RoomWorkshopWindow
{
    // 화면 하나의 자리. 시험 복귀와 뒤로가기가 같은 값으로 되살린다.
    private struct Spot
    {
        public Page page;
        public string item;     // 상태이상 행 key, 아이템·몬스터·소환수·장비 문서 경로, 화면·연출·사운드 "<문서>|<묶음 키>"(사운드 전체 음원은 음원 키), 모든 수치 entry.id(null은 에셋 목록), 대화 id, 아트 원본 경로, 번역 표, 방 id
        public int listPage;    // 모든 수치 dataPage, 아이템 itemPage, 몬스터 monsterPage, 소환수 minionPage, 장비 equipPage, 화면·연출·사운드 목록 쪽, 방 목록 listPage
        public float scroll;    // 상세 content y(논리 px, 정수)
        public string search;   // 모든 수치 dataSearch, 몬스터·소환수·화면·연출·사운드는 보기 이름(MonsterViews·MinionViews·PresentationViews·SoundViews)
        public int tab;         // 몬스터 적 보기·소환수 보기의 하위 탭(monsterTab·minionTab). 같은 화면 판정에는 쓰지 않는다(탭 전환은 기록하지 않는다)
    }
    private string trialWarned;            // F6 경고를 알린 문서+경고 목록. 같으면 두 번째 F6에서 시험한다(StartContentTrial)
    // 시험·게임 오버로 LevelWorkshop 씬이 다시 열려도 남는 화면 상태. remembered*(지도)와 같은 방식이다.
    private static class WorkshopSession
    {
        internal static bool FromContent;      // 콘텐츠 화면에서 시험을 시작했다. 시험이 실제로 시작된 뒤에만 켜고 Start()가 바로 소비한다
        internal static Spot Return;           // 그때 보던 화면
        internal static string Focus;          // FocusKey(부모 이름 + 이름)
        internal static readonly List<Spot> History=new();   // 뒤로가기 기록. 끝이 직전 화면이다
    }
    private const int HistoryLimit=32;
    private float detailScrollY;           // 상세 content y. Scroll의 moved 콜백이 갱신한다
    private bool restoringScroll;          // Restore 중: Detail()이 restoreScroll을 쓴다
    private float restoreScroll;
    private Spot settled;                  // 직전 프레임 끝의 화면. 화면이 바뀐 프레임에 기록으로 넣는다
    private bool hasSettled, typing;       // typing: 직전 프레임에 입력칸이 편집 중이었다(입력칸이 Esc를 먼저 받은 프레임에도 뒤로 가지 않게)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        WorkshopSession.FromContent=false; WorkshopSession.Return=default; WorkshopSession.Focus=null;
        WorkshopSession.History.Clear(); QuitApproved=false;
        // 방 편집의 세션 상태(지도 기억·클립보드·최근 타일·도장·시험 상대·마지막 붓). 도메인 리로드가 켜져 있으면 바뀌는 것이 없지만
        // 꺼져도 이전 플레이의 값이 새 플레이로 넘어가지 않게 같은 규약으로 둔다. 시험 왕복(씬 전환)에는 불리지 않아 그동안은 남는다.
        // 보기 취향(brushSize·newRoomSize·showGrid·hiddenLayers·snapMode, Tools.cs)은 비우지 않는다.
        dirty=false; rememberedSelection=Array.Empty<string>(); rememberedStart=null; rememberedTools=default; rememberedTile=null;
        clipboard.Clear(); recentTiles.Clear(); stamp.Clear(); trialFoeChoice.Clear(); lastBrush=Tool.Paint;
    }

    // 등록표 Trial 칸(F6). 허수아비 없음·Validate 실패로 예외가 나거나 false면 기록하지 않으므로 FromContent가 남는 경로가 없다.
    private void StartContentTrial()
    {
        CommitPendingInputs();
        if(page==Page.Parameters && dataField!=null) AcceptParameter();
        // 경고(⚠)가 있는 아이템·몬스터·소환수·장비는 첫 F6에 경고만 알린다. 같은 항목·같은 경고로 한 번 더 누르면 그대로 시험한다(방 시험의 playWarned와 같다).
        var (warnedEntry,warnings)=page==Page.Items && itemDraft!=null ? (itemDraft.entry,ItemWarnings(itemDraft.entry).Select(w=>w.title).ToList()) :
            page==Page.Monsters && monsterView==0 && monsterDraft!=null ? (monsterDraft.entry,MonsterWarnings(monsterDraft.entry).Select(w=>w.title).ToList()) :
            page==Page.Minions && minionView==0 && minionDraft!=null ? (minionDraft.entry,MinionWarnings(minionDraft.entry).Select(w=>w.title).ToList()) :
            page==Page.Equipment && equipDraft!=null ? (equipDraft.entry,EquipmentWarnings(equipDraft.entry).Select(w=>w.title).ToList()) : (null,null);
        if(warnedEntry!=null)
        {
            string warned=warnings.Count>0 ? warnedEntry.Document+"\n"+string.Join("\n",warnings) : null;
            if(warned!=null && warned!=trialWarned)
            {
                trialWarned=warned;
                Say("확인 · "+warnings[0]+(warnings.Count>1 ? " 외 "+(warnings.Count-1)+"개" : "")+" · 한 번 더 누르면 그대로 시험합니다.");
                return;
            }
            trialWarned=null;
        }
        // 아이템 화면은 고른 항목을 미리보기 주머니 탭의 보유 개수만큼 지급한다. 상태이상·모든 수치는 지급하지 않는다.
        // 몬스터 화면(D15): 일반 적은 시험장에 1마리, 군집 보기는 그 군집의 행 전부(웨이브 하나)를 소환한다. 엘리트·보스는 그 방의 시험(PlayFoe)이고
        // 2페이즈 데이터는 안내만 한다. 패턴 보기에는 F6이 없다(그 패턴을 쓰는 적으로 시험한다).
        WorkshopTrial.Loadout.Clear();
        if(page==Page.Items && itemDraft?.entry.source is ItemSO given) WorkshopTrial.Loadout.Add((itemDraft.entry.id,Mathf.Clamp(itemCount,1,given.MaxStack)));
        if(page==Page.Monsters)
        {
            if(monsterView==2){ Say("패턴은 적 보기에서 그 패턴을 쓰는 적으로 시험합니다."); return; }
            if(monsterView==1 && clusterDraft?.entry.source is EnemyClusterSO cluster)
            {
                foreach(var row in cluster.enemies ?? new List<EnemyCount>())
                    if(row.enemyData!=null && row.count>0) WorkshopTrial.Loadout.Add((ProjectParameterBindings.Reference(row.enemyData),row.count));
                if(WorkshopTrial.Loadout.Count==0){ Say("이 군집에는 소환할 적이 없습니다."); return; }
            }
            else if(monsterView==0 && monsterDraft?.entry.source is EnemyMinionDataSO foe)
            {
                if(foe.isPhaseVariant){ Say("2페이즈 데이터는 그 보스·엘리트의 시험에서 체력을 깎아 확인합니다."); return; }
                if(foe.tier!=EnemyTier.Normal){ ConfirmTrial(()=>{ if(WorkshopTrial.PlayFoe(foe)) RememberContent(); else Say("시험을 시작할 수 없습니다."); }); return; }
                WorkshopTrial.Loadout.Add((monsterDraft.entry.id,1));
            }
        }
        // 소환수 화면: 시험 짝 두 칸(TrialFirst 칸 1 활성, TrialSecond 칸 2)을 장착한다. 같은 계열이면 칸 2는 비운다. 스킬 보기는 안내만 한다.
        if(page==Page.Minions)
        {
            if(minionView==1){ Say("스킬은 소환수 보기에서 그 스킬을 쓰는 소환수로 시험합니다."); return; }
            if(TrialFirst() is not ProjectParameterBindings.Entry first) return;
            WorkshopTrial.Loadout.Add((first.id,1));
            if(TrialSecond(first) is ProjectParameterBindings.Entry second && !SameFamily(first,second)) WorkshopTrial.Loadout.Add((second.id,2));
        }
        // 장비 화면: 고른 장비를 그 단계로 장착한다(강화 ±는 도구막대 장비 패널).
        if(page==Page.Equipment && equipDraft!=null) WorkshopTrial.Loadout.Add((equipDraft.entry.id,1));
        // 사운드 오브젝트 보기: 그 프로필을 쓰는 첫 소환수('쓰는 소환수')를 칸 1에. 없거나 다른 보기면 빈 시험장이다.
        if(page==Page.Sound && sound.view==ObjectView && sound.draft?.entry.source is EntitySoundProfile profile &&
            ProfileUsers(profile).FirstOrDefault() is ProjectParameterBindings.Entry user) WorkshopTrial.Loadout.Add((user.id,1));
        ConfirmTrial(()=>{ if(WorkshopTrial.PlayArena()) RememberContent(); else { WorkshopTrial.Loadout.Clear(); Say("시험을 시작할 수 없습니다."); } });
    }
    // PlayArena는 씬 로드를 요청만 하므로 같은 프레임의 창·선택·스크롤을 그 뒤에 기록해도 된다.
    private void RememberContent()
    {
        var selected=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        WorkshopSession.FromContent=true; WorkshopSession.Return=Here();
        WorkshopSession.Focus=selected!=null && selected.transform.IsChildOf(content) ? FocusKey(selected.transform) : null;
        if(Doc!=null) RememberMap();          // 방을 열어 둔 채 콘텐츠를 시험해도 지도 상태가 남는다
    }
    private void RestoreContent()
    {
        Restore(WorkshopSession.Return);
        Refocus(WorkshopSession.Focus);
    }

    private Spot Here()=>new Spot
    {
        page=page,
        item=page switch
        {
            Page.Status=>statusRow, Page.Items=>itemDraft?.entry.Document, Page.Monsters=>MonsterDocument, Page.Minions=>MinionDocument, Page.Equipment=>equipDraft?.entry.Document,
            Page.Presentation=>presentation.group?.Id, Page.Restaurant=>restaurant.group?.Id,
            Page.Sound=>sound.view==ClipView ? soundClip : sound.group?.Id,
            Page.Parameters=>dataEntry?.id,
            Page.Dialogue=>conversation?.id, Page.Art=>art?.source,
            Page.Translations=>translationTable!=null ? translationTable.TableCollectionName+" · "+translationTable.LocaleIdentifier.Code : null,
            Page.Map or Page.Compare or Page.Passage=>Doc?.id,
            _=>null,
        },
        listPage=page switch { Page.Items=>itemPage, Page.Monsters=>monsterPage, Page.Minions=>minionPage, Page.Equipment=>equipPage, Page.Parameters=>dataPage,
            Page.Presentation=>presentation.listPage, Page.Sound=>sound.listPage, Page.Restaurant=>restaurant.listPage, _=>listPage },
        scroll=detailScrollY, search=page==Page.Monsters ? MonsterViews[monsterView] : page==Page.Minions ? MinionViews[minionView] :
            page==Page.Presentation ? presentation.views[presentation.view].name : page==Page.Sound ? sound.views[sound.view].name :
            page==Page.Restaurant ? restaurant.views[restaurant.view].name : dataSearch,
        tab=page==Page.Monsters ? monsterTab : page==Page.Minions ? minionTab : 0,
    };
    // 같은 화면인가: 목록과 그 항목 화면이 갈리는 페이지(모든 수치·대사·아트·번역)는 항목까지 본다.
    // 목록-상세가 한 화면인 상태이상·아이템·몬스터·소환수·장비·화면·연출·사운드는 행을 바꿔도 기록하지 않는다(돌아가면 떠날 때의 행이 열린다). 몬스터·소환수·화면·연출·사운드의 보기 전환은 다른 화면이다.
    // 방 비교·연결 미리보기는 방 편집의 한 상태다: [편집으로]로 돌아와도 기록이 쌓이지 않고, 뒤로가기는 Back이 닫기로 처리한다.
    private static Page Screen(Page p)=>p is Page.Compare or Page.Passage ? Page.Map : p;
    private static bool SameScreen(Spot a,Spot b)=>Screen(a.page)==Screen(b.page) &&
        (a.page is not (Page.Parameters or Page.Dialogue or Page.Art or Page.Translations) || a.item==b.item) &&
        (a.page is not (Page.Monsters or Page.Minions or Page.Presentation or Page.Sound or Page.Restaurant) || a.search==b.search);

    // 화면 이동 기록: 한 번의 클릭이 Draw를 여러 번 불러도(Navigate 뒤 SelectContent 등) 프레임 끝의 화면만 비교한다.
    private void LateUpdate()
    {
        typing=InputFocused();
        if(content==null) return;
        var here=Here();
        if(hasSettled && !SameScreen(settled,here))
        {
            WorkshopSession.History.Add(settled);
            if(WorkshopSession.History.Count>HistoryLimit) WorkshopSession.History.RemoveAt(0);
        }
        settled=here; hasSettled=true;
    }
    private bool CanGoBack()=>page is Page.Passage or Page.Compare || WorkshopSession.History.Count>0 || hasSettled && !SameScreen(settled,Here());
    private void ForgetHistory(){ WorkshopSession.History.Clear(); hasSettled=false; }

    // [← 뒤로]·Esc·마우스 뒤로. 방 연결 미리보기·비교는 [편집으로]와 같다. 되살릴 수 없는 자리(편집하던 방이 사라짐)는 건너뛴다.
    // 화면이 막으면(미저장 대사 등) 기록을 그대로 두고 그 안내를 띄운다.
    private void Back()
    {
        var history=WorkshopSession.History;
        if(page is Page.Passage or Page.Compare)
        {
            if(page==Page.Passage) ClosePassage(); else CloseComparison();
            settled=Here(); return;
        }
        hasSettled=false;                      // 되살리는 동안 그리는 [뒤로]는 남은 기록만 센다
        try
        {
            while(history.Count>0)
            {
                var spot=history[^1]; history.RemoveAt(history.Count-1);
                if(SameScreen(spot,Here())) continue;   // 건너뛴 자리 뒤에 남은 지금 화면: 누른 뒤로가 제자리에서 끝나지 않게
                bool done;
                try { done=Restore(spot); }
                catch { history.Add(spot); throw; }
                if(done) return;
            }
        }
        finally { settled=Here(); hasSettled=true; }
    }
    // Esc·마우스 뒤로가 비켜 서는 인라인 편집. [← 뒤로] 버튼은 언제나 누를 수 있다.
    private bool EditingInline()=>typing || InputFocused() || page switch
    {
        Page.Parameters=>dataField!=null || showPresets || creatingContent,
        Page.Items=>creatingItem || pendingPurge!=null,
        Page.Monsters=>creatingMonster || pendingMonsterPurge!=null,
        Page.Minions=>creatingMinion || standbyBulk!=null || pendingMinionPurge!=null,   // 일괄 미리보기는 생성 창처럼 [취소]로 닫는다
        Page.Equipment=>creatingEquipment || pendingEquipPurge!=null,
        Page.Sound=>creatingProfile || pendingProfilePurge!=null,   // 소리 조건·창 추가 선택 창은 오버레이라 Esc가 먼저 닫는다
        Page.Translations=>creatingTranslation || translation!=null,
        Page.Game=>routeDraft!=null,
        Page.Desk=>pendingDelete!=null,
        Page.Map=>true,                          // 방 편집은 Esc·마우스 뒤로를 지도 입력이 맡는다(Update가 부르지 않는다)
        _=>false,
    };

    // 그 자리를 다시 연다. false면 되살릴 수 없는 자리다.
    private bool Restore(Spot s)
    {
        restoreScroll=s.scroll; restoringScroll=true;   // Detail()이 한 번 적용한다
        try
        {
            switch(s.page)
            {
                case Page.Status: OpenStatus(s.item); break;
                case Page.Items: OpenItems(s.item,s.listPage); break;
                case Page.Monsters:
                    if(s.item==null) SetMonsterView(Math.Max(0,Array.IndexOf(MonsterViews,s.search)));   // 고른 항목이 없던 보기: 보기부터 되살린다(항목이 있으면 문서 종류가 정한다)
                    monsterTab=s.tab;   // 시험 복귀는 창이 새로 만들어지므로 하위 탭도 기록에서 되살린다
                    OpenMonsters(s.item,s.listPage); break;
                case Page.Minions:   // 몬스터와 같다: 항목이 없던 보기는 보기부터, 하위 탭은 기록에서
                    if(s.item==null) SetMinionView(Math.Max(0,Array.IndexOf(MinionViews,s.search)));
                    minionTab=s.tab;
                    OpenMinions(s.item,s.listPage); break;
                case Page.Equipment: OpenEquipment(s.item,s.listPage); break;
                case Page.Presentation: OpenGroups(presentation,Page.Presentation,s.item,s.listPage,Array.FindIndex(presentation.views,v=>v.name==s.search)); break;
                case Page.Sound: OpenSound(s.item,s.listPage,Array.FindIndex(sound.views,v=>v.name==s.search)); break;
                case Page.Restaurant: OpenGroups(restaurant,Page.Restaurant,s.item,s.listPage,Array.FindIndex(restaurant.views,v=>v.name==s.search)); break;
                case Page.Parameters:
                    showPresets=false;
                    OpenParameters(s.search ?? "");   // 카탈로그를 다시 만든 뒤 그 안의 항목을 고른다(없어졌으면 목록)
                    var entry=s.item==null ? null : Array.Find(dataCatalog,e=>e.id==s.item);
                    if(entry!=null) SelectContent(entry);
                    dataSearch=s.search ?? ""; dataPage=s.listPage; Draw(page);
                    break;
                case Page.Map: case Page.Compare: case Page.Passage:
                    if(Doc==null || Doc.id!=s.item) return false;   // 그 뒤 다른 방을 열었다
                    if(page!=Page.Map) OpenMap(false);
                    break;
                case Page.Dialogue:
                    if(s.item!=null && conversation?.id!=s.item){ if(!OpenRecent(Area.Text,s.item)) return false; break; }   // 저장하지 않은 새 대화는 건너뛴다
                    if(s.item==null && conversation!=null)
                    {
                        if(dialogueDirty) throw new InvalidOperationException("대사를 저장하거나 변경 취소를 눌러 주세요.");
                        conversation=null;
                    }
                    Navigate(Page.Dialogue); break;
                case Page.Art:
                    if(s.item!=null && art?.source!=s.item)
                    {
                        if(!OpenRecent(Area.Art,s.item)) return false;   // 원본 파일이 사라졌다
                        break;
                    }
                    if(s.item==null && art!=null)
                    {
                        if(nextArt!=null) throw new InvalidOperationException("교체본을 저장하거나 교체 취소를 눌러 주세요.");
                        DisposeArt(); art=null; currentArt=null;
                    }
                    Navigate(Page.Art); break;
                case Page.Translations:
                    if(s.item==null && translationTable!=null)
                    {
                        if(translation!=null || creatingTranslation) throw new InvalidOperationException("번역을 저장하거나 취소해 주세요.");
                        translationTable=null;
                    }
                    Navigate(Page.Translations); break;
                case Page.Desk:
                    Navigate(s.page); listPage=s.listPage; Draw(page); break;
                default: Navigate(s.page); break;
            }
            return true;
        }
        finally { restoringScroll=false; }   // Detail()을 쓰지 않는 화면에서 남지 않게
    }

    // 헤더 위치 표시(예: 게임 콘텐츠 › 소환수 › Champion Minion). 첫 화면은 없다.
    private IEnumerable<string> Location()
    {
        var area=pages[(int)page].Area;
        if(area==null) yield break;
        yield return areas[(int)area.Value].caption;
        string Tile(string id)=>contentTiles.FirstOrDefault(t=>t.id==id).caption;
        switch(page)
        {
            case Page.Parameters:
                yield return dataEntry!=null ? Tile(TileOf(dataEntry)) : contentTiles.FirstOrDefault(t=>t.group!=null && t.group==dataSearch).caption ?? "모든 수치";
                if(dataEntry!=null) yield return ContentTitle(dataEntry);
                break;
            case Page.Status: yield return "상태이상"; yield return StatusRows.FirstOrDefault(r=>r.key==statusRow).title; break;
            case Page.Items: yield return "아이템"; if(itemDraft!=null) yield return ContentTitle(itemDraft.entry); break;
            case Page.Monsters:
                yield return monsterView==0 ? "몬스터" : MonsterViews[monsterView];
                if(MonsterViewDraft!=null) yield return ContentTitle(MonsterViewDraft.entry);
                break;
            case Page.Minions:
                yield return MinionViews[minionView];
                if(MinionViewDraft!=null) yield return ContentTitle(MinionViewDraft.entry);
                break;
            case Page.Equipment: yield return "장비"; if(equipDraft!=null) yield return ContentTitle(equipDraft.entry); break;
            case Page.Presentation: yield return "화면·연출"; if(presentation.group!=null) yield return presentation.group.title; break;   // 기본 갈래는 "문서|키" 원문을 보인다
            case Page.Sound:
                yield return "사운드"; yield return sound.views[sound.view].name;
                if(sound.view==ClipView){ if(CatalogRef(soundClip) is WorkshopCatalog.AssetRef clip) yield return ClipName(clip); }
                else if(sound.group!=null) yield return sound.group.title;
                break;
            case Page.Restaurant: yield return "식당"; yield return restaurant.views[restaurant.view].name; if(restaurant.group!=null) yield return restaurant.group.title; break;
            case Page.Balance: yield return "플레이어"; break;
            case Page.Content: break;   // 허브: 탭 캡션 '전체'를 붙이지 않는다(게임 콘텐츠)
            case Page.Map: case Page.Compare: case Page.Passage:
                if(Doc!=null) yield return Doc.title;
                if(page!=Page.Map) yield return page==Page.Compare ? "비교" : "연결 미리보기";
                break;
            default:
                if(pages[(int)page].Tab.caption is string tab) yield return tab;
                var item=Here().item;
                if(item!=null) yield return page==Page.Art ? System.IO.Path.GetFileNameWithoutExtension(item) : item;
                break;
        }
    }
    // 탭 끝(left)부터 오른쪽 첫 헤더 버튼(미저장·뒤로·화면의 헤더 버튼)까지. 숨긴 미저장 버튼도 자리를 차지한다(제자리 편집으로 켜진다).
    // 넘치면 앞 단계부터 "…"로 줄이고, 자리가 좁으면(방 편집, 탭 여섯인 게임 콘텐츠) 그리지 않는다. 가장 짧은 꼴(… › 이름)도 넘치면 숨긴다
    // (켜진 탭이 화면 이름을, 그 이름표가 위치 전체를 보인다).
    private void DrawLocation(int left)
    {
        var path=Location().Where(s=>!string.IsNullOrEmpty(s)).ToList();
        for(int i=path.Count-1;i>0;i--) if(path[i]==path[i-1]) path.RemoveAt(i);   // 게임 콘텐츠 › 게임 콘텐츠
        int right=BackX-4;
        foreach(RectTransform child in content)
            if(child.GetComponent<Button>()!=null && child.anchoredPosition.y>-30 && child.anchoredPosition.x>=left)
                right=Mathf.Min(right,(int)child.anchoredPosition.x-4);
        if(path.Count==0 || right-left<40) return;
        var label=WorkshopUI.Label(content,"",left,5,right-left,20,8);
        label.name="위치";
        var pixel=label.GetComponent<PixelText>();
        for(int skip=0;skip<path.Count;skip++)
        {
            label.text=(skip>0 ? "… › " : "")+string.Join(" › ",path.Skip(skip));
            pixel.PrepareForRender();   // 비트맵 글꼴 크기는 보통 그리기 직전에 정해진다. 재기 전에 적용한다
            if(label.GetPreferredValues(label.text).x<=right-left) return;
        }
        label.gameObject.SetActive(false);
    }

    private void RememberMap()
    {
        rememberedSelection=selection.ToArray(); rememberedStart=start; rememberedTools=(tool,layer,enemyIndex,propIndex,dir);
        rememberedTile=palette?.Length>0 ? palette[materialIndex].id : null;
    }
    private void RestoreMap()
    {
        selection.UnionWith(rememberedSelection); start=rememberedStart;
        (tool,layer,enemyIndex,propIndex,dir)=rememberedTools;
    }
    // 이름에 '/'가 들어가므로(상태이상/poison) Transform 경로 대신 부모 이름 + 이름으로 찾는다.
    private static string FocusKey(Transform t)=>t.parent.name+"\n"+t.name;
    // 입력칸은 되살리지 않는다: Select가 편집을 다시 시작하고, 입력칸 onEndEdit(선택 해제 중)에서 부른 Draw라면 EventSystem이 중첩 선택을 오류로 막는다.
    private void Refocus(string key)
    {
        var events=UnityEngine.EventSystems.EventSystem.current;
        if(key==null || events==null || events.alreadySelecting) return;
        foreach(var s in content.GetComponentsInChildren<Selectable>())
            if(s.interactable && s is not TMPro.TMP_InputField && FocusKey(s.transform)==key){ s.Select(); return; }
    }
}
#endif
