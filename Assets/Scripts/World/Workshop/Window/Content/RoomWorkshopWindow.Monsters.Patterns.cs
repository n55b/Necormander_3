#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Entry = ProjectParameterBindings.Entry;

// 몬스터 화면의 AI 탭·미리보기 [도식]·이 적 전용으로 복제. 고른 적의 패턴 문서(BALANCE/ENEMY 또는 BALANCE/MINION/<패턴 GUID>, 새 콘텐츠는 CATALOG/VARIANTS/<id>)를 편집한다.
// 패턴은 여러 적이 함께 쓰는 SO라 초안을 live로 만들지 않는다. 값은 d.Value로 읽고, 저장하면 살아 있는 패턴에 들어간다(시험 F6은 미저장 초안을 미리 적용한다).
// AI 탭에서는 Ctrl+S·Ctrl+Z·[변경 취소]가 패턴 초안을 고친다(MonsterDraft). 패턴의 동작 코드(AIPatternSO 런타임)는 건드리지 않는다.
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft patternDraft;

    // 고른 적의 지금 패턴(적 초안은 live라 미저장 선택도 반영). 비었거나 카탈로그 밖이면 null.
    private Entry PatternEntry()=>(monsterDraft?.entry.source as EnemyMinionDataSO)?.aiPattern is AIPatternSO p ? EnsureCatalog().FirstOrDefault(e=>e.source==p) : null;
    // 그 패턴의 초안. 패턴이 바뀔 때만 DraftStore.Open(깨끗하면 디스크를 다시 읽음)을 부른다.
    private DraftStore.Draft OpenPattern()
    {
        var e=PatternEntry();
        return patternDraft=e==null ? null : patternDraft!=null && patternDraft.entry.source==e.source ? patternDraft : DraftStore.Open(e);
    }
    // 이 패턴을 쓰는 적(원본+새 콘텐츠, 살아 있는 SO). 패턴을 가리키는 칸은 적의 aiPattern뿐이다.
    private Entry[] PatternUsers(ScriptableObject pattern)=>Enemies().Where(e=>((EnemyMinionDataSO)e.source).aiPattern==pattern).ToArray();

    // AI 탭: 패턴 이름(새 콘텐츠는 이름 칸) · 종류와 함께 쓰는 적 · [이 적 전용으로 복제] · Header 묶음별 칸 · 코드 경로. 다음 y를 돌려준다.
    // 실행 상태 칸([WorkshopReadOnly])은 저장할 값이 아니라 그리지 않는다. 프리팹·곡선은 Fields에 없다(Unity 인스펙터).
    private int DrawMonsterPattern(RectTransform detail)
    {
        var d=patternDraft; int y=2;
        if(d==null) return Note(detail,y,"AI 패턴이 없습니다 · 능력치 탭의 AI 패턴 줄에서 고르세요")+4;
        var e=d.entry;
        Section(detail,ref y,ContentTitle(e));
        if(IsItemVariant(e)) y=TitleRow(detail,y,d,null,MonsterTitleHelp);
        var users=PatternUsers(e.source);
        string kind=Regex.Replace(e.source.GetType().Name,"(AIPattern|Pattern)?SO$","");   // DualSplitAIPatternSO → DualSplit
        y=Note(detail,y,"종류 "+kind+" · "+(users.Length>1 ? "이 패턴을 "+users.Length+"곳이 함께 씁니다: "+string.Join(", ",MonsterLabels(users))+" · 고치면 모두 바뀝니다." : "이 적만 씁니다."));
        if(users.Length>1)
        {
            HintOn(WorkshopUI.Button(detail,"이 적 전용으로 복제",2,y,120,18,()=>Safe(ClonePatternForMonster),false,"패턴 전용 복제"),
                "이 적 전용으로 복제  ·  패턴을 새 콘텐츠로 복제해 이 적만 쓰게 합니다. 다른 적은 그대로입니다");
            y+=22;
        }
        string group=null; bool first=true;
        foreach(var f in d.fields.Where(f=>!f.readOnly).ToArray())
        {
            if(first || f.group!=group){ Section(detail,ref y,f.group ?? "패턴"); group=f.group; first=false; }
            // 2페이즈 데이터(궁수 phase2Data)는 2페이즈 표시가 켜진 적만 고른다.
            y=FieldRow(detail,y,d,f.path,refFilter:f.IsReference ? (Func<Entry,bool>)(x=>x.source is EnemyMinionDataSO m && m.isPhaseVariant) : null);
        }
        return Note(detail,y+4,"문서 "+e.Document+" · "+Basis(d)+"\n프리팹·곡선은 Unity 인스펙터에서 고칩니다")+4;
    }

    // [도식]: 감지 범위·공격 사거리와 패턴의 거리 칸(경로에 Range·Distance·Radius가 든 실수, 값 > 0, 최대 6개)을 한 눈금의 막대로 보인다.
    // 줄 12px(이름 "도식/<경로>"): 라벨(4,66) · 막대(72,80×5). 눈금 끝 = 보이는 값 중 30 이하의 최댓값(없으면 30). 30을 넘는 값(마법사 감지 10000)은
    // 끝까지 채우고 라벨 뒤에 "넓음". 값은 적·패턴 초안(미저장 반영)이고 refresher가 막대 폭과 라벨만 고친다. 최대 8줄 + 눈금 줄 = y22~130.
    private static readonly Regex DiagramFields=new("Range|Distance|Radius");
    private void DrawMonsterDiagram(RectTransform aside)
    {
        var lines=new List<(string path,string label,Color color,Func<double> read)>();
        void Add(DraftStore.Draft d,ProjectParameters.Field f,Color color)=>lines.Add((f.path,f.label,color,()=>Number(d.Value(f))));
        var enemy=monsterDraft; var pattern=patternDraft;
        Add(enemy,enemy.byPath["detectRange"],new Color(WorkshopUI.Paper.r,WorkshopUI.Paper.g,WorkshopUI.Paper.b,.5f));
        Add(enemy,enemy.byPath["attackRange"],WorkshopUI.Mint);
        var extra=pattern==null ? Array.Empty<ProjectParameters.Field>() : pattern.fields.Where(f=>!f.readOnly && (f.type==typeof(float) || f.type==typeof(double)) &&
            DiagramFields.IsMatch(f.path) && Number(pattern.Value(f))>0).ToArray();
        foreach(var f in extra.Take(6)) Add(pattern,f,WorkshopUI.Paper);
        var bars=new List<(TMP_Text label,Image fill)>();
        for(int i=0;i<lines.Count;i++)
        {
            var row=WorkshopUI.Rect(aside,"도식/"+lines[i].path,4,22+i*12,150,12);
            var label=WorkshopUI.Label(row,"",0,0,66,12,8); label.overflowMode=TextOverflowModes.Truncate;
            var track=WorkshopUI.Box(row,"막대",68,4,80,5,WorkshopUI.ButtonColor); track.raycastTarget=false;
            var fill=WorkshopUI.Box(track.transform,"채움",0,0,0,5,lines[i].color); fill.raycastTarget=false;
            bars.Add((label,fill));
        }
        var scale=WorkshopUI.Label(aside,"",4,22+lines.Count*12,150,12,8); scale.name="도식 눈금";
        void Show()
        {
            var values=lines.Select(l=>l.read()).ToArray();
            double end=values.Where(v=>v>0 && v<=30).DefaultIfEmpty(30).Max();
            for(int i=0;i<lines.Count;i++)
            {
                bool wide=values[i]>30;
                bars[i].label.text=lines[i].label+(wide ? " 넓음" : "");
                bars[i].fill.rectTransform.sizeDelta=new Vector2(wide ? 80 : Mathf.Round(80*(float)Math.Clamp(values[i]/end,0,1)),5);
            }
            scale.text="0 · "+WorkshopUI.Shown(end/2)+" · "+WorkshopUI.Shown(end)+" 유닛"+(extra.Length>6 ? " · 외 "+(extra.Length-6)+"개" : "");
        }
        Show(); refreshers.Add(Show);
    }

    // 이 적 전용으로 복제(보상 저장): ① 패턴 변형 생성 → ② 바인딩 → ③ 적 aiPattern = 새 id → ④ 적 문서 저장.
    // ③④가 실패하면 적 초안을 되돌리고(복제 전에 깨끗했다) 방금 만든 폴더만 지운다. 문서 둘을 묶는 저널은 만들지 않는다.
    private void ClonePatternForMonster()
    {
        var enemy=monsterDraft; var source=patternDraft.entry;
        if(enemy.Dirty) throw new InvalidOperationException("적의 변경값을 저장한 뒤 복제하세요");
        if(patternDraft.Dirty) throw new InvalidOperationException("패턴 변경값을 저장하거나 변경 취소한 뒤 복제하세요");   // Create는 저장된 값을 복사한다
        if((enemy.Blocked ?? patternDraft.Blocked) is string blocked) throw new InvalidOperationException(blocked);   // 적 저장이 막혀 폴더만 만들고 되돌리게 된다
        string name=MonsterName(enemy.entry); if(name.Length>58) name=name.Substring(0,58);   // title은 64자까지(" 전용 패턴" 6자)
        string id=ProjectContentVariants.Create(source,name+" 전용 패턴");
        dataCatalog=null; var created=EnsureCatalog().First(e=>e.id==id);   // 바인딩: 새 패턴 복사본이 생긴다
        int undo=enemy.undo.Count;
        try
        {
            DraftStore.Set(enemy,enemy.byPath["aiPattern"],id);
            DraftStore.Save(enemy);
        }
        catch
        {
            DraftStore.Revert(enemy);                                          // 지울 id를 든 미저장 초안을 남기지 않는다
            while(enemy.undo.Count>undo) enemy.undo.Pop();                     // Ctrl+Z가 지운 id를 되살리지 않게 Set·Revert의 실행 취소 칸도 뺀다
            DraftStore.Forget(created.Document); ProjectContentVariants.Purge(created,fresh:true);   // 방금 만든 폴더만(Git 검사 없음)
            dataCatalog=null;                                                  // ReloadCheckout이 변형 SO를 새로 만든다. 적이 변형이면 옛 source는 파괴됐다
            SelectMonster(EnsureCatalog().First(e=>e.Document==enemy.entry.Document));   // 새 엔트리로 다시 연다(source가 다르면 디스크에서 새 초안)
            Draw(page);
            throw;
        }
        patternDraft=DraftStore.Open(created); Draw(page);
        Say("이 적 전용 패턴을 만들었습니다 · 다른 적은 그대로입니다");
    }
}
#endif
