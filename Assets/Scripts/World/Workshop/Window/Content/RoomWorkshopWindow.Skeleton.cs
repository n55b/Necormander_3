#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 목록-상세 골격(640×360 논리 px). 목록 · 상세(ScrollRect) · 미리보기 · 설명 칸 · 행동 줄.
// 값 위젯은 쓰고 나서 Refresh()만 부른다. Draw(page)는 항목 전환·원소 추가·삭제·실행 취소·저장처럼 구조가 바뀔 때만 부른다.
public sealed partial class RoomWorkshopWindow
{
    private const int ListX=8,ListW=156,DetailX=168,DetailW=302,AsideX=474,AsideW=158,BodyY=56,ListH=220,DetailH=240,RowH=22,HelpY=208,ActionsY=299;
    private readonly List<Action> refreshers=new();   // Draw가 비운다
    private TMP_Text help, helpPath;                  // 설명 칸
    private string detailKey;                         // 직전 Detail의 항목. 같으면 스크롤을 되살린다
    private float detailRestore;                      // EndDetail이 적용할 content y
    private int detailTop;                            // 직전 Detail의 위쪽 여백(하위 탭 줄). 보이는 높이는 DetailH-detailTop

    private void Refresh(){ foreach(var r in refreshers) r(); RefreshUnsaved(); }

    // 동작 줄 버튼의 호버 안내(상태 줄, HintOn). 화면마다 같은 버튼은 같은 문구를 쓴다.
    private const string SaveHint="프로젝트 DATA에 저장  Ctrl+S", TrialHint="시험  F6  ·  저장하지 않은 값 그대로 시험장에서",
        RevertHint="변경 취소  ·  이 문서의 저장하지 않은 변경을 모두 버립니다", FieldsHint="모든 필드  ·  모든 수치 화면에서 이 문서의 필드 전부",
        DropHint="판 차이 정리  ·  이 판에 없는 항목을 초안에서 지웁니다";

    // 목록 행: 색 막대(3px) · 제목(10) · 요약(8, 오른쪽 정렬) · 배지(8): "●" 미저장, 민트 4×4 = 원본값과 다름(FieldRow 민트와 같은 기준).
    // 방향키 이동은 페이지 Keys가 맡으므로 Navigation을 끈다. 요약·배지는 refresher로 고친다.
    // icon이 있으면 16px 그림(x7)을 두고 제목은 x26부터 폭 106, 요약은 x120 폭 22(한 가지 표시만)다.
    private Button ListRow(Transform list,int index,string id,string title,Func<string> summary,Color stripe,Func<(bool unsaved,bool changed)> badge,bool selected,Action pick,Sprite icon=null)
    {
        var button=WorkshopUI.Button(list,title,0,index*RowH,ListW,RowH-2,()=>Safe(pick),selected,id);
        WorkshopUI.NoNavigation(button);
        var name=button.GetComponentInChildren<TMP_Text>();
        name.alignment=TextAlignmentOptions.MidlineLeft;
        int titleX=icon!=null ? 26 : 8, briefX=icon!=null ? ListW-36 : 88;
        name.rectTransform.anchoredPosition=new Vector2(titleX,0); name.rectTransform.sizeDelta=new Vector2(icon!=null ? ListW-50 : 80,RowH-2);
        WorkshopUI.Box(button.transform,"Stripe",2,4,3,RowH-10,stripe).raycastTarget=false;
        WorkshopUI.FitPicture(button.transform,"Icon",icon,7,2,16);
        var brief=WorkshopUI.Label(button.transform,"",briefX,0,ListW-14-briefX,RowH-2,8);
        brief.alignment=TextAlignmentOptions.MidlineRight;
        if(selected) brief.color=WorkshopUI.Ink;
        var dot=WorkshopUI.Label(button.transform,"●",ListW-12,0,8,RowH-2,8);
        var mint=WorkshopUI.Box(button.transform,"Changed",ListW-7,(RowH-2)/2-2,4,4,WorkshopUI.Mint);
        mint.raycastTarget=false;
        void Badge(){ brief.text=summary?.Invoke() ?? ""; var (unsaved,changed)=badge(); dot.gameObject.SetActive(unsaved); mint.gameObject.SetActive(changed && !unsaved); }
        Badge(); refreshers.Add(Badge);
        WorkshopTip.Clipped(button);   // 제목 칸(80·106px)에서 잘린 이름은 이름표로
        return button;
    }

    // 상세 ScrollRect를 만들고 content를 돌려준다. key가 직전과 같으면 그 스크롤을, 시험 복귀·뒤로가기 중이면 그 자리의 스크롤(restoreScroll)을 되살린다.
    // top: 상세 위에 하위 탭 줄을 둘 때의 여백(몬스터 20). 스크롤은 그 아래 남은 높이다.
    private RectTransform Detail(string key,string id,int top=0)
    {
        var body=WorkshopUI.Scroll(content,id,DetailX,BodyY+top,DetailW,DetailH-top,y=>detailScrollY=y,out _);
        detailRestore=restoringScroll ? restoreScroll : key==detailKey ? detailScrollY : 0;
        detailKey=key; detailTop=top;
        return body;
    }
    private void EndDetail(RectTransform detail,int height)
    {
        WorkshopUI.SetContentHeight(detail,height);
        detailScrollY=Mathf.Clamp(detailRestore,0,Mathf.Max(0,height-(DetailH-detailTop)));
        detail.anchoredPosition=new Vector2(0,detailScrollY);   // 막대 위치는 다음 onValueChanged가 맞춘다
    }
    private RectTransform Aside()=>WorkshopUI.Frame(content,"Aside",AsideX,BodyY,AsideW,148).rectTransform;
    // 설명 칸: 호버·포커스한 필드의 라벨·단위·범위·설명 전문(Micro 8 줄바꿈, 넘치면 자름)과 맨 아래 코드 경로 한 줄.
    private void HelpBox()
    {
        var box=WorkshopUI.Frame(content,"Help",AsideX,HelpY,AsideW,88).rectTransform;
        help=WorkshopUI.Label(box,"",4,3,AsideW-8,68,8);
        help.textWrappingMode=TextWrappingModes.Normal; help.overflowMode=TextOverflowModes.Truncate; help.alignment=TextAlignmentOptions.TopLeft;
        helpPath=WorkshopUI.Label(box,"",4,73,AsideW-8,12,8);
    }
    private void ShowHelp(string text,string path){ if(help==null) return; help.text=text; helpPath.text=path; }
    // Micro 8 줄바꿈 블록. 다음 y를 돌려준다. name: 검사가 찾는 라벨 이름(없으면 "Label").
    private int Note(RectTransform parent,int y,string text,string name=null)
    {
        var label=WorkshopUI.Label(parent,text,2,y,DetailW-6,0,8);
        if(name!=null) label.name=name;
        label.textWrappingMode=TextWrappingModes.Normal; label.overflowMode=TextOverflowModes.Overflow; label.alignment=TextAlignmentOptions.TopLeft;
        int height=Mathf.CeilToInt(label.GetPreferredValues(text,DetailW-6,0).y);
        label.rectTransform.sizeDelta=new Vector2(DetailW-6,height);
        return y+height+2;
    }
    private void Section(RectTransform parent,ref int y,string title){ WorkshopUI.Label(parent,title,2,y,DetailW-6,14,12); y+=16; }

    // 필드 한 줄(높이 24, Range가 유한하면 아래 슬라이더 줄 +16). 이름은 필드 경로, 그 안에 "−"·"값"·"+"·"원본".
    // 라벨(0,0,118) · [−](120) · 값(140,50) · [+](192) · 단위(212,24) · 원본 칸(238,58): 바뀐 칸이면 "원본 n단위", 누르면 원본값으로.
    // 숫자는 Stepper, bool은 Toggle, enum은 Picker(한 칸에 들어가도록). 바뀐 칸은 라벨이 민트다.
    // d.byPath에 path가 없으면(SO 필드 이름이 바뀜) "필드 없음" 줄을 그린다. 다음 y를 돌려준다.
    // label: 행 라벨 대체(효과 카드의 "수치"). unitOf: 배율·단위를 그릴 때 계산(능력치·비율 보정에 따라 바뀜, 원본 칸도 같은 배율).
    // redraw: 쓰기 뒤 Refresh 대신 Draw(page)(다른 줄의 단위나 결과 문장이 바뀔 때). lines: 문자열 입력칸 줄 수.
    // choices: 열거형을 가로 묶음(Choice, 이름 "<경로>/<라벨>")으로 그린다. disabledReason: 열거형 Picker의 막힌 칸과 이유.
    // 문자열 행(높이 20×lines+16): 입력칸 "값"(120,1,176) · 그 아래 "글꼴 경고"(아틀라스에 없는 글자) · 바뀐 칸이면 라벨 아래 [원본으로].
    // 그림 행(높이 36): 32px 그림 버튼 "아이콘" · 이름 · [기본](비우기). 누르면 같은 시트의 조각 격자가 뜬다. Sprite가 아닌 그림(손 AOC)은 AssetRow.
    // 색 행(높이 24)은 ColorRow, 음원 행(높이 24)은 SoundRow, 음원 목록 칸(AudioClip[])은 ClipListRow. 바뀌면 [원본으로](238)·[원본 n개].
    // SO 참조 행: Picker "값"(120,1,116). 선택지는 "(없음)" + 같은 타입의 바인딩된 항목(refFilter로 좁힘, 삭제 표시는 빼되 지금 값은 남김).
    private int FieldRow(RectTransform parent,int y,DraftStore.Draft d,string path,string note=null,string label=null,
        Func<(float scale,string unit)> unitOf=null,bool redraw=false,int lines=1,string[] choices=null,Func<int,string> disabledReason=null,
        Func<ProjectParameterBindings.Entry,bool> refFilter=null)
    {
        // 참조 목록 칸은 배열 타입이라 아래 number 판정이 참이다. 스테퍼보다 먼저 가로챈다.
        if(d.byPath.TryGetValue(path,out var list) && list.IsReferenceList) return RefListRow(parent,y,d,path,refFilter);
        if(list!=null && list.IsAssetList) return ClipListRow(parent,y,d,path,label);   // 음원 목록도 배열이라 같이 가로챈다
        if(!d.byPath.TryGetValue(path,out var f))
        { WorkshopUI.Label(parent,"필드 없음: "+path,2,y,DetailW-6,22,8); return y+24; }
        var (scale,unit)=unitOf?.Invoke() ?? (f.scale,f.unit);
        bool text=f.type==typeof(string) && !f.readOnly;
        bool number=!f.IsReference && !f.IsAsset && f.type!=typeof(bool) && f.type!=typeof(string) && !f.type.IsEnum && f.type!=typeof(Color);
        bool slider=number && !float.IsInfinity(f.min) && !float.IsInfinity(f.max);
        int height=text ? 20*lines+16 : f.IsAsset && f.type!=typeof(AudioClip) ? 36 : slider ? 40 : 24;
        var row=WorkshopUI.Box(parent,path,0,y,DetailW-6,height,Color.clear);
        void Write(string value)=>Safe(()=>{ DraftStore.Set(d,f,value); if(redraw) Draw(page); else Refresh(); });
        var caption=WorkshopUI.Label(row.transform,label ?? f.label,0,0,118,22,10);
        // 118px에 안 들어가는 라벨(패턴 칸의 "… (유닛)" 등)은 Micro 8로 줄이고 그래도 길면 두 줄로 접는다. 들어가는 라벨은 그대로다.
        caption.GetComponent<PixelText>().PrepareForRender();   // 비트맵 글꼴 크기는 그리기 직전에 정해진다. 재기 전에 적용한다(DrawLocation과 같다)
        if(caption.GetPreferredValues(caption.text).x>118){ PixelText.Configure(caption,8).PrepareForRender(); caption.textWrappingMode=TextWrappingModes.Normal; }
        Button reset=null;
        void Mark(){ bool changed=d.Changed(f); caption.color=changed ? WorkshopUI.Mint : WorkshopUI.Paper; if(reset!=null) reset.gameObject.SetActive(changed); }
        if(number)
        {
            refreshers.Add(WorkshopUI.Stepper(row.transform,null,120,1,90,()=>Number(d.Value(f)),v=>Write(Format(f,v)),Step(f,unit),f.min,f.max,scale));
            if(slider) refreshers.Add(WorkshopUI.Slider(row.transform,"슬라이더",120,24,176,f.min,f.max,()=>(float)Number(d.Value(f)),
                v=>Write(Format(f,Math.Round(v,4))),f.type==typeof(int)));
        }
        else if(f.type==typeof(bool))
            refreshers.Add(WorkshopUI.Toggle(row.transform,"값",120,1,90,()=>On(d.Value(f)),on=>Write(on.ToString())));
        else if(f.type.IsEnum)
        {
            var names=Enum.GetNames(f.type);
            // 퇴역 연출 번호는 카탈로그 칸이 없어 골라도 아무것도 나지 않는다(처치음·시전음). 지금 값이 퇴역 번호일 때만 남긴다.
            if(f.type==typeof(FeedbackCue))
            {
                string current=d.Value(f);
                names=names.Where(n=>n==current || !DesignerInspectorLabels.RetiredCues.Contains((FeedbackCue)Enum.Parse(f.type,n))).ToArray();
            }
            refreshers.Add(choices!=null ? WorkshopUI.Choice(row.transform,path,120,1,90,20,choices,()=>Array.IndexOf(names,d.Value(f)),i=>Write(names[i])) :
                WorkshopUI.Picker(row.transform,content,"값",120,1,90,names.Select(n=>DesignerInspectorLabels.EnumLabel(f.type,n)).ToArray(),
                ()=>Array.IndexOf(names,d.Value(f)),i=>Write(names[i]),disabledReason));
        }
        else if(text)
        {
            var input=Input(row.transform,"값",d.Value(f),120,1,176,20*lines,lines>1);
            input.onValueChanged.AddListener(Write);   // 포커스 없이 넣은 값(검사·붙여넣기)도 바로 초안에 든다
            var glyphs=WorkshopUI.GlyphLine(row.transform,120,20*lines+2,176,()=>d.Value(f));
            refreshers.Add(()=>
            {
                string value=d.Value(f);
                if(!input.isFocused && input.text!=value) input.SetTextWithoutNotify(value);
                glyphs();
            });
        }
        else if(f.IsReference && !f.readOnly)
        {
            var options=EnsureCatalog().Where(e=>f.type.IsInstanceOfType(e.source) && (refFilter?.Invoke(e) ?? true) && (!Removed(e) || e.id==d.Value(f))).ToArray();
            refreshers.Add(WorkshopUI.Picker(row.transform,content,"값",120,1,116,new[]{"(없음)"}.Concat(MonsterLabels(options)).ToArray(),
                ()=>{ string v=d.Value(f); if(string.IsNullOrEmpty(v)) return 0; int i=Array.FindIndex(options,o=>o.id==v); return i>=0 ? i+1 : -1; },
                i=>Write(i==0 ? "" : options[i-1].id),caption:RefTitle(d.Value(f))));   // 선택지 밖의 값(다른 판·기존 연결)은 그 이름을 보인다
        }
        else if(f.type==typeof(Color)) ColorRow(row,d,f,Write);
        else if(f.type==typeof(AudioClip)) SoundRow(row,d,f,Write);
        else if(f.IsAsset && f.type==typeof(Sprite)) IconRow(row,d,f,Write);
        else if(f.IsAsset) AssetRow(row,d,f,Write);
        else WorkshopUI.Label(row.transform,d.Value(f),120,0,90,22,8);
        if(unit!=null && !text && !f.IsAsset) WorkshopUI.Label(row.transform,unit,212,0,24,22,8);
        if(f.readOnly)
        {
            WorkshopUI.Label(row.transform,"읽기 전용",238,0,58,22,8);
            foreach(var s in row.GetComponentsInChildren<Selectable>()) s.interactable=false;
        }
        else if(text || f.IsAsset || f.type==typeof(Color))
        {
            reset=text ? WorkshopUI.Button(row.transform,"원본으로",0,22,60,16,()=>Write(null),false,"원본") :
                WorkshopUI.Button(row.transform,"원본으로",238,2,58,18,()=>Write(null),false,"원본");
            PixelText.Configure(reset.GetComponentInChildren<TMP_Text>(),8);
        }
        else
        {
            string original=ProjectParameters.Original(d.entry.source,f);
            string shown=number ? WorkshopUI.Shown(Number(original)*scale) :
                f.type==typeof(bool) ? (On(original) ? "켜짐" : "꺼짐") : f.type.IsEnum ? DesignerInspectorLabels.EnumLabel(f.type,original) :
                f.IsReference ? RefTitle(original) : original;
            reset=WorkshopUI.Button(row.transform,"원본 "+shown+(unit ?? ""),238,2,58,18,()=>Write(null),false,"원본");
            PixelText.Configure(reset.GetComponentInChildren<TMP_Text>(),8);
            if(f.IsReference) WorkshopTip.Clipped(reset);   // 참조 이름은 58px에 잘린다. 가리키면 전체 이름
        }
        Mark(); refreshers.Add(Mark);
        string help=HelpText(f);
        WorkshopUI.Hover(row,()=>ShowHelp(help,f.path));
        foreach(var s in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(s,()=>ShowHelp(help,f.path));
        y+=height;
        return note==null ? y : Note(parent,y,note);
    }
    // 참조 목록 칸(계획 4.1-6, 소환수 evolutions) 한 줄. 높이 20 + 18×원소 수, 이름은 필드 경로.
    // 라벨(0,0,118) · 원소마다 이름 칸(120,18×i,96×16, Micro 8, 잘리면 이름표)과 [×](218, id "<경로>/×/<i>") ·
    // 맨 아래 Picker "추가"(120,18×n,116): 같은 타입·refFilter·삭제 표시 아님·아직 들지 않은 것 · 바뀐 칸이면 [원본 n개](238,2,58,18, id "원본").
    // 쓰기는 id를 ","로 이은 값 하나(DraftStore.Set, 실행 취소 한 번)이고 원소 수가 바뀌므로 다시 그린다. 순서 바꾸기는 없다(×하고 다시 추가).
    private int RefListRow(RectTransform parent,int y,DraftStore.Draft d,string path,Func<ProjectParameterBindings.Entry,bool> refFilter)
    {
        var f=d.byPath[path];
        var ids=(d.Value(f) ?? "").Split(',').Where(id=>id.Length>0).ToList();
        int height=20+18*ids.Count;
        var row=WorkshopUI.Box(parent,path,0,y,DetailW-6,height,Color.clear);
        void Write(string value)=>Safe(()=>{ DraftStore.Set(d,f,value); Draw(page); });
        var caption=WorkshopUI.Label(row.transform,f.label,0,0,118,22,10);
        caption.color=d.Changed(f) ? WorkshopUI.Mint : WorkshopUI.Paper;
        for(int i=0;i<ids.Count;i++)
        {
            int index=i;
            var cell=WorkshopUI.Box(row.transform,"원소/"+i,120,18*i,96,16,Color.clear);
            WorkshopUI.Label(cell.transform,RefTitle(ids[i]),2,0,92,16,8).overflowMode=TextOverflowModes.Truncate;
            WorkshopTip.Clipped(cell);
            if(f.readOnly) continue;
            var remove=WorkshopUI.Button(row.transform,"×",218,18*i,16,16,()=>Write(string.Join(",",ids.Where((_,k)=>k!=index))),false,path+"/×/"+i);
            PixelText.Configure(remove.GetComponentInChildren<TMP_Text>(),8);
        }
        if(f.readOnly) WorkshopUI.Label(row.transform,"읽기 전용",238,0,58,22,8);
        else
        {
            var options=EnsureCatalog().Where(e=>f.type.GetElementType().IsInstanceOfType(e.source) && !ids.Contains(e.id) && !Removed(e) && (refFilter?.Invoke(e) ?? true)).ToArray();
            WorkshopUI.Picker(row.transform,content,"추가",120,18*ids.Count,116,MonsterLabels(options),()=>-1,
                i=>Write(string.Join(",",ids.Append(options[i].id))),caption:options.Length>0 ? "(추가)" : "(후보 없음)");
            if(d.Changed(f))
            {
                int count=ProjectParameters.Original(d.entry.source,f).Split(',').Count(id=>id.Length>0);
                var reset=WorkshopUI.Button(row.transform,"원본 "+count+"개",238,2,58,18,()=>Write(null),false,"원본");
                PixelText.Configure(reset.GetComponentInChildren<TMP_Text>(),8);
            }
        }
        string help=HelpText(f);
        WorkshopUI.Hover(row,()=>ShowHelp(help,f.path));
        foreach(var s in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(s,()=>ShowHelp(help,f.path));
        return y+height;
    }
    private static Color Warn=>WorkshopUI.Warn;
    // 확인 필요 목록의 글꼴 경고 한 줄(아이템·장비·소환수·몬스터·군집 이름). 없는 글자가 없으면 null.
    private static (string title,string text)? GlyphWarning(string text)
    {
        string missing=PixelText.MissingGlyphs(text);
        return missing.Length==0 ? null : ("글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
            "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드).");
    }
    // 참조 값(id)의 이름. 비었으면 "(없음)", 카탈로그에 없으면 id 그대로(다른 판·기존 연결).
    private string RefTitle(string id)=>string.IsNullOrEmpty(id) ? "(없음)" :
        Array.Find(EnsureCatalog(),e=>e.id==id) is ProjectParameterBindings.Entry e ? ContentTitle(e) : id;
    // 새 콘텐츠의 이름(definition.json title). 입력하는 동안 초안에 넣고, 연속 입력은 실행 취소 한 번이다.
    // note는 줄 아래 Micro 8 한 줄(없으면 생략), help는 호버 설명이다(세이브 여부가 도메인마다 달라 화면이 넘긴다).
    private int TitleRow(RectTransform detail,int y,DraftStore.Draft d,string note,string help)
    {
        var row=WorkshopUI.Box(detail,"title",0,y,DetailW-6,36,Color.clear);
        WorkshopUI.Label(row.transform,"이름",0,0,118,22,10);
        var input=Input(row.transform,"이름",d.Title ?? d.entry.Title,120,1,176,20);
        input.onValueChanged.AddListener(v=>Safe(()=>{ DraftStore.SetTitle(d,v); Refresh(); }));
        var glyphs=WorkshopUI.GlyphLine(row.transform,120,22,176,()=>input.text);
        void Show()
        {
            string title=d.Title ?? d.entry.Title;
            if(!input.isFocused && input.text!=title) input.SetTextWithoutNotify(title);
            glyphs();
        }
        Show(); refreshers.Add(Show);
        WorkshopUI.Hover(row,()=>ShowHelp(help,"definition.json/title"));
        return note==null ? y+36 : Note(detail,y+36,note);
    }
    // 그림 행의 위젯. 후보 = 구운 카탈로그(WorkshopCatalog.assets)에서 지금 그림과 같은 시트의 조각.
    // 빈 그림 후보 = 같은 타입 항목들의 같은 칸 그림 시트(빈 장비가 아이템 아이콘을 보이지 않게). 그것도 없으면 원본 아이템 아이콘들의 시트.
    private void IconRow(Image row,DraftStore.Draft d,ProjectParameters.Field f,Action<string> write)
    {
        var table=WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>();
        // live가 아닌 초안(소환수 화면 스킬 탭)은 SO가 저장값이다. 초안에 값이 있으면 그 그림을 보인다(빈 값 = 기본, 못 찾으면 SO 그림).
        Sprite Current()
        {
            if(d.live || !d.values.TryGetValue(f.path,out var v)) return f.read() as Sprite;
            try{ return f.Parse((string)v) as Sprite; } catch(System.IO.InvalidDataException){ return f.read() as Sprite; }
        }
        // [아이콘]을 누를 때만 돈다(빈 그림이면 같은 타입 항목의 필드를 읽는다).
        Sprite[] Options()
        {
            var sheets=Current() is Sprite now ? new HashSet<Texture2D>{now.texture} :
                new HashSet<Texture2D>(EnsureCatalog().Where(x=>x.source!=null && x.source.GetType()==d.entry.source.GetType())
                    .Select(x=>ProjectParameters.Fields(x.source).FirstOrDefault(g=>g.path==f.path)?.read() as Sprite).Where(s=>s!=null).Select(s=>s.texture));
            if(sheets.Count==0) sheets.UnionWith(EnsureCatalog().Select(e=>e.source).OfType<ItemSO>().Where(i=>i.icon!=null).Select(i=>i.icon.texture));
            return table.Select(a=>a.asset as Sprite).Where(s=>s!=null && sheets.Contains(s.texture)).Distinct().ToArray();
        }
        var button=WorkshopUI.Button(row.transform,"",120,1,32,32,()=>Safe(()=>{
            var options=Options();
            WorkshopUI.IconPicker(content,"아이콘",options,()=>Array.IndexOf(options,Current()),i=>write(WorkshopCatalog.AssetKey(options[i])));
        }),false,"아이콘");
        var picture=WorkshopUI.Rect(button.transform,"Icon",0,0,32,32); Sprite drawn=null;
        WorkshopTip.On(button,()=>Current()?.name);
        var name=WorkshopUI.Label(row.transform,"",156,0,80,16,8);
        WorkshopUI.Button(row.transform,"기본",156,18,40,16,()=>write(""),false,"기본");
        // 그림이 바뀔 때만 FitPicture로 다시 맞춘다(불투명 범위는 그림마다 캐시).
        void Show()
        {
            var s=Current(); name.text=s!=null ? s.name : "비어 있음";
            if(s==drawn) return;
            drawn=s;
            foreach(Transform old in picture){ old.gameObject.SetActive(false); Destroy(old.gameObject); }
            WorkshopUI.FitPicture(picture,"Fit",s,0,0,32);
        }
        Show(); refreshers.Add(Show);
    }
    // Sprite가 아닌 그림 참조 칸(손 AOC). 후보 = 구운 카탈로그(WorkshopCatalog.assets)의 그 타입 줄, 이름(AssetTitle) 순.
    // "손 미리보기"(120,2,32×32, 구운 preview, 가리키면 이름) · Picker "값"(156,1,80): "(없음)" + 후보. 쓰기 = 후보 키(GUID), "(없음)" = "".
    // 지금 값이 후보에 없으면 Picker 글은 "(기존 연결)". 지금 값은 IconRow와 같은 규칙이다(live가 아닌 초안은 초안 값).
    private void AssetRow(Image row,DraftStore.Draft d,ProjectParameters.Field f,Action<string> write)
    {
        var table=(WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>())
            .Where(a=>a?.asset!=null && f.type.IsInstanceOfType(a.asset)).OrderBy(AssetTitle,StringComparer.Ordinal).ToArray();
        UnityEngine.Object Current()
        {
            if(d.live || !d.values.TryGetValue(f.path,out var v)) return f.read() as UnityEngine.Object;
            try{ return f.Parse((string)v) as UnityEngine.Object; } catch(System.IO.InvalidDataException){ return f.read() as UnityEngine.Object; }
        }
        int Index()   // 0 = (없음), -1 = 후보 밖(기존 연결)
        {
            var now=Current(); if(now==null) return 0;
            int found=Array.FindIndex(table,a=>a.asset==now);
            return found>=0 ? found+1 : -1;
        }
        var picture=WorkshopUI.Box(row.transform,"손 미리보기",120,2,32,32,Color.clear);
        WorkshopTip.On(picture,()=>{ int i=Index(); return i==0 ? "기본" : i>0 ? AssetTitle(table[i-1]) : Current()?.name; });
        Sprite drawn=null;
        void Show()
        {
            int i=Index(); var s=i>0 ? table[i-1].preview : null;
            if(s==drawn) return;
            drawn=s;
            foreach(Transform old in picture.transform){ old.gameObject.SetActive(false); Destroy(old.gameObject); }
            WorkshopUI.FitPicture(picture.transform,"Fit",s,0,0,32);
        }
        Show(); refreshers.Add(Show);
        refreshers.Add(WorkshopUI.Picker(row.transform,content,"값",156,1,80,new[]{"(없음)"}.Concat(table.Select(AssetTitle)).ToArray(),
            Index,i=>write(i==0 ? "" : table[i-1].key),caption:"(기존 연결)"));
    }
    // 색 행: 견본 버튼 "값"(120,1,40,20) · 글 "색 값"(164,1,72, Micro 8) "E6D9B3 · 100%", 팔레트 밖이면 끝에 주황 "·밖".
    // 지금 값은 초안 값(d.Value "#RRGGBBAA"). 누르면 WorkshopUI.ColorPicker가 뜨고 고를 때마다 쓴다.
    private void ColorRow(Image row,DraftStore.Draft d,ProjectParameters.Field f,Action<string> write)
    {
        Color Current()=>ColorUtility.TryParseHtmlString(d.Value(f),out var c) ? c : Color.clear;
        var button=WorkshopUI.Button(row.transform,"",120,1,40,20,()=>WorkshopUI.ColorPicker(content,"색",Current,
            c=>write("#"+ColorUtility.ToHtmlStringRGBA(c))),false,"값");
        var swatch=WorkshopUI.Box(button.transform,"견본",4,4,32,12,Color.clear); swatch.raycastTarget=false;
        var shown=WorkshopUI.Label(row.transform,"",164,1,72,20,8); shown.name="색 값";
        void Show()
        {
            var c=Current(); swatch.color=c;
            shown.text=ColorUtility.ToHtmlStringRGB(c)+" · "+Mathf.RoundToInt(c.a*100)+"%"+(WorkshopUI.InPalette(c) ? "" : "<color=#FFB040>·밖</color>");
        }
        Show(); refreshers.Add(Show);
    }
    // 음원 행: [▶](120,1,20, id "▶") = 미리듣기(WorkshopAudition) · 이름 버튼 "값"(142,1,94): 카탈로그 제목, 비었으면 "(없음)", 표 밖이면 "(기존 연결)".
    // 누르면 SoundPicker("(없음)" 줄 + Resources/Sound 음원). 쓰기 = 카탈로그 키(GUID), "(없음)" = "".
    private void SoundRow(Image row,DraftStore.Draft d,ProjectParameters.Field f,Action<string> write)
    {
        var options=SoundOptions(true);
        WorkshopUI.Button(row.transform,"▶",120,1,20,20,()=>{ string v=d.Value(f); WorkshopAudition.Play(v.Length==0 ? null : CatalogClip(v) ?? f.read() as AudioClip); },false,"▶");
        var name=WorkshopUI.Button(row.transform,"",142,1,94,20,()=>WorkshopUI.SoundPicker(content,"음원",options,
            ()=>Array.FindIndex(options,o=>o.key==d.Value(f)),i=>write(options[i].key)),false,"값");
        var label=name.GetComponentInChildren<TMP_Text>(); PixelText.Configure(label,8);
        WorkshopTip.Clipped(name);
        void Show()=>label.text=SoundTitle(d.Value(f));
        Show(); refreshers.Add(Show);
    }
    // 음원 목록 칸(AudioClip[], SoundClipGroup.clips) 한 줄. RefListRow 모양이고 높이 20 + 18×원소 수다(빈 칸 = "(없음)" 원소).
    // 원소마다 [▶](120,18i,16, id "<경로>/▶/<i>") · 이름(138,18i,78×16, Micro 8, 잘리면 이름표) · [×](218, id "<경로>/×/<i>") ·
    // 맨 아래 [+ 음원](120,18n,116,18, id "<경로>/추가") → SoundPicker, 고르면 끝에 붙인다 · 바뀐 칸이면 [원본 n개](238,2,58,18, id "원본").
    // 값에 카탈로그 밖 음원("(기존 연결)")이 있으면 쓰기가 거부되므로 편집 버튼을 막고 다시 굽기를 안내한다. 쓰기는 원소 수가 바뀌므로 다시 그린다.
    private int ClipListRow(RectTransform parent,int y,DraftStore.Draft d,string path,string label)
    {
        var f=d.byPath[path];
        string value=d.Value(f) ?? "";
        var keys=value.Length==0 ? new List<string>() : value.Split(',').ToList();
        bool stale=keys.Contains("(기존 연결)"), editable=!f.readOnly && !stale;
        int height=20+18*keys.Count;
        var row=WorkshopUI.Box(parent,path,0,y,DetailW-6,height,Color.clear);
        void Write(string v)=>Safe(()=>{ DraftStore.Set(d,f,v); Draw(page); });
        var caption=WorkshopUI.Label(row.transform,label ?? f.label,0,0,118,22,10);
        caption.color=d.Changed(f) ? WorkshopUI.Mint : WorkshopUI.Paper;
        for(int i=0;i<keys.Count;i++)
        {
            int index=i; string key=keys[i];
            var play=WorkshopUI.Button(row.transform,"▶",120,18*i,16,16,()=>WorkshopAudition.Play(CatalogClip(key) ?? (f.read() as AudioClip[])?.ElementAtOrDefault(index)),false,path+"/▶/"+i);
            PixelText.Configure(play.GetComponentInChildren<TMP_Text>(),8);
            var cell=WorkshopUI.Box(row.transform,"원소/"+i,138,18*i,78,16,Color.clear);
            WorkshopUI.Label(cell.transform,SoundTitle(key),2,0,74,16,8).overflowMode=TextOverflowModes.Truncate;
            WorkshopTip.Clipped(cell);
            if(!editable) continue;
            var remove=WorkshopUI.Button(row.transform,"×",218,18*i,16,16,()=>Write(string.Join(",",keys.Where((_,k)=>k!=index))),false,path+"/×/"+i);
            PixelText.Configure(remove.GetComponentInChildren<TMP_Text>(),8);
        }
        if(f.readOnly) WorkshopUI.Label(row.transform,"읽기 전용",238,0,58,22,8);
        if(editable)
        {
            var options=SoundOptions(false);
            var add=WorkshopUI.Button(row.transform,"+ 음원",120,18*keys.Count,116,18,()=>WorkshopUI.SoundPicker(content,"음원",options,()=>-1,
                i=>Write(string.Join(",",keys.Append(options[i].key)))),false,path+"/추가");
            PixelText.Configure(add.GetComponentInChildren<TMP_Text>(),8);
            if(d.Changed(f))
            {
                string original=ProjectParameters.Original(d.entry.source,f);
                var reset=WorkshopUI.Button(row.transform,"원본 "+(original.Length==0 ? 0 : original.Split(',').Length)+"개",238,2,58,18,()=>Write(null),false,"원본");
                PixelText.Configure(reset.GetComponentInChildren<TMP_Text>(),8);
            }
        }
        string help=HelpText(f);
        WorkshopUI.Hover(row,()=>ShowHelp(help,f.path));
        foreach(var s in row.GetComponentsInChildren<Selectable>()) WorkshopUI.Hover(s,()=>ShowHelp(help,f.path));
        y+=height;
        return stale && !f.readOnly ? Note(parent,y,"원본 카탈로그에 없는 음원이 있습니다 · Tools > 제작실 > 원본 카탈로그 다시 굽기") : y;
    }
    // 음원 후보: 구운 카탈로그의 AudioClip 줄, 제목 순. none이면 맨 앞에 "(없음)"(키 "").
    private static WorkshopCatalog.AssetRef[] SoundOptions(bool none)=>
        (none ? new[]{new WorkshopCatalog.AssetRef{key="",title="(없음)"}} : Array.Empty<WorkshopCatalog.AssetRef>())
        .Concat((WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>()).Where(a=>a?.asset is AudioClip).OrderBy(AssetTitle,StringComparer.Ordinal)).ToArray();
    private static WorkshopCatalog.AssetRef CatalogRef(string key)=>string.IsNullOrEmpty(key) ? null :
        Array.Find(WorkshopCatalog.Shared?.assets ?? Array.Empty<WorkshopCatalog.AssetRef>(),a=>a?.key==key && a.asset!=null);
    private static AudioClip CatalogClip(string key)=>CatalogRef(key)?.asset as AudioClip;
    // 음원 값(키)의 이름. 빈 키 = "(없음)", 카탈로그에 없으면 "(기존 연결)".
    private static string SoundTitle(string key)=>string.IsNullOrEmpty(key) ? "(없음)" : CatalogRef(key) is {} a ? AssetTitle(a) : "(기존 연결)";
    // 구운 그림 줄의 이름: 손 AOC는 굽힌 폴더 이름(파일 이름이 모두 ViperHand), 그 밖은 에셋 이름.
    private static string AssetTitle(WorkshopCatalog.AssetRef a)=>string.IsNullOrEmpty(a.title) ? a.asset.name : a.title;
    private static string HelpText(ProjectParameters.Field f)
    {
        string range=!float.IsInfinity(f.min) && !float.IsInfinity(f.max) ? "범위 "+Shown(f,f.min)+"~"+Shown(f,f.max) :
            !float.IsInfinity(f.min) ? "최소 "+Shown(f,f.min) : null;
        string head=string.Join(" · ",new[]{f.label,f.unit,range}.Where(s=>!string.IsNullOrEmpty(s)));
        return string.IsNullOrEmpty(f.help) ? head : head+"\n"+f.help;
    }
    private static string Shown(ProjectParameters.Field f,float v)=>(v*f.scale).ToString("0.##",CultureInfo.InvariantCulture);
    // DATA에 소문자 true로 적힌 값도 켜짐이다(모든 수치 화면 DisplayValue와 같은 판정).
    private static bool On(string text)=>bool.TryParse(text,out bool on) && on;
    // 초안 먼저 읽기(X25-1, DraftStore.Pending): 진화 형태·강화 선택지 같은 참조 목록과 bool 칸. 초안이 없거나 원본 참조가 묶이지 않았으면("(기존 연결)") 살아 있는 SO 값이다.
    // 목록 요약·경고·트리는 고르지 않은(live 아닌) 항목의 미저장 초안도 반영해야 저장 전에 결과가 보인다.
    private static T[] Refs<T>(ProjectParameterBindings.Entry e,string path,T[] saved) where T:ScriptableObject
    {
        if(DraftStore.Pending(e.Document,path) is not string ids) return saved ?? Array.Empty<T>();
        try{ return ProjectParameters.ReferenceIds(ids).Select(id=>(T)ProjectParameterBindings.Resolve(id,typeof(T))).ToArray(); }
        catch(System.IO.InvalidDataException){ return saved ?? Array.Empty<T>(); }
    }
    private static bool PendingOn(ProjectParameterBindings.Entry e,string path,bool saved)=>DraftStore.Pending(e.Document,path) is string v ? On(v) : saved;
    internal static double Number(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double v) ? v : 0;
    internal static string Format(ProjectParameters.Field f,double v)=>f.type==typeof(int) ? ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture) :
        ((float)v).ToString(CultureInfo.InvariantCulture);
    // 스테퍼 한 칸(표시 단위): int·피해·체력·스택·%·%p는 1, 그 밖(초·유닛·실수)은 0.1. unit은 FieldRow가 그린 단위(unitOf 포함)다.
    internal static double Step(ProjectParameters.Field f,string unit)=>f.type==typeof(int) || unit is "피해" or "체력" or "스택" or "%" or "%p" ? 1 : 0.1;
}
#endif
