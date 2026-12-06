#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Entry = ProjectParameterBindings.Entry;

// 사운드 화면(이관 계획 P6 명세 7장, D15). 보기 오브젝트·UI·게임 행동·플레이어는 묶음 화면(Groups.cs)이고 전체 음원은 구운 카탈로그의 음원 목록이다.
// 소리 묶음(SoundClipGroup)은 소리 카드 하나다: 머리 줄(제목 · [▶ 테스트] · [■]) · '왜 안 나는지' 줄(정적 판정: 막는 까닭 하나 + 안내 하나) · 칸들.
// [▶ 테스트]는 초안 값으로 만든 임시 묶음을 미리듣기(WorkshopAudition, 게임 볼륨과 무관)로 낸다.
// 오브젝트 보기 = 소리 프로필 문서 한 행(새 프로필 포함). 카드 ▲▼×·[+ 소리 추가]는 LISTS/sounds, UI 보기의 창 원소는 LISTS/windows([+ 창 추가]·[이 창 빼기]).
// 적 공격음은 몬스터 화면 능력치 탭, 스킬 시전음은 소환수 화면 스킬 탭이 소유한다. 미리보기 열은 재생 기록(SoundLog)과 미리듣기 볼륨이다.
// 새 프로필·삭제·복원·파일까지 지우기는 오브젝트 보기에만 있다(원본 프로필은 소환수 그림 프리팹이 써서 지울 수 없다).
public sealed partial class RoomWorkshopWindow
{
    private const int ObjectView=0,UiView=1,ActionView=2,PlayerView=3,ClipView=4;
    internal static readonly GroupView[] SoundViews=
    {
        new GroupView{name="오브젝트",docs=new[]{typeof(EntitySoundProfile)},byDocument=true},
        // UI: 최상위 소리 묶음은 자기 Header 묶음(①②③)에 들고, 창 원소는 따로 한 행이다.
        new GroupView{name="UI",docs=new[]{typeof(UISoundSettings)},key=f=>f.path.StartsWith("windows/",StringComparison.Ordinal) ? GroupKey(f) : "#"+f.group},
        // 게임 행동: 연출 카탈로그의 소리 칸만(연출 보기가 뺀 칸). "전체" 행이 먼저, 그다음 소리가 있는 효과, 그 안은 번호 순.
        new GroupView{name="게임 행동",docs=new[]{typeof(FeedbackCatalog)},include=FeedbackSound,key=f=>f.path=="soundsPerFrame" ? "#전체" : GroupKey(f),
            rank=(d,key)=>key=="#전체" ? 0 : EffectHasSound(d,key) ? 1 : 2},
        new GroupView{name="플레이어",docs=new[]{typeof(PlayerAttackSoundData)}},
        new GroupView{name="전체 음원",docs=Type.EmptyTypes},
    };
    private readonly GroupScreen sound=new("소리",SoundViews);
    private WorkshopCatalog.AssetRef[] soundClips;   // 전체 음원 보기의 목록(검색 반영). null이면 다음 Draw가 만든다
    private string soundClip;                         // 전체 음원 보기에서 고른 음원 키
    private TMP_Text soundLog; private int soundLogShown=-1;
    private bool creatingProfile; private string newProfileTitle=""; private Entry newProfileSource;
    private string pendingProfilePurge;
    private (string document,string head,(string caption,string document,string path)[] rows)? soundBlockers;

    // item: Groups.cs OpenGroups와 같다(전체 음원 보기는 음원 키). 삭제 표시한 프로필이면 '삭제됨' 거름으로 연다.
    private void OpenSound(string item,int? listPage=null,int view=-1)
    {
        creatingProfile=false; pendingProfilePurge=null; soundBlockers=null;
        if(view==ClipView || view<0 && item==null && sound.view==ClipView)
        {
            if(sound.view!=ClipView){ sound.view=ClipView; sound.search=""; }
            soundClips=null; soundClip=item ?? soundClip;
            var rows=SoundClips();
            sound.listPage=listPage ?? Math.Max(0,Array.FindIndex(rows,a=>a.key==soundClip))/GroupsPerPage;
            Navigate(Page.Sound);
            return;
        }
        dataCatalog=null;
        var entry=item==null ? null : EnsureCatalog().FirstOrDefault(e=>e.Document==item.Split('|')[0]);
        if(entry?.source is EntitySoundProfile) sound.removed=Removed(entry);
        // '삭제됨' 거름이 켜졌는데 삭제 표시한 프로필이 없으면(복원·저장 뒤) 끈다. 켜 둔 채면 오브젝트 보기 목록이 비어 화면이 열리지 않는다.
        else if(sound.removed && !EnsureCatalog().Any(e=>e.source is EntitySoundProfile && Removed(e))) sound.removed=false;
        sound.rows=null;
        OpenGroups(sound,Page.Sound,item,listPage,view);
    }
    private void SaveSound()
    {
        if(sound.view==ClipView) return;
        SaveGroup(sound);
    }
    private void ResetSound(){ ResetGroups(sound); sound.removed=false; soundClips=null; soundClip=null; creatingProfile=false; pendingProfilePurge=null; soundBlockers=null; }
    private DraftStore.Draft SoundDraft=>sound.view==ClipView ? null : sound.draft;
    // 묶음 키·재생 기록. 전체 음원 보기는 음원 행의 ↑↓·PgUp/PgDn이다.
    private void SoundKeys()
    {
        if(soundLog!=null && soundLogShown!=SoundLog.Version) ShowSoundLog();
        if(sound.view!=ClipView){ GroupKeys(sound); return; }
        var keys=Keyboard.current; var rows=SoundClips();
        if(keys==null || rows.Length==0 || InputFocused()) return;
        int move=keys.upArrowKey.wasPressedThisFrame ? -1 : keys.downArrowKey.wasPressedThisFrame ? 1 : 0;
        int flip=keys.pageUpKey.wasPressedThisFrame ? -1 : keys.pageDownKey.wasPressedThisFrame ? 1 : 0;
        if(move==0 && flip==0) return;
        if(flip!=0){ sound.listPage=Mathf.Clamp(sound.listPage+flip,0,(rows.Length-1)/GroupsPerPage); Draw(page); return; }
        int next=Mathf.Clamp(Array.FindIndex(rows,a=>a.key==soundClip)+move,0,rows.Length-1);
        soundClip=rows[next].key; sound.listPage=next/GroupsPerPage; Draw(page);
    }

    // y33: 제목 · 보기 다섯 · 검색 · [고정]. 그 아래는 묶음 골격(전체 음원은 음원 목록). 오브젝트 보기는 y280 [새 프로필]·[삭제됨]과 y299 [삭제]/[복원].
    private void DrawSound()
    {
        var s=sound;
        WorkshopUI.Label(content,"사운드",12,33,54,20,15);
        if(!ProjectContentStore.Authoring)
        {   // 허브 타일·탭이 막혀 있어 보통은 들어올 수 없다(방어용).
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        // 보기 전환은 다른 화면이다(뒤로가기 기록). 그 보기의 직전 묶음을 연다.
        WorkshopUI.Choice(content,"소리 보기",68,33,300,18,s.views.Select(v=>v.name).ToArray(),()=>s.view,i=>Safe(()=>{ if(i!=s.view) OpenSound(null,null,i); }));
        if(s.view==ClipView){ DrawSoundClips(); return; }
        if(s.group==null || s.draft?.entry.source==null){ WorkshopUI.Label(content,"이 보기에 고칠 소리가 없습니다.",12,62,612,22,12); return; }
        // 실행 취소가 원소(창·소리)를 걷었거나 뺀 창을 되살렸으면 묶음 목록을 다시 만들고 같은 묶음(없으면 그 문서의 첫 묶음)을 고른다.
        if(s.group.key.Length>0 && (s.group.paths.Any(p=>!s.draft.byPath.ContainsKey(p)) || s.search.Length==0 && s.rows!=null &&
            s.draft.entry.source is UISoundSettings ui && ui.windows.Count!=s.rows.Count(r=>r.key.StartsWith("windows/",StringComparison.Ordinal))))
        {
            string id=s.group.Id; s.rows=GroupRows(s);
            s.group=s.rows.FirstOrDefault(r=>r.Id==id) ?? s.rows.FirstOrDefault(r=>r.entry.Document==s.draft.entry.Document) ?? s.group;
        }
        s.rows ??= GroupRows(s);
        SearchBox("소리 검색",s.search,372,33,190,18,v=>{ s.search=v; s.listPage=0; s.rows=null; Draw(page); },"소리·음원 이름",s.rows.Count);
        var d=s.draft;
        string pin="Workshop.Pinned."+d.entry.Document; bool pinned=PlayerPrefs.GetInt(pin)!=0;
        Btn(pinned ? "고정됨" : "고정",566,33,66,18,()=>{PlayerPrefs.SetInt(pin,pinned ? 0 : 1);Draw(page);},pinned,"소리/고정");
        DrawGroupList(s);
        bool objects=s.view==ObjectView;
        if(objects)
        {
            HintOn(Btn("새 프로필",8,280,58,16,BeginNewProfile,false,"새 프로필"),"새 프로필  ·  고른 프로필을 바탕으로 새로 만듭니다");
            HintOn(Btn("삭제됨",70,280,40,16,()=>{
                if(!s.removed && !EnsureCatalog().Any(e=>e.source is EntitySoundProfile && Removed(e))){ Say("삭제 표시한 프로필이 없습니다"); return; }
                s.removed=!s.removed; s.search=""; s.last.Remove(ObjectView); s.rows=null;
                OpenGroups(s,Page.Sound,null,null,ObjectView);
            },s.removed,"소리/삭제됨"),
                "삭제됨  ·  삭제 표시한 새 프로필만 봅니다(복원·파일까지 지우기)");
            if(creatingProfile && newProfileSource!=d.entry) creatingProfile=false;   // 다른 프로필을 골랐다
            if(creatingProfile)
            {
                DrawProfileCreate();
                SoundAside(Aside());
                HelpBox(); ShowHelp("이름을 넣고 [만들기]를 누르면 DATA에 새 소리 프로필 폴더가 생깁니다.","CATALOG/VARIANTS");
                return;
            }
        }
        bool blocked=soundBlockers is {} b && b.document==d.entry.Document;
        DrawGroupDetail(s,(aside,_)=>SoundAside(aside),SoundNote,SoundBody,help:!blocked);
        if(blocked) DrawBlockers(soundBlockers.Value.head,soundBlockers.Value.rows);
        if(!objects) return;
        if(ProjectStructure.IsRemoved(d.files)) HintOn(Btn("복원",84,ActionsY,60,22,()=>{DraftStore.Edit(d,(f,_)=>f.Remove(ProjectStructure.RemovedFile));Draw(page);},false,"프로필 복원"),"복원  ·  삭제 표시를 걷습니다");
        else HintOn(Btn("삭제",84,ActionsY,60,22,()=>DeleteProfile(d),false,"프로필 삭제"),"삭제  ·  새 프로필만 · 저장하면 소환수 선택지와 목록에서 빠집니다");
    }
    // 상세 맨 위: 오브젝트 보기는 삭제 안내·(새 프로필) 이름 칸·'쓰는 소환수', 플레이어 보기의 공격 묶음은 적중음이 있는 곳, 구르기 묶음은 연출 소리가 대신하는지.
    private int SoundNote(RectTransform detail,int y,Group g)
    {
        var d=sound.draft;
        if(d.entry.source is EntitySoundProfile profile)
        {
            y=RemovedBlock(detail,y,d);
            if(IsItemVariant(d.entry)) y=TitleRow(detail,y,d,null,"이름 · 제작실 목록과 소환수의 소리 프로필 선택지에 보이는 이름입니다. 소리 프로필은 세이브되지 않아 바꿔도 세이브와 무관합니다.");
            if(IsTrapProfile(d)) return Note(detail,y,"함정 프리팹("+profile.name+")이 씁니다 · 함정 코드가 소리 이름으로 부르므로 이름과 소리 삭제는 Unity에서 코드와 함께 바꿉니다");
            return ProfileUsersRow(detail,y,profile);
        }
        if(d.entry.source is PlayerAttackSoundData && g.paths.Contains("attackClips"))
            return Note(detail,y,"적을 맞힌 소리는 게임 행동 › 79 타격음 층 분리에 있습니다(적중마다 한 겹, 소환수는 자기 적중음)");
        if(d.entry.source is PlayerAttackSoundData && g.paths.Contains("dodgeClips"))
        {
            var dash=PolishFeedback.Catalog!=null ? PolishFeedback.Catalog.Find(FeedbackCue.DashStart) : null;
            return Note(detail,y,"연출 '20 대시 출발'에 소리가 있으면 구르기 소리 대신 그것이 납니다(지금: "+(dash?.audio!=null && dash.audio.HasClip ? "있음" : "없음")+")");
        }
        return y;
    }
    // 보기별 상세 본문.
    private int SoundBody(RectTransform detail,int y,Group g)
    {
        var d=sound.draft;
        switch(d.entry.source)
        {
            case EntitySoundProfile profile: return ProfileSounds(detail,y,d,profile);
            case FeedbackCatalog when g.key[0]!='#': return EffectSound(detail,y,d,g.key);
            case UISoundSettings settings:
                y=GroupFields(detail,y,d,g);
                if(g.paths.Contains("soundEnabled")){ WorkshopUI.Button(detail,"+ 창 추가",2,y,100,18,()=>Safe(()=>OpenWindowAdd(d,settings)),false,"창 추가"); y+=24; }
                if(g.key.StartsWith("windows/@",StringComparison.Ordinal))
                {
                    string id=Uri.UnescapeDataString(g.key.Substring("windows/@".Length));
                    WorkshopUI.Button(detail,"이 창 빼기",2,y,100,18,()=>Safe(()=>{
                        DraftStore.Edit(d,(f,v)=>ProjectStructure.RemoveElement(f,v,settings,"windows",id));
                        OpenSound(d.entry.Document);
                    }),false,"창 빼기");
                    y+=24;
                }
                return Note(detail,y,"버튼마다 다른 소리는 Unity에서 고릅니다(UI 버튼 소리 컴포넌트의 이 버튼 전용 칸).");
            default: return GroupFields(detail,y,d,g);
        }
    }
    // 묶음의 칸을 차례로 그리되 소리 묶음(<p>/clips가 음원 목록이고 <p>/volume이 있음)은 처음 나온 자리에 소리 카드 하나로 그린다.
    private int GroupFields(RectTransform detail,int y,DraftStore.Draft d,Group g)
    {
        var done=new HashSet<string>(StringComparer.Ordinal);
        foreach(var path in g.paths)
        {
            int cut=path.LastIndexOf('/');
            string prefix=cut>0 ? path.Substring(0,cut) : null;
            if(prefix!=null && IsSoundGroup(d,prefix)){ if(done.Add(prefix)) y=SoundCard(detail,y,d,prefix); continue; }
            y=FieldRow(detail,y,d,path,label:d.byPath.TryGetValue(path,out var f) ? LineLabel(f.label,g.head) : null);
        }
        return y;
    }
    private static bool IsSoundGroup(DraftStore.Draft d,string prefix)=>d.byPath.TryGetValue(prefix+"/clips",out var clips) && clips.IsAssetList && d.byPath.ContainsKey(prefix+"/volume");

    // ── 소리 카드 ──
    // 틀(이름 = prefix, 행 높이만큼): 제목(4,2) · [▶ 테스트](id "<p>/테스트") · [■](id "<p>/정지") · (프로필 원소) ▲▼×(244·262·280, id "소리/<id>/위·아래·삭제")
    // · '왜 안 나는지' 줄 "<p>/이유"(4,20,288×12, Micro 8, 막는 까닭이면 주황) · 칸들(원소면 이름·재생 조건·상태·지연·공통 간격이 먼저). 다음 y.
    private static readonly string[] EntryLeaves={"name","trigger","animationState","delay","minInterval"};
    private static readonly string[] GroupLeaves={"clips","enabled","volume","pitchMin","pitchMax","volumeVariation","minPlaybackInterval","priority","audibleRange"};
    private int SoundCard(RectTransform detail,int y,DraftStore.Draft d,string prefix,string element=null,int index=0,int count=0)
    {
        int top=y;
        bool entry=d.byPath.ContainsKey(prefix+"/trigger");
        var card=WorkshopUI.Frame(detail,prefix,0,y,DetailW-6,20).rectTransform;
        var head=WorkshopUI.Label(card,"",4,2,entry ? 118 : 172,16,10); head.overflowMode=TextOverflowModes.Truncate;
        void Head()=>head.text=CardTitle(d,prefix);
        Head(); refreshers.Add(Head);
        HintOn(WorkshopUI.Button(card,"▶ 테스트",entry ? 124 : 180,2,56,16,()=>Safe(()=>{
            var group=DraftGroup(d,prefix);
            if(!group.HasClip){ Say("파일이 없어 들을 소리가 없습니다"); return; }
            WorkshopAudition.Play(group);
        }),false,prefix+"/테스트"),"▶ 테스트  ·  지금 초안 값(파일·볼륨·음높이)으로 미리 듣습니다(게임 볼륨과 무관)");
        WorkshopUI.Button(card,"■",entry ? 182 : 240,2,18,16,WorkshopAudition.Stop,false,prefix+"/정지");
        // 함정 프로필의 소리는 함정 코드가 이름 상수로 부른다(EntitySoundSet.PlayNamed). 이름 바꾸기·카드 삭제는 그 소리를 조용히 끄므로 여기서 막는다.
        // DATA는 플레이 시작에야 SO에 들어가 편집 모드 검사(FeedbackSetup.Validate)가 보지 못한다 — 막는 곳은 이 화면 하나다.
        bool trapCall=entry && IsTrapProfile(d);
        if(element!=null && d.entry.source is EntitySoundProfile profile)
        {
            void Structure(Action<Dictionary<string,string>,JObject> change)=>Safe(()=>{ DraftStore.Edit(d,change); Draw(page); });
            WorkshopUI.Button(card,"▲",244,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,profile,"sounds",element,-1)),false,"소리/"+element+"/위").interactable=index>0;
            WorkshopUI.Button(card,"▼",262,2,16,16,()=>Structure((f,_)=>ProjectStructure.MoveElement(f,profile,"sounds",element,1)),false,"소리/"+element+"/아래").interactable=index<count-1;
            WorkshopUI.Button(card,"×",280,2,16,16,()=>Structure((f,v)=>ProjectStructure.RemoveElement(f,v,profile,"sounds",element)),false,"소리/"+element+"/삭제").interactable=!trapCall;
        }
        var why=WorkshopUI.Label(card,"",4,20,288,12,8); why.name=prefix+"/이유"; why.overflowMode=TextOverflowModes.Truncate;
        void Why()
        {
            string reason=SoundBlocked(d,prefix), hint=SoundHint(d,prefix);
            why.text=reason!=null ? reason+(hint!=null ? " · "+hint : "") : hint ?? "";
            why.color=reason!=null ? Warn : WorkshopUI.Paper;
        }
        Why(); refreshers.Add(Why);
        y+=34;
        foreach(string leaf in (entry ? EntryLeaves : Array.Empty<string>()).Concat(GroupLeaves))
        {
            if(!d.byPath.TryGetValue(prefix+"/"+leaf,out var f)) continue;
            if(trapCall && leaf=="name")
            {
                WorkshopUI.Label(detail,Leaf(f),0,y,118,22,10);
                WorkshopUI.Label(detail,d.Value(f),120,y,116,22,10).overflowMode=TextOverflowModes.Truncate;
                WorkshopUI.Label(detail,"함정 코드",238,y,58,22,8);
                y+=24; continue;
            }
            y=FieldRow(detail,y,d,f.path,label:Leaf(f));
        }
        card.sizeDelta=new Vector2(DetailW-6,y-top+2);
        return y+6;
    }
    // 카드 제목: 프로필 원소는 소리 이름, 연출 효과는 "효과음 묶음", 그 밖은 묶음 칸 이름(음원 목록 칸 라벨의 앞 단계: "기본 열림 소리", "열릴 때").
    private static string CardTitle(DraftStore.Draft d,string prefix)
    {
        if(d.byPath.TryGetValue(prefix+"/name",out var name)) return d.Value(name);
        if(prefix.EndsWith("/audio",StringComparison.Ordinal)) return "효과음 묶음";
        var parts=d.byPath[prefix+"/clips"].label.Split(new[]{" · "},StringSplitOptions.None);
        return parts.Length>1 ? parts[^2] : parts[0];
    }
    private static string Leaf(ProjectParameters.Field f){ int cut=f.label.LastIndexOf(" · ",StringComparison.Ordinal); return cut>=0 ? f.label.Substring(cut+3) : f.label; }
    // ▶ 테스트가 낼 임시 묶음: 초안 값(파일·볼륨·음높이·음량 변화). live가 아닌 초안도 초안 값으로 듣는다. 파일 칸을 못 읽으면(다른 판의 키) 살아 있는 값.
    private static SoundClipGroup DraftGroup(DraftStore.Draft d,string prefix)
    {
        float N(string leaf)=>(float)Number(d.Value(d.byPath[prefix+"/"+leaf]));
        var clips=d.byPath[prefix+"/clips"];
        AudioClip[] files;
        try{ files=clips.Parse(d.Value(clips)) as AudioClip[]; } catch(System.IO.InvalidDataException){ files=clips.read() as AudioClip[]; }
        return new SoundClipGroup{clips=files ?? Array.Empty<AudioClip>(),volume=N("volume"),pitchMin=N("pitchMin"),pitchMax=N("pitchMax"),volumeVariation=N("volumeVariation")};
    }
    // '왜 안 나는지'(명세 7.3, 정적·초안 값): 첫 막는 까닭. 없으면 null.
    private static string SoundBlocked(DraftStore.Draft d,string prefix)
    {
        string V(string path)=>d.byPath.TryGetValue(path,out var f) ? d.Value(f) : null;
        // 창 하나의 열림·닫힘 묶음은 비어 있으면 기본 소리가 대신 난다(UISoundSettings.PlayWindow). 그때는 이 묶음의 칸이 아니라 UI 전체·옵션만 막는다.
        if(!HasFiles(d,prefix)) return EmptyWindow(d,prefix) ? SharedBlock(d,prefix) : "파일이 없어 소리가 나지 않습니다";
        if(!On(V(prefix+"/enabled"))) return "꺼져 있습니다";
        if(Number(V(prefix+"/volume"))<=0) return "볼륨이 0입니다";
        return SharedBlock(d,prefix);
    }
    // 묶음 밖의 까닭: UI 소리 전체 꺼짐 · 연출(전체·그 효과) 꺼짐 · 옵션 효과음 볼륨 0.
    private static string SharedBlock(DraftStore.Draft d,string prefix)
    {
        string V(string path)=>d.byPath.TryGetValue(path,out var f) ? d.Value(f) : null;
        if(d.entry.source is UISoundSettings && !On(V("soundEnabled"))) return "UI 소리 전체가 꺼져 있습니다";
        if(d.entry.source is FeedbackCatalog && (!On(V("enabled")) || !On(V(EffectKey(prefix)+"/enabled")))) return "연출이 꺼져 있어 소리도 나지 않습니다";
        if(PlayerPrefs.GetFloat(SoundManager.SfxVolumeKey,SoundManager.DefaultVolume)<=0) return "옵션 효과음 볼륨이 0입니다";
        return null;
    }
    private static string EffectKey(string path){ var p=path.Split('/'); return p.Length>1 ? p[0]+"/"+p[1] : path; }
    private static bool HasFiles(DraftStore.Draft d,string prefix)=>
        d.byPath.TryGetValue(prefix+"/clips",out var clips) && (d.Value(clips) ?? "").Split(',').Any(k=>k.Length>0);
    private static bool EmptyWindow(DraftStore.Draft d,string prefix)=>
        d.entry.source is UISoundSettings && prefix.StartsWith("windows/",StringComparison.Ordinal) && !HasFiles(d,prefix);
    // 안내(막지 않음) 하나: 빈 창 묶음(기본 소리) · 직접 호출 · 공격 조건의 상태 · 들리는 거리 · UI 로딩 · 묶음 최소 간격.
    private static string SoundHint(DraftStore.Draft d,string prefix)
    {
        string V(string leaf)=>d.byPath.TryGetValue(prefix+"/"+leaf,out var f) ? d.Value(f) : null;
        if(EmptyWindow(d,prefix)) return "비어 있어 기본 "+(prefix.EndsWith("/open",StringComparison.Ordinal) ? "열림" : "닫힘")+" 소리가 납니다";
        string trigger=V("trigger");
        if(trigger==nameof(SoundTrigger.Manual)) return IsTrapProfile(d) ? "함정 코드가 이 이름(\""+V("name")+"\")으로 부릅니다" : "애니메이션 이벤트 PlaySound(\""+V("name")+"\")이 있어야 납니다";
        if(trigger is nameof(SoundTrigger.OnAttackHit) or nameof(SoundTrigger.OnAttackEnd) && V("animationState") is {Length:>0} state) return "'"+state+"' 상태에서만 납니다";
        if(Number(V("audibleRange"))>0) return "플레이어에서 "+WorkshopUI.Shown(Number(V("audibleRange")))+" 유닛 밖은 들리지 않습니다";
        if(d.entry.source is UISoundSettings) return "로딩이 끝나기 전에는 나지 않습니다";
        if(Number(V("minPlaybackInterval"))>0) return "같은 묶음은 "+WorkshopUI.Shown(Number(V("minPlaybackInterval")))+"초 안에 다시 나지 않습니다";
        return null;
    }

    // ── 오브젝트 보기 ──
    // 카드 순서는 살아 있는 목록(고른 프로필은 초안이 live)이다. [+ 소리 추가] → 재생 조건 선택 창.
    private int ProfileSounds(RectTransform detail,int y,DraftStore.Draft d,EntitySoundProfile profile)
    {
        var list=profile.sounds ?? new List<SoundEntry>();
        if(list.Count==0) y=Note(detail,y,"소리가 없습니다 · [+ 소리 추가]로 재생 조건을 골라 넣습니다");
        for(int n=0;n<list.Count;n++)
        {
            if(list[n]==null){ y=Note(detail,y,"소리 "+(n+1)+" · 빈 칸 · 게임에서 무시됩니다(Unity에서 정리)"); continue; }
            string id=list[n].id, prefix="sounds/"+(string.IsNullOrEmpty(id) ? n.ToString(CultureInfo.InvariantCulture) : "@"+Uri.EscapeDataString(id));
            y=SoundCard(detail,y,d,prefix,string.IsNullOrEmpty(id) ? null : id,n,list.Count);
        }
        WorkshopUI.Button(detail,"+ 소리 추가",2,y,100,18,()=>Safe(()=>OpenSoundTriggers(d,profile)),false,"소리 추가");
        return Note(detail,y+24,"적 공격음은 몬스터 화면 능력치 탭, 스킬 시전음은 소환수 화면 스킬 탭에서 고릅니다.");
    }
    // 재생 조건 선택 창: 조건 아홉(SoundTrigger). 고르면 실행 취소 한 번으로 원소 + 조건 + 이름(= 조건 이름)을 넣는다.
    private void OpenSoundTriggers(DraftStore.Draft d,EntitySoundProfile profile)
    {
        var triggers=(SoundTrigger[])Enum.GetValues(typeof(SoundTrigger));
        var box=WorkshopUI.Frame(WorkshopUI.Overlay(content,"소리 조건 선택"),"소리 조건",160,40,320,12+triggers.Length*22).rectTransform;
        for(int i=0;i<triggers.Length;i++)
        {
            var trigger=triggers[i];
            string name=DesignerInspectorLabels.EnumLabel(typeof(SoundTrigger),trigger.ToString());
            var pick=WorkshopUI.Button(box,name,8,8+i*22,304,20,()=>Safe(()=>{
                WorkshopUI.CloseOverlay();
                DraftStore.Edit(d,(files,values)=>{
                    string path="sounds/@"+ProjectStructure.AddElement(files,profile,"sounds",typeof(SoundEntry));
                    values[path+"/trigger"]=trigger.ToString(); values[path+"/name"]=name;
                });
                Draw(page);
            }),false,"소리 조건/"+name);
            PixelText.Configure(pick.GetComponentInChildren<TMP_Text>(),8);
        }
    }
    // 함정 프로필: 원본 이름 = 함정 프리팹 이름. 직접 호출 소리를 애니메이션 이벤트가 아니라 함정 코드(TrapArrow 등의 이름 상수)가 부른다.
    // 제작실은 이 프로필의 소리 이름 칸과 소리 카드 [×]를 막는다(SoundCard). 원본 .asset의 프리팹 연결과 이름은 FeedbackSetup.Validate(Baseline·World)가 본다.
    // 이름 목록은 FeedbackSetup.ValidateSound의 함정 표와 같다 — 함정을 더하면 둘 다 고친다. 복사본은 함정이 쓰지 않아 보통 프로필로 보인다.
    private static bool IsTrapProfile(DraftStore.Draft d)=>d.entry.source is EntitySoundProfile p && !IsItemVariant(d.entry) &&
        p.name is nameof(TrapArrow) or nameof(TrapBombBarrel) or nameof(TrapSpike);
    // '쓰는 소환수'(명세 7.4): 살아 있는 메인 소환수 중 소리 프로필이 이 프로필이거나, 비어 있고 그림 프리팹(스킬·자동 공격·대쉬)의 사운드 세트가 이 프로필인 것.
    private IEnumerable<Entry> ProfileUsers(EntitySoundProfile profile)=>EnsureCatalog().Where(e=>e.source is MainMinionDataSO m && !Removed(e) &&
        (m.soundProfile!=null ? m.soundProfile==profile : new[]{m.skillAnim?.visual,m.basicAnim?.visual,m.dashAnim?.visual}.Any(v=>PrefabProfile(v)==profile)));
    private static EntitySoundProfile PrefabProfile(GameObject visual)=>visual!=null && visual.GetComponentInChildren<EntitySoundSet>(true) is EntitySoundSet set ? set.profile : null;
    // 줄 "쓰는 소환수"(2,y) · 소환수마다 [이름](74+74k, 3개씩 줄, id "쓰는 소환수/<문서>") → 소환수 화면 기본 탭. 다음 y.
    private int ProfileUsersRow(RectTransform detail,int y,EntitySoundProfile profile)
    {
        var users=ProfileUsers(profile).ToArray();
        WorkshopUI.Label(detail,"쓰는 소환수",2,y,70,16,8);
        if(users.Length==0)
        {
            WorkshopUI.Label(detail,"없음 · 소환수 화면 › 기본 › 소리 프로필에서 고릅니다",74,y,220,16,8).overflowMode=TextOverflowModes.Truncate;
            return y+20;
        }
        for(int k=0;k<users.Length;k++)
        {
            var user=users[k];
            var open=WorkshopUI.Button(detail,ContentTitle(user),74+k%3*74,y+k/3*18,72,16,()=>Safe(()=>{ minionTab=0; OpenMinions(user.Document); }),false,"쓰는 소환수/"+user.Document);
            PixelText.Configure(open.GetComponentInChildren<TMP_Text>(),8);
            WorkshopTip.Clipped(open);
        }
        return y+(users.Length+2)/3*18+4;
    }

    // ── 새 프로필·삭제 ──
    // 바탕 = 고른 프로필. 저장된 값을 복사하므로 미저장이면 막는다.
    private void BeginNewProfile()
    {
        var d=sound.draft;
        if(d==null || sound.view!=ObjectView) return;
        if(d.Dirty) throw new InvalidOperationException("변경값을 저장한 뒤 새 프로필을 만드세요");
        newProfileSource=d.entry; newProfileTitle="새 프로필"; creatingProfile=true; soundBlockers=null; pendingProfilePurge=null;
        Draw(page);
    }
    // 생성 창(상세 열 자리, 장비 생성 창과 같은 틀): 제목 · 이름 · 안내 · [만들기][취소].
    private void DrawProfileCreate()
    {
        var box=WorkshopUI.Frame(content,"Profile create",DetailX,BodyY,DetailW,DetailH).rectTransform;
        WorkshopUI.Label(box,"새 소리 프로필 · "+ContentTitle(newProfileSource)+" 바탕",8,6,DetailW-16,16,12).overflowMode=TextOverflowModes.Truncate;
        WorkshopUI.Label(box,"이름",8,30,70,20,10);
        Input(box,"새 프로필 이름",newProfileTitle,82,30,DetailW-90,20).onValueChanged.AddListener(v=>newProfileTitle=v);
        int y=Note(box,56,"복사본입니다. 소환수 화면 › 기본 › 소리 프로필에서 고르면 그 소환수만 이 소리를 냅니다.");
        Note(box,y+2,"소리 프로필은 세이브에 남지 않아 이름을 바꾸거나 지워도 세이브와 무관합니다.");
        WorkshopUI.Button(box,"만들기",8,DetailH-30,80,22,()=>Safe(CreateProfile),true,"프로필 만들기");
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ creatingProfile=false; Draw(page); },false,"새 프로필 취소");
    }
    private void CreateProfile()
    {
        var source=newProfileSource;
        if(DraftStore.Find(source.Document)?.Dirty==true) throw new InvalidOperationException("변경값을 저장한 뒤 새 프로필을 만드세요");
        string id=ProjectContentVariants.Create(source,newProfileTitle);
        sound.removed=false; sound.search="";
        OpenSound(ProjectContentVariants.Folder+"/"+id);
        Say("새 소리 프로필 "+newProfileTitle.Trim()+" · 소환수 화면 › 기본 › 소리 프로필에서 고르면 그 소환수가 이 소리를 냅니다");
    }
    // 원본은 막는다(소환수 그림 프리팹이 쓴다). 새 프로필은 소환수의 소리 프로필이 가리키면 설명 칸 자리에 보이고, 없으면 removed.json(Ctrl+Z로 되돌림).
    private void DeleteProfile(DraftStore.Draft d)
    {
        if(!IsItemVariant(d.entry)){ Say((IsTrapProfile(d) ? "원본 프로필은 함정 프리팹이 씁니다" : "원본 프로필은 소환수 그림 프리팹이 씁니다")+"(Unity) · 새 프로필만 지울 수 있습니다"); return; }
        var rows=ProjectStructure.References(d.entry.source,EnsureCatalog()).Select(r=>(r.owner+" · "+r.label,r.document,r.path)).ToArray();
        if(rows.Length>0)
        {
            soundBlockers=(d.entry.Document,"삭제할 수 없습니다 · 이 프로필을 쓰는 소환수",rows);
            Draw(page); Say("삭제할 수 없습니다 · 그 소환수의 소리 프로필을 먼저 바꾸세요."); return;
        }
        soundBlockers=null;
        DraftStore.Edit(d,(f,_)=>f[ProjectStructure.RemovedFile]=ProjectContentStore.Json(new JObject{["removed"]=true}));
        Draw(page);
        Say("삭제 표시 · 저장하면 소환수 선택지와 이 목록에서 빠집니다(Ctrl+Z로 되돌림).");
    }
    // 두 번 누르기. 지운 뒤 초안과 최근 작업 줄을 버리고(SO가 사라졌다) 오브젝트 보기를 다시 연다.
    private void PurgeProfile(DraftStore.Draft d)
    {
        string title=d.Title ?? d.entry.Title;
        if(pendingProfilePurge!=d.entry.Document){ pendingProfilePurge=d.entry.Document; Draw(page); Say("한 번 더 누르면 "+title+" 폴더를 지웁니다. 되돌릴 수 없습니다."); return; }
        ProjectContentVariants.Purge(d.entry);
        DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
        sound.draft=null; sound.group=null; sound.last.Remove(ObjectView); sound.removed=false;
        OpenSound(null,null,ObjectView);
        Say("파일까지 지웠습니다 · "+title);
    }

    // ── UI 보기: 창 추가 ──
    // 선택 창: 알려진 창(UISoundSettings.KnownWindows) 중 목록에 없는 것(id "창 추가/<코드 이름>") + 입력칸 "창 이름" [추가](id "창 추가/입력").
    // 고르면 실행 취소 한 번으로 원소 + 코드 이름 + 설명을 넣고 그 창 묶음을 연다.
    private void OpenWindowAdd(DraftStore.Draft d,UISoundSettings settings)
    {
        var have=new HashSet<string>((settings.windows ?? new List<UISoundSettings.WindowSound>()).Where(w=>w!=null).Select(w=>w.uiName ?? ""),StringComparer.OrdinalIgnoreCase);
        var known=UISoundSettings.KnownWindows.Where(k=>!have.Contains(k.name)).ToArray();
        int rows=Math.Max(1,known.Length), height=58+rows*22;
        // 알려진 창 12개가 모두 빠졌으면 322px이라 y40에서는 360을 넘는다(4px 여백).
        var box=WorkshopUI.Frame(WorkshopUI.Overlay(content,"창 추가 선택"),"창 추가",160,Math.Min(40,356-height),320,height).rectTransform;
        WorkshopUI.Label(box,"게임이 열림·닫힘을 알리는 창",8,6,304,14,8);
        if(known.Length==0) WorkshopUI.Label(box,"알려진 창은 모두 목록에 있습니다",8,24,304,20,8);
        void Add(string uiName,string label)=>Safe(()=>{
            uiName=uiName.Trim();
            if(uiName.Length==0) throw new InvalidOperationException("창 이름(코드 이름)을 입력하세요");
            if(have.Contains(uiName)) throw new InvalidOperationException("이미 목록에 있는 창입니다: "+uiName);
            WorkshopUI.CloseOverlay();
            string id=null;
            DraftStore.Edit(d,(files,values)=>{
                id=ProjectStructure.AddElement(files,settings,"windows",typeof(UISoundSettings.WindowSound));
                values["windows/@"+id+"/uiName"]=uiName;
                if(label.Length>0) values["windows/@"+id+"/label"]=label;
            });
            OpenSound(d.entry.Document+"|windows/@"+id);
        });
        for(int i=0;i<known.Length;i++)
        {
            var k=known[i];
            var pick=WorkshopUI.Button(box,k.label+" · "+k.name,8,24+i*22,304,20,()=>Add(k.name,k.label),false,"창 추가/"+k.name);
            PixelText.Configure(pick.GetComponentInChildren<TMP_Text>(),8);
        }
        int y=24+rows*22+6;
        var input=Input(box,"창 이름","",8,y,220,20);
        WorkshopUI.Button(box,"추가",232,y,80,20,()=>Add(input.text,""),false,"창 추가/입력");
    }

    // ── 게임 행동 보기 ──
    // 효과 하나: 소리 카드(audio) · [연출 열기]. 효과의 소리는 이 묶음 하나뿐이다(옛 단일 효과음 칸은 퇴역).
    private int EffectSound(RectTransform detail,int y,DraftStore.Draft d,string key)
    {
        y=SoundCard(detail,y,d,key+"/audio");
        WorkshopUI.Button(detail,"연출 열기",2,y,90,18,()=>Safe(()=>OpenPresentation(d.entry.Document+"|"+key,null,Array.FindIndex(PresentationViews,v=>v.name=="연출"))),false,"소리/연출");
        return y+24;
    }
    // 목록 순서: 소리 묶음에 파일이 있는 효과.
    private static bool EffectHasSound(DraftStore.Draft d,string key)=>HasFiles(d,key+"/audio");

    // ── 미리보기 열: 재생 기록 · 미리듣기 볼륨 ──
    // "재생 기록"(4,2) · [지우기](110,2, id "기록 지우기") · 본문 "재생 기록 본문"(4,20,150×98, Micro 8, 앞 9줄, 화면 키가 SoundLog.Version을 보고 고친다) · "미리듣기" + 슬라이더(46,121,108).
    private void SoundAside(RectTransform aside)
    {
        WorkshopUI.Label(aside,"재생 기록",4,2,100,16,10);
        var clear=WorkshopUI.Button(aside,"지우기",110,2,44,14,()=>{ SoundLog.Clear(); ShowSoundLog(); },false,"기록 지우기");
        PixelText.Configure(clear.GetComponentInChildren<TMP_Text>(),8);
        soundLog=WorkshopUI.Label(aside,"",4,20,150,98,8);
        soundLog.name="재생 기록 본문"; soundLog.richText=false;
        soundLog.textWrappingMode=TextWrappingModes.Normal; soundLog.overflowMode=TextOverflowModes.Truncate; soundLog.alignment=TextAlignmentOptions.TopLeft;
        ShowSoundLog();
        WorkshopUI.Label(aside,"미리듣기",4,122,40,12,8);
        WorkshopUI.Slider(aside,"미리듣기 볼륨",46,121,108,0,1,()=>WorkshopAudition.Volume,v=>WorkshopAudition.Volume=v);
    }
    private void ShowSoundLog()
    {
        if(soundLog==null) return;
        soundLogShown=SoundLog.Version;
        soundLog.text=SoundLog.Lines.Count==0 ? "아직 재생한 소리가 없습니다 · 시험(F6)에서 나는 소리와 창 열림·닫힘이 여기에 쌓입니다" : string.Join("\n",SoundLog.Lines.Take(9));
    }

    // ── 전체 음원 보기 ──
    // 목록 = 구운 카탈로그의 음원(제목 순, 검색 = 경로) · 상세 = 이름 · 경로 · 길이·Hz·채널 · [▶ 듣기](id "음원/듣기") · [■](id "음원/정지").
    // 어디서 쓰는지는 보이지 않는다(필요하면 모든 수치 찾기로 GUID를 찾는다, 명세 7.3 검토).
    private WorkshopCatalog.AssetRef[] SoundClips()=>soundClips ??= SoundOptions(false)
        .Where(a=>sound.search.Length==0 || AssetTitle(a).IndexOf(sound.search,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
    private static string ClipName(WorkshopCatalog.AssetRef a){ string title=AssetTitle(a); return title.Substring(title.LastIndexOf('/')+1); }
    private void DrawSoundClips()
    {
        var s=sound; var rows=SoundClips();
        SearchBox("소리 검색",s.search,372,33,190,18,v=>{ s.search=v; s.listPage=0; soundClips=null; Draw(page); },"소리·음원 이름",rows.Length);
        int per=GroupsPerPage, pages=Math.Max(1,(rows.Length+per-1)/per);
        s.listPage=Mathf.Clamp(s.listPage,0,pages-1);
        var pick=rows.FirstOrDefault(a=>a.key==soundClip) ?? rows.FirstOrDefault();
        soundClip=pick?.key ?? soundClip;
        var list=WorkshopUI.Rect(content,"음원 목록",ListX,BodyY,ListW,ListH);
        for(int n=s.listPage*per;n<Math.Min(rows.Length,(s.listPage+1)*per);n++)
        {
            var row=rows[n]; var clip=(AudioClip)row.asset;
            ListRow(list,n%per,"음원 행/"+row.key,ClipName(row),()=>clip.length.ToString("0.0",CultureInfo.InvariantCulture)+"초",WorkshopUI.Paper,()=>(false,false),row==pick,
                ()=>{ soundClip=row.key; Draw(page); });
        }
        if(rows.Length==0) WorkshopUI.Label(content,"맞는 음원이 없습니다",ListX+4,BodyY+4,ListW-8,16,8);
        var previous=Btn("◀",112,280,16,16,()=>{s.listPage--;Draw(page);},false,"소리 이전 쪽");
        previous.interactable=s.listPage>0; HintOn(previous,"이전 쪽  PgUp  ·  ↑↓ 한 줄씩");
        WorkshopUI.Label(content,(s.listPage+1)+"/"+pages,128,280,20,16,8).alignment=TextAlignmentOptions.Center;
        var next=Btn("▶",148,280,16,16,()=>{s.listPage++;Draw(page);},false,"소리 다음 쪽");
        next.interactable=s.listPage<pages-1; HintOn(next,"다음 쪽  PgDn  ·  ↑↓ 한 줄씩");
        SoundAside(Aside());
        HelpBox(); ShowHelp("음원은 Assets/Resources/Sound 아래 파일입니다. 소리 칸의 [+ 음원]·음원 이름 버튼이 같은 목록에서 고릅니다.","WorkshopCatalog.assets");
        if(pick?.asset is not AudioClip picked) return;
        var detail=Detail("음원/"+pick.key,"음원 상세");
        var name=WorkshopUI.Label(detail,ClipName(pick),2,2,DetailW-6,14,12); name.overflowMode=TextOverflowModes.Truncate;
        var path=WorkshopUI.Label(detail,"Sound/"+AssetTitle(pick),2,18,DetailW-6,12,8); path.overflowMode=TextOverflowModes.Truncate;
        string channels=picked.channels switch{ 1=>"모노", 2=>"스테레오", _=>picked.channels+"채널" };
        var info=WorkshopUI.Label(detail,"길이 "+picked.length.ToString("0.00",CultureInfo.InvariantCulture)+"초 · "+picked.frequency+"Hz · "+channels,2,32,DetailW-6,12,8);
        info.name="음원 정보";
        WorkshopUI.Button(detail,"▶ 듣기",2,50,70,18,()=>WorkshopAudition.Play(picked),false,"음원/듣기");
        WorkshopUI.Button(detail,"■",76,50,20,18,WorkshopAudition.Stop,false,"음원/정지");
        EndDetail(detail,Note(detail,76,"함정·배경음·대화 글자음처럼 프리팹·씬이 직접 쓰는 소리는 Unity에서 연결합니다.")+4);
    }
}
#endif
