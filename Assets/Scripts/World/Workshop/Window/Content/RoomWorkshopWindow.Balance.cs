#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Kind = ProjectPlayerTuning.Kind;

// 플레이어 화면: ProjectPlayerTuning.Knobs를 묶음 하나씩(이동·공격 | 대쉬 | 소환수 규칙) 보인다. 한 줄 = 한 값, 줄 이름 = 제목(고정 id).
// 숫자 줄은 C6 계약대로 줄 아래 "−"·"값"·"+"이고, 켜기·고르기 줄은 "값"이다. 프리팹 값과 다른 줄은 라벨이 민트이고 [원본 n](id "원본")이 보인다.
// 저장하면 DATA BALANCE/PLAYER/<묶음 파일>에 쓰고 다음 플레이어 생성부터 적용된다(PlayerController.Awake → ApplyTo).
public sealed partial class RoomWorkshopWindow
{
    private ProjectPlayerTuning balance;
    private int playerGroup;

    private void DrawBalance()
    {
        balance ??= new ProjectPlayerTuning();
        var prefab=catalog.playerPrefab;
        WorkshopUI.Label(content,"플레이어",12,33,60,20,15);
        WorkshopUI.Choice(content,"플레이어 묶음",76,33,270,18,ProjectPlayerTuning.Groups,()=>playerGroup,i=>{playerGroup=i;Draw(page);});
        string group=ProjectPlayerTuning.Groups[playerGroup];
        int y=BodyY;
        for(int k=0;k<ProjectPlayerTuning.Knobs.Length;k++)
            if(ProjectPlayerTuning.Knobs[k].group==group){ BalanceRow(k,y,prefab); y+=28; }
        string reach=WorkshopUI.Shown(BalanceNumber("dashSpeed",prefab)*BalanceNumber("dashDuration",prefab));
        if(group=="소환수 규칙") WorkshopUI.Label(content,"스왑 공격 사거리 = 대쉬 속도 × 대쉬 시간 = "+reach+" 유닛 · 대쉬 묶음 값",8,y+2,462,14,8).name="파생";
        var aside=Aside();
        WorkshopUI.Label(aside,"반영",6,4,146,16,12);
        var note=WorkshopUI.Label(aside,"다음 플레이어 생성부터(층 이동·시험 시작) 적용됩니다."+(group switch
        {
            "대쉬"=>"\n\n대쉬 거리 = 속도 × 시간 = "+reach+" 유닛. 소환수 대쉬 공격과 스왑 공격의 사거리도 이 거리입니다.",
            "소환수 규칙"=>"\n\n자동 공격 1타 = 공격력 × 소환수 배율 × 강화 × 무기 × 공통 배율",
            _=>"",
        }),6,22,146,100,8);
        note.textWrappingMode=TextWrappingModes.Normal; note.overflowMode=TextOverflowModes.Truncate; note.alignment=TextAlignmentOptions.TopLeft;
        // 소환수별 값(자동 공격·대쉬·현현 효과)은 소환수 화면이다. 뒤로가기가 이 화면으로 돌아온다.
        HintOn(WorkshopUI.Button(aside,"소환수 화면",4,126,150,18,()=>Safe(()=>OpenMinions(null)),false,"소환수 화면 열기"),"소환수 화면  ·  소환수별 자동 공격·대쉬·현현 효과");
        HelpBox();
        ShowHelp("줄에 마우스를 올리면 설명이 보입니다.","");
        HintOn(Btn("변경 취소",8,ActionsY,72,22,()=>RevertTitle(()=>{balance.Revert();Draw(page);})),RevertHint);
        HintOn(Btn("프로젝트에 저장",504,ActionsY,128,22,SaveBalance,true),SaveHint);
    }
    // 줄(8,y,462,26): 라벨(0,180) · 값(184: 숫자 110, 켜기 110, 고르기 180) · 단위(298,40) · [원본 n](384,74).
    private void BalanceRow(int k,int y,GameObject prefab)
    {
        var n=ProjectPlayerTuning.Knobs[k];
        var row=WorkshopUI.Box(content,n.title,8,y,462,26,Color.clear).rectTransform;
        var caption=WorkshopUI.Label(row,n.title,0,0,180,26,10);
        var field=ProjectPlayerTuning.Field(k);
        object original=ProjectPlayerTuning.Default(k,prefab);
        if(field==null || original==null){ WorkshopUI.Label(row,"필드 없음: "+n.key,184,0,270,26,8); return; }
        void Write(JToken v)=>Safe(()=>{ if(v==null) balance.Reset(k); else balance.Set(k,v); Draw(page); });
        var names=n.kind==Kind.Choice ? Enum.GetNames(field.FieldType) : null;
        string[] labels=names?.Select(s=>ChoiceLabel(field.FieldType,s)).ToArray();
        string ShownValue(object v)=>n.kind switch
        {
            Kind.Toggle=>(bool)v ? "켜짐" : "꺼짐", Kind.Choice=>ChoiceLabel(field.FieldType,v.ToString()),
            _=>WorkshopUI.Shown(Convert.ToDouble(v))+n.unit,
        };
        object current=balance.Value(k) is JToken token ? n.kind switch
        {
            Kind.Toggle=>(object)(bool)token, Kind.Choice=>(string)token, _=>(double)token,
        } : original;
        if(n.kind is Kind.Number or Kind.Whole)
            WorkshopUI.Stepper(row,null,184,3,110,()=>Convert.ToDouble(current),v=>Write(v),n.step,n.min,n.max);
        else if(n.kind==Kind.Toggle) WorkshopUI.Toggle(row,"값",184,3,110,()=>(bool)current,on=>Write(on));
        else WorkshopUI.Picker(row,content,"값",184,3,180,labels,()=>Array.IndexOf(names,current.ToString()),i=>Write(names[i]));
        if(n.unit!=null) WorkshopUI.Label(row,n.unit,298,0,40,26,8);
        bool changed=ShownValue(current)!=ShownValue(original);
        caption.color=changed ? WorkshopUI.Mint : WorkshopUI.Paper;
        var reset=WorkshopUI.Button(row,"원본 "+ShownValue(original),384,3,74,20,()=>Write(null),false,"원본");
        PixelText.Configure(reset.GetComponentInChildren<TMP_Text>(),8);
        WorkshopTip.Clipped(reset);
        reset.gameObject.SetActive(changed);
        string range=n.kind is Kind.Number or Kind.Whole ? " · "+WorkshopUI.Shown(n.min)+"~"+WorkshopUI.Shown(n.max) : "";
        string help=n.title+(n.unit!=null ? " · "+n.unit : "")+range+"\n"+DesignerInspectorLabels.Describe(field).help;
        WorkshopUI.Hover(row,()=>ShowHelp(help,n.file+" · "+n.key));
        foreach(var s in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(s,()=>ShowHelp(help,n.file+" · "+n.key));
    }
    // InspectorName의 괄호 설명은 뺀다("대기 소환수 (필드에 없는 쪽)" → "대기 소환수"). 선택기 칸(100px)에 들어가게.
    private static string ChoiceLabel(Type type,string name)
    {
        string label=DesignerInspectorLabels.EnumLabel(type,name);
        int cut=label.IndexOf(" (",StringComparison.Ordinal);
        return cut>0 ? label.Substring(0,cut) : label;
    }
    // 초안 값, 없으면 프리팹 값(파생 줄·반영 칸).
    private double BalanceNumber(string key,GameObject prefab)
    {
        int k=Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key==key);
        return balance.Value(k) is JToken v ? (double)v : Convert.ToDouble(ProjectPlayerTuning.Default(k,prefab));
    }
    private void SaveBalance()
    {
        balance.Save();
        Draw(page);
        Say("DATA 저장됨 · 다음 플레이어 생성부터 적용");
    }
}
#endif
