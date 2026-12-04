#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

// 장비 화면의 패시브 카드와 [+ 패시브 추가] 종류 선택 창. 추가·순서·삭제는 LISTS(passives, ProjectStructure)다.
// 카드 줄은 접두 passives/@<id>/의 모든 칸이다(조건형 버프의 effects/0·effects/1… 포함). 능력치 추가·삭제 버튼과 패시브 복사는 없다.
// 능력치 칸의 단위·막힌 조합은 아이템 능력치 보정과 같다(StatEffect와 ItemStatEffect는 같은 뜻, ItemAuthoring.StatUnit·StatReason).
public sealed partial class RoomWorkshopWindow
{
    // 종류 표(이름·도움말). 도움말 첫 문장은 카드 아래 Note, 전문은 추가 창 한 줄이다.
    private static readonly (Type type,string name,string help)[] PassiveKinds=
    {
        (typeof(EquipmentStatPassive),"스탯형","들고 있는 동안 플레이어 능력치를 올립니다."),
        (typeof(EquipmentStatusPassive),"상태이상형","플레이어가 직접 낸 스킬 타격의 상태이상 확률·강도를 올립니다. 지금 게임에는 그런 타격이 없어 발동하지 않습니다."),
        (typeof(EquipmentConditionBuffPassive),"조건형 버프","전투 중 일정 시간 맞지 않으면 능력치 버프가 켜집니다. 맞으면 꺼집니다."),
        (typeof(EquipmentTriggerBuffPassive),"발동형 버프","적을 밀치거나 끌면(소환수 스킬 등) 다음 평타 피해가 오릅니다."),
        (typeof(EquipmentSwapTempoPassive),"교대 템포","Space 교대 후 정해진 시간 동안 능력치를 줍니다. 기본은 3초 평타 배율 +0.2(평타 피해 +20%)."),
        (typeof(EquipmentReactionChasePassive),"반응 추격","교대 진입 일격으로 반응형 상태이상이 터지면 정해진 시간 동안 능력치를 줍니다. 기본은 4초 공격 +3."),
    };
    // [+ 패시브 추가]·새 장비의 첫 패시브에 고를 수 있는 종류. 상태이상형은 원칙(장비는 적에게 걸지 않음, 26/12/04)에 어긋나 새로 넣지 못한다.
    // 이미 붙은 상태이상형 카드는 PassiveKinds로 이름을 찾고 경고로 알린다.
    private static readonly (Type type,string name,string help)[] AddablePassiveKinds=PassiveKinds.Where(k=>k.type!=typeof(EquipmentStatusPassive)).ToArray();
    private const string StatusPassiveRule="원칙 위반 · 장비는 적에게 상태이상을 걸지 않습니다(12/04 회의). 아군 버프(교대 템포·반응 추격 등)로 바꾸세요";
    // 상태이상형은 CharacterHealth가 플레이어 GameObject가 낸 스킬 타격에서만 굴린다(게임 동작은 바꾸지 않고 카드·경고로 알린다).
    private const string StatusPassiveIdle="지금은 발동하지 않습니다 · 플레이어가 직접 낸 스킬 타격에서만 굴리는데 게임에 그런 타격이 없습니다(소환수 스킬은 소환수가 낸 타격)";
    private static string PassivePath(EquipmentPassive p)=>"passives/@"+Uri.EscapeDataString(p.id ?? "");
    private static string LabelTail(string label)=>label.Contains(" · ") ? label.Substring(label.LastIndexOf(" · ",StringComparison.Ordinal)+3) : label;

    // 패시브 카드(아이템 효과 카드와 같은 틀): 배경 틀을 먼저 두고 줄은 상세 열에 그린 뒤 틀 높이를 맞춘다. 다음 y.
    // 틀 "패시브/<id>" · "n. 종류"(4,2) · ▲▼×(244·262·280, "패시브/<id>/위·아래·삭제") · 도움말 첫 문장 · 칸 · 메모 · "지금 단계 s: 문구"(이름 "패시브/<id>/문구").
    private int PassiveCard(RectTransform detail,int y,DraftStore.Draft d,EquipmentSO eq,int n)
    {
        var passive=eq.passives[n];
        if(passive==null) return Note(detail,y,(n+1)+". 빈 패시브 칸 · 게임에서 무시됩니다(Unity에서 정리)");
        string id=passive.id, prefix=PassivePath(passive);
        EquipmentPassive Live()=>eq.passives?.FirstOrDefault(x=>x!=null && x.id==id);   // 값을 적용할 때마다 새 원소는 다시 만들어진다
        var kind=PassiveKinds.FirstOrDefault(k=>k.type==passive.GetType());
        int top=y;
        var card=WorkshopUI.Frame(detail,"패시브/"+id,0,y,DetailW-6,20).rectTransform;
        WorkshopUI.Label(card,(n+1)+". "+(kind.name ?? passive.GetType().Name),4,2,234,16,10);
        void Structure(Action<Dictionary<string,string>,JObject> change)=>Safe(()=>{ DraftStore.Edit(d,change); Draw(page); });
        WorkshopUI.Button(card,"▲",244,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,eq,"passives",id,-1)),false,"패시브/"+id+"/위").interactable=n>0;
        WorkshopUI.Button(card,"▼",262,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,eq,"passives",id,1)),false,"패시브/"+id+"/아래").interactable=n<eq.passives.Count-1;
        WorkshopUI.Button(card,"×",280,2,16,16,()=>Structure((f,v)=>ProjectStructure.RemoveElement(f,v,eq,"passives",id)),false,"패시브/"+id+"/삭제");
        y+=22;
        if(passive is EquipmentStatusPassive)
        {
            y=Note(detail,y,StatusPassiveIdle);
            detail.GetChild(detail.childCount-1).GetComponent<TMP_Text>().color=Warn;
        }
        if(!string.IsNullOrEmpty(kind.help)) y=Note(detail,y,kind.help.Split(new[]{". "},StringSplitOptions.None)[0].TrimEnd('.')+".");
        foreach(var f in d.fields.Where(f=>f.path.StartsWith(prefix+"/",StringComparison.Ordinal)).ToArray())
        {
            if(f.path==prefix+"/label") continue;
            // 능력치 한 조각(effect, effects/0 …)이면 같은 조각의 statType·isPercent가 단위와 막힌 조합을 정한다.
            string owner=f.path.Substring(0,f.path.LastIndexOf('/')), leaf=f.path.Substring(owner.Length+1);
            bool stat=d.byPath.ContainsKey(owner+"/statType") && d.byPath.ContainsKey(owner+"/isPercent");
            bool Percent()=>On(d.Value(d.byPath[owner+"/isPercent"]));
            Func<(float,string)> unit=null; Func<int,string> blocked=null;
            if(stat && leaf is "value" or "valuePerLevel")
                unit=()=>ItemAuthoring.StatUnit(new ItemStatEffect{statType=(StatType)Enum.Parse(typeof(StatType),d.Value(d.byPath[owner+"/statType"])),isPercent=Percent()});
            if(stat && leaf=="statType")
            {
                var names=Enum.GetNames(typeof(StatType));
                blocked=i=>ItemAuthoring.StatReason((StatType)Enum.Parse(typeof(StatType),names[i]),Percent());
            }
            y=FieldRow(detail,y,d,f.path,label:LabelTail(f.label),unitOf:unit,redraw:stat && leaf is "statType" or "isPercent",disabledReason:blocked);
        }
        y=FieldRow(detail,y,d,prefix+"/label",label:"메모");
        var shown=WorkshopUI.Label(detail,"",2,y,DetailW-8,12,8);
        shown.name="패시브/"+id+"/문구"; shown.overflowMode=TextOverflowModes.Truncate;
        void Show()=>shown.text="지금 단계 "+eq.upgradeStage+": "+(Live()?.Describe(eq.upgradeStage) ?? "");
        Show(); refreshers.Add(Show);
        y+=14;
        card.sizeDelta=new Vector2(DetailW-6,y-top+2);
        return y+6;
    }
    // [+ 패시브 추가]: 종류 하나 = 버튼(id "패시브 종류/<이름>") + 도움말 한 줄. 고르면 LISTS에 새 원소(목록 끝)를 더한다.
    private void OpenPassiveKinds(DraftStore.Draft d,EquipmentSO eq)
    {
        var box=WorkshopUI.Frame(WorkshopUI.Overlay(content,"패시브 종류 선택"),"패시브 종류",160,40,320,12+AddablePassiveKinds.Length*34).rectTransform;
        for(int i=0;i<AddablePassiveKinds.Length;i++)
        {
            var kind=AddablePassiveKinds[i];
            WorkshopUI.Button(box,kind.name,8,8+i*34,304,18,()=>Safe(()=>{
                WorkshopUI.CloseOverlay();
                DraftStore.Edit(d,(f,_)=>ProjectStructure.AddElement(f,eq,"passives",kind.type));
                Draw(page);
            }),false,"패시브 종류/"+kind.name);
            WorkshopUI.Label(box,kind.help,10,27+i*34,300,12,8).overflowMode=TextOverflowModes.Truncate;
        }
    }
}
#endif
