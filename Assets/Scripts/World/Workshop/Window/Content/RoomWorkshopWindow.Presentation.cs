#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

// 화면·연출 화면(이관 계획 P6 명세 4.3): 설정 SO 11개(PRESENTATION/·UI/STYLE)를 보기 여섯으로 나눈 묶음 화면(Groups.cs).
// 연출 보기는 소리 칸을 뺀다(사운드 화면 게임 행동 보기 몫, 미리보기 열 [소리 열기]). 렌즈·PPU·제외 씬·효과 번호(cue)는 읽기 전용이다(명세 D5, Unity에서 고친다).
// 미리보기 열: 연출 효과의 설명, 글자 모션 프리셋 견본(▶), UI 스타일 역할 견본(UISkinPart, UI 원본 1px = 논리 1px). 월드 연출은 시험(F6)에서 본다.
public sealed partial class RoomWorkshopWindow
{
    internal static readonly GroupView[] PresentationViews=
    {
        new GroupView{name="화면",docs=new[]{typeof(CameraSettingsSO),typeof(HitBoxColorConfigSO)},
            note="카메라·벡터·분위기 수치는 바로 반영됩니다. 시험(F6) 중 F7 › 최근에서 고친 칸을 바로 다듬고, F7 › 조명에서 F8 조명을 장면 기본값으로 저장합니다. 렌즈·PPU는 Unity Sunyunie 화면 탭에서 고칩니다."},
        new GroupView{name="연출",docs=new[]{typeof(FeedbackCatalog)},include=f=>!FeedbackSound(f),
            note="효과 수치는 다음 재생부터 반영됩니다. 시험(F6)에서 그 행동을 하거나 F7 › 미리보기로 이 효과를 재생해 확인합니다. 효과음은 [소리 열기](사운드 › 게임 행동)에서 고칩니다."},
        new GroupView{name="분위기",docs=new[]{typeof(AtmosphereLibrary),typeof(TerrainReliefProfile)},
            note="방 종류별 분위기는 바로, 절벽 높이·밑단은 다음 방부터 반영됩니다. 시험 중 F7 › 조명에서 F8 조명 패널을 열고 장면 기본값으로 저장합니다."},
        new GroupView{name="입자",docs=new[]{typeof(ParticleLibrary)},
            note="입자 프리셋·밀도·예산은 바로 반영됩니다. 시험(F6)에서 전투 입자의 양을 보며 다듬습니다."},
        new GroupView{name="글자",docs=new[]{typeof(TextMotionLibrary),typeof(CombatTextLibrary),typeof(StatusEffectPalette)},
            note="글자는 다음 표시부터 반영됩니다. 글자 모션 프리셋 묶음을 고르면 ▶로 견본 글에 재생합니다. 피해 숫자·상태이상 글자는 시험(F6)에서 적을 때리거나 F7 › 미리보기로 봅니다."},
        new GroupView{name="UI 스타일",docs=new[]{typeof(UISkinSettings),typeof(UIChrome)},
            note="모양은 켜진 UI가 바로 다시 칠합니다. 창 열림·체력바·스킬 연출은 시험(F6)에서 V·C 창과 피격으로 확인합니다."},
    };
    private readonly GroupScreen presentation=new("연출",PresentationViews);
    // 설정 SO의 화면 이름(칩·미저장 목록·위치 표시). 이 표에 있는 타입은 허브 '화면·연출' 타일 소속이고 찾기·최근 칩이 이 화면으로 연다.
    private static readonly Dictionary<Type,string> SettingTitles=new()
    {
        [typeof(CameraSettingsSO)]="카메라·화면", [typeof(FeedbackCatalog)]="연출 카탈로그", [typeof(AtmosphereLibrary)]="월드 분위기",
        [typeof(TerrainReliefProfile)]="절벽 높이", [typeof(ParticleLibrary)]="GPU 입자", [typeof(TextMotionLibrary)]="글자 모션",
        [typeof(CombatTextLibrary)]="피해 숫자", [typeof(StatusEffectPalette)]="상태이상 글자 색", [typeof(HitBoxColorConfigSO)]="히트박스 색",
        [typeof(UISkinSettings)]="UI 스타일", [typeof(UIChrome)]="UI 판·버튼",
    };
    private static bool IsSetting(ProjectParameterBindings.Entry e)=>e.source!=null && SettingTitles.ContainsKey(e.source.GetType());
    // 연출 보기에서 빼는 소리 칸(사운드 화면의 게임 행동 보기 몫, 이관 계획 P6 명세 4.3).
    internal static bool FeedbackSound(ProjectParameters.Field f)
    {
        var p=f.path.Split('/');
        return f.path=="soundsPerFrame" || p.Length>2 && p[0]=="effects" && p[2] is "audio" or "sound" or "volume" or "pitchVariation";
    }
    // UI 스킨 역할을 쓰는 프리팹·씬(UI 키트 68334e74 뒤 범위 재조사, 명세 0.5). 개수는 적지 않는다(프리팹에 UISkinPart를 새로 붙여도 낡지 않게).
    // 화면·연출 검사 9가 실제 프리팹·씬의 UISkinPart role과 '쓰는 곳 없음 / 있음'을 대조한다. 쓰는 곳 없는 역할도 프리팹에 UISkinPart('UI 스킨/스킨 이미지')로 다시 붙일 수 있어 지우지 않는다.
    internal const string SkinUnused="쓰는 곳 없음 · UI 키트 뒤";
    internal static readonly Dictionary<UISkinRole,string> SkinUses=new()
    {
        [UISkinRole.WindowFrame]="설명창(V)·옵션 창", [UISkinRole.InnerPanel]=SkinUnused, [UISkinRole.TooltipBack]="공용 툴팁", [UISkinRole.TabOuter]=SkinUnused,
        [UISkinRole.TabFace]="주머니 정렬 탭", [UISkinRole.SmallButton]="옵션 창 버튼", [UISkinRole.Divider]="주머니 구분선", [UISkinRole.HpBarFrame]="HUD 체력바",
        [UISkinRole.GaugeFrame]="HUD 스왑 게이지", [UISkinRole.GaugeTrack]="HUD 게이지 바탕", [UISkinRole.GaugeFill]=SkinUnused, [UISkinRole.SkillSlotBack]="HUD 스킬 칸",
        [UISkinRole.SkillSlotFrame]="HUD 스킬 칸 테두리", [UISkinRole.MiniMapFrame]=SkinUnused, [UISkinRole.ItemSlot]="주머니 아이템 칸",
        [UISkinRole.ItemDetailFrame]="주머니 상세 아이콘", [UISkinRole.SelectionFrame]="주머니 선택 표시", [UISkinRole.SmallIconSlot]="설명창 소환수 칸",
        [UISkinRole.InfoPanel]="설명창 장식 패널", [UISkinRole.ItemListBack]=SkinUnused,
    };
    // 역할 묶음 키(UISkinSettings의 칸 이름 windowFrame …)는 UISkinSettings.Get(role)과 같은 이름이다.
    internal static UISkinRole? SkinRole(string key)=>key.Length>0 && key[0]!='#' && key.IndexOf('/')<0 &&
        Enum.TryParse(char.ToUpperInvariant(key[0])+key.Substring(1),out UISkinRole role) ? role : (UISkinRole?)null;

    // item·view: Groups.cs OpenGroups. 탭·허브 타일은 직전 묶음을 연다.
    private void OpenPresentation(string item,int? listPage=null,int view=-1)=>OpenGroups(presentation,Page.Presentation,item,listPage,view);

    // y33: 제목 · 보기 여섯 · 검색 · [고정]. 그 아래는 묶음 골격(목록 · 상세 · 미리보기 열 · 설명 칸 · 행동 줄).
    private void DrawPresentation()
    {
        var s=presentation;
        WorkshopUI.Label(content,"화면·연출",12,33,72,20,15);
        if(!ProjectContentStore.Authoring || s.group==null || s.draft?.entry.source==null)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        // 보기 전환은 다른 화면이다(뒤로가기 기록). 그 보기의 직전 묶음을 연다.
        WorkshopUI.Choice(content,"연출 보기",86,33,340,18,s.views.Select(v=>v.name).ToArray(),()=>s.view,
            i=>Safe(()=>{ if(i!=s.view) OpenPresentation(null,null,i); }));
        s.rows ??= GroupRows(s);
        SearchBox("연출 검색",s.search,430,33,132,18,v=>{ s.search=v; s.listPage=0; s.rows=null; Draw(page); },"묶음·칸 이름",s.rows.Count);
        string pin="Workshop.Pinned."+s.draft.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"연출/고정");
        DrawGroups(s,PresentationAside,(detail,y,g)=>g.entry.source is UISkinSettings && SkinRole(g.key) is UISkinRole role ? Note(detail,y,"쓰는 곳: "+SkinUses[role]) : y);
    }
    // 미리보기 열(158×148): "미리보기" y2 · 역할 견본(4,22,150×60) / 글자 견본(4,24,150×40)과 [▶](4,70) / 본문(보기 안내, 연출 효과는 그 설명 먼저)
    // · 연출 효과는 [소리 열기](4,128, id "연출/소리") → 사운드 화면 게임 행동 보기의 그 효과.
    private void PresentationAside(RectTransform aside,Group g)
    {
        WorkshopUI.Label(aside,"미리보기",4,2,150,16,10);
        // 시험 중 F7 › 미리보기의 기본 연출·피해 숫자 스타일 = 이 화면에서 마지막으로 고른 효과·스타일.
        if(g.entry.source is FeedbackCatalog && presentation.draft.byPath.TryGetValue(g.key+"/cue",out var cue) && Enum.TryParse(presentation.draft.Value(cue),out FeedbackCue picked))
            WorkshopTuning.PreviewCue=picked;
        if(g.entry.source is CombatTextLibrary && g.key.StartsWith("styles/@",StringComparison.Ordinal)) WorkshopTuning.PreviewStyle=Uri.UnescapeDataString(g.key.Substring("styles/@".Length));
        string body=presentation.views[presentation.view].note;
        int top=22, bottom=144;
        if(g.entry.source is UISkinSettings && SkinRole(g.key) is UISkinRole role)
        {   // AddComponent가 OnEnable에서 기본 역할로 한 번 칠한다. 역할을 정한 뒤 다시 칠하고, 설정이 바뀌면(NotifyChanged) 스스로 다시 칠한다.
            var part=WorkshopUI.Box(aside,"스킨 견본",4,22,150,60,Color.white).gameObject.AddComponent<UISkinPart>();
            part.role=role; part.Apply();
            WorkshopUI.Label(aside,"1:1 · 9분할 테두리",4,86,150,12,8);
            top=102; body="창 열림·체력바·스킬 연출은 시험(F6)에서 V·C 창과 피격으로 확인합니다.";
        }
        else if(g.entry.source is TextMotionLibrary && g.key.StartsWith("presets/@",StringComparison.Ordinal))
        {
            string id=Uri.UnescapeDataString(g.key.Substring("presets/@".Length));
            var sample=WorkshopUI.Label(aside,"치명타! 128  획득",4,24,150,40,12);
            sample.name="글자 견본"; sample.alignment=TextAlignmentOptions.Center;
            var player=sample.gameObject.AddComponent<TMPTextEffectPlayer>();
            WorkshopUI.Button(aside,"▶",4,70,40,16,()=>Safe(()=>player.PlayPreset(id)),false,"글자/재생");
            top=92; body="▶로 이 프리셋을 견본 글에 재생합니다. 게임에서는 번역 문구의 <fx="+id+"> 태그가 이 프리셋을 씁니다.";
        }
        else if(g.entry.source is FeedbackCatalog && g.key.StartsWith("effects/",StringComparison.Ordinal))
        {
            if(presentation.draft.byPath.TryGetValue(g.key+"/description",out var description) && presentation.draft.Value(description) is {Length:>0} text) body=text+"\n\n"+body;
            WorkshopUI.Button(aside,"소리 열기",4,128,80,16,()=>Safe(()=>OpenSound(g.entry.Document+"|"+g.key,null,ActionView)),false,"연출/소리");
            bottom=126;
        }
        var label=WorkshopUI.Label(aside,body,4,top,150,bottom-top,8);
        label.name="미리보기 본문"; label.richText=false;
        label.textWrappingMode=TextWrappingModes.Normal; label.overflowMode=TextOverflowModes.Truncate; label.alignment=TextAlignmentOptions.TopLeft;
    }
}
#endif
