#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static WorkshopStatusCheck;

// 제작실 아이템 화면 검사. 상태이상 검사(WorkshopStatusCheck) 다음에 같은 조건으로 부른다: 새 아이템·삭제 표시를 실제 DATA에 쓰므로
// 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// DraftStore·ProjectParameters·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopStatusCheck와 같다).
// 1~8은 목록·상세(5 효과 메뉴 분류·2열·설명 줄·스크롤·행동 칸, 5b 상태이상 지속 시간 규칙, 5c 계기: 능력치 버프 타이머, 5d 계기 효과, 5e 시간 규칙·행동 바꾸기·칸 경고, 5f 묶음 1 능력치, 5g 묶음 2~5, 7b 커서 높이, 8b 시작 아이템 해제·재지정), 9~14는 생성·이름(경고 있는 첫 F6은 경고만)·삭제·영구 삭제(최근 작업에서 빠짐)·복원·표 보기·크게 보기, 15는 시험 지급과 복귀, 16은 헤더 탭의 도메인 이동, 17은 뒤로가기·위치 표시다. 검사가 만든 새 아이템은 지우고 원본 삭제는 복원한다.
// 위치 표시는 논리 경로(CheckLocation)를 읽는다. 그려진 라벨은 탭이 여섯이면 숨고(켜진 탭 이름표가 위치), 넘침은 화면 묶음의 VerifyText가 본다.
// 모든 변경을 되돌리고 아이템 상세("Item detail")를 연 채로 끝난다.
public static class WorkshopItemCheck
{
    private const string Items="Assets/SOData/Items/";

    public static IEnumerator Run(Action<string> capture=null)
    {
        var cloth=Load("ClothArmor"); var whetstone=Load("Whetstone"); var charm=Load("HealingCharm");
        string clothId=Id(cloth);
        // 1. 처음 화면 → 게임 콘텐츠 → 아이템: 아이콘과 등급 색이 있는 행, 글리프·넘침
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Click("아이템"); yield return Frames();
        var rows=Rows();
        Require(rows.Length==Math.Min(10,AssetDatabase.FindAssets("t:ItemSO",new[]{"Assets/SOData/Items"}).Length) && rows.Length>=10,"first page lists ten item rows ("+rows.Length+")");
        foreach(var row in rows)
        {
            var item=Item(row.name.Substring("아이템/".Length));
            // FitPicture: "Icon"은 그림의 보이는 부분만 잘라 16px 칸 안에 두는 창, 그림은 그 안의 "Art". 아이콘을 비운 새 아이템(DATA icon "")은 칸이 없다.
            var icon=row.transform.Find("Icon") as RectTransform;
            Require((icon?.Find("Art") is Transform art && art.TryGetComponent(out Image picture) ? picture.sprite : null)==item.icon && (item.icon!=null || ProjectContentVariants.IsVariant(item)),"row "+item.name+" shows its icon");
            Require(icon==null || icon.rect.width<=16 && icon.rect.height<=16,"row "+item.name+" icon stays inside its 16px slot");
            Require(Close(row.transform.Find("Stripe").GetComponent<Image>().color,item.TierColor),"row "+item.name+" stripe is the tier color");
        }
        WorkshopStatusCheck.VerifyText("items");
        capture?.Invoke("1");
        // 2. 화면 필드 = SO 필드(세이브 옛 이름 제외)
        yield return Select(clothId);
        var expected=ProjectParameters.Fields(cloth).Select(f=>f.path).Where(p=>!p.StartsWith("formerAssetNames/",StringComparison.Ordinal)).ToHashSet();
        var shown=Detail().Cast<Transform>().Select(t=>t.name).Where(n=>expected.Contains(n) || n.Contains("/@")).ToHashSet();
        // 딸린 칸(26/12/09)은 앞 칸을 켰을 때만 보인다: 체력 기준(체력 조건), 단계별 배수(비례), 확률 개수 합산(확률 < 100%), 1개당 N 감소·N 최소(N > 1),
        // 연속 시간(연속 횟수 > 1), 지속 시간(방 동안 버프), 양(교대 대기 초기화), 켜지는 때(성장 목표 자신). 숨김 규칙은 5g와 카드 그리기가 맡는다.
        string[] dependentLeaves={"threshold","stepTable","chancePerCopy","nthPerCopy","nthMin","streakWindow","duration","amount","activation"};
        var hiddenFields=expected.Except(shown).ToArray();
        Require(hiddenFields.All(path=>path.Contains("/@") && dependentLeaves.Contains(path.Substring(path.LastIndexOf('/')+1))) && !shown.Except(expected).Any(),
            "item detail covers every ItemSO field; hidden: "+string.Join(",",hiddenFields)+" extra: "+string.Join(",",shown.Except(expected)));
        Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),"no missing field rows");
        WorkshopStatusCheck.VerifyText("item detail");
        capture?.Invoke("2");
        // 3. 등급 → 상점 미리보기 가격·목록 색, Ctrl+Z
        var startTier=cloth.tier;   // 기획 값(DATA)이 등급을 바꿨을 수 있어 시작 등급을 기억한다
        Click("tier/2"); yield return Frames();
        Click("미리보기/상점"); yield return Frames();
        Require(cloth.tier==ItemTier.Tier2,"tier choice edits the live item");
        string price=ItemTierRules.Price(ItemTier.Tier2)+" G";
        Require(Texts().Any(t=>t.text.Contains(price) && t.transform.IsChildOf(GameObject.Find("Aside").transform)),"shop preview shows the tier price ("+price+")");
        Require(Close(Rows().Single(r=>r.name=="아이템/"+clothId).transform.Find("Stripe").GetComponent<Image>().color,ItemTierRules.TierColor(ItemTier.Tier2)),"list stripe follows the tier");
        capture?.Invoke("3");
        yield return Press(Key.LeftCtrl,Key.Z);
        Require(cloth.tier==startTier,"Ctrl+Z restores the tier");
        // 더 되돌릴 것이 없으면 상태 줄이 알리고, 다시 실행이 되면 그 안내를 걷는다
        yield return Press(Key.LeftCtrl,Key.Z);
        Require(Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"Ctrl+Z with nothing left says so on the status line");
        yield return Press(Key.LeftCtrl,Key.Y);
        Require(cloth.tier==ItemTier.Tier2 && !Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"Ctrl+Y redoes the tier and takes the notice down");
        yield return Press(Key.LeftCtrl,Key.Z);
        // 4. 최대 보유 → 주머니 보유 개수 상한
        Click("미리보기/주머니"); yield return Frames();
        string Count()=>Child<Button>("보유 개수","값").GetComponentInChildren<TMP_Text>().text;
        // 상한을 넘겨 눌러 본다. 상한에서 [+]가 꺼지면 거기서 멈춘다(꺼진 버튼은 누르지 않는다)
        for(int i=0;i<cloth.MaxStack+2 && Child<Button>("보유 개수","+").IsInteractable();i++) Press(Child<Button>("보유 개수","+"));
        yield return Frames();
        int max=cloth.MaxStack;
        Require(Count()==max.ToString(),"pouch count stops at the max stack ("+Count()+")");
        Press(Child<Button>("maxStack","+"));
        Press(Child<Button>("보유 개수","+"));
        yield return Frames();
        Require(cloth.MaxStack==max+1 && Count()==(max+1).ToString(),"raising the max stack raises the pouch count limit");
        // 스테퍼 값 입력은 계산식이다(WorkshopMath)
        Press(Child<Button>("maxStack","값"));
        var typed=Child<TMP_InputField>("maxStack","값 입력");
        typed.text="2*3"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Require(cloth.MaxStack==6,"typing 2*3 in the max stack box writes 6 ("+cloth.MaxStack+")");
        capture?.Invoke("4");
        Click("변경 취소"); yield return Frames();
        Debug.Log("[Workshop items] PASS rows, field coverage, tier preview, undo and its nothing-left notice, pouch count limit, formula input");
        // 5. 효과 추가 · 순서 · 삭제 · 실행 취소 · 변경 취소
        string document=Draft(cloth).entry.Document;
        int before=cloth.effects.Count;
        Click("효과 추가"); yield return Frames();
        // 효과 메뉴(26/12/07 2열 타일): 상시·계기 효과·치명타·상태이상 머리줄 아래에 모든 종류가 한 칸씩 있다. 계기 효과는 행동마다 한 칸("계기: "를 뗀 이름)이다.
        // 칸은 두 열이고, 요약은 칸 대신 맨 아래 설명 줄("효과 설명")에 나와 마우스를 올리면 바뀐다.
        // 상자는 종류 수와 상관없이 화면(360) 안이고, 안쪽 목록이 스크롤되어 맨 아래 종류까지 닿는다. 글자는 잘리지 않는다(VerifyText).
        var actionKinds=RoomWorkshopWindow.ActionTypes(null);
        string MenuName(Type type)=>actionKinds.FirstOrDefault(x=>x.type==type).name ?? ItemAuthoring.EffectTypes.FirstOrDefault(t=>t.type==type).name;
        var menuKinds=ItemAuthoring.EffectTypes.Select(t=>MenuName(t.type)).ToArray();
        foreach(string kind in menuKinds.Concat(new[]{"능력치 보정","최대 대시 횟수 증가","상태이상 지속 시간 증가","치명타 초과분 변환","치명타 시 반응형 스택","반응형 상태이상 퍼뜨리기","터짐 치명타 허용","처치 시 상태이상 전이",
            "능력치 버프","피격 무효","투사체","보호막","회복"}).Distinct())
            Require(WorkshopStatusCheck.Find("효과 종류/"+kind)?.gameObject.activeInHierarchy==true,"the effect menu offers "+kind);
        Require(WorkshopStatusCheck.Find("효과 종류/계기 효과 추가")==null,"the old single trigger row is gone");
        foreach(string group in ItemAuthoring.Groups)
            Require(Texts().Any(t=>t.name=="효과 분류/"+group && t.text==group),"the effect menu has the group header "+group);
        var kinds=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("효과 종류/",StringComparison.Ordinal))
            .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).Select(b=>b.name.Substring("효과 종류/".Length)).ToArray();
        Require(kinds.Length==menuKinds.Length,"the effect menu has one tile per kind ("+kinds.Length+"/"+menuKinds.Length+")");
        // 지금 있는 모든 아이템(에셋·새 콘텐츠)이 쓰는 효과 종류가 메뉴에 있다: 어느 아이템이든 메뉴로 다시 만들 수 있다.
        var usedTypes=AssetDatabase.FindAssets("t:ItemSO").Select(g=>AssetDatabase.LoadAssetAtPath<ItemSO>(AssetDatabase.GUIDToAssetPath(g)))
            .Concat(ProjectContentVariants.Entries.Select(v=>v.source).OfType<ItemSO>())
            .Where(i=>i!=null && i.effects!=null).SelectMany(i=>i.effects).Where(x=>x!=null).Select(x=>x.GetType()).Distinct().ToArray();
        foreach(var type in usedTypes)
            Require(MenuName(type) is string used && kinds.Contains(used),"the effect menu can add "+type.Name+", which an existing item uses");
        // 두 열: 칸의 x는 두 가지뿐이다(분류마다 왼쪽 열에서 시작).
        var columns=kinds.Select(k=>Mathf.RoundToInt(((RectTransform)WorkshopStatusCheck.Find("효과 종류/"+k).transform).anchoredPosition.x)).Distinct().ToArray();
        Require(columns.Length==2,"the effect menu lays its kinds out in two columns ("+string.Join(",",columns)+")");
        // 설명 줄: 처음에는 안내 문구, 칸에 마우스를 올리면 그 종류의 한 줄 요약
        var helpLine=Texts().Single(t=>t.name=="효과 설명");
        Require(helpLine.text==RoomWorkshopWindow.EffectHelpIdle,"the effect menu help line starts with the hint ("+helpLine.text+")");
        WorkshopStatusCheck.Find("효과 종류/피격 무효").GetComponent<WorkshopHover>().enter(); yield return Frames();
        string blockBrief=ItemAuthoring.Brief(ItemAuthoring.EffectTypes.First(t=>t.type==typeof(ItemHitBlockEffect)).help);
        Require(helpLine.text==blockBrief,"hovering a kind shows its summary on the help line ("+helpLine.text+")");
        var kindBox=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Single(t=>t.name=="효과 종류" && t.gameObject.activeInHierarchy);
        Require(kindBox.anchoredPosition.y<=0 && -kindBox.anchoredPosition.y+kindBox.rect.height<=360,"the effect menu fits the 360px frame ("+(-kindBox.anchoredPosition.y)+"+"+kindBox.rect.height+")");
        var menuScroll=kindBox.GetComponentInChildren<ScrollRect>();
        Require(menuScroll!=null,"the effect menu lists its kinds in a scroll view");
        menuScroll.verticalNormalizedPosition=0f; yield return Frames();
        var lastKind=(RectTransform)WorkshopStatusCheck.Find("효과 종류/"+kinds.Last()).transform;
        Require(InsideView(lastKind,menuScroll.viewport),"scrolling the effect menu reaches its last kind ("+kinds.Last()+")");
        menuScroll.verticalNormalizedPosition=1f; yield return Frames();
        Require(InsideView((RectTransform)WorkshopStatusCheck.Find("효과 종류/"+kinds.First()).transform,menuScroll.viewport),"scrolling back shows the first kind");
        WorkshopStatusCheck.VerifyText("effect menu");
        capture?.Invoke("5-menu");
        // 행동 칸을 하나씩 누르면 그 행동의 카드가 바로 생긴다([행동 ▼] 줄 포함). 하나 볼 때마다 변경 취소로 되돌리고 메뉴를 다시 연다.
        foreach(var action in actionKinds)
        {
            Click("효과 종류/"+action.name); yield return Frames();
            var tileEffect=cloth.effects.LastOrDefault();
            Require(cloth.effects.Count==before+1 && tileEffect?.GetType()==action.type &&
                Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(t=>t.name=="행동/"+tileEffect.id && t.gameObject.activeInHierarchy),
                "the \""+action.name+"\" tile adds a "+action.type.Name+" card with an action row ("+tileEffect?.GetType().Name+")");
            Click("변경 취소"); yield return Frames();
            Require(cloth.effects.Count==before && !Draft(cloth).Dirty,"discarding drops the "+action.name+" card");
            Click("효과 추가"); yield return Frames();
        }
        Click("효과 종류/능력치 버프"); yield return Frames();   // 아래 순서·삭제 검사는 능력치 버프 카드로 한다
        var added=Draft(cloth).files.Where(p=>p.Key.StartsWith("LISTS/effects/",StringComparison.Ordinal) && p.Value.Contains("\"type\"")).ToArray();
        Require(added.Length==1 && Draft(cloth).files.Keys.Count(k=>k.StartsWith("LISTS/",StringComparison.Ordinal))==1,"adding an effect writes one LISTS draft file");
        string id=added[0].Key.Substring("LISTS/effects/".Length).Replace(".json","");
        Require(cloth.effects.Count==before+1 && Cards().Last()==id,"new effect card is last");
        Click("효과/"+id+"/위"); yield return Frames();
        Require(Cards()[Cards().Length-2]==id && cloth.effects[before-1].id==id,"moving up swaps the card order");
        capture?.Invoke("5");
        Click("효과/"+id+"/삭제"); yield return Frames();
        Require(!Cards().Contains(id),"removing deletes the card");
        yield return Press(Key.LeftCtrl,Key.Z);
        Require(Cards().Contains(id),"Ctrl+Z restores the card");
        Click("변경 취소"); yield return Frames();
        Require(!Draft(cloth).files.Keys.Any(k=>k.StartsWith("LISTS/",StringComparison.Ordinal)) && !Draft(cloth).Dirty && cloth.effects.Count==before,"discarding drops the LISTS drafts");
        Debug.Log("[Workshop items] PASS effect add, move, delete, undo and discard");
        // 5b. 상태이상 지속 시간 증가(CharacterStatus.ResolveDuration): 적에게 거는 것만 x(1+합), 경직·약점 노출·자초한 그로기 제외, 기절은 2초 상한
        float Dur(StatusType type,float duration,bool bypass,bool enemy,float bonus)=>CharacterStatus.ResolveDuration(type,duration,bypass,enemy,bonus);
        bool Same(float a,float b2)=>Mathf.Abs(a-b2)<.001f;
        Require(Same(Dur(StatusType.Bleed,5f,false,true,.5f),7.5f),"an enemy's 5s bleed with +50% lasts 7.5s ("+Dur(StatusType.Bleed,5f,false,true,.5f)+")");
        Require(Same(Dur(StatusType.Poison,0f,false,true,.5f),StatusRules.DefaultDuration(StatusType.Poison)*1.5f),"the default duration grows too");
        Require(Same(Dur(StatusType.Stun,1f,false,true,.5f),Mathf.Clamp(1.5f,StatusRules.STUN_MIN,StatusRules.STUN_MAX)) && Same(Dur(StatusType.Stun,1.5f,false,true,.5f),StatusRules.STUN_MAX),
            "stun grows but stops at the "+StatusRules.STUN_MAX+"s cap ("+Dur(StatusType.Stun,1.5f,false,true,.5f)+")");
        Require(Same(Dur(StatusType.Hitstun,.2f,false,true,.5f),.2f) && Same(Dur(StatusType.Exposed,3f,false,true,.5f),3f),"hitstun and exposed do not grow");
        Require(Same(Dur(StatusType.Stun,1f,false,false,.5f),1f) && Same(Dur(StatusType.Poison,5f,false,false,.5f),5f),"statuses on the player side do not grow");
        Require(Same(Dur(StatusType.Stun,4f,true,true,.5f),4f),"a self-inflicted groggy (bypassLimits) is untouched");
        Require(Same(Dur(StatusType.Freeze,2.5f,false,true,0f),2.5f),"without the item nothing changes");
        var durationEffect=new ItemStatusDurationEffect{bonus=.2f};
        Require(durationEffect.Describe(2)=="상태이상 지속 시간 +40%","two copies read +40% ("+durationEffect.Describe(2)+")");
        Debug.Log("[Workshop items] PASS effect menu scroll and status duration rule");
        // 5c. 계기: 능력치 버프(ItemTriggerBuffs): 다른 계기는 무시 → 계기로 켜짐(수치 x 개수, 시간은 그대로, 최대 체력은 막힘) → 다시 발동하면 시간만 갱신(중첩 없음)
        //     → 개수가 바뀌면 수치만 다시 → 시간이 다 되면 꺼짐 → 주머니에서 빠지면 꺼짐
        var dashBuff=new ItemTriggerBuffEffect{trigger=ItemBuffTrigger.Dash,duration=3f,statType=StatType.MoveSpeed,value=.1f,isPercent=true};
        var hpBuff=new ItemTriggerBuffEffect{trigger=ItemBuffTrigger.Dash,duration=3f,statType=StatType.Health,value=10f,isPercent=false};
        var timers=new ItemTriggerBuffs(); int applied=0, removed=0;
        var owned=new System.Collections.Generic.List<(ItemTriggerBuffEffect effect,int count)>{(dashBuff,2),(hpBuff,1)};
        timers.Fire(ItemBuffTrigger.Hurt,owned,_=>applied++);
        Require(timers.Active.Count==0 && applied==0,"another trigger does not start the dash buff");
        timers.Fire(ItemBuffTrigger.Dash,owned,_=>applied++);
        var dashOn=timers.Find(dashBuff);
        Require(dashOn!=null && dashOn.count==2 && Same(dashOn.remaining,3f) && Same(dashBuff.Amount(dashOn.count),.2f) && timers.Find(hpBuff)==null && applied==1,
            "a dash starts the buff: value x2 copies, duration unchanged, max HP is blocked");
        timers.Tick(2f,_=>removed++);
        timers.Fire(ItemBuffTrigger.Dash,owned,_=>applied++);
        Require(timers.Active.Count==1 && Same(timers.Find(dashBuff).remaining,3f) && removed==0,"firing again only resets the time (no stacking)");
        owned[0]=(dashBuff,3); timers.Retain(owned,_=>applied++,_=>removed++);
        Require(timers.Find(dashBuff)?.count==3 && Same(timers.Find(dashBuff).remaining,3f),"a third copy raises the value and keeps the time");
        timers.Tick(3.01f,_=>removed++);
        Require(timers.Active.Count==0 && removed==1,"the buff ends when its time runs out");
        timers.Fire(ItemBuffTrigger.Dash,owned,_=>applied++);
        timers.Retain(new System.Collections.Generic.List<(ItemTriggerBuffEffect effect,int count)>(),_=>applied++,_=>removed++);
        Require(timers.Active.Count==0 && removed==2,"taking the item out of the pouch ends the buff");
        Require(dashBuff.Describe(2)=="대시 후 3초 동안 이동 속도 +20%","two copies read '대시 후 3초 동안 이동 속도 +20%' ("+dashBuff.Describe(2)+")");
        Require(ItemAuthoring.TriggerStatReason(StatType.Health,false)!=null && ItemAuthoring.TriggerStatReason(StatType.MoveSpeed,true)==null,"the stat picker blocks max HP but not move speed");
        Debug.Log("[Workshop items] PASS trigger buff timers");
        // 5d. 발동 효과(26/12/05): 피격 무효는 상태이상 피해(디버프 갈래)에 쓰지 않고, 아이템 피해는 치명타가 없으며, 투사체 피해 = 공격력 x 비율 x 개수
        var enemyHit=new DamageInfo(10f,DamageType.Physical,null,category:DamageCategory.EnemyMinion);
        var poisonTick=new DamageInfo(3f,DamageType.Poison,null,1f,"중독",category:DamageCategory.Debuff);
        var trapHit=new DamageInfo(5f,DamageType.Fixed,null,category:DamageCategory.Trap);
        Require(CharacterHealth.ConsumesHitBlock(enemyHit) && CharacterHealth.ConsumesHitBlock(trapHit) && !CharacterHealth.ConsumesHitBlock(poisonTick),"hit block covers enemy and trap hits but not status ticks");
        Require(!DamageRules.CanCrit(new DamageInfo(10f,DamageType.Physical,null,category:DamageCategory.Item)),"item damage cannot crit");
        var blade=new ItemProjectileEffect{trigger=ItemBuffTrigger.Dash,attackRatio=.25f,pierce=true};
        Require(Same(blade.Damage(100f,1),25f) && Same(blade.Damage(100f,3),75f),"projectile damage is attack x 25% per copy (3 copies = 75%)");
        Require(blade.Describe(3)=="대시할 때 진행 방향으로 투사체 1발 (공격력 75%, 관통)","projectile text ("+blade.Describe(3)+")");
        var blockEffect=new ItemHitBlockEffect();
        Require(blockEffect.trigger==ItemBuffTrigger.RoomEnter && blockEffect.Describe(1)=="방에 들어갈 때마다 다음 피격 1회 무효","hit block starts on room entry ("+blockEffect.Describe(1)+")");
        Require(ItemProjectile.DefaultSprite!=null,"the projectile has a placeholder picture");
        Debug.Log("[Workshop items] PASS proc effects: hit block rule, item damage, projectile damage");
        // 5f. 아이템 목록 묶음 1(26/12/09): 새 능력치 10종(비율 전용), 교대 가속 임시 공식, 소환수·교대·받는 피해 배율, 평타 흡혈, 받는 보호막, 바람 칼날
        var bundleStats=new[]{StatType.SwapHaste,StatType.SwapDamage,StatType.MinionDamage,StatType.MinionBasicDamage,StatType.MinionDashDamage,
            StatType.DamageTaken,StatType.BasicLifesteal,StatType.ShieldGain,StatType.BladeDamage,StatType.BladeRange};
        Require(bundleStats.All(s=>ItemAuthoring.PercentOnlyStats.Contains(s) && ItemAuthoring.StatReason(s,false)!=null && ItemAuthoring.StatReason(s,true)==null && ItemAuthoring.TriggerStatReason(s,true)==null),
            "the ten new stats are percent only and can be timed buffs");
        string hasteText=new ItemStatEffect{statType=StatType.SwapHaste,value=.5f,isPercent=true}.Describe(2), takenText=new ItemStatEffect{statType=StatType.DamageTaken,value=-.1f,isPercent=true}.Describe(1);
        Require(hasteText=="교대 가속 +100%" && takenText=="받는 피해 -10%","new stat texts ("+hasteText+" / "+takenText+")");
        var hasteD=PlayerSkillController.SwapHasteMode.Diminishing; var hasteL=PlayerSkillController.SwapHasteMode.Linear; var hasteOff=PlayerSkillController.SwapHasteMode.Off;
        float Swap(PlayerSkillController.SwapHasteMode mode,float up,float down)=>PlayerSkillController.SwapCooldownWith(15f,5f,mode,up,down);
        Require(Same(Swap(hasteD,0f,0f),15f) && Same(Swap(hasteD,.5f,0f),10f) && Same(Swap(hasteD,1f,0f),7.5f) && Same(Swap(hasteD,.5f,.2f),12f) && Same(Swap(hasteD,3f,0f),5f),
            "diminishing swap haste: 15 x (1 + down) / (1 + up), floor 5");
        Require(Same(Swap(hasteL,.5f,0f),7.5f) && Same(Swap(hasteL,.5f,.2f),10.5f) && Same(Swap(hasteL,1f,0f),5f) && Same(Swap(hasteOff,2f,0f),15f),"linear and off swap haste");
        var hasteSplit=new StatModifierRegistry(); object hasteUpSource=new object(), hasteDownSource=new object();
        hasteSplit.AddPercent(hasteUpSource,StatType.SwapHaste,.5f); hasteSplit.AddPercent(hasteDownSource,StatType.SwapHaste,-.2f); hasteSplit.AddPercent(null,StatType.SwapHaste,.1f);
        hasteSplit.PercentSplit(StatType.SwapHaste,out float hasteUp,out float hasteDown);
        Require(Same(hasteUp,.6f) && Same(hasteDown,.2f),"swap haste reads raising and lowering sums apart ("+hasteUp+" / "+hasteDown+")");
        int hasteKnob=Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key=="swapHasteMode");
        Require(hasteKnob>=0 && ProjectPlayerTuning.Knobs[hasteKnob].file=="summons.json" && ProjectPlayerTuning.Field(hasteKnob)!=null,"player rules have the swap haste mode choice");
        var bundleHost=new GameObject("Bundle1 stat probe"); bundleHost.SetActive(false);
        var bundleCasterHost=new GameObject("Bundle1 caster probe"); bundleCasterHost.SetActive(false);
        try
        {
            var probe=bundleHost.AddComponent<CharacterStat>(); var probeCaster=bundleCasterHost.AddComponent<MinionSkillCaster>();
            probe.Mods.AddPercent(null,StatType.MinionDamage,.1f); probe.Mods.AddPercent(null,StatType.MinionDashDamage,.2f); probe.Mods.AddPercent(null,StatType.SwapDamage,.5f);
            probe.Mods.AddPercent(null,StatType.MinionBasicDamage,1f); probe.Mods.AddPercent(null,StatType.DamageTaken,-.25f); probe.Mods.AddPercent(null,StatType.BasicLifesteal,.03f);
            probe.Mods.AddPercent(null,StatType.ShieldGain,.5f); probe.Mods.AddPercent(null,StatType.BladeDamage,.5f); probe.Mods.AddPercent(null,StatType.BladeRange,.2f);
            float Outgoing(DamageCategory category,bool minion,bool entry)
            {
                var info=new DamageInfo(100f,DamageType.Physical,null,category:category);
                if(minion) info.minionSource=probeCaster;
                info.triggersReaction=entry;
                ItemCombatStats.ApplyOutgoing(probe,ref info);
                return info.amount;
            }
            float Incoming(DamageCategory category)
            {
                var info=new DamageInfo(100f,DamageType.Physical,null,category:category);
                ItemCombatStats.ApplyIncoming(probe,ref info);
                return info.amount;
            }
            Require(Same(Outgoing(DamageCategory.DashAttack,false,true),165f),"entry strike: minion +10% x swap +50%");
            Require(Same(Outgoing(DamageCategory.DashAttack,true,false),132f) && Same(Outgoing(DamageCategory.BasicAttack,true,false),220f) && Same(Outgoing(DamageCategory.Skill,true,false),110f),
                "minion dash x1.1 x1.2, minion basic x1.1 x2, minion skill x1.1 (swap damage only on the entry strike)");
            Require(Same(Outgoing(DamageCategory.BasicAttack,false,false),100f) && Same(Outgoing(DamageCategory.Debuff,false,false),100f) && Same(Outgoing(DamageCategory.Item,false,false),100f),
                "player hits, bursts and item damage get no minion or swap bonus");
            Require(Same(Incoming(DamageCategory.EnemyMinion),75f) && Same(Incoming(DamageCategory.Trap),75f) && Same(Incoming(DamageCategory.EnemyDebuff),100f) && Same(Incoming(DamageCategory.Debuff),100f),
                "damage taken -25% on direct hits, not on status ticks");
            var playerBasic=new DamageInfo(10f,DamageType.Physical,bundleHost,category:DamageCategory.BasicAttack);
            var minionBasic=playerBasic; minionBasic.minionSource=probeCaster;
            Require(ItemCombatStats.IsPlayerBasicAttack(playerBasic,bundleHost) && !ItemCombatStats.IsPlayerBasicAttack(minionBasic,bundleHost) && Same(ItemCombatStats.LifestealOf(probe,50f),1.5f),
                "lifesteal 3% of dealt damage, player basic attacks only");
            var probeStatus=bundleHost.AddComponent<CharacterStatus>();
            typeof(CharacterStatus).GetField("_stat",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(probeStatus,probe);
            float enemyShield=probeStatus.ShieldGained(10f);
            typeof(CharacterStat).GetField("_isPlayer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(probe,true);
            Require(Same(enemyShield,10f) && Same(probeStatus.ShieldGained(10f),15f),"shield gain +50% on the player only");
            Require(Same(probe.BLADE_DAMAGE_MULT,1.5f) && Same(probe.BLADE_RANGE_MULT,1.2f) && !new ItemProjectileEffect().windBlade,"wind blade damage and range multipliers, off by default");
        }
        finally { Object.DestroyImmediate(bundleHost); Object.DestroyImmediate(bundleCasterHost); }
        var windBladeItem=Item("1308baa42dae4221a7becb210bd50cc6");
        Require(windBladeItem.effects.OfType<ItemProjectileEffect>().Count()==1 && windBladeItem.effects.OfType<ItemProjectileEffect>().All(e=>e.windBlade),"the Wind Blade item counts as a wind blade");
        Debug.Log("[Workshop items] PASS bundle 1 stats: swap haste, minion and swap damage, damage taken, lifesteal, shield gain, wind blade");
        // 5g. 아이템 목록 묶음 2~5(26/12/09): 조건·비례, 발동 조건·새 행동·다음 공격 강화, 성장 목표, 목숨·죽음 유예·대시 규칙·교대 충전·함께 못 갖는 묶음
        Require(ItemStatGate.Met(ItemStatCondition.HealthBelow,.5f,.4f,false,false) && !ItemStatGate.Met(ItemStatCondition.HealthBelow,.5f,.6f,false,false) &&
            ItemStatGate.Met(ItemStatCondition.HealthExactly,.5f,.504f,false,false) && !ItemStatGate.Met(ItemStatCondition.HealthExactly,.5f,.51f,false,false) &&
            ItemStatGate.Met(ItemStatCondition.SwapCooldown,0f,1f,true,false) && ItemStatGate.Met(ItemStatCondition.InCombat,0f,1f,false,true),"stat conditions");
        Require(Same(ItemStatGate.Factor(ItemStatScaling.BossKills,"0, 1, 2, 4",2),2f) && Same(ItemStatGate.Factor(ItemStatScaling.BossKills,"0, 1, 2, 4",9),4f) &&
            Same(ItemStatGate.Factor(ItemStatScaling.BossKills,"",3),3f) && Same(ItemStatGate.Factor(ItemStatScaling.BossKills,"a",3),0f),"scaling factor and step table");
        var lowHp=new ItemStatEffect{statType=StatType.Attack,value=.1f,isPercent=true,condition=ItemStatCondition.HealthBelow,threshold=.5f};
        Require(lowHp.Describe(1)=="체력 50% 미만일 때 공격 +10%" && Same(ItemPouch.DynamicFactor(lowHp,2,.4f,false,false,_=>0),2f) && Same(ItemPouch.DynamicFactor(lowHp,2,.6f,false,false,_=>0),0f),"conditional stat");
        Require(new ItemStatEffect{statType=StatType.Health,value=10f,condition=ItemStatCondition.HealthBelow}.IgnoredByGame,"health condition + max HP is ignored");
        var allStats=new ItemAllStatsEffect{value=.05f,critChance=2f,critDamage=10f,condition=ItemStatCondition.InCombat};
        Require(allStats.Describe(1)=="전투 중 모든 기본 능력치 +5%, 치명타 확률 +2%p, 치명타 피해 +10%p","all stats text ("+allStats.Describe(1)+")");
        var evolvesFrom=new System.Collections.Generic.Dictionary<MainMinionDataSO,MainMinionDataSO>();
        var registry=CurrentRegistryForCheck();
        if(registry!=null)
        {
            ItemPouch.BuildEvolvesFrom(registry.minionDatas,evolvesFrom);
            var hero=registry.minionDatas.OfType<MainMinionDataSO>().FirstOrDefault(m=>m.minionName=="용사");
            var fighter=registry.minionDatas.OfType<MainMinionDataSO>().FirstOrDefault(m=>m.minionName=="전사");
            Require(hero==null || ItemPouch.EvolutionStage(hero,evolvesFrom)==2,"hero is evolution stage 2");
            Require(fighter==null || ItemPouch.EvolutionStage(fighter,evolvesFrom)==0,"fighter is evolution stage 0");
        }
        var gateClock=new ItemTriggerClock(); var gates=new ItemProcGates(gateClock); float roll=0f; gates.Roll=()=>roll;
        var nthBlade=new ItemProjectileEffect{trigger=ItemBuffTrigger.BasicAttackHit,everyNth=10,nthPerCopy=1,windBlade=true};
        int nthFired=0; for(int i=0;i<20;i++) if(gates.Pass(nthBlade,"n",1,true)) nthFired++;
        Require(nthBlade.NthFor(5)==6 && nthFired==2 && nthBlade.ActionCount(5)==1,"N-th: 10 then 6 at 5 copies, action stays one copy");
        var chanceBlade=new ItemProjectileEffect{trigger=ItemBuffTrigger.BasicAttackHit,chance=.15f,cooldown=.5f};
        roll=.5f; bool missed=gates.Pass(chanceBlade,"c",1,true); roll=.1f; bool hitNow=gates.Pass(chanceBlade,"c",1,true), cooling=gates.Pass(chanceBlade,"c",1,true);
        Require(!missed && hitNow && !cooling,"a failed chance keeps the cooldown free");
        var streak=new ItemHealProcEffect{trigger=ItemBuffTrigger.Kill,streakCount=3,streakWindow=3f};
        bool k1=gates.Pass(streak,"s",1,true); gateClock.Tick(1f); bool k2=gates.Pass(streak,"s",1,true); gateClock.Tick(2.5f); bool k3=gates.Pass(streak,"s",1,true); gateClock.Tick(.2f); bool k4=gates.Pass(streak,"s",1,true);
        Require(!k1 && !k2 && !k3 && k4 && !gates.Pass(streak,"s",1,true),"streak: three within three seconds, then starts over");
        var pickA=new ItemTriggerBuffEffect{trigger=ItemBuffTrigger.RoomEnter,choiceGroup=1,untilRoomExit=true}; var pickB=new ItemShieldProcEffect{trigger=ItemBuffTrigger.RoomEnter,choiceGroup=1};
        var losers=new System.Collections.Generic.HashSet<ItemProcEffect>(); roll=.7f;
        gates.Pick(ItemBuffTrigger.RoomEnter,new System.Collections.Generic.List<(ItemProcEffect,string)>{(pickA,"i"),(pickB,"i")},losers);
        Require(losers.Count==1 && losers.Contains(pickA),"choice keeps one of the group");
        Require(new ItemProjectileEffect{trigger=ItemBuffTrigger.BasicAttackHit,chance=.15f,cooldown=.5f}.Describe(1)=="기본 공격이 적중할 때 바라보는 방향으로 투사체 1발 (공격력 25%, 관통) (재사용 대기 0.5초, 15% 확률)","gate note text");
        object empowerSource=new object(), swingA=new object(), swingB=new object();
        ItemCombatStats.Arm(empowerSource,ItemEmpowerTarget.PlayerBasic,.4f,1,0f,0f);
        Require(Same(ItemCombatStats.ConsumeEmpower(ItemEmpowerTarget.PlayerBasic,swingA,1f),.4f) && Same(ItemCombatStats.ConsumeEmpower(ItemEmpowerTarget.PlayerBasic,swingA,1f),.4f) &&
            Same(ItemCombatStats.ConsumeEmpower(ItemEmpowerTarget.PlayerBasic,swingB,1f),0f),"empower: one swing is one use");
        Require(new ItemSwapCooldownCutEffect().Describe(1)=="교대 일격으로 적을 처치할 때 남은 교대 대기 5% 감소" && new ItemDashGaugeEffect{trigger=ItemBuffTrigger.Kill,amount=.1f}.Describe(3)=="적을 처치할 때 대시 충전 게이지 30%","new action texts");
        var goalHost=new GameObject("Bundle check goalPouch"); goalHost.SetActive(false);
        var goalItem=ScriptableObject.CreateInstance<ItemSO>(); goalItem.name="Bundle check goal item"; goalItem.maxStack=1;
        var catItem=ScriptableObject.CreateInstance<ItemSO>(); catItem.name="Bundle check cat"; catItem.exclusiveGroup="부활";
        var endItem=ScriptableObject.CreateInstance<ItemSO>(); endItem.name="Bundle check end"; endItem.exclusiveGroup="부활";
        var goalRegistry=ScriptableObject.CreateInstance<GrowthRegistrySO>();
        var previousPouch=ItemPouch.Instance;
        try
        {
            var goal=new ItemGrowthGoalEffect{goal=ItemGoalKind.DamageTaken,target=600f,id="g"};
            var afterGoal=new ItemStatEffect{statType=StatType.Defense,value=2f,activation=ItemActivation.AfterGoal,id="d"};
            goalItem.effects=new System.Collections.Generic.List<ItemEffect>{goal,afterGoal}; goalRegistry.items.Add(goalItem);
            var goalPouch=goalHost.AddComponent<ItemPouch>();
            Require(goalPouch.TryAdd(goalItem) && goalPouch.TryAdd(catItem) && !goalPouch.CanAdd(endItem),"items in the same exclusive group cannot be held together");
            ItemPouch.Instance=goalPouch;
            ItemGrowthGoalEffect.ProgressOf=e=>ItemPouch.Instance!=null ? ItemPouch.Instance.GoalProgress(e) : null;
            typeof(ItemPouch).GetMethod("CollectGoals",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(goalPouch,null);
            goalPouch.AddGoalProgress(ItemGoalKind.DamageTaken,240f); goalPouch.AddGoalProgress(ItemGoalKind.ShieldAbsorbed,500f);
            Require(goal.Describe(1)=="피해를 600 받으면 효과가 켜짐 (240/600)" && !goalPouch.IsActive(goalItem,afterGoal),"goal progress and the effect waits");
            var saved=new SaveData(); goalPouch.SaveToData(saved);
            goalPouch.AddGoalProgress(ItemGoalKind.DamageTaken,999f);
            Require(goalPouch.IsActive(goalItem,afterGoal) && goal.Describe(1).EndsWith("(달성)"),"reaching the goal turns the effect on");
            goalPouch.LoadFromData(saved,goalRegistry);
            Require(goal.Describe(1)=="피해를 600 받으면 효과가 켜짐 (240/600)","goal progress is saved");
            goalPouch.LoadFromData(JsonUtility.FromJson<SaveData>("{\"pouchItemNames\":[\""+goalItem.name+"\"]}"),goalRegistry);
            Require(goal.Describe(1)=="피해를 600 받으면 효과가 켜짐 (0/600)" && goalPouch.LivesLost==0,"an old save starts goals and lives at zero");
        }
        finally
        {
            // 시험 주머니가 Refresh 로 실제 플레이어에 붙었으면 떼고, 원래 주머니가 다시 건다.
            var testPouch=goalHost.GetComponent<ItemPouch>();
            if(testPouch!=null) typeof(ItemPouch).GetMethod("UnbindPlayer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(testPouch,null);
            ItemPouch.Instance=previousPouch; if(previousPouch!=null) previousPouch.Refresh();
            ItemGrowthGoalEffect.ProgressOf=e=>ItemPouch.Instance!=null ? ItemPouch.Instance.GoalProgress(e) : null;
            Object.DestroyImmediate(goalHost); Object.DestroyImmediate(goalItem); Object.DestroyImmediate(catItem); Object.DestroyImmediate(endItem); Object.DestroyImmediate(goalRegistry);
        }
        var livesHost=new GameObject("Bundle check lives"); livesHost.SetActive(false);
        var livesPlayer=new GameObject("Bundle check player"); livesPlayer.SetActive(false);
        try
        {
            const System.Reflection.BindingFlags Any=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            var livesPouch=livesHost.AddComponent<ItemPouch>();
            var livesStat=livesPlayer.AddComponent<CharacterStat>(); var livesHealth=livesPlayer.AddComponent<CharacterHealth>();
            var livesStatus=livesPlayer.GetComponent<CharacterStatus>() ?? livesPlayer.AddComponent<CharacterStatus>();
            foreach(var f in typeof(CharacterHealth).GetFields(Any)){ if(f.FieldType==typeof(CharacterStat)) f.SetValue(livesHealth,livesStat); if(f.FieldType==typeof(CharacterStatus)) f.SetValue(livesHealth,livesStatus); }
            typeof(CharacterStatus).GetField("_stat",Any).SetValue(livesStatus,livesStat);
            typeof(CharacterStat).GetProperty("Health").SetValue(livesStat,livesHealth); typeof(CharacterStat).GetProperty("Status").SetValue(livesStat,livesStatus);
            typeof(CharacterStat).GetField("baseMaxHP",Any).SetValue(livesStat,90f); typeof(CharacterStat).GetField("_isPlayer",Any).SetValue(livesStat,true);
            typeof(CharacterHealth).GetField("curHP",Any).SetValue(livesHealth,50f);
            livesStatus.SetShield(new object(),20f); livesHealth.SetHitBlocks(3);
            typeof(ItemPouch).GetField("_boundStat",Any).SetValue(livesPouch,livesStat);
            ((System.Collections.IList)typeof(ItemPouch).GetField("_lives",Any).GetValue(livesPouch)).Add((new ItemLivesEffect{lives=3,grace=0f},1));
            typeof(ItemPouch).GetMethod("BindHealth",Any).Invoke(livesPouch,new object[]{livesHealth});
            Require(Same(livesHealth.CurHP,90f) && Same(livesStatus.TotalShield,0f) && livesHealth.HitBlocks==1,"lives mode: full bar, no shield, one hit block");
            livesHealth.SetHitBlocks(0);
            livesHealth.TakeDamage(new DamageInfo(5f,DamageType.Poison,null,category:DamageCategory.EnemyDebuff));
            Require(livesPouch.LivesLeft==3 && Same(livesHealth.CurHP,90f),"a small tick does nothing");
            livesHealth.TakeDamage(new DamageInfo(1f,DamageType.Physical,null,category:DamageCategory.EnemyMinion));
            Require(livesPouch.LivesLeft==2 && Same(livesHealth.CurHP,60f),"a hit costs one life and one bar segment");
            livesHealth.TakeDamage(new DamageInfo(20f,DamageType.Poison,null,category:DamageCategory.EnemyDebuff));
            Require(livesPouch.LivesLeft==1 && !livesHealth.IsDead,"a big tick costs a life");
            typeof(ItemPouch).GetMethod("BindHealth",Any).Invoke(livesPouch,new object[]{null});
            ((System.Collections.IList)typeof(ItemPouch).GetField("_lives",Any).GetValue(livesPouch)).Clear();
            Require(!livesStatus.ShieldsBlocked && livesHealth.HitBlockCap==int.MaxValue,"leaving lives mode lifts the limits");
            ((System.Collections.IList)typeof(ItemPouch).GetField("_reprieves",Any).GetValue(livesPouch)).Add((new ItemReprieveEffect(),1));
            typeof(ItemPouch).GetMethod("BindHealth",Any).Invoke(livesPouch,new object[]{livesHealth});
            typeof(CharacterHealth).GetField("curHP",Any).SetValue(livesHealth,10f);
            livesHealth.TakeDamage(new DamageInfo(50f,DamageType.Fixed,null,category:DamageCategory.EnemyMinion));
            var reprieveSource=typeof(ItemPouch).GetField("_reprieveSource",Any).GetValue(livesPouch);
            Require(!livesHealth.IsDead && Same(livesHealth.CurHP,1f) && Same(livesStatus.ShieldOf(reprieveSource),100f) && livesPouch.ReprieveActive,"a lethal hit starts the reprieve");
            livesHealth.TakeDamage(new DamageInfo(30f,DamageType.Fixed,null,category:DamageCategory.EnemyMinion));
            Require(Same(livesStatus.ShieldOf(reprieveSource),70f) && Same(livesHealth.CurHP,1f),"reprieve livesHealth takes the hits");
            typeof(ItemPouch).GetMethod("TickReprieve",Any).Invoke(livesPouch,null);
            // 살아 있는 적이 없으면 4%로 살아나고, 있으면(이 장면에 적이 남아 있으면) 유예가 이어진다.
            if(CharacterStatus.ActiveEnemies.Count==0) Require(!livesPouch.ReprieveActive && Same(livesHealth.CurHP,90f*.04f),"no enemies left: revive at 4% max HP ("+livesHealth.CurHP+")");
            else Require(livesPouch.ReprieveActive && Same(livesHealth.CurHP,1f),"enemies left: the reprieve goes on");
            typeof(ItemPouch).GetMethod("BindHealth",Any).Invoke(livesPouch,new object[]{null});
        }
        finally { Object.DestroyImmediate(livesHost); Object.DestroyImmediate(livesPlayer); ItemLivesEffect.RemainingLives=()=>ItemPouch.Instance!=null && ItemPouch.Instance.LivesMode ? ItemPouch.Instance.LivesLeft : (int?)null; }
        var dashRule=new ItemDashRuleEffect{interval=.6f,intervalPerCopy=.1f};
        Require(Same(dashRule.IntervalFor(1),.6f) && Same(dashRule.IntervalFor(4),.3f) && Same(dashRule.IntervalFor(9),.1f) && dashRule.Describe(1).EndsWith("대시 무적 없음"),"dash rule interval and no invulnerability");
        var swapCharge=new ItemSwapChargeEffect{perSecond=.05f,max=1f};
        Require(Same(swapCharge.Bonus(4f,1),.2f) && Same(swapCharge.Bonus(5f,4),1f) && Same(swapCharge.Bonus(30f,1),1f),"swap charge: 5% a second, four copies full in five seconds");
        Debug.Log("[Workshop items] PASS bundles 2-5: conditions, scaling, gates, empower, goals, lives, reprieve, dash rule, swap charge, exclusive groups");
        // 5e. 계기 효과(26/12/06): 시간 규칙(재사용 대기·N초마다·막고 나서 다시 채움), 옛 효과를 옮긴 원본 두 개,
        //     카드의 [행동 ▼](새 원소는 id 그대로 종류만, 원본 원소는 삭제 표시 + 같은 자리 새 원소, 기본값은 옮기지 않음), 칸 아래 경고
        var clock=new ItemTriggerClock();
        Require(clock.TryUse("a",2f) && !clock.TryUse("a",2f),"a cooldown ignores the same trigger at once");
        clock.Tick(2.1f);
        Require(clock.TryUse("a",2f),"the cooldown ends after its time");
        var every=new ItemTriggerClock(); int fired=0;
        for(int i=0;i<100;i++){ every.Tick(.1f); if(every.Due("p",3f)) fired++; }
        Require(fired==3,"N seconds: first after the interval, then every interval ("+fired+" in 10s at 3s)");
        var lag=new ItemTriggerClock(); lag.Due("q",3f); lag.Tick(10f);
        Require(lag.Due("q",3f) && !lag.Due("q",3f),"a long gap fires once, not in a burst");
        var refill=new ItemTriggerClock();
        Require(!refill.Refill("h",45f,true,44f) && refill.Refill("h",45f,true,1f) && !refill.Refill("h",45f,false,99f),"the hit block refills 45s after it is missing and resets when full");
        Require(new ItemHitBlockEffect{trigger=ItemBuffTrigger.Periodic,cooldown=45f}.Describe(1)=="45초마다 다음 피격 1회 무효","periodic hit block text");
        Require(new ItemHitBlockEffect{rechargeAfterBlock=45f}.Describe(1)=="방에 들어갈 때마다 다음 피격 1회 무효, 막은 뒤 45초가 지나면 다시 채움","refill hit block text");
        var shieldItem=Load("PortableShield");
        // 옛 효과를 옮긴 것은 에셋 파일(옛 효과 id 그대로)로 본다. 실행 중 아이템에는 기획 DATA가 얹혀 효과를 바꿀 수 있다
        // (26/12/07 기획이 휴대 방패의 보호막을 새 id 효과로 바꿨다). 실행 중에는 종류와 계기만 본다.
        string shieldFile=File.ReadAllText(AssetDatabase.GetAssetPath(shieldItem)), charmFile=File.ReadAllText(AssetDatabase.GetAssetPath(charm));
        Require(shieldFile.Contains("class: ItemShieldProcEffect") && shieldFile.Contains("id: 69794bb2a6cd") && shieldFile.Contains("trigger: 7") && shieldFile.Contains("amount: 6"),
            "the portable shield asset is room entry + shield 6 with its old effect id");
        Require(charmFile.Contains("class: ItemHealProcEffect") && charmFile.Contains("id: a6473175d85f") && charmFile.Contains("trigger: 9"),
            "the healing charm asset is room clear + heal with its old effect id");
        Require(shieldItem.effects.OfType<ItemShieldProcEffect>().Any(e=>e.trigger==ItemBuffTrigger.RoomEnter),"the live portable shield shields on room entry");
        Require(charm.effects.Count==1 && charm.effects[0] is ItemHealProcEffect movedHeal && movedHeal.id=="a6473175d85f" && movedHeal.trigger==ItemBuffTrigger.RoomClear,
            "the live healing charm keeps its original heal effect (the action swap below needs an original element)");
        foreach(var variant in ProjectContentVariants.Entries.Select(v=>v.source).OfType<ItemSO>().Where(v=>v.DisplayName is "반격태세" or "잔상" or "기습타격"))
            Require(!variant.effects.Any(e=>e is ItemShieldProcEffect),variant.DisplayName+" (a portable shield copy) keeps its shield removed by the same id");
        yield return Select(Id(cloth));
        int clothCount=cloth.effects.Count;
        Click("효과 추가"); yield return Frames();
        Click("효과 종류/능력치 버프"); yield return Frames();
        var proc=cloth.effects.Last();
        string procId=proc.id, procPath=ItemAuthoring.EffectPath(proc);
        Require(cloth.effects.Count==clothCount+1 && proc is ItemTriggerBuffEffect && Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Any(t=>t.name=="행동/"+procId && t.gameObject.activeInHierarchy),"the trigger row adds a stat buff card with an action row ("+cloth.effects.Count+"/"+(clothCount+1)+" "+proc?.GetType().Name+")");
        Child<Button>("행동/"+procId,"값").onClick.Invoke(); yield return Frames();
        Click("값/투사체"); yield return Frames();
        Require(cloth.effects.Last() is ItemProjectileEffect changed && changed.id==procId && changed.trigger==ItemBuffTrigger.Dash &&
            Draft(cloth).files["LISTS/effects/"+procId+".json"].Contains(typeof(ItemProjectileEffect).FullName),"changing a new effect's action keeps its id and trigger and rewrites its type");
        Require(!Draft(cloth).values.Properties().Any(p=>p.Name.StartsWith(procPath+"/",StringComparison.Ordinal)),"default values are not carried (no changed fields)");
        yield return Press(Key.LeftCtrl,Key.Z);
        Require(cloth.effects.Last() is ItemTriggerBuffEffect,"Ctrl+Z puts the stat buff back");
        Child<Button>(procPath+"/trigger","값").onClick.Invoke(); yield return Frames();
        Click("값/"+DesignerInspectorLabels.EnumLabel(typeof(ItemBuffTrigger),"Periodic")); yield return Frames();
        var warnLine=Texts().FirstOrDefault(t=>t.name=="칸 경고/"+procPath+"/cooldown");
        Require(warnLine!=null && warnLine.text.Contains("간격"),"an N-seconds trigger with cooldown 0 shows the warning under the cooldown field");
        WorkshopStatusCheck.VerifyText("trigger card");
        capture?.Invoke("5e");
        Click("변경 취소"); yield return Frames();
        Require(!Draft(cloth).Dirty && cloth.effects.Count==clothCount,"discarding drops the trigger card test");
        yield return Select(Id(charm));
        Child<Button>("행동/a6473175d85f","값").onClick.Invoke(); yield return Frames();
        Click("값/보호막"); yield return Frames();
        Require(Draft(charm).files.TryGetValue("LISTS/effects/a6473175d85f.json",out var goneHeal) && goneHeal.Contains("removed") &&
            charm.effects.Count==1 && charm.effects[0] is ItemShieldProcEffect newShield && newShield.id!="a6473175d85f" && newShield.trigger==ItemBuffTrigger.RoomClear,
            "changing an original effect's action marks it removed and puts a new one in its place with the same trigger");
        Click("변경 취소"); yield return Frames();
        Require(!Draft(charm).Dirty && charm.effects[0] is ItemHealProcEffect,"discarding restores the heal");
        Debug.Log("[Workshop items] PASS trigger clock, moved old effects, action change, field warning");
        // 6. 비율 보정 켠 능력치 보정: 고정치만 읽는 능력치는 흐리고 고를 수 없다
        yield return Select(Id(whetstone));
        var stat=whetstone.effects.OfType<ItemStatEffect>().First();
        string prefix=ItemAuthoring.EffectPath(stat);
        var statBefore=stat.statType;
        if(!stat.isPercent){ Press(Child<Button>(prefix+"/isPercent","값")); yield return Frames(); }
        Press(Child<Button>(prefix+"/statType","값")); yield return Frames();
        var crit=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b=>b.name=="값/"+DesignerInspectorLabels.EnumLabel(typeof(StatType),"CritChance"));
        Require(crit.GetComponentInChildren<TMP_Text>().alpha<.5f,"crit chance is dimmed for a percent bonus");
        Press(crit); yield return Frames();   // 흐린 선택지도 누를 수 있다: 눌러야 까닭을 보인다
        string reason=ItemAuthoring.StatReason(StatType.CritChance,true);
        Require(Texts().Any(t=>t.text==reason),"picker explains why");
        Require(whetstone.effects.OfType<ItemStatEffect>().First().statType==statBefore,"a blocked stat is not written");
        capture?.Invoke("6");
        WorkshopUI.CloseOverlay();
        Click("변경 취소"); yield return Frames();
        // 7. 글꼴에 없는 글자 경고
        string missing="QA"+(char)0xBDC1;
        Child<TMP_InputField>("itemName","값").text=missing; yield return Frames();
        var warning=Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).SingleOrDefault(t=>t.name=="글꼴 경고" && t.transform.parent.name=="itemName");
        Require(warning!=null && warning.gameObject.activeInHierarchy && warning.text.Contains((char)0xBDC1),"name input warns about a glyph missing from the atlas");
        Require(whetstone.DisplayName==missing,"name input writes the draft without leaving the field");
        capture?.Invoke("7");
        // 7b. 커서는 한 줄 높이다: 빈 두 줄 칸(표시 문구)에서도, 글자를 넣은 뒤에도 같은 높이·같은 줄이다
        var display=Child<TMP_InputField>(prefix+"/displayText","값");
        display.text=""; display.Select(); display.ActivateInputField(); yield return Frames(3);
        Rect? Bar()=>display.GetComponent<WorkshopCaret>().CheckBar;
        var displayBox=((RectTransform)display.transform).rect; var emptyBar=Bar();
        Require(display.isFocused && emptyBar.HasValue && emptyBar.Value.height<=display.textComponent.fontSize+4 && displayBox.height>=emptyBar.Value.height*2,
            "the caret in an empty two-line box is one line tall ("+emptyBar+" in "+displayBox+")");
        display.text="아"; display.stringPosition=1; yield return Frames(3);
        var typedBar=Bar();
        Require(typedBar.HasValue && Mathf.Abs(typedBar.Value.height-emptyBar.Value.height)<=1 && Mathf.Abs(typedBar.Value.yMax-emptyBar.Value.yMax)<=1 && typedBar.Value.x>emptyBar.Value.x,
            "the caret keeps its line height after typing and moves right ("+typedBar+" vs "+emptyBar+")");
        // 입력을 끝내면 다음 프레임에 그 글이 초안에 한 번 더 쓰인다. 끝난 뒤에 변경 취소해야 시험 글자가 남지 않는다.
        display.DeactivateInputField(); yield return Frames(3);
        Click("변경 취소"); yield return Frames();
        Require(!Draft(whetstone).Dirty,"the caret check leaves the whetstone draft clean");
        Debug.Log("[Workshop items] PASS blocked stat choice and missing-glyph warning");
        // 8. 시작 아이템은 지울 수 없고, 참조 버튼이 그 필드로 간다
        yield return Select(Id(charm));
        Click("아이템 삭제"); yield return Frames();
        var reference=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).SingleOrDefault(b=>b.name.StartsWith("참조/",StringComparison.Ordinal) && b.name.EndsWith("/startingItem",StringComparison.Ordinal));
        Require(reference!=null && !ProjectStructure.IsRemoved(Draft(charm).files),"deleting the starting item is blocked and lists the reference");
        capture?.Invoke("8");
        Press(reference); yield return Frames();
        var growth=ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().First();
        Require(Texts().Any(t=>t.text.StartsWith(growth.name,StringComparison.Ordinal)) && GameObject.Find("Item detail")==null,"reference opens the registry in all values");
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Click("아이템"); yield return Frames();
        Require(GameObject.Find("Item detail")!=null && Draft(charm).live,"returning reopens the item screen");
        Require(!DraftStore.Unsaved.Any(),"item check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS starting-item delete block and reference jump");
        // 8b. 시작 아이템 [해제] → 성장 레지스트리 문서에 빈 값(바로 저장) → [시작 아이템으로] → 키 없음(원본과 같음)·미저장 없음
        string growthFolder=Path.Combine(ProjectContentStore.Root,ProjectParameterBindings.EntryFor(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(growth))).Document), growthFile=Path.Combine(growthFolder,"parameters.json");
        bool growthExisted=Directory.Exists(growthFolder);
        JObject GrowthSaved()=>File.Exists(growthFile) ? JObject.Parse(File.ReadAllText(growthFile)) : new JObject();
        bool Shown(string name)=>WorkshopStatusCheck.Find(name) is Button b && b.gameObject.activeInHierarchy;
        Require(growth.startingItem==charm && Shown("시작 아이템 해제") && !Shown("시작 아이템"),"the starting item offers [해제]");
        Click("시작 아이템 해제"); yield return Frames();
        Require(growth.startingItem==null && GrowthSaved().ContainsKey("startingItem") && string.IsNullOrEmpty((string)GrowthSaved()["startingItem"]),
            "[해제] clears the starting item and saves it ("+GrowthSaved().ToString(Newtonsoft.Json.Formatting.None)+")");
        Require(Shown("시작 아이템") && !Shown("시작 아이템 해제"),"after [해제] the row offers [시작 아이템으로] again");
        capture?.Invoke("8b");
        Click("시작 아이템"); yield return Frames();
        Require(growth.startingItem==charm && !GrowthSaved().ContainsKey("startingItem") && Shown("시작 아이템 해제"),
            "choosing it again matches the original and drops the key ("+GrowthSaved().ToString(Newtonsoft.Json.Formatting.None)+")");
        if(!growthExisted && Directory.Exists(growthFolder) && !Directory.EnumerateFiles(growthFolder,"*",SearchOption.AllDirectories).Any()) Directory.Delete(growthFolder,true);
        Require(!DraftStore.Unsaved.Any(),"starting item clear check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS starting item clear and choose again");
        // 9. 새 아이템 → 빈 아이템 → 만들기: 등장 꺼짐 초안(효과 없음 ⚠1), 세이브 해석 목록에만 가입
        var shop=ProjectParameterBindings.Registries().OfType<ShopRegistrySO>().First();
        Click("새 아이템"); yield return Frames();
        GameObject.Find("새 아이템 이름").GetComponent<TMP_InputField>().text="QA 빈 주머니";
        Click("시작/빈 아이템"); yield return Frames();
        Require(GameObject.Find("만들 때 등장").GetComponentInChildren<TMP_Text>().text=="꺼짐","new items start hidden from rewards and shops");
        WorkshopStatusCheck.VerifyText("item create");
        Click("만들기"); yield return Frames();
        var blank=ProjectContentVariants.Entries.Single(e=>e.title=="QA 빈 주머니");
        var made=(ItemSO)blank.source;
        var madeRow=Rows().SingleOrDefault(r=>r.name=="아이템/"+blank.id);
        Require(madeRow!=null && madeRow.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="⚠1"),"new blank row shows one warning (no effects)");
        Require(made.effects.Count==0 && Cards().Length==0 && !made.availableAsReward,"blank item has no effect cards and appearance off");
        Require(!shop.itemPool.Contains(made) && growth.items.Contains(made),"blank item joins only the save-resolving list");
        capture?.Invoke("9");
        // 9b. 체크아웃을 다시 묶어도(새 콘텐츠 생성·파일까지 지우기·전용 복제 롤백의 ReloadCheckout = 변형 SO를 새로 만든다) 새 아이템의 미저장 초안은
        //     같은 초안(값·●)으로 남고, 화면을 다시 열면 새 SO에 다시 묶여 적용된다 → 변경 취소
        var blankDraft=Draft(made);
        var stackField=blankDraft.byPath["maxStack"];
        string raisedStack=(made.maxStack+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        DraftStore.Set(blankDraft,stackField,raisedStack);
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        ProjectParameterBindings.ReloadCheckout();   // 실제 흐름처럼 바로 카탈로그를 다시 읽는다(허브 타일)
        Click("아이템"); yield return Frames();
        blank=ProjectContentVariants.Entries.Single(e=>e.id==blank.id); made=(ItemSO)blank.source;
        Require(DraftStore.Find(blank.Document)==blankDraft && blankDraft.Dirty && blankDraft.Value(stackField)==raisedStack,
            "a rebind keeps the new item's unsaved draft ("+(DraftStore.Find(blank.Document)==blankDraft ? "same draft, dirty "+blankDraft.Dirty : "replaced by a fresh draft")+")");
        Require(blankDraft.entry.source==made && blankDraft.live && made.maxStack.ToString(System.Globalization.CultureInfo.InvariantCulture)==raisedStack,
            "reopening reconnects the draft to the new copy and applies it ("+made.maxStack+")");
        Click("변경 취소"); yield return Frames();
        Require(!DraftStore.Unsaved.Any() && made.maxStack.ToString(System.Globalization.CultureInfo.InvariantCulture)!=raisedStack,"discarding leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS a checkout rebind keeps another new item's unsaved draft");
        // 10. 이름 변경 → 저장: definition.json title, 표시 이름, 최근 칩
        Child<TMP_InputField>("title","이름").text="QA 빈 주머니 2"; yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string folder=Path.Combine(ProjectContentStore.Root,blank.Document);
        Require((string)JObject.Parse(File.ReadAllText(Path.Combine(folder,"definition.json")))["title"]=="QA 빈 주머니 2" && made.DisplayName=="QA 빈 주머니 2","renaming saves the title");
        Require(PlayerPrefs.GetString("Workshop.Recent","").Contains("\t"+blank.Document+"\tQA 빈 주머니 2"),"recent chip uses the saved name");
        capture?.Invoke("10");
        // 경고(효과 없음)가 있는 아이템의 첫 F6은 경고만 띄우고 시험하지 않는다
        Click("시험 F6");
        Require(!WorkshopTrial.Active && Texts().Any(t=>t.text.StartsWith("확인 · ",StringComparison.Ordinal)),"the first F6 on a warned item only warns");
        Debug.Log("[Workshop items] PASS blank item creation, rename and the trial warning");
        // 11. 삭제 → 저장: 목록에서 빠지고 세이브 키는 풀린다. 파일까지 지우기는 Git에 올린 적 없는 새 콘텐츠만 연다
        Click("아이템 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!Rows().Any(r=>r.name=="아이템/"+blank.id),"a deleted item leaves the list");
        Require(!growth.items.Contains(made) && growth.ResolveSavedItem("content_"+blank.id)==made,"a deleted new item keeps its save key");
        Click("아이템 필터/삭제됨"); yield return Frames();
        Require(Rows().Any(r=>r.name=="아이템/"+blank.id),"the deleted filter lists it");
        // (X27W-2) 삭제를 저장한 새 아이템의 상세는 PurgeRow의 막는 이유(git status·ls-files)를 처음 그릴 때만 읽고 기억한다(purgeBlockers).
        // 고치기 전에는 다시 그릴 때마다 git 2번이라 5번에 10이었다. 먼저 한 번 그려 기억을 채운다(사이 프레임에 창 초점이 바뀌면 비워진다).
        var itemWindow=UnityEngine.Object.FindFirstObjectByType<RoomWorkshopWindow>();
        itemWindow.CheckRedraw();
        int gitRuns=ProjectGit.Runs;
        var redraw=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<5;i++) itemWindow.CheckRedraw();
        WorkshopSelfCheck.Info("[Workshop items] 삭제된 새 아이템 상세 5회 다시 그리기 = "+redraw.Elapsed.TotalMilliseconds.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" ms");   // 같은 실행의 ms 기록(정지 방지 항목이라 판정하지 않는다)
        Require(ProjectGit.Runs==gitRuns,"(X27W-2) redrawing a deleted new item's detail runs no git (git runs per 5 redraws = "+(ProjectGit.Runs-gitRuns)+")");
        yield return Frames();
        // 격리 복사본은 Workshop 실행 동안 DATA를 커밋한 Git 저장소라(ps1) 막는 까닭이 없어야 한다. 화면의 두 번 누름 경로를 실제로 돈다(D1-015).
        string blocker=ProjectContentVariants.PurgeBlocker(blank.id);
        Require(blocker==null,"purge is open in the verification copy: "+blocker);
        capture?.Invoke("11");
        Click("아이템 영구 삭제"); yield return Frames();
        Click("아이템 영구 삭제"); yield return Frames();
        Require(!Directory.Exists(folder) && !ProjectContentVariants.Entries.Any(e=>e.id==blank.id),"the purged folder is gone");
        Require(!PlayerPrefs.GetString("Workshop.Recent","").Contains("\t"+blank.Document+"\t"),"the purged item leaves the recent list");
        Click("아이템 필터/전체"); yield return Frames();
        Debug.Log("[Workshop items] PASS delete, deleted filter and purge");
        // 12. 원본 삭제 → 저장 → 목록에서 빠지고 세이브 이름은 풀린다 → 복원 → 저장 → 원래 순서
        var shield=Load("PortableShield");
        var itemsBefore=growth.items.ToArray(); var poolBefore=shop.itemPool.ToArray();
        yield return Select(Id(shield));
        Click("아이템 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!growth.items.Contains(shield) && !shop.itemPool.Contains(shield) && growth.ResolveSavedItem("PortableShield")==shield,"a deleted original leaves the lists and keeps its save");
        capture?.Invoke("12");
        Click("아이템 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(growth.items.SequenceEqual(itemsBefore) && shop.itemPool.SequenceEqual(poolBefore),"restoring returns it to the original order");
        Debug.Log("[Workshop items] PASS original delete and restore");
        // 13. 표 보기: 9행, 등급 정렬(같으면 이름 순, 다시 누르면 내림차순), 칸 편집은 그 항목의 초안
        Click("표 보기"); yield return Frames();   // 고른 항목의 쪽으로 열린다. 정렬은 첫 쪽으로 돌아간다
        Click("정렬/등급"); yield return Frames();
        Require(TableRows().Length==9,"table shows nine rows ("+TableRows().Length+")");
        var ascending=TableRows().Select(b=>Item(b.name.Substring(2))).ToArray();
        Require(ascending.Zip(ascending.Skip(1),(a,b)=>a.tier<b.tier || a.tier==b.tier && string.CompareOrdinal(a.DisplayName,b.DisplayName)<=0).All(x=>x),"tier sort is ascending, then by name");
        Click("정렬/등급"); yield return Frames();
        var descending=TableRows().Select(b=>Item(b.name.Substring(2))).ToArray();
        Require(descending.Zip(descending.Skip(1),(a,b)=>a.tier>=b.tier).All(x=>x),"the same header again sorts descending");
        WorkshopStatusCheck.VerifyText("item table");
        string first=TableRows()[0].name.Substring(2);
        var firstItem=Item(first);
        Press(Child<Button>("표/"+first+"/maxStack","+")); yield return Frames();
        Require(TableRows()[0].transform.Find("●").gameObject.activeSelf && Draft(firstItem).Dirty,"a table edit marks that row unsaved");
        capture?.Invoke("13");
        // 표에서 시작 아이템의 등장을 켜면(미저장, 고른 행이 아니라 live 아님) 그 행의 ⚠가 하나 는다('시작 아이템인데 등장 켜짐'): 경고는 초안 값을 읽는다(X25-4)
        string charmId=Id(charm);
        yield return WorkshopStatusCheck.Page("아이템 이전 쪽","아이템 다음 쪽",()=>TableRows().Any(r=>r.name=="표/"+charmId));
        int CharmWarnings()=>int.TryParse(WorkshopStatusCheck.Label("표/"+charmId+"/⚠").text,out int n) ? n : 0;
        int charmBefore=CharmWarnings();
        Click("표/"+charmId+"/availableAsReward"); yield return Frames();
        Require(!Draft(charm).live && On(Draft(charm),"availableAsReward") && CharmWarnings()==charmBefore+1,
            "turning the starting item on in the table adds one warning ("+charmBefore+" → "+CharmWarnings()+")");
        DraftStore.Revert(Draft(charm));
        Click("상세 보기"); yield return Frames();
        DraftStore.Revert(Draft(firstItem));
        Require(!DraftStore.Unsaved.Any(),"table check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS table rows, sort and row edit");
        // 14. 크게 보기: 주머니 실물·상점 카드 실물에 표시 이름, Esc로 닫힘
        var opened=(ItemSO)DraftStore.All.Single(d=>d.live).entry.source;
        Click("미리보기 크게"); yield return Frames();
        for(float until=Time.realtimeSinceStartup+1f;Time.realtimeSinceStartup<until;) yield return null;   // 주머니 실물의 열림 연출(UIOpenMotion)이 끝난 화면을 남긴다
        var big=GameObject.Find("아이템 미리보기");
        var pouch=big!=null ? big.GetComponentInChildren<PouchUI>(true) : null;
        Require(pouch!=null && pouch.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.text==opened.DisplayName),"large preview shows the pouch detail");
        capture?.Invoke("14");
        Click("크게 보기/상점"); yield return Frames();
        capture?.Invoke("14-shop");
        var card=big.GetComponentInChildren<ShopPopupSlot>(true);
        Require(card!=null && big.GetComponentInChildren<PouchUI>(true)==null && card.GetComponentsInChildren<TMP_Text>(true).Any(t=>t.text==opened.DisplayName),"large preview shows the shop card");
        yield return Press(Key.Escape);
        Require(GameObject.Find("아이템 미리보기")==null && GameObject.Find("Item detail")!=null,"Esc closes the large preview");
        Require(!DraftStore.Unsaved.Any(),"item check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS blank item, rename, delete, purge, restore, table and large preview");
        // 15. 시험 지급: 주머니 탭의 보유 개수만큼 넣고, 도구막대 패널로 하나 더 넣고, 돌아오면 같은 항목·같은 스크롤
        yield return Select(clothId);
        Click("미리보기/주머니"); yield return Frames();
        for(int n=0;n<20 && Count()!="1";n++) Press(Child<Button>("보유 개수","−"));
        Press(Child<Button>("보유 개수","+")); yield return Frames();
        Require(Count()=="2","pouch preview count is two ("+Count()+")");
        GameObject.Find("Item detail").GetComponent<ScrollRect>().verticalNormalizedPosition=.5f; yield return Frames();
        float scrolled=((RectTransform)Detail()).anchoredPosition.y;
        Require(scrolled>0,"item detail scrolls before the trial");
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 띄운다(10). 두 번째에 시험한다
        yield return WorkshopStatusCheck.Battle();
        var pouchNow=ItemPouch.Instance;
        Require(pouchNow!=null && pouchNow.CountOf(cloth)>=2,"trial gives the previewed count ("+(pouchNow!=null ? pouchNow.CountOf(cloth) : -1)+")");
        Require(Texts().Any(t=>t.text=="지급: "+cloth.DisplayName+" ×2"),"toolbar reports what the trial gave");
        int had=pouchNow.CountOf(cloth);
        Click("아이템 지급"); yield return Frames();
        Click("방식/넣기"); yield return Frames();
        for(int n=0;n<5 && WorkshopStatusCheck.Find("지급/"+clothId)?.gameObject.activeInHierarchy!=true;n++){ Click("지급 다음 쪽"); yield return Frames(); }
        Click("지급/"+clothId); yield return Frames();
        Require(pouchNow.CountOf(cloth)==had+1,"toolbar panel adds one more");
        capture?.Invoke("15");
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        Require(GameObject.Find("Item detail")!=null && Draft(cloth).live,"returning reopens the same item");
        Require(Mathf.Abs(((RectTransform)Detail()).anchoredPosition.y-scrolled)<1,"returning restores the detail scroll");
        Require(WorkshopStatusCheck.Find("뒤로")?.interactable==true,"the back history survives the trial round trip");
        Require(!DraftStore.Unsaved.Any(),"item check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS trial loadout, toolbar give and return");
        // 16. 게임 콘텐츠 [화면 고르기]: 허브와 전용 화면 여덟이 목록 행이고, 목록으로 도메인을 오가도 미저장 초안이 남는다
        Click(RoomWorkshopWindow.ScreenPick); yield return Frames();
        var tabs=Object.FindObjectsByType<RoomWorkshopWindow>(FindObjectsSortMode.None).Single().CheckScreenMenu;
        Require(tabs.SequenceEqual(WorkshopStatusCheck.ScreenMenu),"the screen list holds the hub and the dedicated screens: "+string.Join(",",tabs));
        yield return WorkshopItemCheck.Press(UnityEngine.InputSystem.Key.Escape);
        int stack=cloth.MaxStack;
        Press(Child<Button>("maxStack","+")); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/상태이상");
        Require(WorkshopStatusCheck.Find("상태이상/poison")?.gameObject.activeInHierarchy==true && Draft(cloth).Dirty,"status tab opens the status screen and keeps the item draft");
        Click("상태이상/poison"); yield return Frames();
        Press(Child<Button>("poisonTickDamage","+")); yield return Frames();
        var status=DraftStore.All.Single(d=>d.entry.source is StatusBalanceSO);
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        Require(GameObject.Find("Item detail")!=null && Draft(cloth).live && Draft(cloth).Dirty && cloth.MaxStack==stack+1,"item tab reopens the same item with its unsaved edit");
        Require(status.Dirty,"the status draft survives the tab move");
        capture?.Invoke("16");
        Click("변경 취소"); yield return Frames();
        DraftStore.Revert(status);
        Require(!DraftStore.Unsaved.Any() && cloth.MaxStack==stack,"tab check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS content header tabs keep drafts across domains");
        // 17. 뒤로가기: [← 뒤로]·Esc·마우스 뒤로가 직전 화면의 항목·쪽·검색·스크롤을 되살린다. 모든 수치의 [에셋 목록]은 없다.
        // 영역 거름은 모든 수치 검색칸의 'AUDIO/'다(P6-5에 사운드도 전용 화면이 생겨 영역 목록을 여는 허브 타일이 없다). 위치 표시는 그 영역의 타일 이름 '사운드'다.
        GameObject.Find("Item detail").GetComponent<ScrollRect>().verticalNormalizedPosition=.5f; yield return Frames();
        scrolled=((RectTransform)Detail()).anchoredPosition.y;
        Require(scrolled>0 && Location().Contains("아이템"),"item screen shows where it is ("+Location()+")");
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Click("콘텐츠 수치"); yield return Frames();
        Click("다음"); yield return Frames();
        Click(AssetRows()[0].name); yield return Frames();
        Require(WorkshopStatusCheck.Find("에셋 목록")==null && GameObject.Find("데이터 검색")!=null,"value screen has no asset list button");
        Click("뒤로"); yield return Frames();
        Require(Texts().Any(t=>t.text.StartsWith("2 / ",StringComparison.Ordinal)) && Search()=="" && AssetRows().Length>0,"back returns to the same asset list page");
        yield return Press(Key.Escape);
        Require(WorkshopStatusCheck.Find("콘텐츠 수치")?.gameObject.activeInHierarchy==true,"Esc goes back to the content hub");
        Click("콘텐츠 수치"); yield return Frames();
        var filter=GameObject.Find("데이터 검색").GetComponent<TMP_InputField>();
        filter.text="AUDIO/"; filter.onEndEdit.Invoke(filter.text); yield return Frames();
        Require(Search()=="AUDIO/" && Location().Contains("사운드"),"the area filter lists the sound documents ("+Location()+")");
        var asset=AssetRows()[0].name;
        Click(asset); yield return Frames();
        string title=asset.Substring(asset.IndexOf("   ",StringComparison.Ordinal)+3);
        Require(Location().EndsWith(" › "+title,StringComparison.Ordinal),"header shows content › sound › "+title+" ("+Location()+")");
        capture?.Invoke("17");
        yield return MouseBack();
        Require(Search()=="AUDIO/" && AssetRows().Any(r=>r.name==asset),"mouse back restores the filtered list");
        yield return MouseBack();
        Require(WorkshopStatusCheck.Find("사운드")?.gameObject.activeInHierarchy==true,"mouse back reaches the hub");
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Card")!=null,"back reaches the home screen");
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Item detail")!=null && Draft(cloth).live && Rows().Any(r=>r.name=="아이템/"+clothId),"back reopens the item on its list page");
        Require(Mathf.Abs(((RectTransform)Detail()).anchoredPosition.y-scrolled)<1,"back restores the item detail scroll");
        Require(!DraftStore.Unsaved.Any(),"back check leaves nothing unsaved");
        Debug.Log("[Workshop items] PASS back button, Esc, mouse back and location");
    }
    private static string Location()=>Object.FindFirstObjectByType<RoomWorkshopWindow>()?.CheckLocation ?? "";
    private static string Search()=>GameObject.Find("데이터 검색").GetComponent<TMP_InputField>().text;
    // 모든 수치 에셋 목록의 행: 이름이 "<영역>   <제목>"이고 위에서부터 정렬한다.
    private static Button[] AssetRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.name.Contains("   ") && b.transform.parent.name=="Workspace")
        .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();
    private static string[] Cards()=>Detail().Cast<Transform>().Where(t=>t.name.StartsWith("효과/",StringComparison.Ordinal) && t.GetComponent<Image>()!=null && !t.GetComponent<Button>())
        .OrderBy(t=>-((RectTransform)t).anchoredPosition.y).Select(t=>t.name.Substring(3)).ToArray();
    // 표 보기의 이름 칸 버튼("표/<GUID>"), 위에서 아래 순.
    private static Button[] TableRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("표/",StringComparison.Ordinal) && b.name.Count(c=>c=='/')==1)
        .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();

    private static GrowthRegistrySO CurrentRegistryForCheck()
    {
        var guid=AssetDatabase.FindAssets("t:GrowthRegistrySO").FirstOrDefault();
        return guid!=null ? AssetDatabase.LoadAssetAtPath<GrowthRegistrySO>(AssetDatabase.GUIDToAssetPath(guid)) : null;
    }
    private static ItemSO Load(string name)
    {
        var item=AssetDatabase.LoadAssetAtPath<ItemSO>(Items+name+".asset");
        Require(item!=null,"item asset "+name);
        return item;
    }
    // 목록·표 행의 id: 원본은 에셋 GUID, 새 아이템(DATA CATALOG/VARIANTS)은 콘텐츠 id다.
    private static ItemSO Item(string id)
    {
        var item=AssetDatabase.LoadAssetAtPath<ItemSO>(AssetDatabase.GUIDToAssetPath(id)) ?? ProjectContentVariants.Entries.FirstOrDefault(e=>e.id==id)?.source as ItemSO;
        Require(item!=null,"item row "+id);
        return item;
    }
    private static Transform Detail()=>GameObject.Find("Item detail").transform.Find("Content");
    private static bool On(DraftStore.Draft d,string path)=>bool.TryParse(d.Value(d.byPath[path]),out bool on) && on;
    private static string Id(ItemSO item)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(item));
    private static Button[] Rows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="아이템 목록").ToArray();
    // 행이 스크롤 창 안에 보이는지(세로, 0.5px 여유).
    private static bool InsideView(RectTransform row,RectTransform view)
    {
        var corners=new Vector3[4]; row.GetWorldCorners(corners);
        float low=view.InverseTransformPoint(corners[0]).y, high=view.InverseTransformPoint(corners[2]).y; var r=view.rect;
        return low>=r.yMin-.5f && high<=r.yMax+.5f;
    }
    private static bool Close(Color a,Color b)=>Mathf.Abs(a.r-b.r)<.01f && Mathf.Abs(a.g-b.g)<.01f && Mathf.Abs(a.b-b.b)<.01f;
    // 첫 쪽부터 그 행이 보일 때까지 쪽을 넘긴 뒤 누른다(앞에서 연 아이템이 뒤 쪽이면 목록이 그 쪽에 머문다).
    private static IEnumerator Select(string id)
    {
        yield return WorkshopStatusCheck.Page("아이템 이전 쪽","아이템 다음 쪽",()=>Rows().Any(r=>r.name=="아이템/"+id));
        Click("아이템/"+id); yield return Frames();
    }
    private static void Press(Button button)=>WorkshopStatusCheck.Press(button);
    internal static IEnumerator Press(params Key[] keys)=>Send<Keyboard,KeyboardState>(new KeyboardState(keys),new KeyboardState());
    private static IEnumerator MouseBack()=>Send<Mouse,MouseState>(new MouseState().WithButton(MouseButton.Back),new MouseState());
    // 가상 장치를 붙여 상태를 차례로 보낸다(보통 누름·뗌. 끌기는 누름·누른 채 이동·뗌). 상태마다 두 프레임을 기다린다.
    internal static IEnumerator Send<TDevice,TState>(params TState[] states) where TDevice:InputDevice where TState:struct,IInputStateTypeInfo
    {
        var previous=InputSystem.settings;
        var settings=Object.Instantiate(previous);
        settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings=settings;
        var device=InputSystem.AddDevice<TDevice>();
        try
        {
            foreach(var state in states){ InputSystem.QueueStateEvent(device,state); yield return Frames(); }
        }
        finally { InputSystem.RemoveDevice(device); InputSystem.settings=previous; Object.Destroy(settings); }
    }
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop items] "+message);
    }
}
#endif
