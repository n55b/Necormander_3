#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 소환수 화면의 대기 효과 탭(효과 카드 ▲▼×·[+ 효과 추가])과 일괄 확률(미리보기 → [적용]).
// 행 추가·순서·삭제는 LISTS/standbyInfusions(ProjectStructure)이고 값은 standbyInfusions/@<id>/…다. 행이 없는 소환수(전사)는 그대로 둔다.
// 일괄 [적용]은 행이 있는 소환수의 초안에만 쓴다(문서마다 실행 취소 한 번). 저장은 [모두 저장](Ctrl+Shift+S)이다.
public sealed partial class RoomWorkshopWindow
{
    private double standbyBulkInput=50;   // 일괄 확률 입력(%)
    private double? standbyBulk;          // 미리보기 중인 일괄 확률(%). 있으면 상세 열 자리에 미리보기를 그린다
    private const string StandbyLists="LISTS/standbyInfusions/";

    // 대기 효과 탭: 대표 상태 · 효과 카드 · [+ 효과 추가] · 일괄. 카드 순서는 살아 있는 목록(고른 소환수는 초안이 live)이다.
    private int DrawMinionStandby(RectTransform detail,DraftStore.Draft d)
    {
        var m=Main(d.entry); var list=m.standbyInfusions ?? new List<MinionStandbyInfusion>();
        var (status,from)=StandbyStatus(d.entry);
        int y=Note(detail,2,"대표 상태 "+MinionStandbyInfusion.StatusLabel(status)+"("+(from ?? "기본")+") · [+ 효과 추가]가 이 상태로 시작합니다");
        if(list.Count==0) y=Note(detail,y,"대기 효과 없음 · 대기 칸에 있어도 평타에 묻는 효과가 없습니다");
        for(int n=0;n<list.Count;n++) y=StandbyCard(detail,y,d,m,n);
        WorkshopUI.Button(detail,"+ 효과 추가",2,y,90,18,()=>Safe(()=>{
            DraftStore.Edit(d,(files,values)=>{
                string path="standbyInfusions/@"+ProjectStructure.AddElement(files,m,"standbyInfusions",typeof(MinionStandbyInfusion));
                values[path+"/status"]=status.ToString(); values[path+"/chance"]="0.5";
            });
            Draw(page);
        }),false,"대기 효과 추가");
        y=Note(detail,y+24,"효과마다 휘두르기 1회마다 따로 추첨합니다(여러 개가 함께 붙을 수 있음)\n대기 효과를 쓸지는 플레이어 화면 · 상태이상 수치는 상태이상 화면");
        Section(detail,ref y,"일괄");
        var row=WorkshopUI.Box(detail,"일괄 확률",0,y,DetailW-6,24,Color.clear);
        WorkshopUI.Label(row.transform,"일괄 확률",0,0,118,22,10);
        WorkshopUI.Stepper(row.transform,null,120,1,90,()=>standbyBulkInput,v=>standbyBulkInput=v,1,0,100);
        WorkshopUI.Label(row.transform,"%",212,0,24,22,10);
        HintOn(WorkshopUI.Button(row.transform,"미리보기",238,1,58,20,()=>Safe(()=>{ standbyBulk=standbyBulkInput; Draw(page); }),false,"일괄 미리보기"),
            "미리보기  ·  모든 소환수의 대기 효과 확률을 이 값으로 바꾸면 어떻게 되는지 봅니다");
        return Note(detail,y+26,"행이 있는 소환수의 초안에만 씁니다 · 저장은 모두 저장")+4;
    }
    // 효과 카드(아이템 효과 카드와 같은 모양): 머리 "효과 n · <짧은 설명>" ▲▼× · 상태이상 · 확률 · 적용 타 · 지속 시간.
    private int StandbyCard(RectTransform detail,int y,DraftStore.Draft d,MainMinionDataSO m,int n)
    {
        var list=m.standbyInfusions;
        if(list[n]==null) return Note(detail,y,"효과 "+(n+1)+" · 빈 칸 · 게임에서 무시됩니다(Unity에서 정리)");
        string id=list[n].id, prefix=StandbyPath(list,n);
        int top=y;
        var card=WorkshopUI.Frame(detail,"대기/"+id,0,y,DetailW-6,20).rectTransform;
        var head=WorkshopUI.Label(card,"",4,2,234,16,10); head.overflowMode=TextOverflowModes.Truncate;
        void Head()=>head.text="효과 "+(n+1)+" · "+(m.standbyInfusions?.FirstOrDefault(x=>x!=null && x.id==id)?.DescribeShort() ?? "");
        Head(); refreshers.Add(Head);
        void Structure(Action<Dictionary<string,string>,JObject> change)=>Safe(()=>{ DraftStore.Edit(d,change); Draw(page); });
        WorkshopUI.Button(card,"▲",244,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,m,"standbyInfusions",id,-1)),false,"대기/"+id+"/위").interactable=n>0;
        WorkshopUI.Button(card,"▼",262,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,m,"standbyInfusions",id,1)),false,"대기/"+id+"/아래").interactable=n<list.Count-1;
        WorkshopUI.Button(card,"×",280,2,16,16,()=>Structure((f,v)=>ProjectStructure.RemoveElement(f,v,m,"standbyInfusions",id)),false,"대기/"+id+"/삭제");
        y+=22;
        foreach(string leaf in new[]{"status","chance","swings","duration"}) y=MinionRow(detail,y,d,prefix+"/"+leaf,choices:leaf=="swings" ? Swings : null);
        card.sizeDelta=new Vector2(DetailW-6,y-top+2);
        return y+6;
    }
    // 값 경로 앞부분: 키가 있으면 "standbyInfusions/@<id>", 비었으면 순서 번호(ProjectParameters와 같다).
    private static string StandbyPath(IList<MinionStandbyInfusion> list,int i)=>
        "standbyInfusions/"+(string.IsNullOrEmpty(list[i]?.id) ? i.ToString(CultureInfo.InvariantCulture) : "@"+Uri.EscapeDataString(list[i].id));
    // 대표 상태(옛 창과 같다): 스킬 → 자동 공격 → 대쉬 순 첫 상태이상과 그 출처(초안 값). 없으면 빙결.
    private (StatusType status,string from) StandbyStatus(Entry e)
    {
        foreach(var (owner,path,from) in new[]{(SkillEntryOf(Main(e)),"onHitStatus","스킬"),(e,"finisher/onHitStatus","자동 공격"),(e,"dashModifier/onHitStatus","대쉬")})
            if(owner!=null && Enum.TryParse(Raw(owner,path),out StatusType s) && s!=StatusType.None) return (s,from);
        return (StatusType.Freeze,null);
    }

    // 그 초안의 대기 효과 행(값 경로 앞부분, 지금 확률). 살아 있는 목록(live가 아니면 저장된 구조) + 초안이 더한 새 행 − 초안이 지운 행.
    private static List<(string path,double chance)> StandbyRows(DraftStore.Draft d)
    {
        var list=Main(d.entry).standbyInfusions ?? new List<MinionStandbyInfusion>();
        var paths=Enumerable.Range(0,list.Count).Where(i=>list[i]!=null).Select(i=>StandbyPath(list,i)).ToList();
        foreach(var (file,json) in d.files)
        {
            if(!file.StartsWith(StandbyLists,StringComparison.Ordinal)) continue;
            string path="standbyInfusions/@"+Uri.EscapeDataString(file.Substring(StandbyLists.Length,file.Length-StandbyLists.Length-5));
            var data=JObject.Parse(json);
            if(data["removed"]?.Value<bool>()==true) paths.Remove(path);
            else if(data["type"]!=null && !paths.Contains(path)) paths.Add(path);
        }
        double fresh=new MinionStandbyInfusion().chance;   // live가 아닌 초안의 새 행은 필드가 없다(값이 없으면 새 원소 기본값)
        return paths.Select(p=>(p,d.byPath.TryGetValue(p+"/chance",out var f) ? Number(d.Value(f)) : d.values.TryGetValue(p+"/chance",out var v) ? Number((string)v) : fresh)).ToList();
    }
    // 일괄 확률 percent(%)로 바뀌는 행: 삭제 표시 밖 소환수마다 그 초안(없으면 연다)의 행 중 확률이 다른 것. k는 소환수 안 순서(1부터).
    private List<(DraftStore.Draft d,int k,string path,double chance)> StandbyBulkRows(double percent)=>
        Minions().Where(e=>!Removed(e)).SelectMany(e=>{
            var d=DraftStore.Find(e.Document) ?? DraftStore.Open(e);
            return StandbyRows(d).Select((r,i)=>(d,i+1,r.path,r.chance));
        }).Where(r=>Math.Abs(r.chance*100-percent)>1e-4).ToList();
    // 일괄 미리보기(상세 열 자리, 생성 창과 같은 틀): 머리 · 바뀌는 행(최대 8 + 외 n개, 이름 "일괄 줄") · 바뀌지 않는 소환수 수 · [적용][취소].
    private void DrawStandbyBulk(double percent)
    {
        var box=WorkshopUI.Frame(content,"Standby bulk",DetailX,BodyY,DetailW,DetailH).rectTransform;
        string n=WorkshopUI.Shown(percent);
        WorkshopUI.Label(box,"대기 효과 일괄 확률 · "+n+"%",8,6,DetailW-16,16,12);
        int y=Note(box,28,"모든 소환수의 대기 효과 확률을 "+n+"%로 · 초안에만 씁니다");
        var rows=StandbyBulkRows(percent);
        foreach(var r in rows.Take(8))
        {
            var line=WorkshopUI.Label(box,MonsterName(r.d.entry)+" 효과 "+r.k+": "+WorkshopUI.Shown(r.chance*100)+"% → "+n+"%",10,y,DetailW-20,12,8);
            line.name="일괄 줄"; line.overflowMode=TextOverflowModes.Truncate;
            y+=13;
        }
        if(rows.Count>8) y=Note(box,y,"외 "+(rows.Count-8)+"개");
        int still=Minions().Count(e=>!Removed(e))-rows.Select(r=>r.d).Distinct().Count();
        y=Note(box,y+4,"바뀌지 않는 소환수 "+still+"개 · 대기 효과가 없거나 이미 "+n+"%");
        if(rows.Count==0) Note(box,y,"바꿀 행이 없습니다");
        var apply=WorkshopUI.Button(box,"적용",8,DetailH-30,80,22,()=>Safe(()=>ApplyStandbyBulk(percent)),true,"일괄 적용");
        apply.interactable=rows.Count>0;
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ standbyBulk=null; Draw(page); },false,"일괄 취소");
    }
    // 소환수마다 DraftStore.Edit 한 번(실행 취소 한 번). 판 차이로 막힌 초안은 건너뛰고 이름을 알린다. 원본값과 같으면 키를 지운다(DraftStore.Set과 같다).
    private void ApplyStandbyBulk(double percent)
    {
        string text=((float)(percent/100)).ToString(CultureInfo.InvariantCulture);
        var skipped=new List<string>(); int done=0;
        foreach(var group in StandbyBulkRows(percent).GroupBy(r=>r.d))
        {
            var d=group.Key;
            if(d.Blocked!=null){ skipped.Add(MonsterName(d.entry)); continue; }
            DraftStore.Edit(d,(_,values)=>{
                foreach(var r in group)
                {
                    string key=r.path+"/chance";
                    if(d.byPath.TryGetValue(key,out var f) && ProjectParameters.Original(d.entry.source,f)==text) values.Remove(key); else values[key]=text;
                }
            });
            done++;
        }
        standbyBulk=null; Draw(page);
        Say(done+"개 소환수 초안에 넣었습니다 · 모두 저장 Ctrl+Shift+S"+(skipped.Count>0 ? " · 판 차이로 건너뜀: "+string.Join(", ",skipped) : ""));
    }
}
#endif
