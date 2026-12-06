#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 소환수 화면의 하위 탭 기본·자동 공격·대쉬, 진화, 미리보기 열 요약·경고. 현현 효과 탭(카드·일괄)은 .Standby.cs다.
// 네 탭의 줄을 합치면 소환수 문서의 편집 칸 전부다(WorkshopMinionCheck 8). 연출 배선·프리팹은 Unity 인스펙터에 남는다(소리는 프로필 참조 soundProfile만 이 문서).
// 진화 판정(진화 형태·진화로만 얻음)은 초안 먼저다(Evolutions·Evolved, X25-1): 고르지 않은 소환수의 미저장 초안도 진화 전·경고에 반영된다.
public sealed partial class RoomWorkshopWindow
{
    private static readonly string[] Elements={"물리","마법"}, Swings={"모든 타","3타만"};   // DamageType·SwingFilter 앞 칸 이름 순서
    private const string MinionTitleHelp="이름 · 세이브 키는 에셋 이름(새 콘텐츠는 content_<id>)이라 바꿔도 세이브가 깨지지 않습니다.";

    // 소환수 탭 줄: 섹션 제목이 묶음을 말하므로 라벨은 마지막 단계만 쓴다("자동 공격 · 타수" → "타수"). 나머지는 FieldRow 그대로다.
    private int MinionRow(RectTransform detail,int y,DraftStore.Draft d,string path,string note=null,bool redraw=false,int lines=1,string[] choices=null)
    {
        string label=null;
        if(d.byPath.TryGetValue(path,out var f)){ int cut=f.label.LastIndexOf(" · ",StringComparison.Ordinal); if(cut>=0) label=f.label.Substring(cut+3); }
        return FieldRow(detail,y,d,path,note,label,redraw:redraw,lines:lines,choices:choices);
    }

    // 기본 탭: (삭제됨) · 기본 · 진화 · 강화 · 소리 · 보상 카드 · 스킬 연출 · 코드 경로. 다음 y(= 내용 높이)를 돌려준다.
    private int DrawMinionBasics(RectTransform detail,DraftStore.Draft d)
    {
        var e=d.entry; var m=Main(e); bool variant=IsItemVariant(e);
        int y=RemovedBlock(detail,2,d);
        Section(detail,ref y,"기본");
        y=variant ? TitleRow(detail,y,d,"새 콘텐츠 · 세이브 키 content_"+e.id,MinionTitleHelp) : MinionRow(detail,y,d,"minionName");
        // 원본 카드 이름은 번역(localizedItemName)이 이긴다. 번역이 없는 원본은 이름 칸이 카드 제목이다(P4-2a가 itemName을 비웠다).
        if(!variant && m.rewardItemData?.localizedItemName is {IsEmpty:false}) y=Note(detail,y,"카드 이름은 번역 표가 정합니다(글 > UI·보상 번역)");
        y=MinionRow(detail,y,d,"minionIcon");
        y=MinionRow(detail,y,d,"minionSkill");
        y=MinionRow(detail,y,d,"feedbackTier");
        y=MinionRow(detail,y,d,"feedbackColor");
        Section(detail,ref y,"진화");
        y=FieldRow(detail,y,d,"evolutions",refFilter:x=>EvolutionCandidate(m,x));
        var parents=Parents(e);
        // 마을 소환수 선택은 MinionSelectNPC.VillagePool(성장 목록의 기본형 앞 CardCount개)만 본다. VillageScene의 choices 덮어쓰기는 제작실이 읽지 않는다(지금 비어 있다).
        string result=!m.isEvolvedForm ? (MinionSelectNPC.VillagePool(ItemGrowth).Contains(m) ? "마을 소환수 선택·보상 카드에 나옵니다" :
                "보상 카드에만 나옵니다 · 마을은 기본형 앞 "+RewardSelectionUI.CardCount+"개만") :
            parents.Length>0 ? "진화로만 얻습니다(진화 전: "+string.Join(", ",parents.Select(MonsterName))+")" : "진화 전이 없어 얻을 수 없습니다";
        y=MinionRow(detail,y,d,"isEvolvedForm",note:result,redraw:true);
        y=MinionRow(detail,y,d,"evolveRequiredLevelOverride",note:"-1이면 공통값(InventoryManager)");
        y=ParentsRow(detail,y,parents);
        Section(detail,ref y,"강화");
        // 카드 줄(Note "강화 카드")은 게임의 강화 카드 문구 그대로(MinionEnhance.DescribeNext)라 칸을 고치면 다시 그린다.
        foreach(string path in new[]{"basicAttackMultiplier","dashDamageMultiplier","skillDamageMultiplier"}) y=MinionRow(detail,y,d,"enhanceSteps/0/"+path,redraw:true);
        y=MinionRow(detail,y,d,"enhanceSteps/0/description",lines:2,redraw:true);
        y=Note(detail,y,"강화 카드: "+MinionEnhance.DescribeNext(m,0),"강화 카드");
        Section(detail,ref y,"소리");
        y=MinionRow(detail,y,d,"soundProfile",note:"(없음) = 그림 프리팹의 프로필 · 소리는 사운드 › 오브젝트");
        Section(detail,ref y,"보상 카드");
        y=MinionRow(detail,y,d,"rewardItemData/description",lines:2);
        y=MinionRow(detail,y,d,"rewardItemData/icon");
        y=MinionRow(detail,y,d,"rewardItemData/rarity");
        Section(detail,ref y,"스킬 연출");
        y=MinionRow(detail,y,d,"skillAnim/duration");
        return Note(detail,y+4,"문서 "+e.Document+" · "+Basis(d)+"\n프리팹·그림 배선·태그는 Unity 인스펙터")+4;
    }
    // "진화 전" 줄: 이 소환수를 진화 형태로 가진 소환수마다 [열기](id "진화 전/<문서>").
    private int ParentsRow(RectTransform detail,int y,Entry[] parents)
    {
        int height=Math.Max(1,parents.Length)*18+4;
        var row=WorkshopUI.Box(detail,"진화 전",0,y,DetailW-6,height,Color.clear);
        WorkshopUI.Label(row.transform,"진화 전",0,0,118,18,10);
        if(parents.Length==0) WorkshopUI.Label(row.transform,"없음",120,0,176,18,8);
        for(int i=0;i<parents.Length;i++)
        {
            var parent=parents[i];
            WorkshopTip.Clipped(WorkshopUI.Button(row.transform,MonsterName(parent)+" 열기",120,18*i,176,16,()=>Safe(()=>OpenMinions(parent.Document)),false,"진화 전/"+parent.Document));
        }
        return y+height;
    }
    // 자동 공격 탭: 자동 공격 · 타격감 · 연출 · 설명창 · 플레이어 규칙 연결.
    private int DrawMinionAuto(RectTransform detail,DraftStore.Draft d)
    {
        int y=2;
        Section(detail,ref y,"자동 공격");
        y=MinionRow(detail,y,d,"finisher/hitCount");
        y=MinionRow(detail,y,d,"finisher/damageMultiplier");
        y=MinionRow(detail,y,d,"finisher/element",choices:Elements);
        y=MinionRow(detail,y,d,"finisher/onHitStatus");
        y=MinionRow(detail,y,d,"finisher/summonAttackDistance");
        y=MinionRow(detail,y,d,"finisher/spawnOffset");
        // MinionRow는 라벨 마지막 단계(" · x")만 쓰므로 판정 크기 두 칸은 라벨을 넘긴다.
        y=FieldRow(detail,y,d,"finisher/hitBoxSize/x",label:"판정 폭");
        y=FieldRow(detail,y,d,"finisher/hitBoxSize/y",label:"판정 높이");
        Section(detail,ref y,"타격감");
        foreach(string path in new[]{"causesHitstun","knockbackForce","superArmorDamage"}) y=MinionRow(detail,y,d,"finisher/"+path);
        Section(detail,ref y,"연출");
        y=MinionRow(detail,y,d,"basicAnim/duration");
        y=Explanation(detail,y,d,"finisher/");
        y=Note(detail,y+4,"전용 히트박스는 Unity 인스펙터\n주기·발견 범위·공통 배율은 플레이어 화면");
        return PlayerRulesButton(detail,y);
    }
    // 대쉬 탭: 대쉬 상태(배지) · 판정 · 연출 · 설명창 · 플레이어 규칙 연결. 폭과 반지름은 판정 방식에 따라 하나만 쓰인다.
    private int DrawMinionDash(RectTransform detail,DraftStore.Draft d)
    {
        bool origin=On(d.byPath.TryGetValue("dashModifier/hitAtOrigin",out var at) ? d.Value(at) : null);
        int y=2;
        // 대쉬 상태 줄(22): 라벨(0,0,118) · 배지 글자(120,0,176, 이름 "대쉬 배지"). 타수·폭을 고치면 refresher가 다시 판정한다.
        var state=WorkshopUI.Box(detail,"대쉬 상태",0,y,DetailW-6,22,Color.clear);
        WorkshopUI.Label(state.transform,"대쉬 상태",0,0,118,22,10);
        var badge=WorkshopUI.Label(state.transform,"",120,0,176,22,10); badge.name="대쉬 배지";
        void Badge(){ badge.text=DashBadge(d.entry); badge.color=DashColor(badge.text); }
        Badge(); refreshers.Add(Badge);
        WorkshopUI.Hover(state,()=>ShowHelp(DashHelp,"대쉬 상태"));
        y+=24;
        Section(detail,ref y,"판정");
        y=MinionRow(detail,y,d,"dashModifier/hitAtOrigin",redraw:true);
        y=MinionRow(detail,y,d,"dashModifier/width",note:origin ? "출발점 판정이라 쓰지 않습니다" : null);
        y=MinionRow(detail,y,d,"dashModifier/originRadius",note:origin ? null : "경로 판정이라 쓰지 않습니다");
        y=MinionRow(detail,y,d,"dashModifier/hitCount");
        y=MinionRow(detail,y,d,"dashModifier/damageMultiplier");
        y=MinionRow(detail,y,d,"dashModifier/element",choices:Elements);
        y=MinionRow(detail,y,d,"dashModifier/onHitStatus");
        y=MinionRow(detail,y,d,"dashModifier/pushesEnemies");
        y=MinionRow(detail,y,d,"dashModifier/pushForce");
        // 교대 진입 일격(26/12/04): 이 소환수가 Space 교대로 '들어올 때' 내는 일격. 상태이상은 따로 두지 않고 위 '적중 상태이상'을 쓴다.
        Section(detail,ref y,"교대 진입 일격 (들어올 때)");
        y=MinionRow(detail,y,d,"entryStrike/damageMultiplier",note:"0이면 진입 일격 없음");
        y=MinionRow(detail,y,d,"entryStrike/radius");
        y=MinionRow(detail,y,d,"entryStrike/causesHitstun");
        y=LiveNote(detail,y,()=>"건다: "+EntryStatusText(d)+" · 터뜨린다: 그와 다른 반응형(출혈·취약)");
        y=Note(detail,y,"스왑 탐지 범위 안에서 터뜨릴 적(없으면 가장 가까운 적) 옆에 나타나 원형으로 칩니다. 범위·지연은 플레이어 화면.");
        Section(detail,ref y,"연출");
        y=MinionRow(detail,y,d,"dashAnim/clipDuration");
        y=Explanation(detail,y,d,"dashModifier/");
        y=Note(detail,y+4,"전용 히트박스(hitBoxPrefab)는 Unity 인스펙터. 비우면 플레이어 프리팹 기본 히트박스\n누가 대쉬 공격을 내는지는 플레이어 화면(기본은 현현 소환수)");
        return PlayerRulesButton(detail,y);
    }
    // 진입 일격이 거는 상태이상(MainMinionDataSO.ReactionStatus와 같은 순서): 대쉬 적중 상태이상 → 첫 현현 효과 → 없음(아무것도 안 터뜨림).
    private static string EntryStatusText(DraftStore.Draft d)
    {
        if(d.byPath.TryGetValue("dashModifier/onHitStatus",out var f) && f.type.IsEnum)
        {
            string v=d.Value(f)?.ToString();
            if(!string.IsNullOrEmpty(v) && v!=nameof(StatusType.None)) return DesignerInspectorLabels.EnumLabel(f.type,v)+"(대쉬)";
        }
        var main=d.entry.source as MainMinionDataSO;
        var status=main!=null ? main.ReactionStatus : StatusType.None;
        return status==StatusType.None ? "없음 → 아무것도 터뜨리지 않음" : MinionStandbyInfusion.StatusLabel(status)+"(현현 효과)";
    }
    // 설명창(V)에 보이는 이름·설명·아이콘.
    private int Explanation(RectTransform detail,int y,DraftStore.Draft d,string prefix)
    {
        Section(detail,ref y,"설명창(V)");
        y=MinionRow(detail,y,d,prefix+"uiTitle");
        y=MinionRow(detail,y,d,prefix+"uiDescription",lines:2);
        return MinionRow(detail,y,d,prefix+"uiIcon");
    }
    // 대쉬 배지(D9). 런타임 MeleeDodgeController.CanCastSummonDashAttack과 같은 판정을 그 행의 초안 값으로 한다:
    // 피해를 내는가(deals = 타수 > 0이고 출발점이거나 폭 > 0) → 전용 히트박스(소환수 SO) 또는 플레이어 프리팹 기본 히트박스(HasHitBox, 런타임과 같은 함수).
    // 살아 있는 SO를 다시 읽지 않으므로 표의 다른 행(live 아님)도 고친 값대로 보인다. 프리팹 칸(dashModifier.hitBoxPrefab·dashAnim.visual)은 Unity 값이다.
    internal static string DashState(MainMinionDataSO m,bool deals,bool atOrigin,MeleeDodgeController rules)=>
        !deals ? (m.dashAnim!=null && m.dashAnim.HasVisual ? "연출만" : "없음") :
        m.dashModifier?.hitBoxPrefab!=null || rules!=null && rules.HasHitBox(atOrigin) ? "발동 가능" : "히트박스 없음";
    private string DashBadge(Entry e)
    {
        bool origin=On(Raw(e,"dashModifier/hitAtOrigin"));
        bool deals=Number(Raw(e,"dashModifier/hitCount"))>0 && (origin || Number(Raw(e,"dashModifier/width"))>0);
        return DashState(Main(e),deals,origin,catalog.playerPrefab!=null ? catalog.playerPrefab.GetComponentInChildren<MeleeDodgeController>(true) : null);
    }
    private static Color DashColor(string state)=>state=="발동 가능" ? WorkshopUI.Mint : state=="히트박스 없음" ? Warn : MonsterColor(EnemyTier.Normal);
    // 설명 칸(HelpBox 150×68, Micro 8 = 6줄, 넘치면 잘림)에 5줄로 들어간다. 길게 고치면 마지막 뜻이 잘린다. 제목은 경로 줄의 "대쉬 상태".
    private const string DashHelp="발동 가능: 판정이 납니다. 히트박스 없음: 피해 설정은 있지만 히트박스가 모두 비어 판정이 없습니다(Unity). "+
        "연출만: 타수나 폭이 0이라 인형만 지나갑니다. 없음: 둘 다 없습니다.";
    private int PlayerRulesButton(RectTransform detail,int y)
    {
        HintOn(WorkshopUI.Button(detail,"플레이어 규칙",2,y,90,18,()=>Safe(()=>{ playerGroup=Array.IndexOf(ProjectPlayerTuning.Groups,"소환수 규칙"); Navigate(Page.Balance); }),
            false,"플레이어 규칙 열기"),"플레이어 규칙  ·  자동 공격 주기·발견 범위·공통 배율, 스왑·대쉬 공격 규칙");
        return y+22;
    }
    // 진화 형태·진화로만 얻음(초안 먼저). 다른 소환수를 고르면 그 초안은 live가 아니어서 SO는 저장값이다.
    private static MainMinionDataSO[] Evolutions(Entry e)=>Refs(e,"evolutions",Main(e).evolutions);
    private static bool Evolved(Entry e)=>PendingOn(e,"isEvolvedForm",Main(e).isEvolvedForm);
    private bool EvolvedForm(MainMinionDataSO c)=>Minions().FirstOrDefault(x=>x.source==c) is Entry x ? Evolved(x) : c.isEvolvedForm;
    // 이 소환수를 진화 형태로 가진 소환수(삭제 표시 제외, 초안 먼저).
    private Entry[] Parents(Entry e)=>Minions().Where(p=>p.source!=e.source && !Removed(p) && Evolutions(p).Contains(Main(e))).ToArray();
    private HashSet<MainMinionDataSO> Ancestors(MainMinionDataSO m)
    {
        var all=Minions().Select(Main).ToArray();
        var found=new HashSet<MainMinionDataSO>(); var queue=new Queue<MainMinionDataSO>(); queue.Enqueue(m);
        while(queue.Count>0){ var x=queue.Dequeue(); foreach(var p in all) if(p.evolutions?.Contains(x)==true && found.Add(p)) queue.Enqueue(p); }
        return found;
    }
    // 진화 형태 후보: 진화형이고 자기·조상(순환)이 아니며 다른 소환수의 진화 형태가 아닌 것. 진화 전이 둘이면 계열 판정(InventoryManager.FamilyRoot)이 첫 진화 전만 본다.
    // 기본형을 진화 형태로 쓰려면 그 소환수의 '진화로만 얻음'을 먼저 켜고, 다른 소환수의 형태를 옮기려면 원래 진화 전에서 ×하고 저장한다.
    private bool EvolutionCandidate(MainMinionDataSO m,Entry x)=>x.source is MainMinionDataSO c && c!=m && c.isEvolvedForm && !Ancestors(m).Contains(c) &&
        !Minions().Any(p=>p.source!=m && !Removed(p) && Main(p).evolutions?.Contains(c)==true);

    // 확인 필요. 제목은 Micro 8로 경고 줄 버튼(122px)에 들어간다. field는 누르면 그 탭(MinionTabOf)으로 가서 스크롤할 줄이다.
    // 얻을 수 없음(진화형인데 진화 전이 없음)은 경고가 아니라 목록 요약 '꺼짐'과 경고 줄의 쉬는 문구다.
    private List<(string field,string title,string text)> MinionWarnings(Entry e)
    {
        var m=Main(e); var list=new List<(string field,string title,string text)>();
        bool variant=IsItemVariant(e);
        if(!variant && string.IsNullOrWhiteSpace(m.minionName)) list.Add(("minionName","이름이 비어 있음","선택·카드 화면의 이름이 비어 보입니다. 목록은 에셋 이름을 씁니다."));
        string missing=PixelText.MissingGlyphs(MonsterName(e));
        if(missing.Length>0) list.Add((variant ? "title" : "minionName","글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
            "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드)."));
        if(!string.IsNullOrEmpty(m.rewardItemData?.itemName) && m.rewardItemData.itemName!=m.minionName)
            list.Add(("minionName","카드 이름이 이름과 다름 · Unity","보상·마을 카드는 rewardItemData.itemName("+m.rewardItemData.itemName+")을 보입니다. Unity 인스펙터에서 비우면 이 이름을 따릅니다."));
        if(m.minionIcon==null) list.Add(("minionIcon","아이콘 없음","목록·슬롯·카드의 그림이 비어 보입니다."));
        if(m.minionSkill==null) list.Add(("minionSkill","스킬 없음","우클릭 스킬이 없어 활성 소환수가 시전하지 않습니다."));
        else if(m.minionSkill is MinionActionSkillSO skill && !(skill.useHitBox && skill.hitBoxPrefab!=null))
            list.Add(("minionSkill","스킬 판정 없음 · Unity","우클릭 스킬에 판정(useHitBox·hitBoxPrefab)이 없습니다. 판정 프리팹은 Unity 인스펙터에서 연결합니다."));
        if(m.minionSkill!=null && SkillUsers(m.minionSkill) is {Length:>1} sharing)
            list.Add(("minionSkill","스킬을 "+sharing.Length+"곳이 함께 씀","우클릭 스킬을 "+string.Join(", ",MonsterLabels(sharing))+"이(가) 함께 씁니다. 고치면 모두 바뀝니다. "+
                "스킬 탭의 [이 소환수 전용으로 분리]로 나눕니다."));
        if(DashBadge(e)=="히트박스 없음")
            list.Add(("dashModifier/hitCount","대쉬 히트박스 없음","대쉬 공격에 피해 설정은 있지만 전용 히트박스(dashModifier.hitBoxPrefab)와 플레이어 프리팹의 기본 히트박스가 "+
                "모두 비어 판정이 나지 않습니다. Unity 인스펙터에서 연결합니다."));
        var forms=Evolutions(e).Where(c=>c!=null).ToArray();
        if(forms.Contains(m)) list.Add(("evolutions","진화 형태에 자기 자신","진화 형태에 이 소환수 자신이 들어 있습니다."));
        int cards=RewardSelectionUI.CardCount;   // 진화 보상도 보상창 프리팹 한 장에 형태 하나다
        if(forms.Count(c=>c!=m)>cards) list.Add(("evolutions","진화 형태 "+(cards+1)+"개 이상","진화 보상 카드는 "+cards+"장이라 "+(cards+1)+"번째 형태부터 나오지 않습니다."));
        var basic=forms.Where(c=>c!=m && !EvolvedForm(c)).Select(c=>c.minionName).ToArray();
        if(basic.Length>0) list.Add(("evolutions","진화 형태가 기본형",string.Join(", ",basic)+"은(는) 기본형이라 마을·보상 카드에도 나옵니다. 그 소환수의 '진화로만 얻음'을 켜세요."));
        var twice=forms.Where(c=>c!=m && Minions().Any(p=>p.source!=m && p.source!=c && !Removed(p) && Evolutions(p).Contains(c))).Select(c=>c.minionName).ToArray();
        if(twice.Length>0) list.Add(("evolutions","다른 소환수와 같은 진화 형태",string.Join(", ",twice)+"의 진화 전이 둘입니다. 계열 판정이 첫 진화 전만 보아 같은 계열이 두 칸에 들어갈 수 있습니다."));
        var parents=Parents(e);
        bool evolved=Evolved(e);
        if(!evolved && parents.Length>0)
            list.Add(("isEvolvedForm","기본형인데 진화로도 나옴","진화 전("+string.Join(", ",parents.Select(MonsterName))+")이 있는데 기본형이라 마을·보상 카드에도 나옵니다. '진화로만 얻음'을 켜세요."));
        if(!evolved && !Removed(e) && ItemGrowth is GrowthRegistrySO growth && growth.minionDatas.Contains(m) && !MinionSelectNPC.VillagePool(growth).Contains(m))
            list.Add(("isEvolvedForm","마을 소환수 선택에 안 나옴","마을 소환수 선택은 성장 목록의 기본형 앞 "+cards+"개만 보입니다. 이 소환수는 보상 카드에만 나옵니다."));
        var standby=m.standbyInfusions ?? new List<MinionStandbyInfusion>();
        for(int i=0;i<standby.Count;i++)
            if(standby[i]!=null && !standby[i].IsActive)
                list.Add((StandbyPath(standby,i)+"/status","현현 효과 "+(i+1)+"이 비어 있음","상태이상이 없음이거나 확률이 0이라 평타에 붙지 않습니다."));
        if(m.skillAnim?.visual==null) list.Add(("skillAnim/duration","스킬 연출 없음 · Unity","우클릭 스킬 연출 프리팹(skillAnim.visual)이 없어 인형이 보이지 않습니다. Unity 인스펙터에서 연결합니다."));
        if(m.basicAnim?.visual==null) list.Add(("basicAnim/duration","자동 공격 연출 없음 · Unity","자동 공격 연출 프리팹(basicAnim.visual)이 없어 인형이 보이지 않습니다. Unity 인스펙터에서 연결합니다."));
        return list;
    }
    // 경고 칸이 있는 하위 탭.
    private static int MinionTabOf(string field)=>Array.IndexOf(MinionTabs,
        field.StartsWith("finisher/",StringComparison.Ordinal) || field.StartsWith("basicAnim/",StringComparison.Ordinal) ? "자동 공격" :
        field.StartsWith("dashModifier/",StringComparison.Ordinal) || field.StartsWith("dashAnim/",StringComparison.Ordinal) ? "대쉬" :
        field.StartsWith("standbyInfusions/",StringComparison.Ordinal) ? "현현 효과" : "기본");
    private bool MinionUnreachable(Entry e)=>Evolved(e) && Parents(e).Length==0;
    // 목록 요약 칸(22px)은 한 가지만: ⚠n > 꺼짐(진화형인데 진화 전이 없어 얻을 수 없음) > 새(새 콘텐츠).
    private string MinionSummary(Entry e)
    {
        int warnings=MinionWarnings(e).Count;
        return warnings>0 ? "⚠"+warnings : MinionUnreachable(e) ? "꺼짐" : IsItemVariant(e) ? "새" : "";
    }

    // 플레이어 공통 규칙 값(플레이어 화면의 초안, 없으면 프리팹 값). 요약·표의 파생 값이 쓴다.
    private double PlayerRule(string key){ balance ??= new ProjectPlayerTuning(); return BalanceNumber(key,catalog.playerPrefab); }
    private bool PlayerRuleOn(string key)
    {
        balance ??= new ProjectPlayerTuning();
        int k=Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key==key);
        return balance.Value(k) is JToken v ? (bool)v : ProjectPlayerTuning.Default(k,catalog.playerPrefab) is true;
    }
    // 미리보기 열(158×148): "요약 · <탭>" y2 · 본문 y22(104, 지금 탭 기준) · 경고 줄 y130.
    private void DrawMinionAside(DraftStore.Draft d)
    {
        var aside=Aside();
        WorkshopUI.Label(aside,"요약 · "+MinionTabs[minionTab],4,2,150,16,10);
        var body=WorkshopUI.Label(aside,"",4,22,150,104,8);
        body.name="요약 본문"; body.textWrappingMode=TextWrappingModes.Normal; body.overflowMode=TextOverflowModes.Truncate; body.alignment=TextAlignmentOptions.TopLeft;
        void Show()=>body.text=MinionBrief(d.entry);
        Show(); refreshers.Add(Show);
        WarnLine(aside,()=>MinionWarnings(d.entry),()=>MinionUnreachable(d.entry) ? "얻을 수 없음 · 진화 전 없음" : null,w=>{ minionTab=MinionTabOf(w.field); minionFocus=w; });
    }
    private string MinionBrief(Entry e)
    {
        var m=Main(e);
        static string N(double v)=>WorkshopUI.Shown(v);
        static string Names(IEnumerable<string> names)=>names.DefaultIfEmpty("없음").Aggregate((a,b)=>a+", "+b);
        switch(MinionTabs[minionTab])
        {
            case "스킬":
            {
                var skill=SkillEntry();
                if(skill==null) return "우클릭 스킬 없음";
                double dm=Number(Raw(skill,"damageMultiplier")), hits=Math.Max(1,Number(Raw(skill,"hitCount")));
                string status=Raw(skill,"onHitStatus");
                var lines=new List<string>{ ContentTitle(skill)+" · 재사용 "+N(Number(Raw(skill,"cooldownTime")))+"초",
                    SkillZones(skill) ? "구역 "+N(Number(Raw(skill,"zoneCount")))+"개, 대상당 배율 ×"+N(dm)+" 그대로" : "타당 ×"+N(dm)+" × "+N(hits)+"타 = ×"+N(dm*hits),
                    "상태이상 "+(string.IsNullOrEmpty(status) ? "없음" : DesignerInspectorLabels.EnumLabel(typeof(StatusType),status)),
                    "강화 1단계 스킬 ×"+N(Number(Raw(e,"enhanceSteps/0/skillDamageMultiplier"))) };
                int users=SkillUsers(skill.source).Length;
                if(users>1) lines.Add("함께 쓰는 소환수 "+users+"곳 · 고치면 모두 바뀝니다");
                return string.Join("\n",lines);
            }
            case "자동 공격":
                return (m.finisher?.Describe() ?? "")+"\n1타 = 공격력 × "+N(m.finisher?.damageMultiplier ?? 0)+" × 강화 × 무기 × 공통 "+N(PlayerRule("autoAttackDamageMultiplier"))+
                    "(플레이어 화면)\n주기 "+N(PlayerRule("autoAttackInterval"))+"초 · 발견 범위 "+N(PlayerRule("autoAttackRange"))+" 유닛";
            case "대쉬":
                return "대쉬 공격: "+DashBadge(e)+"\n"+(m.dashModifier?.Describe() ?? "")+"\n스왑 공격 사거리 "+N(PlayerRule("dashSpeed")*PlayerRule("dashDuration"))+" 유닛(플레이어 화면)";
            case "현현 효과":
                return MinionStandbyInfusion.DescribeAll(m.standbyInfusions)+"\n현현 효과 사용: "+(PlayerRuleOn("standbyInfusionEnabled") ? "켬" : "끔")+"(플레이어 화면)";
            default:
            {
                // 카드 제목은 게임과 같은 순서: 번역 → rewardItemData.itemName → minionName(RewardProcessor.BuildMinionDisplayData).
                var card=m.rewardItemData?.localizedItemName is {IsEmpty:false} ? "번역 표" : !string.IsNullOrEmpty(m.rewardItemData?.itemName) ? m.rewardItemData.itemName : m.minionName;
                var skill=SkillEntryOf(m); var step=m.GetEnhanceStep(1); var first=TrialFirst(); var partner=TrialSecond(first);
                return "카드 제목: "+card+"\n우클릭 스킬: "+(skill!=null ? ContentTitle(skill) : m.minionSkill!=null ? m.minionSkill.name : "없음")+
                    "\n진화 전: "+Names(Parents(e).Select(MonsterName))+"\n진화: "+Names((m.evolutions ?? Array.Empty<MainMinionDataSO>()).Where(c=>c!=null).Select(c=>c.minionName))+
                    "\n시험 짝: "+(first!=null ? MonsterName(first) : "없음")+" · "+(partner!=null ? MonsterName(partner) : "없음")+"([시험 짝]에서 바꿈)"+
                    (step!=null ? "\n강화 1단계: 자동 ×"+N(step.basicAttackMultiplier)+" · 대쉬 ×"+N(step.dashDamageMultiplier)+" · 스킬 ×"+N(step.skillDamageMultiplier) : "");
            }
        }
    }
}
#endif
