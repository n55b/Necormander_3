#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public sealed class WorkshopReturn : MonoBehaviour
{
    private static readonly List<RectTransform> blockers=new();
    private static bool dragging;
    private RectTransform statusPanel; private TMP_Text statusResult; private int target;   // 0 가까운 적, 1 모든 적, 2 플레이어
    private RectTransform itemPanel; private TMP_Text giveResult; private int itemMode, itemPage;   // 방식 0 넣기, 1 빼기
    private const int ItemsPerPage=15;
    private RectTransform foePanel; private int foePage;
    private PlayerInput muted;   // 입력 칸 포커스 동안 이 컴포넌트가 끈 플레이어 입력
    private const int FoesPerPage=12;                                  // 3열×4행: 다섯째 줄 자리(y106)가 [모두 제거]다
    private readonly List<GameObject> spawned=new();                   // 적 패널·F6이 소환한 적. [모두 제거]는 이것만 지운다(허수아비는 남는다)
    private RectTransform summonPanel; private TMP_Text summonResult; private float summonRefresh; private TMP_Text[] summonLines;   // 소환수 패널(실황 세 줄은 0.25초마다 글자만)
    private RectTransform equipPanel;                                  // 장비 패널(강화 −/+)
    private WorkshopTuning tuning;                                     // 튜닝 F7(패널과 자리가 겹쳐 '패널은 하나만'에 든다)

    internal static void Block(RectTransform rect){ if(rect!=null && !blockers.Contains(rect)) blockers.Add(rect); }
    // 도구막대·열린 패널 사각형 안이거나, 그 안에서 시작한 드래그 중이면 전투 클릭을 막는다(LightingDebugPanel 방식).
    // F7 고르기 창(WorkshopUI.Picker의 전체 화면 차단막)이 열려 있는 동안도 막는다.
    internal static bool CapturesPointer=>WorkshopTrial.Active && (dragging || WorkshopUI.OverlayOpen || Inside());
    private static bool Inside()
    {
        var mouse=Mouse.current; if(mouse==null) return false;
        blockers.RemoveAll(r=>r==null);
        foreach(var rect in blockers)
        {
            if(!rect.gameObject.activeInHierarchy) continue;
            var canvas=rect.GetComponentInParent<Canvas>().rootCanvas;
            if(RectTransformUtility.RectangleContainsScreenPoint(rect,PixelViewport.PointerForCanvas(canvas,mouse.position.ReadValue()),PixelViewport.CanvasCamera(canvas))) return true;
        }
        return false;
    }
    private void Start()
    {
        var canvas=WorkshopUI.Canvas("Workshop trial toolbar",32000);
        canvas.transform.SetParent(transform,false);
        if (WorkshopTrial.Village!=null && gameObject.scene.name=="VillageScene")
            gameObject.AddComponent<WorkshopVillageEditor>().Initialize(canvas,WorkshopTrial.Village);   // Initialize가 '마을 편집' 토글을 Block한다
        // id는 검사 클릭 계약(WorkshopStatusCheck·WorkshopItemCheck): 캡션을 바꿔도 버튼 이름은 그대로 둔다.
        Block((RectTransform)WorkshopUI.Button(canvas.transform,"편집으로 F6",275,4,90,19,()=>WorkshopTrial.Open(),id:"편집으로").transform);
        Block((RectTransform)WorkshopUI.Button(canvas.transform,"상태이상",369,4,64,19,()=>ToggleStatus(canvas),false,"상태이상 부여").transform);
        Block((RectTransform)WorkshopUI.Button(canvas.transform,"아이템",437,4,52,19,()=>ToggleItems(canvas),false,"아이템 지급").transform);
        // 위 줄 275~549는 버튼 넷, 오른쪽은 미니맵이라 적 소환은 그 왼쪽(x229)에 둔다. 마을 시험에는 없다.
        if(WorkshopTrial.Village==null) Block((RectTransform)WorkshopUI.Button(canvas.transform,"적",229,4,42,19,()=>ToggleFoes(canvas),false,"적 소환").transform);
        // 소환수 실황은 적 왼쪽(x175~225, 왼쪽 위에는 HUD가 없다). 마을 시험에는 없다.
        if(WorkshopTrial.Village==null) Block((RectTransform)WorkshopUI.Button(canvas.transform,"소환수",175,4,50,19,()=>ToggleSummons(canvas),false,"소환수 실황").transform);
        // 장비 실황은 소환수 왼쪽(x121~171, 왼쪽 위에는 HUD가 없다). 마을 시험에는 없다.
        if(WorkshopTrial.Village==null) Block((RectTransform)WorkshopUI.Button(canvas.transform,"장비",121,4,50,19,()=>ToggleEquipment(canvas),false,"장비 실황").transform);
        // 다시 시작은 버튼으로만 한다(R 키는 게임 조작과 겹칠 수 있어 쓰지 않는다). 마을 시험은 다시 시작이 없다.
        bool restart=WorkshopTrial.Village==null;
        if(restart) Block((RectTransform)WorkshopUI.Button(canvas.transform,"다시 시작",493,4,56,19,()=>WorkshopTrial.Restart(),id:"다시 시작").transform);
        // 위 줄이 버튼 넷으로 차면 안내(걷기 모드 · 미저장 초안)는 한 줄로 묶어 버튼 묶음(275~549) 가운데 아래에 둔다.
        // 마을 시험은 버튼이 셋이라 미저장 안내가 예전처럼 위 줄 오른쪽에 들어간다.
        if (restart)
        {
            var notes=new List<string>();
            // 시험장·적 시험(콘텐츠 시험)은 걷기 모드를 무시한다(WorkshopTrial.Walking이 뺀다).
            if (WorkshopTrial.Walking) notes.Add("걷기 모드 · 적 없음");
            if (DraftStore.Previewing) notes.Add("<color=#"+ColorUtility.ToHtmlStringRGB(WorkshopUI.Mint)+">미저장 초안으로 시험 중</color>");
            if (notes.Count>0)
                WorkshopUI.Label(canvas.transform,string.Join("  ·  ",notes),275,24,274,12,8).alignment=TextAlignmentOptions.Center;
        }
        else if (DraftStore.Previewing) WorkshopUI.Label(canvas.transform,"미저장 초안으로 시험 중",493,6,140,15,8).color=WorkshopUI.Mint;
        giveResult=WorkshopUI.Label(canvas.transform,"",493,22,140,12,8);   // 패널과 겹치므로 패널이 열려 있는 동안 숨긴다
        tuning=gameObject.AddComponent<WorkshopTuning>(); tuning.Initialize(canvas,this);
        StartCoroutine(Give());
    }
    // 콘텐츠 시험의 지급·소환. 아이템은 새 게임 초기화(시작 아이템·장비 등)가 끝난 주머니에 넣고, 적(몬스터 화면 F6)은 count번 소환하고, 장비(장비 화면 F6)는 시작 장비 대신 장착한다.
    // 소환수(소환수 화면 F6)는 count가 칸 번호다: 칸 1이면 칸 2를 먼저 비우고(같은 계열 충돌 없이) 칸 1에 넣어 활성으로, 칸 2는 그 짝이다.
    private IEnumerator Give()
    {
        if(WorkshopTrial.Loadout.Count==0) yield break;
        while(GameManager.Instance==null || !GameManager.Instance.IsPlayerReady || ItemPouch.Instance==null || InventoryManager.Instance==null) yield return null;
        var lines=new List<string>();
        foreach(var (id,count) in WorkshopTrial.Loadout)
        {
            ScriptableObject found;
            try { found=ProjectParameterBindings.Resolve(id,typeof(ScriptableObject)); }
            catch(InvalidDataException e){ lines.Add(e.Message); continue; }
            if(found is EnemyMinionDataSO foe)
            {
                int made=0;
                for(int n=0;n<count;n++) if(Spawn(foe)) made++;
                lines.Add("소환: "+Name(foe)+" ×"+(made==count ? count.ToString() : made+"/"+count));
                continue;
            }
            if(found is MainMinionDataSO minion)
            {
                var inventory=InventoryManager.Instance;
                if(count==1) inventory.EquipMinion(1,null);
                bool equipped=inventory.EquipMinion(count-1,minion);
                if(count==1) inventory.SetActiveSummonSlot(0);
                // 결과 줄은 140px다. 두 칸이 한 줄에 들어가게 실황/슬롯과 같은 '칸n 이름'으로 쓴다('장착: … · 칸 n' 둘은 넘쳐 짝이 잘렸다).
                lines.Add("칸"+count+" "+(equipped ? "" : "장착 못 함(같은 계열): ")+minion.minionName);
                continue;
            }
            // 장비(장비 화면 F6): 그 장비를 그 단계로 장착한다(강화 상점·불러오기와 같은 Roll).
            if(found is EquipmentSO equipment)
            {
                var manager=EquipmentInventoryManager.Instance;
                if(manager==null){ lines.Add("장비 관리자가 없습니다"); continue; }
                manager.EquipEquipment(EquipmentInstance.Roll(equipment));
                lines.Add("장비: "+Title(equipment)+" · 단계 "+equipment.upgradeStage);
                continue;
            }
            if(found is not ItemSO item){ lines.Add("지급할 수 없는 콘텐츠: "+found.name); continue; }
            int given=0;
            while(given<count && ItemPouch.Instance.TryAdd(item)) given++;
            lines.Add("지급: "+item.DisplayName+" ×"+(given==count ? count.ToString() : given+"/"+count+" · 최대 보유"));
        }
        giveResult.text=string.Join(" · ",lines);
    }
    // 패널(상태이상·아이템·적·소환수·장비·튜닝 F7)은 하나만 열린다. 결과 줄은 패널과 겹치므로 열린 패널이 없을 때만 보인다.
    internal void ShowResult()=>giveResult.gameObject.SetActive(statusPanel==null && itemPanel==null && foePanel==null && summonPanel==null && equipPanel==null && !tuning.IsOpen);
    internal void ClosePanels(){ CloseStatus(); CloseItems(); CloseFoes(); CloseSummons(); CloseEquipment(); }
    private void CloseItems(){ if(itemPanel!=null) Destroy(itemPanel.gameObject); itemPanel=null; ShowResult(); }
    private void CloseStatus(){ if(statusPanel!=null) Destroy(statusPanel.gameObject); statusPanel=null; ShowResult(); }
    private void CloseFoes(){ if(foePanel!=null) Destroy(foePanel.gameObject); foePanel=null; ShowResult(); }
    private void CloseSummons(){ if(summonPanel!=null) Destroy(summonPanel.gameObject); summonPanel=null; ShowResult(); }
    private void CloseEquipment(){ if(equipPanel!=null) Destroy(equipPanel.gameObject); equipPanel=null; ShowResult(); }
    // 아이템 패널(196×150): 방식 · 쪽 넘김 y4 / 3열×5행 아이템 y26(아이콘+이름, 이름 "지급/<문서 id>") / 결과 줄 y127 / 능력치 줄 y138.
    private void ToggleItems(Canvas canvas)
    {
        if(itemPanel!=null){ CloseItems(); return; }
        CloseStatus(); CloseFoes(); CloseSummons(); CloseEquipment(); tuning.Hide();
        itemPanel=WorkshopUI.Frame(canvas.transform,"Trial items",437,25,196,150).rectTransform; Block(itemPanel);
        giveResult.gameObject.SetActive(false);
        DrawItems("");
    }
    private void DrawItems(string result)
    {
        foreach(Transform child in itemPanel){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
        // 바인딩 뒤의 세이브 해석 목록이다. DATA 변형이 들어 있고 삭제 표시 항목은 빠져 있다.
        var registry=GameManager.Instance!=null && GameManager.Instance.dataManager!=null ? GameManager.Instance.dataManager.GET_GROWTH_REGISTRY() : null;
        var items=registry!=null ? registry.items.Where(i=>i!=null).ToArray() : new ItemSO[0];
        int pages=Mathf.Max(1,(items.Length+ItemsPerPage-1)/ItemsPerPage);
        itemPage=Mathf.Clamp(itemPage,0,pages-1);
        WorkshopUI.Choice(itemPanel,"방식",4,4,120,18,new[]{"넣기","빼기"},()=>itemMode,i=>itemMode=i);
        WorkshopUI.Button(itemPanel,"◀",150,4,20,18,()=>{ itemPage--; DrawItems(""); },false,"지급 이전 쪽").interactable=itemPage>0;
        WorkshopUI.Button(itemPanel,"▶",172,4,20,18,()=>{ itemPage++; DrawItems(""); },false,"지급 다음 쪽").interactable=itemPage<pages-1;
        for(int n=0;n<ItemsPerPage && itemPage*ItemsPerPage+n<items.Length;n++)
        {
            var item=items[itemPage*ItemsPerPage+n];
            var button=WorkshopUI.Button(itemPanel,item.DisplayName,4+n%3*63,26+n/3*20,60,18,()=>Change(item),false,"지급/"+ProjectParameterBindings.Reference(item));
            var caption=button.GetComponentInChildren<TMP_Text>();
            PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft;
            caption.rectTransform.anchoredPosition=new Vector2(20,0); caption.rectTransform.sizeDelta=new Vector2(38,18);
            WorkshopUI.FitPicture(button.transform,"Icon",item.icon,2,1,16);
        }
        WorkshopUI.Label(itemPanel,result,4,127,188,10,8);
        WorkshopUI.Label(itemPanel,Stats(),4,138,188,10,8);
    }
    // 넣기는 최대 보유까지, 빼기는 그 아이템의 첫 칸을 뺀다.
    private void Change(ItemSO item)
    {
        var pouch=ItemPouch.Instance;
        string result;
        if(pouch==null) result="주머니가 아직 준비되지 않았습니다";
        else if(itemMode==0) result=pouch.TryAdd(item) ? "넣음: "+item.DisplayName+" ×"+pouch.CountOf(item) : "최대 보유입니다";
        else
        {
            int slot=-1;
            for(int i=0;i<pouch.SlotCount && slot<0;i++) if(pouch.Get(i)==item) slot=i;
            result=slot>=0 && pouch.RemoveAt(slot)!=null ? "뺌: "+item.DisplayName+" ×"+pouch.CountOf(item) : "가지고 있지 않습니다";
        }
        DrawItems(result);
    }
    // 주머니 합계와 아이템 효과가 반영된 플레이어 능력치.
    private static string Stats()
    {
        var pouch=ItemPouch.Instance;
        int held=0;
        if(pouch!=null) for(int i=0;i<pouch.SlotCount;i++) if(pouch.Get(i)!=null) held++;
        var stat=GameManager.Instance!=null && GameManager.Instance.PLAYERCONTROLLER!=null ? GameManager.Instance.PLAYERCONTROLLER.Stat : null;
        if(stat==null) return "보유 "+held;
        return "보유 "+held+" · 체력 "+Mathf.RoundToInt(stat.MAXHP)+" · 치명 "+Mathf.RoundToInt(stat.CRIT_CHANCE)+"% · 대시 "+Mathf.RoundToInt(stat.DASH_CDR*100)+"%";
    }

    // 적 패널(196×150): 쪽 넘김 y4 / 3열×4행 적 y26(프리팹 그림+이름, 이름 "소환/<문서 id>") / [모두 제거] y106 / 결과 줄 y127 / 소환 수 y138.
    private void ToggleFoes(Canvas canvas)
    {
        if(foePanel!=null){ CloseFoes(); return; }
        CloseStatus(); CloseItems(); CloseSummons(); CloseEquipment(); tuning.Hide();
        foePanel=WorkshopUI.Frame(canvas.transform,"Trial foes",229,25,196,150).rectTransform; Block(foePanel);
        giveResult.gameObject.SetActive(false);
        DrawFoes("");
    }
    private void DrawFoes(string result)
    {
        foreach(Transform child in foePanel){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
        var foes=Foes();
        int pages=Mathf.Max(1,(foes.Length+FoesPerPage-1)/FoesPerPage);
        foePage=Mathf.Clamp(foePage,0,pages-1);
        WorkshopUI.Label(foePanel,"일반 적",4,4,140,18,8);
        WorkshopUI.Button(foePanel,"◀",150,4,20,18,()=>{ foePage--; DrawFoes(""); },false,"소환 이전 쪽").interactable=foePage>0;
        WorkshopUI.Button(foePanel,"▶",172,4,20,18,()=>{ foePage++; DrawFoes(""); },false,"소환 다음 쪽").interactable=foePage<pages-1;
        for(int n=0;n<FoesPerPage && foePage*FoesPerPage+n<foes.Length;n++)
        {
            var foe=foes[foePage*FoesPerPage+n];
            var button=WorkshopUI.Button(foePanel,Name(foe),4+n%3*63,26+n/3*20,60,18,()=>DrawFoes(Spawn(foe) ? "소환: "+Name(foe) : "소환할 수 없습니다"),false,
                "소환/"+ProjectParameterBindings.Reference(foe));
            var caption=button.GetComponentInChildren<TMP_Text>();
            PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft;
            caption.rectTransform.anchoredPosition=new Vector2(20,0); caption.rectTransform.sizeDelta=new Vector2(38,18);
            WorkshopTip.Clipped(button);   // 적 이름은 대개 "Enemy …"로 잘려 구별되지 않으므로 가리키면 전체 이름
            WorkshopUI.FitPicture(button.transform,"Icon",RoomWorkshopWindow.MonsterPicture(foe),2,1,16);
        }
        WorkshopUI.Button(foePanel,"모두 제거",4,106,80,18,()=>{
            int removed=spawned.Count(x=>x!=null);
            foreach(var unit in spawned) if(unit!=null) Destroy(unit);
            spawned.Clear(); DrawFoes("제거: "+removed+"마리");
        },false,"적 모두 제거");
        WorkshopUI.Label(foePanel,result,4,127,188,10,8);
        WorkshopUI.Label(foePanel,"소환한 적 "+spawned.Count(x=>x!=null && x.activeInHierarchy)+" · 허수아비는 남음",4,138,188,10,8);
    }
    // 일반 등급·2페이즈 아님·삭제 표시 아님(엘리트·보스는 몬스터 화면 F6의 방 시험). 몬스터 등록부 목록은 바인딩 뒤라 DATA 가입·삭제가 들어 있고,
    // 어디에도 가입하지 않은 새 콘텐츠는 변형 목록에서 더한다.
    private static EnemyMinionDataSO[] Foes()
    {
        var data=GameManager.Instance!=null ? GameManager.Instance.dataManager : null;
        var listed=data!=null ? (data.ENEMY_MINION_DATA ?? new List<EnemyMinionDataSO>()).Concat(data.ELITE_MINION_DATA ?? new List<EnemyMinionDataSO>()) : Enumerable.Empty<EnemyMinionDataSO>();
        return listed.Concat(ProjectContentVariants.Entries.Select(e=>e.source).OfType<EnemyMinionDataSO>())
            .Where(m=>m!=null && m.tier==EnemyTier.Normal && !m.isPhaseVariant && !ProjectStructure.Removed(m))
            .Distinct().OrderBy(Name,System.StringComparer.Ordinal).ToArray();
    }
    private static string Name(EnemyMinionDataSO m)=>string.IsNullOrWhiteSpace(m.minionName) ? m.name : m.minionName;
    // 플레이어 오른쪽 3유닛(걸을 수 있는 가장 가까운 칸, 못 찾으면 플레이어 자리). 여럿이면 위아래로 조금씩 벌린다.
    private bool Spawn(EnemyMinionDataSO data)
    {
        var game=GameManager.Instance;
        var player=game!=null ? game.PLAYERCONTROLLER : null;
        if(player==null || game.dataManager==null) return false;
        var at=player.transform.position+Vector3.right*3+Vector3.up*((spawned.Count%3-1)*.75f);
        var unit=game.dataManager.CreateUnit(data,NavMesh.SamplePosition(at,out var hit,2,Layers.GroundAreas) ? hit.position : player.transform.position);
        if(unit==null) return false;
        spawned.Add(unit);
        return true;
    }
    // 소환수 패널(196×86): 실황 y4 칸 · y16 다음 대쉬 공격 · y28 평타 현현 효과 / [활성 칸 바꾸기] y44 · 결과 줄 / 칸 1·칸 2 고르기 y64(id "교체/1"·"교체/2").
    // 옛 소환수 관리 창의 '지금 상태'를 대신한다. 고른 두 칸은 시험 짝(WorkshopTrial.Pair)과 다시 시작의 지급 목록에도 남는다.
    private void ToggleSummons(Canvas canvas)
    {
        if(summonPanel!=null){ CloseSummons(); return; }
        CloseStatus(); CloseItems(); CloseFoes(); CloseEquipment(); tuning.Hide();
        summonPanel=WorkshopUI.Frame(canvas.transform,"Trial summons",175,25,196,86).rectTransform; Block(summonPanel);
        giveResult.gameObject.SetActive(false);
        // 이름에 '/'가 있어 Transform.Find로 찾지 않고 배열로 든다(검사는 이름으로 읽는다).
        summonLines=new[]{"실황/슬롯","실황/대쉬","실황/대기"}.Select((id,n)=>{
            var line=WorkshopUI.Label(summonPanel,"",4,4+12*n,188,12,8);
            line.name=id; line.overflowMode=TextOverflowModes.Truncate;
            return line;
        }).ToArray();
        WorkshopUI.Button(summonPanel,"활성 칸 바꾸기",4,44,120,16,SwapActiveSlot,false,"활성 칸 바꾸기");
        summonResult=WorkshopUI.Label(summonPanel,"",128,44,64,16,8); summonResult.overflowMode=TextOverflowModes.Truncate;
        // 칸 고르기: 후보 = 성장 목록의 소환수(삭제 표시는 빠짐). 칸 2만 비울 수 있다. 다른 칸과 같은 계열을 고르면 두 칸을 맞바꾼다.
        var list=TrialMinions(); var names=list.Select(m=>m.minionName).ToArray();
        int At(int slot)=>InventoryManager.Instance?.GetSummonAt(slot) is MainMinionDataSO m ? System.Array.IndexOf(list,m) : -1;
        WorkshopUI.Picker(summonPanel,(RectTransform)canvas.transform,"교체/1",4,64,92,names,()=>At(0),i=>PlaceSummon(0,list[i]),caption:"칸1");
        WorkshopUI.Picker(summonPanel,(RectTransform)canvas.transform,"교체/2",100,64,92,names.Prepend("비움").ToArray(),
            ()=>InventoryManager.Instance?.GetSummonAt(1)==null ? 0 : At(1) is var n && n>=0 ? n+1 : -1,i=>PlaceSummon(1,i==0 ? null : list[i-1]),caption:"칸2");
        RefreshSummons();
    }
    private static MainMinionDataSO[] TrialMinions()=>ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().SelectMany(g=>g.minionDatas).OfType<MainMinionDataSO>()
        .Where(m=>m!=null).Distinct().OrderBy(m=>m.minionName,System.StringComparer.Ordinal).ToArray();
    // 칸 slot에 소환수를 넣는다(null = 비움, 칸 2만). 다른 칸에 같은 계열이 있으면 그 칸에 이 칸의 소환수를 옮긴다(맞바꾸기).
    // 시험 짝(WorkshopTrial.Pair)과 지급 목록의 소환수 줄을 지금 두 칸으로 고쳐 다시 시작·다음 F6도 같은 두 칸이다.
    private void PlaceSummon(int slot,MainMinionDataSO minion)
    {
        var inventory=InventoryManager.Instance; if(inventory==null) return;
        var here=inventory.GetSummonAt(slot); var there=inventory.GetSummonAt(1-slot); int active=inventory.ActiveSummonSlot;
        bool swap=minion!=null && there!=null && InventoryManager.IsSameFamily(minion,there);
        if(swap) inventory.EquipMinion(1-slot,null);
        bool ok=inventory.EquipMinion(slot,minion);
        if(swap) inventory.EquipMinion(1-slot,ok ? here : there);
        inventory.SetActiveSummonSlot(inventory.GetSummonAt(active)!=null ? active : 0);   // 잠시 비운 칸 때문에 활성 칸이 옮겨 가지 않게
        var ids=new string[2];
        for(int i=0;i<2;i++) ids[i]=ProjectParameterBindings.EntryOf(inventory.GetSummonAt(i))?.id ?? "";
        WorkshopTrial.Pair[0]=ids[0].Length>0 ? ids[0] : null; WorkshopTrial.Pair[1]=ids[1];
        WorkshopTrial.Loadout.RemoveAll(x=>ProjectParameterBindings.Source(x.id) is MainMinionDataSO);
        for(int i=0;i<2;i++) if(ids[i].Length>0) WorkshopTrial.Loadout.Add((ids[i],i+1));
        summonResult.text=ok ? (swap ? "맞바꿈" : "칸 "+(slot+1)+" 바꿈") : "못 넣음";
        RefreshSummons();
    }
    // 런타임이 읽는 값 그대로: 칸(InventoryManager), 다음 LShift 대쉬 공격(MeleeDodgeController), 지금 평타에 묻는 현현 효과와 마지막에 붙은 효과(MeleeCombatController).
    private void RefreshSummons()
    {
        if(summonPanel==null) return;
        var inventory=InventoryManager.Instance;
        var player=GameManager.Instance!=null ? GameManager.Instance.PLAYERCONTROLLER : null;
        var dodge=player!=null ? player.GetComponentInChildren<MeleeDodgeController>() : null;
        var melee=player!=null ? player.GetComponentInChildren<MeleeCombatController>() : null;
        string Slot(int i)=>"칸"+(i+1)+" "+(inventory.GetSummonAt(i) is MainMinionDataSO m ? m.minionName : "비어 있음")+(inventory.ActiveSummonSlot==i ? "(활성)" : "");
        Line(0,inventory==null ? "소환수 칸 준비 중" : Slot(0)+" · "+Slot(1));
        var dash=dodge!=null ? dodge.GetPlayerDashAttackMinion() : null;
        Line(1,"다음 대쉬 공격: "+(dash==null ? "없음" : dash.minionName+(dodge.CanDealPlayerDashAttack(dash) ? "" : "(판정 없음)")));
        var source=melee!=null ? melee.GetStandbyInfusionSource() : null;
        var active=source!=null ? source.standbyInfusions.Where(x=>x!=null && x.IsActive).Select(x=>x.DescribeShort()).ToArray() : new string[0];
        string last=melee!=null && melee.LastInfusionStatuses.Count>0 ? " · 마지막 "+string.Join(",",melee.LastInfusionStatuses.Select(MinionStandbyInfusion.StatusLabel)) : "";
        Line(2,"현현 효과: "+(active.Length>0 ? string.Join(", ",active) : "없음")+last);
    }
    private void Line(int n,string text){ if(summonLines[n].text!=text) summonLines[n].text=text; }
    // 옛 소환수 관리 창의 [활성 슬롯 전환]과 같은 SetActiveSummonSlot이다(OnMinionUpdated → 스킬 동기화만). Space 교대·스왑 공격 경로가 아니다.
    private void SwapActiveSlot()
    {
        var inventory=InventoryManager.Instance;
        bool two=inventory!=null && inventory.EquippedSummonCount==InventoryManager.SLOT_COUNT;
        if(two) inventory.SetActiveSummonSlot(1-inventory.ActiveSummonSlot);
        summonResult.text=two ? "활성 칸 "+(inventory.ActiveSummonSlot+1) : "2마리일 때만";
        RefreshSummons();
    }
    // 장비 패널(196×64): 지금 장비 y4 · 패시브 문구 y16 / [강화 −] · [→ 선택지](최대 3, 강화 카드 수) y32 / 결과 줄 y48. 장착은 F6이 한다(다른 장비는 그 장비를 골라 F6).
    // 강화 +는 강화 상점과 같은 UpgradeTo(연출 포함, 골드·상점당 1회 제한 없음), 강화 −는 이 장비를 선택지로 가진 첫 장비(성장 목록 순)를 Roll로 다시 장착한다.
    private void ToggleEquipment(Canvas canvas)
    {
        if(equipPanel!=null){ CloseEquipment(); return; }
        CloseStatus(); CloseItems(); CloseFoes(); CloseSummons(); tuning.Hide();
        equipPanel=WorkshopUI.Frame(canvas.transform,"Trial equipment",121,25,196,64).rectTransform; Block(equipPanel);
        giveResult.gameObject.SetActive(false);
        DrawEquipment("");
    }
    private void DrawEquipment(string result)
    {
        foreach(Transform child in equipPanel){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
        var manager=EquipmentInventoryManager.Instance;
        var weapon=manager!=null ? manager.Weapon : null;
        int level=manager!=null && manager.EquippedEquipment!=null ? manager.EquippedEquipment.enhanceLevel : 0;
        void Text(string id,int y,string text){ var line=WorkshopUI.Label(equipPanel,text,4,y,188,12,8); line.name=id; line.overflowMode=TextOverflowModes.Truncate; }
        Text("장비/지금",4,weapon==null ? "장비 없음" : Title(weapon)+" · 단계 "+level+" · 손 "+Hand(weapon));
        Text("장비/패시브",16,weapon==null ? "" : string.Join(" · ",(weapon.passives ?? new List<EquipmentPassive>()).Where(p=>p!=null).Select(p=>p.Describe(level))));
        var parent=Parent(weapon);
        WorkshopUI.Button(equipPanel,"강화 −",4,32,40,16,()=>{ manager.EquipEquipment(EquipmentInstance.Roll(parent)); DrawEquipment("강화 −: "+Title(parent)); },false,"강화 −").interactable=parent!=null;
        var options=weapon!=null ? (weapon.upgradeOptions ?? new EquipmentSO[0]).Where(o=>o!=null).Take(3).ToArray() : new EquipmentSO[0];
        for(int i=0;i<options.Length;i++)
        {
            var next=options[i];
            var button=WorkshopUI.Button(equipPanel,"→ "+Title(next),48+i*48,32,46,16,
                ()=>DrawEquipment(manager.UpgradeTo(next) ? "강화: "+Title(next)+" · 단계 "+next.upgradeStage : "강화할 수 없습니다"),false,"강화 +/"+ProjectParameterBindings.Reference(next));
            PixelText.Configure(button.GetComponentInChildren<TMP_Text>(),8);
            WorkshopTip.Clipped(button);   // 선택지 이름은 46px에 잘리므로 가리키면 전체 이름
        }
        Text("장비/결과",48,result);
    }
    // 바인딩 뒤의 성장 목록(DATA 변형 포함, 삭제 표시 제외)에서 이 장비를 강화 선택지로 가진 첫 장비.
    private static EquipmentSO Parent(EquipmentSO equipment)
    {
        var registry=equipment!=null && GameManager.Instance!=null && GameManager.Instance.dataManager!=null ? GameManager.Instance.dataManager.GET_GROWTH_REGISTRY() : null;
        return registry?.equipments.FirstOrDefault(p=>p!=null && p.upgradeOptions!=null && System.Array.IndexOf(p.upgradeOptions,equipment)>=0);
    }
    // 손 이름 = 구운 카탈로그의 손 AOC 제목(폴더 이름, 셋 모두 파일 이름이 ViperHand라). 없으면 기본(원래 손 모양).
    private static string Hand(EquipmentSO equipment)
    {
        var hand=equipment.handAnimationOverride;
        if(hand==null) return "기본";
        var row=System.Array.Find(WorkshopCatalog.Shared!=null ? WorkshopCatalog.Shared.assets : new WorkshopCatalog.AssetRef[0],a=>a!=null && a.asset==hand);
        return row!=null && !string.IsNullOrEmpty(row.title) ? row.title : hand.name;
    }
    private static string Title(EquipmentSO equipment)=>string.IsNullOrWhiteSpace(equipment.equipmentName) ? equipment.name : equipment.equipmentName;
    private void ToggleStatus(Canvas canvas)
    {
        if(statusPanel!=null){ CloseStatus(); return; }
        CloseItems(); CloseFoes(); CloseSummons(); CloseEquipment(); tuning.Hide(); giveResult.gameObject.SetActive(false);
        statusPanel=WorkshopUI.Frame(canvas.transform,"Trial status",369,25,196,104).rectTransform; Block(statusPanel);
        WorkshopUI.Choice(statusPanel,"대상",4,4,188,18,new[]{"가까운 적","모든 적","플레이어"},()=>target,i=>target=i);   // 버튼 이름 "대상/<라벨>"
        var kinds=new[]{(StatusType.Stun,"기절"),(StatusType.Freeze,"빙결"),(StatusType.Bleed,"출혈"),(StatusType.Poison,"중독"),(StatusType.BloodPop,"비폭"),(StatusType.Vulnerable,"취약")};
        for(int i=0;i<kinds.Length;i++)
        {
            var (type,label)=kinds[i];
            WorkshopUI.Button(statusPanel,label,4+i%3*64,26+i/3*20,60,18,()=>{
                var (hit,total)=ApplyStatus(type,target); statusResult.text=label+" → "+hit+"/"+total+" 걸림"; },false,"부여/"+label);
        }
        // 같은 대상의 상태이상과 내성을 모두 푼다(감속·보호막·슈퍼아머는 그대로).
        WorkshopUI.Button(statusPanel,"모두 풀기",4,68,188,18,()=>{
            int n=0; foreach(var s in Targets(target)) if(s!=null){ s.ClearStatusEffects(); n++; }
            statusResult.text="모두 풀기 → "+n+"명"; },false,"상태 모두 풀기");
        // ApplyStatus는 내성(기절 뒤 3초)·슈퍼아머·사망이면 조용히 돌아간다. 연달아 눌러 안 걸리는 것이 고장처럼 보이지 않게 숫자로 보인다.
        statusResult=WorkshopUI.Label(statusPanel,"",4,90,188,11,8);
    }
    // 제작판 릴리스에서도 컴파일된다.
    // 출혈은 실제 공격처럼 플레이어 공격력을 기억시킨다(CharacterHealth의 power 계산과 같다). 반환: 부여 뒤 실제로 그 상태인 대상 수 / 대상 수.
    internal static (int hit,int total) ApplyStatus(StatusType type,int target)
    {
        var player=GameManager.Instance!=null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if(player==null) return (0,0);
        float power=player.Stat!=null ? player.Stat.ATK*(1f+player.Stat.PHYS_AMP) : 0f;
        var targets=Targets(target);
        int hit=0;
        foreach(var status in targets)   // 순회 중 비폭 폭발이 목록을 바꿀 수 있어 복사본을 돈다
        {
            if(status==null) continue;
            status.ApplyStatus(type,power:power);
            if(status!=null && status.HasStatus(type)) hit++;
        }
        return (hit,targets.Length);
    }
    // 대상 0 가까운 적, 1 모든 적, 2 플레이어. 플레이어 상태는 자식 CharacterStatStuff에 있다.
    private static CharacterStatus[] Targets(int target)
    {
        var player=GameManager.Instance!=null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if(player==null) return new CharacterStatus[0];
        return target==2 ? new[]{player.GetComponentInChildren<CharacterStatus>()} :
            target==1 ? CharacterStatus.ActiveEnemies.ToArray() :
            CharacterStatus.ActiveEnemies.Where(s=>s!=null).OrderBy(s=>(s.transform.position-player.transform.position).sqrMagnitude).Take(1).ToArray();
    }
    private void Update()
    {
        DraftStore.Tick();
        var mouse=Mouse.current;
        if(mouse!=null){ if(mouse.leftButton.wasPressedThisFrame) dragging=Inside(); if(!mouse.leftButton.isPressed) dragging=false; }
        if(summonPanel!=null && Time.unscaledTime>=summonRefresh){ summonRefresh=Time.unscaledTime+.25f; RefreshSummons(); }
        // 입력 칸에 쓰는 동안 Player 맵 전체(WASD·Space 교대·Esc 옵션·Tab 지도·F 상호작용)를 끈다. 다시 켜면 Move의 initial state check가 누른 방향을 되살린다.
        bool typing=RoomWorkshopWindow.InputFocused();
        if(typing && muted==null)
        {
            var pc=GameManager.Instance!=null ? GameManager.Instance.PLAYERCONTROLLER : null;
            if(pc!=null && pc.TryGetComponent(out muted) && muted.inputIsActive) muted.DeactivateInput(); else muted=null;
        }
        else if(!typing) Unmute();
        var keys=Keyboard.current;
        if (keys==null) return;
        if (keys.f6Key.wasPressedThisFrame) WorkshopTrial.Open();
    }
    // 우리가 끈 PlayerInput만 다시 켠다(다른 소유자가 끈 입력은 건드리지 않는다). 장면 전환·시험 종료로 이 컴포넌트가 꺼질 때도 켠다.
    private void Unmute(){ if(muted!=null && muted.isActiveAndEnabled) muted.ActivateInput(); muted=null; }
    private void OnDisable()=>Unmute();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBlockers(){ blockers.Clear(); dragging=false; }
}
#endif
