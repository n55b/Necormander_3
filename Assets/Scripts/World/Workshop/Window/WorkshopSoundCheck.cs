#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 제작실 사운드 화면 검사(이관 계획 P6 명세 10장, P6-5). WorkshopPresentationCheck 다음에 같은 조건으로 부른다:
// 실제 DATA(AUDIO/…, BALANCE/MINION, CATALOG/VARIANTS)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다. internal 멤버를 쓰므로 런타임 어셈블리에 둔다.
// 1 헤더 넘침·보기 다섯, 2 오브젝트 보기(프로필 7·카드·쓰는 소환수), 3 ▶ 테스트·■, 4 음원 목록 ×·추가·실행 취소, 5 왜 안 나는지, 6 소리 추가(LISTS),
// 7 UI 보기 카드·창 추가·빼기, 8 게임 행동(전체 행·단일/묶음), 9 새 프로필·소환수 덮어쓰기·재생 기록·F6·F7 소리 탭, 10 삭제 막힘·삭제·복원,
// 11 전체 음원(행 수·검색·듣기·정지), 12 미리보기 열 재생 기록, 13 플레이어 보기 저장.
// 배치는 오디오 출력이 없어 재생 여부 대신 미리듣기(WorkshopAudition.Last·Playing)와 재생 기록(SoundLog)을 본다(명세 10장 검토).
// 만든 프로필(CATALOG/VARIANTS)은 Purge(fresh)로 지운다(화면의 영구 삭제 경로는 아이템·소환수 검사가 본다). 원본 변경은 실행 취소하거나 원본값으로 되돌려 저장한다.
// 캡처 sound-<n>. 끝나면 미저장이 없다.
public static class WorkshopSoundCheck
{
    private static readonly Color Warn=new Color32(255,176,64,255);

    public static IEnumerator Run(Action<string> capture=null)
    {
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var fighter=Load<EntitySoundProfile>("Assets/SOData/Sound/Entities/Fighter.asset");
        var ui=Load<UISoundSettings>("Assets/Resources/UI/UISoundSettings.asset");
        var player=Load<PlayerAttackSoundData>("Assets/SOData/Sound/PlayerAttackSoundData.asset");
        var feedback=Load<FeedbackCatalog>("Assets/Resources/FeedbackCatalog.asset");
        var warrior=Load<MainMinionDataSO>("Assets/SOData/Minion/Main/Fighter Minion.asset");
        string fighterDoc=Doc(fighter), uiDoc=Doc(ui), playerDoc=Doc(player), feedbackDoc=Doc(feedback), warriorDoc=Doc(warrior);

        // 1. 허브 → [화면 고르기] → 탭/사운드: 캡션 '사운드 ▼', 위치 = 게임 콘텐츠 › 사운드 › …, 보기 다섯의 글자
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        yield return WorkshopStatusCheck.Tab("탭/사운드");
        Require(window.CheckPage=="Sound","the menu row opens the sound screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        WorkshopPresentationCheck.RequireScreenPick(window,"사운드");
        Require(window.CheckLocation.StartsWith("게임 콘텐츠 › 사운드 › ",StringComparison.Ordinal),"the location reads the sound screen ("+window.CheckLocation+")");
        foreach(var view in RoomWorkshopWindow.SoundViews)
        {
            Click("소리 보기/"+view.name); yield return Frames();
            Require(window.CheckView==view.name && window.CheckPage=="Sound",view.name+" view opens ("+window.CheckNotice+")");
            Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),view.name+" detail has no missing field rows");
            WorkshopStatusCheck.VerifyText("sound "+view.name);
            capture?.Invoke("1-"+view.name);
        }
        Debug.Log("[Workshop sound] PASS header overflow, lit tab and five views");

        // 2. 오브젝트: 원본 프로필 행 10개(이름 = 소환수 그림 프리팹 7 + 함정 프리팹 3), Fighter 상세 = 카드 4장(이관한 소리 수), '쓰는 소환수'에 전사
        Click("소리 보기/오브젝트"); yield return Frames();
        string[] prefabs={"DashDoll","Fighter","IceMage","Knight","Knight_2","TrapArrow","TrapBombBarrel","TrapSpike","Warlord","Warrior"};
        var originals=window.CheckGroups.Where(g=>!g.document.StartsWith(ProjectContentVariants.Folder+"/",StringComparison.Ordinal)).Select(g=>g.title).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        Require(originals.SequenceEqual(prefabs),"ten original profile rows named after the prefabs: "+string.Join(", ",originals));
        // 함정 프로필(X22-11): 함정 코드가 이름 상수로 부르므로 이름 칸은 입력이 아니고 카드 [×]는 꺼져 있다
        var spike=Load<EntitySoundProfile>("Assets/SOData/Sound/Entities/TrapSpike.asset");
        Click("소리/"+Doc(spike)+"|"); yield return Frames();
        Require(window.CheckGroup==Doc(spike)+"|" && Texts().Any(t=>t.text.StartsWith("함정 프리팹(",StringComparison.Ordinal)),"the TrapSpike row opens with the trap note");
        var trapDelete=spike.sounds.Select(s=>Active("소리/"+s.id+"/삭제")).ToArray();
        Require(trapDelete.Length>0 && trapDelete.All(b=>b!=null && !b.interactable),"trap sound cards cannot be deleted ("+trapDelete.Length+")");
        Click("소리/"+fighterDoc+"|"); yield return Frames();
        Require(window.CheckGroup==fighterDoc+"|","the Fighter row opens its profile");
        string[] ids=fighter.sounds.Select(s=>s.id).ToArray();
        Require(ids.Length>0 && ids.All(id=>Card(Prefix(id))!=null),"Fighter shows one card per sound ("+ids.Length+")");
        Require(Active("쓰는 소환수/"+warriorDoc)!=null,"the warrior uses the Fighter profile");
        capture?.Invoke("2");
        // [KoLabel(이름, 최소, 최대)]의 범위가 제작실 칸의 범위다(X25-9): 카드 볼륨은 0~1이고 3은 거절한다. 범위를 단 칸은 모두 유한한 최소·최대를 받는다
        var volume=ProjectParameters.Fields(fighter).Single(f=>f.path=="sounds/@"+Uri.EscapeDataString(ids[0])+"/volume");
        bool refused=false; try{ volume.Parse("3"); } catch(InvalidDataException){ refused=true; }
        Require(volume.min==0 && volume.max==1 && refused,"the card volume takes the KoLabel range 0..1 and refuses 3 ("+volume.min+".."+volume.max+")");
        var ranged=typeof(SoundClipGroup).Assembly.GetTypes().SelectMany(t=>t.GetFields(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.DeclaredOnly)).Where(f=>f.GetCustomAttributes(typeof(KoLabelAttribute),false) is KoLabelAttribute[]{Length:>0} a && a[0].hasMax).ToArray();
        var open=ranged.Where(f=>ProjectParameters.Range(f) is var r && (float.IsInfinity(r.min) || float.IsInfinity(r.max))).Select(f=>f.DeclaringType.Name+"."+f.Name).ToArray();
        Require(ranged.Length>=28 && open.Length==0,"every KoLabel range reaches the workshop ("+ranged.Length+" fields, open: "+string.Join(",",open)+")");
        Debug.Log("[Workshop sound] PASS object view rows, cards, users and KoLabel ranges");

        // 3. ▶ 테스트: 첫 카드 → 미리듣기의 마지막 클립 ∈ 카드 클립, 볼륨 = 카드 볼륨 × (1 ± 음량 변화) · ■ → 재생 중 아님
        string first=Prefix(ids[0]); var entry=fighter.sounds[0];
        Click(first+"/테스트"); yield return Frames();
        var last=WorkshopAudition.Last;
        Require(last.HasValue && entry.clips.Contains(last.Value.clip) && WorkshopAudition.Playing &&
            last.Value.volume>=entry.volume*(1-entry.volumeVariation)-1e-4f && last.Value.volume<=entry.volume*(1+entry.volumeVariation)+1e-4f,
            "▶ plays a card clip at the card volume ("+last?.clip+" · "+last?.volume+")");
        Click(first+"/정지"); yield return Frames();
        Require(!WorkshopAudition.Playing,"■ stops the audition");
        Debug.Log("[Workshop sound] PASS test play and stop");

        // 4. 음원 목록: × 첫 파일 → 살아 있는 클립 −1 → [+ 음원] → 검색 'zq9#' 0행 → 지우고 첫 행 → 끝에 붙음 → Ctrl+Z → 원래(같은 칸 쓰기는 실행 취소 하나로 묶인다)
        var draft=Draft(fighter);
        var clips=entry.clips.ToArray();
        Click(first+"/clips/×/0"); yield return Frames();
        Require(fighter.sounds[0].clips.Length==clips.Length-1,"× removes one clip from the live profile");
        Click(first+"/clips/추가"); yield return Frames();
        var search=Object.FindObjectsByType<TMP_InputField>(FindObjectsSortMode.None).Single(f=>f.gameObject.activeInHierarchy && f.name=="음원 검색");
        search.text="zq9#"; yield return Frames();
        Require(PickerRows().Length==0,"a missing name leaves the sound picker empty");
        search.text=""; yield return Frames();
        var row=PickerRows().First();
        string key=row.name.Substring("음원/".Length);
        Press(row); yield return Frames();
        var now=fighter.sounds[0].clips;
        Require(now.Length==clips.Length && WorkshopCatalog.AssetKey(now[^1])==key,"the picked sound is appended ("+now.Length+")");
        capture?.Invoke("4");
        for(int n=0;n<2 && draft.Dirty;n++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!draft.Dirty && fighter.sounds[0].clips.SequenceEqual(clips),"Ctrl+Z restores the clip list");
        Debug.Log("[Workshop sound] PASS clip list remove, picker search, append and undo");

        // 5. 왜 안 나는지: 소리 켜기 끔 → 이유 '꺼져 있습니다'(주황) → 볼륨 0 → 꺼짐이 먼저 → Ctrl+Z 둘 → 막는 까닭 없음
        Press(Child<Button>(first+"/enabled","값")); yield return Frames();
        Require(Label(first+"/이유").text.StartsWith("꺼져 있습니다",StringComparison.Ordinal) && Label(first+"/이유").color==Warn,"turning the sound off says why: "+Label(first+"/이유").text);
        // 볼륨 칸은 [Range]가 없어 슬라이더 없이 스테퍼(0.1씩)다. 0 이하가 될 때까지 −(같은 칸 연속 쓰기는 실행 취소 하나)
        for(int n=0;n<20 && fighter.sounds[0].volume>0;n++){ Press(Child<Button>(first+"/volume","−")); yield return Frames(1); }
        Require(fighter.sounds[0].volume<=0,"− lowers the card volume to zero ("+fighter.sounds[0].volume+")");
        Require(Label(first+"/이유").text.StartsWith("꺼져 있습니다",StringComparison.Ordinal),"the first blocking reason stays first: "+Label(first+"/이유").text);
        capture?.Invoke("5");
        for(int n=0;n<3 && draft.Dirty;n++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!draft.Dirty && Label(first+"/이유").color!=Warn,"Ctrl+Z clears the blocking reason: "+Label(first+"/이유").text);
        Debug.Log("[Workshop sound] PASS why it is silent");

        // 6. 소리 추가: [+ 소리 추가] → '맞았을 때' → LISTS 원소(type SoundEntry) + 조건 OnHurt·이름 → 새 카드 × → 파일 없음 · 미저장 없음
        Click("소리 추가"); yield return Frames();
        Click("소리 조건/맞았을 때"); yield return Frames();
        var added=fighter.sounds.LastOrDefault();
        string listFile=added!=null ? "LISTS/sounds/"+added.id+".json" : "";
        Require(fighter.sounds.Count==ids.Length+1 && added.trigger==SoundTrigger.OnHurt && added.name=="맞았을 때" && draft.files.TryGetValue(listFile,out var json) &&
            (string)JObject.Parse(json)["type"]=="SoundEntry" && Card(Prefix(added.id))!=null,"adding a sound writes a LISTS element with its trigger and name");
        capture?.Invoke("6");
        Click("소리/"+added.id+"/삭제"); yield return Frames();
        Require(fighter.sounds.Count==ids.Length && !draft.files.ContainsKey(listFile) && !draft.Dirty,"× on the new card removes its file");
        Debug.Log("[Workshop sound] PASS add and remove a sound");

        // 7. UI: ① 묶음의 기본 열림 카드 ▶ · [+ 창 추가] → 알려진 창 중 목록에 없는 것(모두 있으면 입력칸 'QA창') → LISTS 새 원소 + 코드 이름 → 그 창 묶음 → [이 창 빼기] → 원래
        Click("소리 보기/UI"); yield return Frames();
        Require(window.CheckGroup!=null && window.CheckGroup.StartsWith(uiDoc+"|#",StringComparison.Ordinal) && Card("defaultOpen")!=null && Card("defaultClose")!=null,
            "the UI view opens the first header group with the default cards ("+window.CheckGroup+")");
        int cards=window.CheckGroups.Where(g=>g.document==uiDoc && g.key[0]=='#').Sum(g=>g.paths.Where(p=>p.EndsWith("/clips",StringComparison.Ordinal)).Count());
        Require(cards==9,"the header groups hold nine sound cards ("+cards+")");
        Click("defaultOpen/테스트"); yield return Frames();
        Require(!ui.defaultOpen.HasClip || WorkshopAudition.Last.HasValue && ui.defaultOpen.clips.Contains(WorkshopAudition.Last.Value.clip),"▶ plays the default open sound");
        Click("defaultOpen/정지"); yield return Frames();
        var uiDraft=Draft(ui);
        int windows=ui.windows.Count;
        Click("창 추가"); yield return Frames();
        var known=UISoundSettings.KnownWindows.Select(k=>k.name).FirstOrDefault(n=>ui.windows.All(w=>!string.Equals(w.uiName,n,StringComparison.OrdinalIgnoreCase)));
        if(known!=null) Click("창 추가/"+known);
        else
        {
            var name=Object.FindObjectsByType<TMP_InputField>(FindObjectsSortMode.None).Single(f=>f.gameObject.activeInHierarchy && f.name=="창 이름");
            name.text=known="QA창";
            Click("창 추가/입력");
        }
        yield return Frames();
        var window1=ui.windows.LastOrDefault();
        Require(ui.windows.Count==windows+1 && window1.uiName==known && uiDraft.files.ContainsKey("LISTS/windows/"+window1.id+".json") &&
            window.CheckGroup==uiDoc+"|windows/@"+window1.id,"adding a window writes a LISTS element and opens it ("+window.CheckGroup+")");
        // 빈 창 묶음은 기본 소리가 대신 난다(UISoundSettings.PlayWindow): 막는 까닭이 아니라 안내다.
        var openWhy=Label("windows/@"+Uri.EscapeDataString(window1.id)+"/open/이유");
        Require(openWhy.color!=Warn && openWhy.text.Contains("기본 열림"),"an empty window sound says the default plays: "+openWhy.text);
        capture?.Invoke("7");
        Click("창 빼기"); yield return Frames();
        Require(ui.windows.Count==windows && !uiDraft.Dirty && window.CheckGroup.StartsWith(uiDoc+"|#",StringComparison.Ordinal),"[이 창 빼기] removes it again");
        Debug.Log("[Workshop sound] PASS UI cards, add and remove a window");

        // 8. 게임 행동: 첫 행 '전체'(soundsPerFrame), 소리 묶음에 파일이 있는 효과가 그다음 · 조용한 효과의 묶음에 파일 → 소리 있는 행 순위 → Ctrl+Z
        //    (행은 보기·검색·저장 때만 다시 만들어 값을 고쳐도 움직이지 않는다. 순위는 그 보기의 rank로 본다.)
        Click("소리 보기/게임 행동"); yield return Frames();
        var rows=window.CheckGroups;
        Require(rows.Length>1 && rows[0].title=="전체" && rows[0].paths.SequenceEqual(new[]{"soundsPerFrame"}),"the action view starts with the whole-catalog row");
        string EffectKey(FeedbackRecipe r)=>"effects/@"+Uri.EscapeDataString(r.id ?? "");
        FeedbackRecipe RecipeOf(string group)=>feedback.effects.FirstOrDefault(x=>x!=null && EffectKey(x)==group);
        int lastSounding=Array.FindLastIndex(rows,g=>RecipeOf(g.key) is FeedbackRecipe r && r.audio.HasClip);
        int firstSilent=Array.FindIndex(rows,g=>RecipeOf(g.key) is FeedbackRecipe r && !r.audio.HasClip);
        Require(lastSounding>0 && (firstSilent<0 || lastSounding<firstSilent),"effects with sound come before silent ones ("+lastSounding+" < "+firstSilent+")");
        Require(rows.All(g=>g.paths.All(path=>path=="soundsPerFrame" || path.Split('/')[2]=="audio")),"the action view shows only sound-group fields (no retired single-sound rows)");
        var quiet=feedback.effects.First(r=>r!=null && !r.audio.HasClip && !string.IsNullOrEmpty(r.id) && rows.Any(g=>g.key==EffectKey(r)));
        string effect=EffectKey(quiet);
        var actionView=RoomWorkshopWindow.SoundViews.First(v=>v.name=="게임 행동");
        var feedbackDraft=Draft(feedback);
        Require(actionView.rank(feedbackDraft,effect)==2,"a silent effect ranks with the silent rows");
        yield return Select(feedbackDoc+"|"+effect);
        Click(effect+"/audio/clips/추가"); yield return Frames();
        Press(PickerRows().First()); yield return Frames();
        Require(quiet.audio.HasClip && actionView.rank(feedbackDraft,effect)==1,"a clip in the group makes the effect a sounding row");
        capture?.Invoke("8");
        for(int n=0;n<2 && feedbackDraft.Dirty;n++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!feedbackDraft.Dirty && !quiet.audio.HasClip && actionView.rank(feedbackDraft,effect)==2,"Ctrl+Z empties the group again");
        Debug.Log("[Workshop sound] PASS action view order and sound-group ranking");

        // 9. 새 프로필: Fighter [새 프로필] → 'QA 소리' → 변형 폴더(template = Fighter) → 쓰는 소환수 전사 → 기본 탭 소리 프로필 = QA 소리 → 저장 → QA 소리의 쓰는 소환수에 전사
        //    · ProfileFor(전사, Fighter) = QA 소리 · 빈 오브젝트의 사운드 세트로 평타 적중 소리 → 재생 기록 첫 줄 · 시험 F6(전사 칸 1) → F7 소리 탭에 기록 → 편집으로
        Click("소리 보기/오브젝트"); yield return Frames();
        Click("소리/"+fighterDoc+"|"); yield return Frames();
        Click("새 프로필"); yield return Frames();
        var title=Object.FindObjectsByType<TMP_InputField>(FindObjectsSortMode.None).Single(f=>f.gameObject.activeInHierarchy && f.name=="새 프로필 이름");
        title.text="QA 소리";
        Click("프로필 만들기"); yield return Frames();
        var qa=ProjectContentVariants.Entries.SingleOrDefault(e=>e.source is EntitySoundProfile && e.Title=="QA 소리");
        Require(qa!=null && window.CheckGroup==qa.Document+"|","creating opens the new profile ("+window.CheckGroup+")");
        string qaFolder=Path.Combine(ProjectContentStore.Root,qa.Document);
        Require((string)JObject.Parse(File.ReadAllText(Path.Combine(qaFolder,"definition.json")))["template"]==Id(fighter) &&
            ((EntitySoundProfile)qa.source).sounds.Count==fighter.sounds.Count,"the new profile copies the Fighter profile");
        Require(Texts().Any(t=>t.text.StartsWith("없음 · 소환수 화면",StringComparison.Ordinal)),"a new profile has no users yet");
        Click("소리/"+fighterDoc+"|"); yield return Frames();
        Click("쓰는 소환수/"+warriorDoc); yield return Frames();
        Require(window.CheckPage=="Minions" && Draft(warrior).live,"the user button opens the warrior");
        Press(Child<Button>("soundProfile","값")); yield return Frames();
        Click("값/QA 소리"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(warrior.soundProfile==qa.source && !Draft(warrior).Dirty,"the warrior saves the QA profile");
        yield return WorkshopStatusCheck.Tab("탭/사운드");
        Click("소리/"+qa.Document+"|"); yield return Frames();
        Require(Active("쓰는 소환수/"+warriorDoc)!=null,"the QA profile lists the warrior");
        Require(MinionSkillCaster.ProfileFor(warrior,fighter)==qa.source,"ProfileFor prefers the minion's profile");
        SoundLog.Clear();   // 기록 상한(40줄)에 앞 소리가 차 있으면 시험 씬 소리가 이 줄을 밀어낸다. 비우고 시작해 그 경우를 따로 두지 않는다
        var holder=new GameObject("QA 소리 세트");
        var set=holder.AddComponent<EntitySoundSet>();
        set.profile=MinionSkillCaster.ProfileFor(warrior,fighter);
        set.Play(SoundTrigger.OnBasicDamageDealt);
        Object.Destroy(holder);
        string hit=((EntitySoundProfile)qa.source).sounds.First(s=>s.trigger==SoundTrigger.OnBasicDamageDealt).name;
        string line=SoundLog.Lines.FirstOrDefault() ?? "";
        Require(line.Contains("오브젝트 · QA 소리 세트 · "+hit+" · "),"the sound set logs the basic hit: "+line);
        yield return Frames();
        Require(Label("재생 기록 본문").text.StartsWith(line,StringComparison.Ordinal),"the aside shows the newest log line");
        capture?.Invoke("9");
        Click("시험 F6");
        yield return WorkshopStatusCheck.Battle();
        Require(WorkshopTrial.Active && SoundLog.Lines.Contains(line),"the log survives the trial scene");
        Click("튜닝 F7"); yield return Frames();
        Click("튜닝 탭/소리"); yield return Frames();
        var shown=Label("튜닝/소리 기록").text.Split('\n');
        int at=SoundLog.Lines.ToList().IndexOf(line);
        Require(shown.All(l=>SoundLog.Lines.Contains(l)) && (at<0 || at>=14 || shown.Contains(line)),"F7 shows the sound log ("+shown[0]+")");
        capture?.Invoke("9-f7");
        Click("튜닝/닫기"); yield return Frames();
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        Require(window.CheckPage=="Sound" && window.CheckGroup==qa.Document+"|","returning reopens the QA profile ("+window.CheckPage+" · "+window.CheckGroup+")");
        Debug.Log("[Workshop sound] PASS new profile, minion override, log, trial and F7");

        // 10. 삭제: Fighter(원본) 막힘 · QA 소리는 전사가 쓰니 막힘([참조] → 전사 → 원본으로 저장) → 삭제 → 저장 → removed.json · 소환수 후보에서 빠짐
        //     → '삭제됨' 거름에서 안내·영구 삭제 줄 → 복원 → 저장. 정리: Forget + Purge(fresh)
        Click("소리/"+fighterDoc+"|"); yield return Frames();
        Click("프로필 삭제"); yield return Frames();
        Require(window.CheckNotice.StartsWith("원본 프로필은 소환수 그림 프리팹이 씁니다",StringComparison.Ordinal) && !ProjectStructure.IsRemoved(Draft(fighter).files),"an original profile cannot be deleted");
        Click("소리/"+qa.Document+"|"); yield return Frames();
        Click("프로필 삭제"); yield return Frames();
        Require(Active("참조/"+warriorDoc+"/soundProfile")!=null && !ProjectStructure.IsRemoved(Draft(qa.source).files),"the warrior blocks deleting the QA profile");
        capture?.Invoke("10");
        Click("참조/"+warriorDoc+"/soundProfile"); yield return Frames();
        Require(window.CheckPage=="Minions","the reference opens the warrior");
        Press(Child<Button>("soundProfile","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(warrior.soundProfile==null && !Draft(warrior).Dirty,"the warrior is back on its prefab profile");
        yield return WorkshopStatusCheck.Tab("탭/사운드");
        Click("소리/"+qa.Document+"|"); yield return Frames();
        Click("프로필 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string removed=Path.Combine(qaFolder,ProjectStructure.RemovedFile);
        Require(File.Exists(removed) && !window.CheckGroups.Any(g=>g.document==qa.Document),"deleting saves removed.json and leaves the list");
        yield return WorkshopStatusCheck.Tab("탭/소환수");
        Press(Child<Button>("soundProfile","값")); yield return Frames();
        Require(Active("값/QA 소리")==null && Active("값/Fighter")!=null,"the deleted profile leaves the minion choices");
        WorkshopUI.CloseOverlay(); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/사운드");
        Click("소리/삭제됨"); yield return Frames();
        Require(window.CheckGroup==qa.Document+"|" && Texts().Any(t=>t.text.StartsWith("삭제됨 · 소환수 선택지와 이 목록에서 빠졌습니다",StringComparison.Ordinal)) &&
            Active("프로필 영구 삭제")!=null,"the removed filter shows the QA profile with its note and purge row");
        WorkshopStatusCheck.VerifyText("sound removed");
        Click("프로필 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(removed) && !Draft(qa.source).Dirty,"restoring saves without the mark");
        Click("소리/삭제됨"); yield return Frames();
        Require(window.CheckGroups.Any(g=>g.document==qa.Document),"the restored profile is listed again");
        // 이름 변경(새 프로필의 이름 칸) → 저장: definition.json title, 목록 행 이름
        Click("소리/"+qa.Document+"|"); yield return Frames();
        Child<TMP_InputField>("title","이름").text="QA 소리 2"; yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require((string)JObject.Parse(File.ReadAllText(Path.Combine(qaFolder,"definition.json")))["title"]=="QA 소리 2" &&
            window.CheckGroups.Any(g=>g.document==qa.Document && g.title=="QA 소리 2"),"renaming the profile saves its title");
        Click("소리/"+fighterDoc+"|"); yield return Frames();
        DraftStore.Forget(qa.Document); ProjectContentVariants.Purge(qa,fresh:true);
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/사운드");
        Require(!Directory.Exists(qaFolder) && !ProjectContentVariants.Entries.Any(e=>e.Title.StartsWith("QA 소리",StringComparison.Ordinal)) &&
            !window.CheckGroups.Any(g=>g.title.StartsWith("QA 소리",StringComparison.Ordinal)),"the QA profile is purged");
        Debug.Log("[Workshop sound] PASS delete guards, removal, restore, rename and cleanup");

        // 11. 전체 음원: 행 수 = 카탈로그 음원 수(85 이상) · 검색 · [▶ 듣기] → 마지막 재생 = 고른 음원 · [■] → 재생 중 아님
        Click("소리 보기/전체 음원"); yield return Frames();
        int catalog=WorkshopCatalog.Shared.assets.Count(a=>a?.asset is AudioClip);
        Require(catalog>=85 && window.CheckSoundClips==catalog,"the clip view lists every catalog sound ("+window.CheckSoundClips+" / "+catalog+")");
        var box=window.CheckInput("소리 검색");
        box.text="Hit/"; box.onEndEdit.Invoke(box.text); yield return Frames();
        Require(window.CheckSoundClips>0 && window.CheckSoundClips<catalog,"searching narrows the clips ("+window.CheckSoundClips+")");
        Click("검색어 지우기"); yield return Frames();
        Click("음원/듣기"); yield return Frames();
        var picked=WorkshopCatalog.Shared.assets.First(a=>a.key==window.CheckSoundClip).asset;
        Require(WorkshopAudition.Last?.clip==picked && Label("음원 정보").text.Contains("Hz"),"▶ 듣기 plays the chosen clip ("+picked.name+")");
        Click("음원/정지"); yield return Frames();
        Require(!WorkshopAudition.Playing,"■ stops it");
        capture?.Invoke("11");
        Debug.Log("[Workshop sound] PASS clip view count, search, play and stop");

        // 12. 재생 기록 열: 목록에 없는 창 열림 → 본문 첫 줄 '창 열림 · QA없는창 (목록에 없음 → 기본 소리)' · [지우기] → 비어 있음
        UIEventBus.NotifyOpen("QA없는창"); yield return Frames();
        Require(Label("재생 기록 본문").text.Split('\n')[0].EndsWith("창 열림 · QA없는창 (목록에 없음 → 기본 소리)",StringComparison.Ordinal),
            "the aside logs an unknown window: "+Label("재생 기록 본문").text.Split('\n')[0]);
        capture?.Invoke("12");
        Click("기록 지우기"); yield return Frames();
        Require(SoundLog.Lines.Count==0 && !Label("재생 기록 본문").text.Contains("QA없는창"),"[지우기] empties the log");
        Debug.Log("[Workshop sound] PASS aside sound log");

        // 13. 저장: 플레이어 보기 볼륨 묶음 공격 볼륨 + → 저장 → AUDIO/CUES/<guid>/parameters.json 키 하나·'바로' → [원본으로] → 저장 → 키 없음
        Click("소리 보기/플레이어"); yield return Frames();
        yield return Select(playerDoc+"|#볼륨");
        string file=Path.Combine(ProjectContentStore.Root,playerDoc,"parameters.json");
        var start=WorkshopStatusCheck.Json(file);   // 기획 값이 있을 수 있어 비어 있다고 가정하지 않는다
        Press(Child<Button>("attackVolume","+")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        var saved=WorkshopStatusCheck.Json(file);
        Require(WorkshopStatusCheck.Changed(start,file).SequenceEqual(new[]{"attackVolume"}) && saved["attackVolume"]!=null && window.CheckNotice.Contains("바로"),"saving writes one key and says when it applies ("+saved.ToString(Newtonsoft.Json.Formatting.None)+" · "+window.CheckNotice+")");
        Press(Child<Button>("attackVolume","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("attackVolume"),"saving the original removes the key");
        capture?.Invoke("13");
        Debug.Log("[Workshop sound] PASS player view save and save back");

        Require(!DraftStore.Unsaved.Any(),"the sound check leaves nothing unsaved: "+string.Join(", ",DraftStore.Unsaved.Select(d=>d.entry.Document)));
    }

    private static string Prefix(string id)=>"sounds/@"+Uri.EscapeDataString(id);
    // 소리 카드 틀(이름 = 묶음 경로, Frame이라 Image가 있고 Button은 없다).
    private static RectTransform Card(string prefix)=>Object.FindObjectsByType<Image>(FindObjectsSortMode.None)
        .FirstOrDefault(i=>i.gameObject.activeInHierarchy && i.name==prefix && i.GetComponent<Button>()==null)?.rectTransform;
    // 음원 선택 창의 줄(이름 "음원/<GUID>"), 위에서 아래 순.
    private static Button[] PickerRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && Regex.IsMatch(b.name,"^음원/[0-9a-f]{32}$")).OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();
    // 그 묶음 행("소리/<문서>|<키>")이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다.
    private static IEnumerator Select(string id)
    {
        id="소리/"+id;
        yield return WorkshopStatusCheck.Page("소리 이전 쪽","소리 다음 쪽",()=>Active(id)!=null);
        Click(id); yield return Frames();
    }

    private static T Load<T>(string path) where T:ScriptableObject
    {
        var data=AssetDatabase.LoadAssetAtPath<T>(path);
        Require(data!=null,"asset "+path);
        return data;
    }
    private static string Id(Object data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static string Doc(Object data)=>ProjectParameterBindings.Group(AssetDatabase.GetAssetPath(data))+"/"+Id(data);
    private static DraftStore.Draft Draft(ScriptableObject data)=>WorkshopStatusCheck.Draft(data);
    private static Button Active(string name)=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b=>b.gameObject.activeInHierarchy && b.name==name);
    private static TMP_Text[] Texts()=>WorkshopStatusCheck.Texts();
    private static TMP_Text Label(string name)=>WorkshopStatusCheck.Label(name);
    private static T Child<T>(string parent,string child) where T:Component=>WorkshopStatusCheck.Child<T>(parent,child);
    private static void Press(Button button)=>WorkshopStatusCheck.Press(button);
    private static void Click(string name)=>WorkshopStatusCheck.Click(name);
    private static IEnumerator Frames(int count=2)=>WorkshopStatusCheck.Frames(count);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop sound] "+message);
    }
}
#endif
