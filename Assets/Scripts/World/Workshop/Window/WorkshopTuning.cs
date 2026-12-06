#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Kind = ProjectPlayerTuning.Kind;

// 시험 중 튜닝 오버레이 F7(이관 계획 5.4, P6 명세 5.1). WorkshopReturn이 붙인다. 비모달: 틀 사각형만 전투 클릭을 막는다(WorkshopReturn.Block).
// 틀(240×244)은 전투 x8 · 마을 x172(F8 패널 x417과 겹치지 않게), y26이고 도구막대 패널과 자리가 겹쳐 '패널은 하나만' 규칙에 든다
// (열면 WorkshopReturn.ClosePanels, 패널을 열면 Hide). 탭 최근 · 플레이어 · 조명 · 미리보기 · 소리(재생 기록). Ctrl+S = Authoring이면 최근 줄의 초안과 플레이어 값을 저장한다.
// 핀은 만들지 않는다(명세 16장 2). F8 패널(LightingDebugPanel)은 바꾸지 않고 조명 탭이 열기·장면 기본값·저장을 맡는다(D10 위임).
internal sealed class WorkshopTuning : MonoBehaviour
{
    // 미리보기 탭의 기본값: 화면·연출 화면에서 마지막으로 고른 연출 효과·피해 숫자 스타일(Presentation.cs).
    internal static FeedbackCue? PreviewCue;
    internal static string PreviewStyle;
    private static readonly string[] Tabs={"최근","플레이어","조명","미리보기","소리"};
    private const int Lighting=2, Sounds=4;
    private static readonly string[] Passes={"합성","월드 색","발광 마스크","바닥 마스크","안개 농도"};   // WorldAtmosphere.View 순서
    private Canvas canvas;
    private WorkshopReturn owner;
    private RectTransform frame;
    private TMP_Text result, live;
    private int tab, playerGroup, logShown=-1;
    private ImpactKind impact;
    // F7 플레이어 값. 다시 시작·사망·다음 층의 새 플레이어(Awake가 디스크 값을 읽는다)에도 다시 쓰도록 시험 동안 정적으로 둔다. 제작실 창이 시작하면(시험 끝) 버린다.
    private static ProjectPlayerTuning player;
    internal static void ForgetPlayer()=>player=null;
    private PlayerController tuned;                  // 이 장면에서 F7 값을 쓴 플레이어
    private float refreshAt;
    private readonly List<Action> refreshers=new();
    internal bool IsOpen=>frame!=null;
    private bool Village=>WorkshopTrial.Village!=null;

    internal void Initialize(Canvas target,WorkshopReturn toolbar)
    {
        canvas=target; owner=toolbar;
        // 전투 시험은 장비(x121) 왼쪽, 마을 시험은 [마을 편집](8~92) 오른쪽.
        WorkshopReturn.Block((RectTransform)WorkshopUI.Button(canvas.transform,"튜닝 F7",Village ? 96 : 8,4,56,19,Toggle,false,"튜닝 F7").transform);
    }
    private void Toggle(){ if(IsOpen) Hide(); else Show(); }
    private void Show()
    {
        owner.ClosePanels();
        frame=WorkshopUI.Frame(canvas.transform,"Tuning F7",Village ? 172 : 8,26,240,244).rectTransform;
        WorkshopReturn.Block(frame);
        Draw("");
        owner.ShowResult();
    }
    internal void Hide()
    {
        if(frame==null) return;
        WorkshopUI.CloseOverlay();
        if(WorldAtmosphere.Current!=null) WorldAtmosphere.Current.Preview=WorldAtmosphere.View.Composite;
        frame.gameObject.SetActive(false); Destroy(frame.gameObject); frame=null;
        owner.ShowResult();
    }
    // 머리 "튜닝 F7" · [닫기] · 탭 y22 · 본문 y42~222 · 결과 줄 y226.
    private void Draw(string message)
    {
        WorkshopUI.CloseOverlay();
        foreach(Transform child in frame){ child.gameObject.SetActive(false); Destroy(child.gameObject); }
        refreshers.Clear(); live=null;
        WorkshopUI.Label(frame,"튜닝 F7",6,4,80,16,12);
        WorkshopUI.Button(frame,"닫기",198,4,36,16,Hide,false,"튜닝/닫기");
        WorkshopUI.Choice(frame,"튜닝 탭",6,22,228,16,Tabs,()=>tab,i=>{ tab=i; Draw(""); });
        if(tab==0) DrawRecent(); else if(tab==1) DrawPlayer(); else if(tab==Lighting) DrawLighting(); else if(tab==Sounds) DrawSounds(); else DrawPreview();
        result=WorkshopUI.Label(frame,message,6,226,228,14,8); result.name="튜닝/결과";
        refreshAt=0;
    }
    private void Say(string message){ if(result!=null) result.text=message; }
    private void Safe(Action action)
    {
        try{ action(); }
        catch(Exception e){ Say(e.Message); Debug.LogWarning("[Workshop F7] "+e.Message); }
    }
    private static PlayerController Player()=>GameManager.Instance!=null ? GameManager.Instance.PLAYERCONTROLLER : null;
    private TMP_Text Note(string text,int x,int y,int w,int h)
    {
        var note=WorkshopUI.Label(frame,text,x,y,w,h,8);
        note.textWrappingMode=TextWrappingModes.Normal; note.overflowMode=TextOverflowModes.Truncate; note.alignment=TextAlignmentOptions.TopLeft;
        return note;
    }

    // 최근: DraftStore.Recent의 앞 4칸(초안이 지금 있는 것). 줄(6,42+44n,228×42): 이름 y0 · 값 y14(숫자 = 스테퍼 + 범위가 있으면 슬라이더).
    private static (DraftStore.Draft d,ProjectParameters.Field f)[] RecentRows()=>DraftStore.Recent
        .Select(r=>(d:DraftStore.Find(r.document),r.path)).Where(r=>r.d!=null && r.d.entry.source!=null && r.d.byPath.ContainsKey(r.path))
        .Select(r=>(r.d,r.d.byPath[r.path])).Take(4).ToArray();
    private void DrawRecent()
    {
        var rows=RecentRows();
        if(rows.Length==0){ Note("최근에 고친 칸이 없습니다 · 제작실 화면에서 값을 고친 뒤 F6으로 시험하면 여기에 나옵니다",6,42,228,60); return; }
        for(int n=0;n<rows.Length;n++)
        {
            var (d,f)=rows[n];
            string id="튜닝/최근/"+n;
            var row=WorkshopUI.Rect(frame,id+"/줄",6,42+n*44,228,42);
            WorkshopUI.Label(row,RoomWorkshopWindow.ContentTitle(d.entry)+" › "+RoomWorkshopWindow.LineLabel(f.label,null),0,0,228,12,8).name=id+"/이름";
            void Write(string value)=>Safe(()=>{
                DraftStore.Tune(d,f,value);
                foreach(var refresh in refreshers) refresh();
                Say("미저장 · Ctrl+S로 저장");
            });
            if(f.type.IsPrimitive && f.type!=typeof(bool) && f.type!=typeof(char))
            {
                refreshers.Add(WorkshopUI.Stepper(row,id,0,14,120,()=>RoomWorkshopWindow.Number(d.Value(f)),v=>Write(RoomWorkshopWindow.Format(f,v)),
                    RoomWorkshopWindow.Step(f,f.unit),f.min,f.max,f.scale));
                if(!float.IsInfinity(f.min) && !float.IsInfinity(f.max))
                    refreshers.Add(WorkshopUI.Slider(row,id+"/슬라이더",124,17,104,f.min,f.max,()=>(float)RoomWorkshopWindow.Number(d.Value(f)),
                        v=>Write(RoomWorkshopWindow.Format(f,Math.Round(v,4))),f.type==typeof(int)));
            }
            else if(f.type==typeof(bool))
                refreshers.Add(WorkshopUI.Toggle(row,id,0,14,60,()=>bool.TryParse(d.Value(f),out bool on) && on,on=>Write(on.ToString())));
            else if(f.type.IsEnum)
            {
                var names=Enum.GetNames(f.type);
                refreshers.Add(WorkshopUI.Picker(row,(RectTransform)canvas.transform,id,0,14,120,names.Select(x=>DesignerInspectorLabels.EnumLabel(f.type,x)).ToArray(),
                    ()=>Array.IndexOf(names,d.Value(f)),i=>Write(names[i])));
            }
            else WorkshopUI.Label(row,"제작실에서 고칩니다",0,14,228,16,8);
        }
    }

    // 플레이어: ProjectPlayerTuning.Knobs를 지금 플레이어 컴포넌트에 바로 쓴다(값 표시 = 살아 있는 필드). 줄 y62부터 20px: 라벨(6,110) · 칸(118,116).
    private void DrawPlayer()
    {
        WorkshopUI.Choice(frame,"튜닝 플레이어",6,42,228,16,ProjectPlayerTuning.Groups,()=>playerGroup,i=>{ playerGroup=i; Draw(""); });
        var body=Player();
        if(body==null){ Note("플레이어가 아직 준비되지 않았습니다",6,62,228,16); return; }
        player ??= new ProjectPlayerTuning();
        string group=ProjectPlayerTuning.Groups[playerGroup];
        int y=62;
        for(int k=0;k<ProjectPlayerTuning.Knobs.Length;k++)
        {
            var n=ProjectPlayerTuning.Knobs[k];
            if(n.group!=group) continue;
            int knob=k;
            WorkshopUI.Label(frame,n.title,6,y,110,20,8);
            var field=ProjectPlayerTuning.Field(k);
            var component=body.GetComponentInChildren(n.owner,true);
            string id="튜닝/플레이어/"+n.key;
            void Write(JToken value)=>Safe(()=>{
                player.Set(knob,value); player.ApplyTo(body.gameObject);
                Say(ProjectContentStore.Authoring ? "플레이어에 적용 · 미저장 · Ctrl+S 저장" : "플레이어에 적용 · 이번 시험만");
            });
            if(field==null || component==null) WorkshopUI.Label(frame,"필드 없음",118,y,116,20,8);
            else if(n.kind is Kind.Number or Kind.Whole)
                WorkshopUI.Stepper(frame,id,118,y,116,()=>Convert.ToDouble(field.GetValue(component)),v=>Write(v),n.step,n.min,n.max);
            else if(n.kind==Kind.Toggle)
                WorkshopUI.Toggle(frame,id,118,y,116,()=>(bool)field.GetValue(component),on=>Write(on));
            else
            {
                var names=Enum.GetNames(field.FieldType);
                WorkshopUI.Picker(frame,(RectTransform)canvas.transform,id,118,y,116,names.Select(x=>DesignerInspectorLabels.EnumLabel(field.FieldType,x)).ToArray(),
                    ()=>Array.IndexOf(names,field.GetValue(component).ToString()),i=>Write(names[i]));
            }
            y+=20;
        }
    }

    // 조명: [F8 조명 패널] · 상태 · [장면 기본값으로] · [던전 조명 저장](전투 시험) · 안내. 슬라이더는 F8 패널 것을 그대로 쓴다.
    private void DrawLighting()
    {
        WorkshopUI.Button(frame,"F8 조명 패널 열기 · 닫기",6,42,228,18,()=>{
            var panel=LightingDebugPanel.Instance;
            if(panel==null){ Say("이 장면에는 조명 패널이 없습니다"); return; }
            panel.SetOpen(!panel.IsOpen); RefreshLive();
        },false,"튜닝/조명 패널");
        live=Note("",6,64,228,28); live.name="튜닝/조명 상태";
        WorkshopUI.Button(frame,"장면 기본값으로",6,96,110,18,()=>{ LightingPreview.Active=null; ReopenPanel(); Draw("장면 기본값으로 돌아갔습니다"); },false,"튜닝/조명 복원");
        if(!Village) WorkshopUI.Button(frame,"던전 조명 저장",120,96,114,18,()=>Safe(SaveSceneLighting),false,"튜닝/던전 조명 저장");
        Note(Village ? "마을 조명은 마을 편집 › 조명 조정 · 마을 저장으로 저장합니다." :
            "카메라 설정(PRESENTATION/CAMERA)의 장면 기본값으로 저장합니다. 마을 조명을 따로 저장하지 않았으면 마을도 이 값을 씁니다.",6,118,228,64);
    }
    // F8 패널의 슬라이더는 열 때 LightingPreview.Active(없으면 장면 기본값)를 읽는다. 열려 있으면 다시 열어 새 값을 보인다.
    private static void ReopenPanel()
    {
        var panel=LightingDebugPanel.Instance;
        if(panel!=null && panel.IsOpen){ panel.SetOpen(false); panel.SetOpen(true); }
    }
    // 지금 LightingPreview.Active를 카메라 설정 문서의 칸 19개로 저장한다(원본과 같은 칸은 키 없음). 미리보기가 없는 모든 씬의 기본값이 된다.
    // 저장 대상 엔트리는 바인딩 색인에서 찾는다(제작판 시험 씬은 CreatorCatalog가 비고 DATA 문서가 없는 설정은 Published에 없다).
    private void SaveSceneLighting()
    {
        var look=LightingPreview.Active;
        if(!ProjectContentStore.Authoring){ Say("프로젝트에 연결해야 저장합니다"); return; }
        if(look==null){ Say("바꾼 조명이 없습니다 · F8 조명 패널에서 먼저 조정하세요"); return; }
        var entry=ProjectParameterBindings.EntryOf(CameraSettingsSO.Instance);
        if(entry==null){ Say("카메라 설정 문서를 찾지 못했습니다 · 제작실 화면·연출을 연 뒤 시험하세요"); return; }
        var d=DraftStore.Open(entry);
        if(d.Dirty){ Say("카메라 설정에 저장하지 않은 변경이 있습니다 · 제작실 화면·연출에서 먼저 저장하세요"); return; }
        if(d.Blocked is string reason){ Say(reason); return; }   // 저장이 거부될 문서에 조명 값을 미저장으로 남기지 않는다
        // 미리보기는 float다. 정수 칸(외곽 폭·나무 바람)은 반올림해 쓴다(Parse가 "44.2"를 int로 바꾸지 못한다). 실수는 소수 4자리.
        var values=new (string path,object value)[]
        {
            ("groundShadowAngle",Mathf.Repeat(look.azimuth,360)-180), ("groundShadowLength",Mathf.Clamp(1/Mathf.Tan(look.elevation*Mathf.Deg2Rad),0,2.75f)),
            ("groundShadowStrength",look.shadows), ("bloomStrength",look.bloom), ("mistStrength",look.mist), ("canopyWindPixels",Mathf.RoundToInt(look.canopy)),
            ("edgeMistOpacity",look.borderOpacity), ("edgeMistWidth",Mathf.RoundToInt(look.borderWidth)), ("edgeMistSpeed",look.borderSpeed),
            ("sunIntensity",look.intensity), ("sunHighlight",look.highlight), ("sunColor",look.sun), ("bloomThreshold",look.threshold), ("bloomRadius",look.radius),
            ("shaftScale",look.shafts), ("mistWindScale",look.wind), ("depthSuppression",look.depthSuppression), ("cloudSuppression",look.cloudSuppression),
            ("airSuppression",look.airSuppression),
        };
        DraftStore.Edit(d,(_,json)=>{
            foreach(var (path,value) in values)
            {
                if(!d.byPath.TryGetValue(path,out var f)) throw new InvalidOperationException("카메라 설정에 "+path+" 칸이 없습니다");
                string text=f.Format(value is float x ? (float)Math.Round(x,4) : value);
                f.Parse(text);   // 범위 밖이면 예외 → Edit가 초안을 되돌린다
                if(text==ProjectParameters.Original(d.entry.source,f)) json.Remove(path); else json[path]=text;
            }
        });
        DraftStore.Save(d);
        LightingPreview.Active=null;
        ReopenPanel();
        Draw("던전 조명을 저장했습니다 · 모든 장면의 기본값");
    }

    // 미리보기: 연출 효과 ▶ · 타격(단일·3연타) · 피해 숫자 ▶ · 월드 패스 · 실황(0.25초마다).
    private void DrawPreview()
    {
        var overlay=(RectTransform)canvas.transform;
        var effects=PolishFeedback.Catalog!=null ? PolishFeedback.Catalog.effects.Where(e=>e!=null).Select(e=>e.cue).Distinct().ToArray() : new FeedbackCue[0];
        if(effects.Length>0)
        {
            var cue=PreviewCue is FeedbackCue c && Array.IndexOf(effects,c)>=0 ? c : effects[0];
            string Label(FeedbackCue x)=>DesignerInspectorLabels.EnumLabel(typeof(FeedbackCue),x.ToString());
            WorkshopUI.Picker(frame,overlay,"튜닝/연출",6,42,170,effects.Select(Label).ToArray(),()=>Array.IndexOf(effects,cue),i=>{ PreviewCue=cue=effects[i]; });
            WorkshopUI.Button(frame,"▶",180,42,54,18,()=>Safe(()=>{
                var body=Player();
                if(body==null){ Say("플레이어가 아직 준비되지 않았습니다"); return; }
                Say(PolishFeedback.Play(cue,body.transform.position,Vector2.right,3)!=null ? "연출 재생: "+Label(cue) : "재생되지 않음(꺼짐·간격·그림 없음): "+Label(cue));
            }),false,"튜닝/연출 재생");
        }
        var kinds=(ImpactKind[])Enum.GetValues(typeof(ImpactKind));
        WorkshopUI.Picker(frame,overlay,"튜닝/타격",6,64,110,kinds.Select(k=>DesignerInspectorLabels.EnumLabel(typeof(ImpactKind),k.ToString())).ToArray(),
            ()=>Array.IndexOf(kinds,impact),i=>impact=kinds[i]);
        WorkshopUI.Button(frame,"단일",120,64,54,18,()=>Hit(1),false,"튜닝/타격 단일");
        WorkshopUI.Button(frame,"3연타",180,64,54,18,()=>Hit(3),false,"튜닝/타격 3연타");
        var library=Resources.Load<CombatTextLibrary>("UI/CombatText");
        var styles=library!=null && library.styles!=null ? library.styles.Where(s=>s!=null && !string.IsNullOrEmpty(s.id)).Select(s=>s.id).ToArray() : new string[0];
        if(styles.Length>0)
        {
            string style=Array.IndexOf(styles,PreviewStyle)>=0 ? PreviewStyle : styles[0];
            WorkshopUI.Picker(frame,overlay,"튜닝/피해 숫자",6,86,170,styles,()=>Array.IndexOf(styles,style),i=>{ PreviewStyle=style=styles[i]; });
            WorkshopUI.Button(frame,"▶",180,86,54,18,()=>Safe(()=>{
                var body=Player();
                if(body==null || FloatingTextManager.Instance==null){ Say("플레이어·피해 숫자가 아직 준비되지 않았습니다"); return; }
                var anchor=body.GetComponentInChildren<FloatingTextSpawner>();
                var point=anchor!=null ? anchor.DamagePoint : body.transform.position;
                FloatingTextManager.Instance.ShowDamage(style=="Miss" ? "MISS" : "128",Color.white,point,style=="Critical",style);   // 옛 Sunyunie 피해 숫자 미리보기와 같은 호출
                Say("피해 숫자: "+style);
            }),false,"튜닝/피해 숫자 재생");
        }
        WorkshopUI.Picker(frame,overlay,"튜닝/월드 패스",6,108,228,Passes,()=>WorldAtmosphere.Current!=null ? (int)WorldAtmosphere.Current.Preview : 0,
            i=>{ if(WorldAtmosphere.Current!=null) WorldAtmosphere.Current.Preview=(WorldAtmosphere.View)i; });
        live=Note("",6,130,228,90); live.name="튜닝/실황";
    }
    // 소리: 재생 기록(SoundLog) 앞 14줄(6,42,228×160, Micro 8) · [지우기](6,204). 시험 씬에는 제작실 창이 없어 시험 중 기록은 여기서 본다.
    private void DrawSounds()
    {
        live=Note("",6,42,228,160); live.name="튜닝/소리 기록"; live.richText=false; logShown=-1;
        WorkshopUI.Button(frame,"지우기",6,204,60,16,()=>{ SoundLog.Clear(); RefreshLive(); },false,"튜닝/기록 지우기");
    }
    private void Hit(int count)
    {
        var manager=CameraManager.Instance;
        if(manager==null){ Say("카메라 관리자가 없습니다"); return; }
        StartCoroutine(Hits(manager,impact,count));
        Say("타격: "+DesignerInspectorLabels.EnumLabel(typeof(ImpactKind),impact.ToString())+(count>1 ? " ×"+count : ""));
    }
    private static IEnumerator Hits(CameraManager manager,ImpactKind kind,int count)
    {
        for(int i=0;i<count;i++)
        {
            if(manager==null) yield break;
            manager.Request(kind,Vector2.right);
            yield return new WaitForSecondsRealtime(.12f);   // FeedbackCatalogEditor의 3연타 미리보기와 같은 간격
        }
    }
    // 조명 상태 줄과 미리보기 실황(옛 Sunyunie 분위기·GPU 입자 탭 글).
    private void RefreshLive()
    {
        if(live==null) return;
        if(tab==Sounds)
        {   // 기록이 바뀔 때만 글을 다시 쓴다
            if(logShown==SoundLog.Version) return;
            logShown=SoundLog.Version;
            live.text=SoundLog.Lines.Count==0 ? "아직 재생한 소리가 없습니다 · 시험 중 나는 소리와 창 열림·닫힘이 여기에 쌓입니다" : string.Join("\n",SoundLog.Lines.Take(14));
            return;
        }
        var atmosphere=WorldAtmosphere.Current;
        string mood="분위기 "+(atmosphere!=null ? atmosphere.ProfileSource : "없음");
        if(tab==Lighting)
        {
            var panel=LightingDebugPanel.Instance;
            live.text="지금: "+(LightingPreview.Active==null ? "장면 기본값" : "조정 중")+" · "+mood+"\nF8 패널 "+(panel==null ? "없음" : panel.IsOpen ? "열림" : "닫힘");
            return;
        }
        var field=WorldSparkField.Current;
        live.text=mood+"\n"+(field==null ? "입자 없음" :
            "입자 "+(field.UsesCompute ? "Compute" : "Vertex")+" · 요청/실제/예산 생략/시야 밖 "+field.Requested+"/"+field.Emitted+"/"+field.BudgetDrops+"/"+field.Offscreen+
            "\n면적 생략/살아 있는 입자 "+field.AreaDrops+"/"+field.ActiveSlots+" · 충돌 쿼리 "+field.CollisionQueries);
    }

    // Authoring이면 최근 줄의 미저장 초안과 플레이어 값을 저장한다. 저장하지 않은 최근 값은 시험이 끝나도 초안(●)으로 남는다.
    private void Save()=>Safe(()=>{
        if(!ProjectContentStore.Authoring){ Say("프로젝트에 연결해야 저장합니다"); return; }
        var saved=new List<string>(); string blocked=null;
        foreach(var d in RecentRows().Select(r=>r.d).Distinct().Where(d=>d.Dirty))
        {
            if(d.Blocked is string reason){ blocked ??= RoomWorkshopWindow.ContentTitle(d.entry)+" · "+reason; continue; }
            DraftStore.Save(d); saved.Add(RoomWorkshopWindow.ContentTitle(d.entry));
        }
        if(player!=null && player.Dirty){ player.Save(); saved.Add("플레이어"); }
        Say(blocked!=null ? "막힘 · "+blocked : saved.Count>0 ? "저장됨 · "+string.Join(", ",saved) : "저장할 변경이 없습니다");
    });

    private void Update()
    {
        var keys=Keyboard.current;
        var selected=EventSystem.current!=null ? EventSystem.current.currentSelectedGameObject : null;
        bool typing=selected!=null && selected.TryGetComponent<TMP_InputField>(out var input) && input.isFocused;
        if(keys!=null && !typing)
        {
            if(keys.f7Key.wasPressedThisFrame) Toggle();
            else if(IsOpen && keys.f8Key.wasPressedThisFrame && tab!=Lighting){ tab=Lighting; Draw(""); }   // 패널 자체는 F8이 연다
            if(IsOpen && keys.ctrlKey.isPressed && keys.sKey.wasPressedThisFrame) Save();
        }
        if(IsOpen && Time.unscaledTime>=refreshAt){ refreshAt=Time.unscaledTime+.25f; RefreshLive(); }
        var body=Player();
        if(body!=tuned){ tuned=body; if(body!=null && player?.Dirty==true) Safe(()=>player.ApplyTo(body.gameObject)); }   // 새 플레이어에 저장하지 않은 F7 값을 다시 쓴다
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPreview(){ PreviewCue=null; PreviewStyle=null; player=null; }
}
#endif
