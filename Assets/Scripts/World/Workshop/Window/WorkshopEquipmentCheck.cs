#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static WorkshopStatusCheck;

// 제작실 장비 화면 검사. WorkshopMinionCheck 다음에 같은 조건으로 부른다: 실제 DATA(BALANCE/EQUIPMENT)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// DraftStore·ProjectParameters·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopMinionCheck와 같다).
// P5-2: 1~8(탭/장비·강화 트리 목록·헤더 탭 여섯과 켜진 탭 이름표, 상세 줄 = 편집 칸 전부, 평타 한 칸·요약·실행 취소, 콤보 배율 Vector 칸,
// 손 AOC 카탈로그·선택기·미리보기, 패시브 카드 문구, 패시브 추가·순서·삭제(LISTS)·이벤트 버프 종류, 저장·원본·이름·탭 왕복과 뒤로가기).
// P5-3: 9~13(강화 선택지 후보·얻을 수 없음 행, 얻는 길 [열기]·시작 장비 줄, 선택지를 비운 가지, 단계 줄로 본 요약·다음 강화 비용·단계 경고, [시작 장비로] 왕복).
// 13은 성장 레지스트리 문서(BALANCE/REGISTRY)에 쓰고 원본값으로 되돌려 저장한다.
// P5-4: 14~20(빈 장비·복사 장비 생성, 연결로 얻을 수 없음 해제, 참조·시작 장비 삭제 막힘, 삭제 → retired 해석 → 복원, F6 시험 장착·손·장비 패널 강화 ±, 편집으로 복귀).
// 만든 새 장비(CATALOG/VARIANTS)는 Purge(fresh)로 지운다(화면의 영구 삭제 경로는 아이템·소환수 검사가 본다).
// 원본 변경은 원본값으로 되돌려 저장한다. 캡처 equipment-<n>은 자동 점검이 Logs/Verification에 남긴다. 끝나면 미저장이 없다.
public static class WorkshopEquipmentCheck
{
    private const string Weapons="Assets/SOData/Equipment/Weapons/";

    public static IEnumerator Run(Action<string> capture=null)
    {
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var gauntlet=Load("Gauntlet"); var viper=Load("Viper"); var sc=Load("ViperSC"); var serendipity=Load("Serendipity");
        var viperAS=Load("ViperAS"); var marionette=Load("Marionette");
        string gauntletId=Id(gauntlet);

        // 1. 처음 화면 → 게임 콘텐츠 → 탭/장비: 강화 트리 6행(제목 들여쓰기·행 그림 = icon), 탭 켜짐, 헤더 탭 여섯의 자리, 위치 표시는 숨고 켜진 탭 이름표 = 위치 전체
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        yield return WorkshopStatusCheck.Tab("탭/장비");
        Require(window.CheckPage=="Equipment","the equipment tab opens the equipment screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        yield return Select(gauntletId);
        var tree=new[]{gauntlet,viper,sc,serendipity,viperAS,marionette};
        string[] titles={gauntlet.equipmentName,"└ "+viper.equipmentName,"  └ "+sc.equipmentName,"    └ "+serendipity.equipmentName,"  └ "+viperAS.equipmentName,"    └ "+marionette.equipmentName};
        var rows=ListRows();
        Require(rows.Select(r=>r.name).SequenceEqual(tree.Select(e=>"장비/"+Id(e))) && rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text).SequenceEqual(titles),
            "rows follow the upgrade tree: "+string.Join(" | ",rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text)));
        for(int i=0;i<tree.Length;i++)
            Require((rows[i].transform.Find("Icon/Art") is Transform art && art.TryGetComponent(out Image picture) ? picture.sprite : null)==tree[i].icon,"row "+tree[i].name+" shows its icon");
        WorkshopPresentationCheck.RequireScreenPick(window,"장비");
        Require(window.CheckLocation=="게임 콘텐츠 › 장비 › "+gauntlet.equipmentName,"the location reads the equipment ("+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("equipment");
        capture?.Invoke("1");
        Debug.Log("[Workshop equipment] PASS tab, upgrade tree, icons, header tabs and location tag");

        // 2. 상세 줄 = 건틀렛 문서의 편집 칸 전부(카드 줄도 상세 직계), 그 밖의 필드 이름 줄 없음, 지운 필드 없음, 새 칸(평타 배율·손·강화 선택지) 있음, 강화 선택지는 참조 목록 줄
        var fields=ProjectParameters.Fields(gauntlet);
        var editable=ProjectParameters.EditablePaths(gauntlet);
        var children=Detail().Cast<Transform>().Select(t=>t.name).ToHashSet();
        Require(editable.All(children.Contains),"the detail covers every editable field; missing: "+string.Join(",",editable.Where(p=>!children.Contains(p))));
        Require(fields.Where(f=>children.Contains(f.path)).All(f=>!f.readOnly),"every field row in the detail is editable");
        Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),"no missing field rows");
        var paths=fields.Select(f=>f.path).ToHashSet();
        Require(!paths.Overlaps(new[]{"rarity","upgradeOnly","maxEnhanceLevel"}) &&
            new[]{"comboMultipliers/x","comboMultipliers/y","comboMultipliers/z","handAnimationOverride","upgradeOptions"}.All(paths.Contains),"fields: "+string.Join(",",paths));
        var options=Named("upgradeOptions");
        Require(options.Cast<Transform>().Any(c=>c.name=="upgradeOptions/×/0") && options.Find("값")==null,"upgradeOptions is a reference list row, not a stepper");
        capture?.Invoke("2");
        Debug.Log("[Workshop equipment] PASS detail rows cover the editable fields");

        // 3. 타격당 배율 + 한 칸 = 1.1(초안·살아 있는 SO·민트), 요약은 접촉 1회라 '타격당'이 없다가 접촉 + 뒤 생긴다 → Ctrl+Z 세 번(셋째는 없음 안내)
        var draft=Draft(gauntlet);
        float perHit=gauntlet.basicDamagePerHit; int hits=gauntlet.basicHitsPerContact;
        Press(Child<Button>("basicDamagePerHit","+")); yield return Frames();
        Require(draft.values["basicDamagePerHit"]?.ToString()=="1.1" && Mathf.Abs(gauntlet.basicDamagePerHit-1.1f)<1e-4f && Caption("basicDamagePerHit").color==WorkshopUI.Mint,
            "+ steps the per-hit multiplier to 1.1 ("+draft.values["basicDamagePerHit"]+" · "+gauntlet.basicDamagePerHit+")");
        Require(!Text("요약 본문").Contains("타격당 ×1.1"),"one hit per contact keeps the per-hit line out: "+Text("요약 본문"));
        Press(Child<Button>("basicHitsPerContact","+")); yield return Frames();
        Require(Text("요약 본문").Contains("타격당 ×1.1"),"two hits per contact show the per-hit line: "+Text("요약 본문"));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(gauntlet.basicDamagePerHit==perHit && gauntlet.basicHitsPerContact==hits && !draft.Dirty,"two Ctrl+Z restore both values");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"a third Ctrl+Z says nothing is left");
        capture?.Invoke("3");

        // 4. 콤보 배율 z(라벨 3타 배율)에 2를 넣으면 z만 바뀌고, [원본]이 1.5와 키 없음으로 되돌린다
        var combo=gauntlet.comboMultipliers;
        Require(Caption("comboMultipliers/z").text=="3타 배율","the z row reads 3타 배율 ("+Caption("comboMultipliers/z").text+")");
        Press(Child<Button>("comboMultipliers/z","값")); yield return Frames();
        var typed=Child<TMP_InputField>("comboMultipliers/z","값 입력");
        typed.text="2"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Require(gauntlet.comboMultipliers.z==2f && gauntlet.comboMultipliers.x==combo.x && gauntlet.comboMultipliers.y==combo.y,"typing 2 sets z only ("+gauntlet.comboMultipliers+")");
        Press(Child<Button>("comboMultipliers/z","원본")); yield return Frames();
        Require(gauntlet.comboMultipliers.z==combo.z && !draft.values.ContainsKey("comboMultipliers/z"),"[원본] restores z and drops the key");
        capture?.Invoke("4");
        Debug.Log("[Workshop equipment] PASS one step, summary, undo and the combo vector row");

        // 5. 손: 카탈로그의 손 AOC 줄은 셋(키 = 바이퍼·AS·SC 손의 GUID, 제목 = 폴더 이름, 미리보기 있음, 기본 컨트롤러 = 플레이어 몸)
        // → 건틀렛 손 선택지 = (없음)·Viper·ViperAS·ViperSC → ViperSC → 초안 키·살아 있는 손·미리보기 → [원본]
        var hands=WorkshopCatalog.Shared.assets.Where(a=>a?.asset is AnimatorOverrideController).ToArray();
        var expectedHands=new[]{viper,viperAS,sc}.Select(e=>e.handAnimationOverride).ToArray();
        var body=WorkshopCatalog.Shared.playerPrefab.GetComponentInChildren<PlayerEquipmentVisualController>(true).GetComponent<Animator>().runtimeAnimatorController;
        Require(hands.Length==3 && hands.Select(a=>a.key).ToHashSet().SetEquals(expectedHands.Select(Id)) &&
            hands.Select(a=>a.title).OrderBy(t=>t,StringComparer.Ordinal).SequenceEqual(new[]{"Viper","ViperAS","ViperSC"}) &&
            hands.All(a=>a.preview!=null && BaseOf((AnimatorOverrideController)a.asset)==BaseOf(body)),
            "the catalog holds the three hand AOCs: "+string.Join(", ",hands.Select(a=>a.title+"="+a.key)));
        Press(Child<Button>("handAnimationOverride","값")); yield return Frames();
        var choices=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid")
            .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ThenBy(b=>((RectTransform)b.transform).anchoredPosition.x).Select(b=>b.name).ToArray();
        Require(choices.SequenceEqual(new[]{"값/(없음)","값/Viper","값/ViperAS","값/ViperSC"}),"the hand picker offers none and the three hands: "+string.Join(", ",choices));
        Click("값/ViperSC"); yield return Frames();
        var scHand=hands.Single(a=>a.title=="ViperSC");
        Require(draft.values["handAnimationOverride"]?.ToString()==scHand.key && gauntlet.handAnimationOverride==sc.handAnimationOverride,"picking ViperSC writes its GUID and the live hand");
        Require(Named("handAnimationOverride").Find("손 미리보기/Fit/Art") is Transform handArt && handArt.TryGetComponent(out Image handPicture) && handPicture.sprite==scHand.preview,"the hand preview shows the baked ViperSC hand");
        Require(Text("요약 본문").Contains("손 ViperSC"),"the summary names the hand: "+Text("요약 본문"));
        capture?.Invoke("5");
        Press(Child<Button>("handAnimationOverride","원본")); yield return Frames();
        Require(gauntlet.handAnimationOverride==null && !draft.values.ContainsKey("handAnimationOverride"),"[원본] clears the hand and drops the key");
        Debug.Log("[Workshop equipment] PASS hand AOC catalog, picker and preview");

        // 6. 패시브 카드: 머리 "1. 스탯형", 칸 statType·value·isPercent·valuePerLevel·메모, 문구 "지금 단계 0: 공격 +5" → 수치 + 한 칸 → 문구가 따라간다 → Ctrl+Z
        var stat=(EquipmentStatPassive)gauntlet.passives[0]; string statId=stat.id, prefix="passives/@"+statId;
        var card=Named("패시브/"+statId);
        Require(card.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="1. 스탯형"),"the card head reads 1. 스탯형");
        foreach(string leaf in new[]{"effect/statType","effect/value","effect/isPercent","effect/valuePerLevel","label"}) Named(prefix+"/"+leaf);
        Require(Caption(prefix+"/label").text=="메모","the label row reads 메모");
        string phrase=Text("패시브/"+statId+"/문구");
        Require(phrase=="지금 단계 0: "+stat.Describe(0),"the card phrase reads the stage-0 stat ("+phrase+")");
        float raised=stat.effect.value+.1f;   // 고정치 공격은 단위가 없어 한 칸 0.1(아이템 능력치 보정과 같은 Step)
        Press(Child<Button>(prefix+"/effect/value","+")); yield return Frames();
        Require(Text("패시브/"+statId+"/문구")=="지금 단계 0: 공격 +"+WorkshopUI.Shown(raised),"the phrase follows the draft: "+Text("패시브/"+statId+"/문구"));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Text("패시브/"+statId+"/문구")==phrase && !draft.Dirty,"Ctrl+Z restores the phrase");
        capture?.Invoke("6");

        // 7. 패시브 추가(조건형 버프) → LISTS 파일·능력치 칸·살아 있는 두 패시브 → ▲ → 두 파일 order → 새 카드 × → 파일 지움 → 원래 카드 × → 삭제 표시·'패시브 없음'
        // → Ctrl+Z 네 번 → 원래. 교대 템포 추가 → 기본값·문구·경고 없음 → [변경 취소]
        string ListFile(string id)=>"LISTS/passives/"+id+".json";
        JObject ListJson(string id)=>draft.files.TryGetValue(ListFile(id),out var json) ? JObject.Parse(json) : null;
        Click("패시브 추가"); yield return Frames();
        Click("패시브 종류/조건형 버프"); yield return Frames();
        Require(gauntlet.passives.Count==2 && gauntlet.passives[1] is EquipmentConditionBuffPassive,"the condition buff joins the live passives");
        string added=gauntlet.passives[1].id;
        var lists=draft.files.Keys.Where(k=>k.StartsWith("LISTS/",StringComparison.Ordinal)).ToArray();
        Require(lists.SequenceEqual(new[]{ListFile(added)}) && (string)ListJson(added)["type"]==nameof(EquipmentConditionBuffPassive) && (int)ListJson(added)["order"]==1,
            "one LISTS file for the new passive: "+string.Join(",",lists));
        Named("passives/@"+added+"/effects/0/value");
        Click("패시브/"+added+"/위"); yield return Frames();
        Require((int)ListJson(added)["order"]==0 && (int)ListJson(statId)["order"]==1 && gauntlet.passives[0].id==added,"▲ writes both orders");
        Click("패시브/"+added+"/삭제"); yield return Frames();
        Require(ListJson(added)==null && gauntlet.passives.Count==1,"× on the new card drops its file");
        Click("패시브/"+statId+"/삭제"); yield return Frames();
        Require(ListJson(statId)?["removed"]?.Type==JTokenType.Boolean && (bool)ListJson(statId)["removed"] && gauntlet.passives.Count==0,"× on the original card marks it removed");
        Require(window.CheckEquipmentWarnings.Contains("패시브 없음"),"the warnings say there is no passive: "+string.Join(",",window.CheckEquipmentWarnings));
        capture?.Invoke("7");
        for(int i=0;i<4;i++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(gauntlet.passives.Count==1 && gauntlet.passives[0].id==statId && !draft.files.Keys.Any(k=>k.StartsWith("LISTS/",StringComparison.Ordinal)) && !draft.Dirty,
            "four Ctrl+Z restore the original passive");
        // 메뉴에 교대 템포·반응 추격이 있다(상태이상형은 Phase 3 B21에서 퇴역). 교대 템포 카드: 유지 시간·능력치 칸과 문구.
        Click("패시브 추가"); yield return Frames();
        bool Offered(string kind)=>WorkshopStatusCheck.Find("패시브 종류/"+kind)?.gameObject.activeInHierarchy==true;
        Require(Offered("교대 템포") && Offered("반응 추격"),
            "the add menu offers 교대 템포·반응 추격");
        Click("패시브 종류/교대 템포"); yield return Frames();
        var tempo=gauntlet.passives.Last(); var fresh=new EquipmentSwapTempoPassive();   // 새 카드는 클래스 기본값으로 시작한다
        Require(tempo is EquipmentSwapTempoPassive t0 && t0.buffDuration==fresh.buffDuration && t0.effects.Count==fresh.effects.Count && t0.effects[0].statType==fresh.effects[0].statType,
            "the swap tempo passive starts at the class defaults ("+fresh.buffDuration+"s, "+fresh.effects[0].statType+")");
        Named("passives/@"+tempo.id+"/buffDuration"); Named("passives/@"+tempo.id+"/effects/0/value");
        Require(Text("패시브/"+tempo.id+"/문구").Contains(fresh.Describe(0)),"the card says when it fires: "+Text("패시브/"+tempo.id+"/문구"));
        Require(!window.CheckEquipmentWarnings.Any(w=>w.Contains("이벤트 버프")),"a filled swap tempo passive has no warning: "+string.Join(",",window.CheckEquipmentWarnings));
        WorkshopStatusCheck.VerifyText("equipment passives");
        Click("변경 취소"); yield return Frames();
        Require(!DraftStore.Unsaved.Any() && gauntlet.passives.Count==1,"revert leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS passive cards, LISTS add·move·remove, undo, event buff kinds");
        // 측정(Phase 4 X27W-5): LISTS가 있는 장비(바이퍼, DATA에 LISTS/passives)의 값 한 칸 쓰기 1회 ms와 칸 트리 재구성(Traversals) 증가분.
        // live 초안의 값 쓰기도 구조를 다시 적용하는지(DraftStore.Apply valuesOnly) 보는 기준선이다. Ctrl+Z로 되돌리고 건틀렛으로 돌아간다(8은 건틀렛 상세에서 시작).
        yield return Select(Id(viper));
        var listsDraft=Draft(viper);
        int traversals=ProjectParameters.Traversals;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        Press(Child<Button>("basicDamagePerHit","+"));
        clock.Stop();
        Require(listsDraft.Dirty,"the measured + wrote Viper's draft (otherwise the number below measures no write)");
        WorkshopSelfCheck.Info("[Workshop equipment] live write on a LISTS equipment (Viper basicDamagePerHit +, "+listsDraft.files.Keys.Count(ProjectStructure.IsStructure)+" structure files) took "+
            clock.ElapsedMilliseconds+" ms, traversals +"+(ProjectParameters.Traversals-traversals));
        yield return Frames();
        if(listsDraft.Dirty) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!listsDraft.Dirty,"Ctrl+Z restores Viper after the measured write");
        yield return Select(gauntletId);

        // 8. 저장: 접촉당 타격 2 → parameters.json에 그 키 하나·상태 줄 반영 시점 → 원본으로 저장 → 키 없음. 이름 "건틀렛Q" → 위치·행 글 → 되돌림.
        // 탭/아이템 → 탭/장비가 건틀렛을 되살리고 ← 뒤로가 아이템으로
        string file=Path.Combine(ProjectContentStore.Root,draft.entry.Document,"parameters.json");
        var start=WorkshopStatusCheck.Json(file);
        Press(Child<Button>("basicHitsPerContact","+")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        var saved=WorkshopStatusCheck.Json(file);
        Require(WorkshopStatusCheck.Changed(start,file).SequenceEqual(new[]{"basicHitsPerContact"}) && (string)saved["basicHitsPerContact"]==(hits+1).ToString(),
            "saving changes the hit count only ("+saved.ToString(Newtonsoft.Json.Formatting.None)+")");
        Require(window.CheckNotice.Contains("평타·손 모양"),"the status line says when it applies ("+window.CheckNotice+")");
        Press(Child<Button>("basicHitsPerContact","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("basicHitsPerContact"),"the original button and save drop the key");
        string renamed=gauntlet.equipmentName+"Q";
        Child<TMP_InputField>("equipmentName","값").text=renamed; yield return Frames();
        Require(gauntlet.equipmentName==renamed && window.CheckLocation.EndsWith(" › "+renamed,StringComparison.Ordinal),"the location follows the new name ("+window.CheckLocation+")");
        Click("장비/"+gauntletId); yield return Frames();
        Require(ListRows()[0].GetComponentInChildren<TMP_Text>().text==renamed,"the list row follows the new name");
        capture?.Invoke("8");
        Click("변경 취소"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/장비");
        Require(window.CheckPage=="Equipment" && Live()==gauntlet,"the equipment tab reopens the gauntlet");
        Click("뒤로"); yield return Frames();
        Require(window.CheckPage=="Items","back returns to the item screen ("+window.CheckPage+")");
        Require(!DraftStore.Unsaved.Any(),"equipment check leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS save, original, name, tab round trip and back");

        // 9. 바이퍼 강화 선택지(SC, AS) → 둘째 × → 초안·살아 있는 선택지 = SC, 바이퍼-AS·마리오네트 행 ⚠·주황 막대
        // → 추가 후보 = 바이퍼-AS·세렌디피티·마리오네트(자기·조상 건틀렛·이미 든 SC 없음) → 바이퍼-AS를 다시 넣으면 원본과 같아 키 없음·행이 원래대로
        yield return WorkshopStatusCheck.Tab("탭/장비");
        yield return Select(Id(viper));
        var viperDraft=Draft(viper); var upgrade=viperDraft.byPath["upgradeOptions"];
        Require(viperDraft.Value(upgrade)==Id(sc)+","+Id(viperAS),"the viper upgrades into SC and AS ("+viperDraft.Value(upgrade)+")");
        var branch=new[]{viperAS,marionette}; var branchBrief=branch.ToDictionary(x=>x,x=>Row(x).brief);
        Click("upgradeOptions/×/1"); yield return Frames();
        Require(viperDraft.values["upgradeOptions"]?.ToString()==Id(sc) && viper.upgradeOptions.Length==1 && viper.upgradeOptions[0]==sc,"× drops AS from the draft and the live options");
        foreach(var lost in branch) Require(Row(lost).brief.StartsWith("⚠",StringComparison.Ordinal) && Row(lost).stripe==WorkshopUI.Warn,lost.name+" is unobtainable ("+Row(lost).brief+")");
        Press(Child<Button>("upgradeOptions","추가")); yield return Frames();
        var offered=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid").Select(b=>b.name).ToArray();
        Require(offered.ToHashSet().SetEquals(new[]{viperAS,serendipity,marionette}.Select(x=>"추가/"+x.equipmentName)),"the add picker offers AS, serendipity and marionette: "+string.Join(", ",offered));
        capture?.Invoke("9");
        Click("추가/"+viperAS.equipmentName); yield return Frames();
        Require(!viperDraft.Changed(upgrade) && !viperDraft.Dirty,"adding AS back matches the original and leaves no key");
        foreach(var back in branch) Require(Row(back).brief==branchBrief[back] && Row(back).stripe==WorkshopUI.Mint,back.name+" is obtainable again ("+Row(back).brief+")");
        Debug.Log("[Workshop equipment] PASS upgrade option candidates, unobtainable rows and undoing by re-adding");

        // 10. 바이퍼의 얻는 길 [건틀렛 열기] → 건틀렛. 건틀렛의 얻는 길은 시작 장비이고 [시작 장비로] 대신 안내 글
        string gauntletDoc=draft.entry.Document;
        Require(Named("강화 전").GetComponentsInChildren<Button>().Select(b=>b.name).SequenceEqual(new[]{"강화 전/"+gauntletDoc}),"the viper is obtained from the gauntlet only");
        Click("강화 전/"+gauntletDoc); yield return Frames();
        Require(Live()==gauntlet,"the obtain button opens the gauntlet");
        Require(Named("강화 전").GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="시작 장비 · 새 게임에 지급"),"the gauntlet is obtained as the start");
        Require(Named("시작 장비").GetComponentsInChildren<Button>().Length==0 && Named("시작 장비").GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="새 게임에 이 장비로 시작"),
            "the gauntlet row says it is the start instead of offering the button");
        WorkshopStatusCheck.VerifyText("equipment upgrade");
        capture?.Invoke("10");

        // 11. 건틀렛 선택지를 비우면 나머지 다섯 행 ⚠·주황 막대, 건틀렛 행은 '시작' → [변경 취소] → 원래 요약·민트 막대
        var below=new[]{viper,sc,serendipity,viperAS,marionette}; var belowBrief=below.ToDictionary(x=>x,x=>Row(x).brief);
        Click("upgradeOptions/×/0"); yield return Frames();
        Require(gauntlet.upgradeOptions.Length==0,"× empties the gauntlet options");
        foreach(var lost in below) Require(Row(lost).brief.StartsWith("⚠",StringComparison.Ordinal) && Row(lost).stripe==WorkshopUI.Warn,lost.name+" is unobtainable ("+Row(lost).brief+")");
        Require(Row(gauntlet).brief=="시작" && Row(gauntlet).stripe==WorkshopUI.Mint,"the gauntlet stays the start ("+Row(gauntlet).brief+")");
        capture?.Invoke("11");
        // 다른 장비를 고르면 건틀렛 초안은 live가 아니어서 SO는 저장값으로 돌아간다. 목록은 초안의 선택지(DraftStore.Pending)로 판정해야 한다(X25-3)
        yield return Select(Id(viper));
        foreach(var lost in below) Require(Row(lost).brief.StartsWith("⚠",StringComparison.Ordinal) && Row(lost).stripe==WorkshopUI.Warn,lost.name+" stays unobtainable by the unsaved gauntlet draft ("+Row(lost).brief+")");
        yield return Select(gauntletId);
        Click("변경 취소"); yield return Frames();
        foreach(var back in below) Require(Row(back).brief==belowBrief[back] && Row(back).stripe==WorkshopUI.Mint,back.name+" is obtainable again ("+Row(back).brief+")");
        Debug.Log("[Workshop equipment] PASS obtain row, starting equipment row and the unobtainable branch");

        // 12. 건틀렛 요약 공격 +5 · 다음 강화 바이퍼 250 G → 단계당 값 1, 단계 + 세 번 → 단계 3 · 공격 +8 · 325 G · 선택지 단계 경고 → Ctrl+Z → 원래.
        // 바이퍼는 SC·AS 275 G, 세렌디피티는 최종 장비. 단계 미리보기는 upgradeStage 슬라이더 줄이 한다(요약 열 슬라이더 없음)
        // 다음 강화 비용 = 상점 레지스트리의 EnhanceCost(단계). EnhanceShopNPC.CurrentCost와 같은 식 하나다(X25-20)
        var shop=ProjectParameterBindings.Registries().OfType<ShopRegistrySO>().First();
        string Cost(int stage)=>shop.EnhanceCost(stage)+" G";
        // 실행 취소가 패시브 목록을 다시 읽으면 7의 stat은 옛 객체일 수 있어 살아 있는 패시브를 그때그때 읽는다
        string Phrase(int stage)=>gauntlet.passives.First(x=>x.id==statId).Describe(stage);
        string brief=Text("요약 본문"), stage0=Phrase(0);
        Require(brief.Contains(stage0) && brief.Contains("다음 강화: "+viper.equipmentName+" · "+Cost(0)+" (상점당 1회)"),"the gauntlet summary: "+brief);
        string perLevel=prefix+"/effect/valuePerLevel";
        Press(Child<Button>(perLevel,"값")); yield return Frames();
        var level=Child<TMP_InputField>(perLevel,"값 입력");
        level.text="1"; level.onEndEdit.Invoke(level.text); yield return Frames();
        for(int i=0;i<3;i++){ Press(Child<Button>("upgradeStage","+")); yield return Frames(); }
        brief=Text("요약 본문");
        Require(gauntlet.upgradeStage==3 && brief.Contains("단계 3") && brief.Contains(Phrase(3)) && Phrase(3)!=stage0 && brief.Contains("다음 강화: "+viper.equipmentName+" · "+Cost(3)),"the stage-3 summary: "+brief);
        Require(window.CheckEquipmentWarnings.Contains("선택지 단계가 높지 않음"),"the stage-1 viper option warns at stage 3: "+string.Join(",",window.CheckEquipmentWarnings));
        capture?.Invoke("12");
        for(int i=0;i<4 && draft.Dirty;i++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        brief=Text("요약 본문");
        Require(!draft.Dirty && gauntlet.upgradeStage==0 && brief.Contains(stage0) && brief.Contains(" · "+Cost(0)) && !window.CheckEquipmentWarnings.Contains("선택지 단계가 높지 않음"),
            "Ctrl+Z restores stage 0: "+brief);
        yield return Select(Id(viper));
        Require(Text("요약 본문").Contains("다음 강화: "+sc.equipmentName+", "+viperAS.equipmentName+" · "+Cost(viper.upgradeStage)),"the viper summary: "+Text("요약 본문"));
        yield return Select(Id(serendipity));
        Require(Text("요약 본문").EndsWith("\n최종 장비",StringComparison.Ordinal),"the serendipity summary ends final: "+Text("요약 본문"));
        Debug.Log("[Workshop equipment] PASS stage slider summary, next upgrade cost and the stage warning");

        // 13. 바이퍼 [시작 장비로] → 성장 레지스트리 문서에 바이퍼 id(바로 저장)·건틀렛 '얻을 수 없음' → 건틀렛 [시작 장비로] → 키 없음(원본과 같음)·경고 없음·미저장 없음
        var growth=ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().First();
        string growthFile=Path.Combine(ProjectContentStore.Root,ProjectParameterBindings.EntryFor(Id(growth)).Document,"parameters.json");
        JObject GrowthSaved()=>WorkshopStatusCheck.Json(growthFile);
        yield return Select(Id(viper));
        Click("시작 장비"); yield return Frames();
        Require(growth.startingEquipment==viper && (string)GrowthSaved()["startingEquipment"]==Id(viper),"[시작 장비로] saves the viper as the start ("+GrowthSaved().ToString(Newtonsoft.Json.Formatting.None)+")");
        yield return Select(gauntletId);
        Require(window.CheckEquipmentWarnings.FirstOrDefault()=="얻을 수 없음" && Row(gauntlet).stripe==WorkshopUI.Warn,"the gauntlet is no longer obtainable: "+string.Join(",",window.CheckEquipmentWarnings));
        Require(Named("강화 전").GetComponentsInChildren<TMP_Text>().Any(t=>t.text.StartsWith("얻을 수 없음",StringComparison.Ordinal)),"the obtain row says unobtainable");
        capture?.Invoke("13");
        Click("시작 장비"); yield return Frames();
        Require(growth.startingEquipment==gauntlet && !GrowthSaved().ContainsKey("startingEquipment") && !window.CheckEquipmentWarnings.Contains("얻을 수 없음"),
            "the gauntlet start matches the original and drops the key ("+GrowthSaved().ToString(Newtonsoft.Json.Formatting.None)+")");
        Require(!DraftStore.Unsaved.Any(),"equipment tree check leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS starting equipment round trip");

        // 14. 마리오네트 [새 장비] → 'QA 빈 장비'(빈 장비·첫 패시브 스탯형이 기본) → 만들기: 폴더 하나(바탕 마리오네트, autoJoin false), parameters에 JSON null 없음·단계 "0"·
        //     선택지·손·아이콘 "", LISTS = 바탕의 지금 패시브 전부 삭제 표시 + 새 스탯형, 저장됨, 살아 있는 사본 패시브 1개·이름, 목록 끝 행 ⚠·주황 막대·첫 경고 '얻을 수 없음'
        //     → 경고/0이 '강화 전' 줄을 상세 맨 위로, 바인딩된 성장 목록에 있음, 세이브 키 Note, 빈 아이콘 후보 = 장비 아이콘 시트(D15)
        var known=ProjectContentVariants.Entries.Select(e=>e.id).ToHashSet();
        ProjectParameterBindings.Entry Made()=>ProjectContentVariants.Entries.Single(e=>!known.Contains(e.id));
        bool Listed(string id)=>growth.equipments.Any(e=>e!=null && e.name=="content_"+id);
        yield return Select(Id(marionette));
        Click("새 장비"); yield return Frames();
        Require(GameObject.Find("Equipment create")!=null && Texts().Any(t=>t.text.StartsWith("빈 장비: 기본값과 첫 패시브",StringComparison.Ordinal)) &&
            WorkshopStatusCheck.Find("첫 패시브")?.GetComponentInChildren<TMP_Text>().text=="스탯형 ▼","the create window starts as a blank equipment with a stat passive");
        GameObject.Find("새 장비 이름").GetComponent<TMP_InputField>().text="QA 빈 장비";
        WorkshopStatusCheck.VerifyText("equipment create");
        capture?.Invoke("14");
        Click("장비 만들기"); yield return Frames();
        var blank=Made(); known.Add(blank.id);
        var copy=(EquipmentSO)blank.source;
        string blankFolder=Path.Combine(ProjectContentStore.Root,blank.Document);
        var definition=JObject.Parse(File.ReadAllText(Path.Combine(blankFolder,"definition.json")));
        var values=JObject.Parse(File.ReadAllText(Path.Combine(blankFolder,"parameters.json")));
        Require((string)definition["template"]==Id(marionette) && definition["autoJoin"]?.Type==JTokenType.Boolean && !(bool)definition["autoJoin"] && (string)definition["title"]=="QA 빈 장비",
            "the definition is based on the marionette without joining: "+definition.ToString(Newtonsoft.Json.Formatting.None));
        Require(!values.Descendants().Any(t=>t.Type==JTokenType.Null) && (string)values["upgradeStage"]=="0" && (string)values["upgradeOptions"]=="" &&
            (string)values["handAnimationOverride"]=="" && (string)values["icon"]=="" && !values.ContainsKey("equipmentName"),
            "the blank values start from the defaults without null: "+values.ToString(Newtonsoft.Json.Formatting.None));
        // 삭제 표시 = 바탕의 지금 패시브 전부(원본 두 행 + DATA가 더한 행, DATA가 이미 지운 원본 행이 있으면 그것도). 그 밖의 행은 새 스탯형 하나다.
        var rowFiles=Directory.GetFiles(Path.Combine(blankFolder,"LISTS","passives")).ToDictionary(f=>Path.GetFileNameWithoutExtension(f),f=>JObject.Parse(File.ReadAllText(f)));
        var marked=rowFiles.Where(p=>p.Value["removed"]?.Type==JTokenType.Boolean && (bool)p.Value["removed"]).Select(p=>p.Key).ToHashSet();
        Require(marked.IsSupersetOf(marionette.passives.Select(p=>p.id)) && rowFiles.Count==marked.Count+1 && rowFiles.Values.Count(j=>(string)j["type"]==nameof(EquipmentStatPassive))==1,
            "LISTS marks every marionette passive removed ("+string.Join(",",marionette.passives.Select(p=>p.id))+") and adds one stat passive: "+string.Join(",",rowFiles.Keys));
        Require(!DraftStore.Unsaved.Any() && Live()==copy && copy.passives.Count==1 && copy.passives[0] is EquipmentStatPassive && copy.equipmentName=="QA 빈 장비" && Listed(blank.id),
            "the blank is saved, live with one stat passive, named by its title and in the bound growth list");
        var last=ListRows().Last();
        Require(last.name=="장비/"+blank.id && RowOf(blank.id).brief.StartsWith("⚠",StringComparison.Ordinal) && RowOf(blank.id).stripe==WorkshopUI.Warn && FirstWarning()=="얻을 수 없음",
            "the new row ends the list unobtainable ("+RowOf(blank.id).brief+" · "+FirstWarning()+")");
        Require(Texts().Any(t=>t.text.Contains("세이브 키 content_"+blank.id)),"the detail shows the save key");
        Click("경고/0"); yield return Frames();
        Require(Mathf.Approximately(((RectTransform)Detail()).anchoredPosition.y,-Named("강화 전").anchoredPosition.y) && ((RectTransform)Detail()).anchoredPosition.y>0,
            "the warning scrolls the obtain row to the top");
        Press(Child<Button>("icon","아이콘")); yield return Frames();
        var sheet=WorkshopCatalog.Shared.assets.Select(a=>a?.asset as Sprite).Where(s=>s!=null && s.texture==gauntlet.icon.texture).Select(s=>"아이콘/"+s.name).ToHashSet();
        var offeredIcons=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid").Select(b=>b.name).ToArray();
        Require(offeredIcons.Length>0 && offeredIcons.All(sheet.Contains),"the empty icon offers the equipment icon sheet: "+string.Join(", ",offeredIcons.Take(4)));
        WorkshopUI.CloseOverlay(); yield return Frames();
        Debug.Log("[Workshop equipment] PASS new blank equipment: definition, values, first passive, unobtainable warning and icon sheet");

        // 15. 바이퍼 [새 장비] → 시작/복사 → 'QA 복사 장비': 이름 키 없음, 값·LISTS는 바이퍼의 DATA 문서와 같다(원본 에셋에 없는 DATA 패시브도 따라온다),
        //     사본의 강화 선택지·손·패시브가 바이퍼와 같다(D9 물려받음)
        yield return Select(Id(viper));
        Click("새 장비"); yield return Frames();
        Click("시작/복사"); yield return Frames();
        Require(Texts().Any(t=>t.text.StartsWith("복사: "+viper.equipmentName+"의 값",StringComparison.Ordinal)) && !Texts().Any(t=>t.text=="첫 패시브"),"copy says what it inherits and hides the first passive");
        GameObject.Find("새 장비 이름").GetComponent<TMP_InputField>().text="QA 복사 장비";
        Click("장비 만들기"); yield return Frames();
        var copied=Made(); known.Add(copied.id);
        var twin=(EquipmentSO)copied.source;
        string copiedFolder=Path.Combine(ProjectContentStore.Root,copied.Document), copiedFile=Path.Combine(copiedFolder,"parameters.json");
        var copiedValues=File.Exists(copiedFile) ? JObject.Parse(File.ReadAllText(copiedFile)) : new JObject();
        // 바이퍼의 DATA/BALANCE가 더한 행은 사본에 그 행(LISTS)과 값(passives/@행/...)으로 실린다. 이름 키는 없다.
        // 바이퍼가 DATA로 고친 값·붙인 원소(예: 4d9e6d69의 교대 템포 패시브)는 복사본도 같은 파일로 들고 간다(ProjectContentVariants.Create). 이름만 title이 대신한다.
        string viperFolder=Path.Combine(ProjectContentStore.Root,ProjectParameterBindings.EntryFor(Id(viper)).Document), viperFile=Path.Combine(viperFolder,"parameters.json");
        var viperValues=File.Exists(viperFile) ? JObject.Parse(File.ReadAllText(viperFile)) : new JObject();
        viperValues.Remove("equipmentName");
        Func<string,string[]> listFiles=folder=>Directory.Exists(Path.Combine(folder,"LISTS"))
            ? Directory.GetFiles(Path.Combine(folder,"LISTS"),"*.json",SearchOption.AllDirectories).Select(f=>f.Substring(folder.Length)+"="+JObject.Parse(File.ReadAllText(f)).ToString(Newtonsoft.Json.Formatting.None)).OrderBy(s=>s,StringComparer.Ordinal).ToArray()
            : new string[0];
        Require(!copiedValues.ContainsKey("equipmentName") && JToken.DeepEquals(copiedValues,viperValues) && listFiles(copiedFolder).SequenceEqual(listFiles(viperFolder)),
            "the copy writes no name key and carries the viper's DATA values and LISTS: "+copiedValues.ToString(Newtonsoft.Json.Formatting.None)+" vs "+viperValues.ToString(Newtonsoft.Json.Formatting.None)+" · LISTS "+string.Join(",",listFiles(copiedFolder))+" vs "+string.Join(",",listFiles(viperFolder)));
        Require(twin.equipmentName=="QA 복사 장비" && twin.upgradeOptions.SequenceEqual(viper.upgradeOptions) && twin.handAnimationOverride==viper.handAnimationOverride &&
            twin.passives.Select(p=>p.id).SequenceEqual(viper.passives.Select(p=>p.id)),"the copy inherits the viper's upgrade options, hand and passives");
        capture?.Invoke("15");
        Debug.Log("[Workshop equipment] PASS copied equipment inherits the upgrade options");

        // 16. 마리오네트 선택지에 'QA 빈 장비'를 넣으면 '얻을 수 없음'이 풀리고(막대 민트) Ctrl+Z로 다시 생긴다
        yield return Select(Id(marionette));
        copy=(EquipmentSO)ProjectContentVariants.Entries.Single(e=>e.id==blank.id).source;   // 새 장비를 만들면(15) 체크아웃을 다시 묶어 변형 SO가 새로 만들어진다
        string blankBrief=RowOf(blank.id).brief;
        Press(Child<Button>("upgradeOptions","추가")); yield return Frames();
        Click("추가/QA 빈 장비"); yield return Frames();
        Require(marionette.upgradeOptions.Contains(copy) && RowOf(blank.id).stripe==WorkshopUI.Mint && RowOf(blank.id).brief!=blankBrief,
            "linking the blank under the marionette makes it obtainable ("+RowOf(blank.id).brief+")");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!marionette.upgradeOptions.Contains(copy) && !Draft(marionette).Dirty && RowOf(blank.id).stripe==WorkshopUI.Warn && RowOf(blank.id).brief==blankBrief,
            "Ctrl+Z unlinks it and the warning returns");
        Debug.Log("[Workshop equipment] PASS linking a new equipment clears the unobtainable warning");

        // 16b. 저장하지 않은 참조도 삭제를 막는다(D1-021): 마리오네트 선택지에 'QA 빈 장비'를 넣고 저장하지 않은 채 빈 장비를 고르면
        //      마리오네트 초안은 live가 아니게 되고 살아 있는 SO는 저장값으로 돌아간다. 그래도 [장비 삭제]는 마리오네트 초안의 강화 선택지가 막는다 → 마리오네트 Ctrl+Z
        string marionetteDoc=Draft(marionette).entry.Document;
        Press(Child<Button>("upgradeOptions","추가")); yield return Frames();
        Click("추가/QA 빈 장비"); yield return Frames();
        Require(Draft(marionette).Dirty,"the marionette holds the unsaved link");
        yield return Select(blank.id);
        Click("장비 삭제"); yield return Frames();
        Require(WorkshopStatusCheck.Find("참조/"+marionetteDoc+"/upgradeOptions")?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(DraftStore.Find(blank.Document).files),
            "an unsaved upgrade option blocks deleting the blank");
        yield return Select(Id(marionette));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!Draft(marionette).Dirty && !marionette.upgradeOptions.Contains(copy),"Ctrl+Z on the marionette drops the unsaved link");
        Debug.Log("[Workshop equipment] PASS an unsaved reference blocks the delete");

        // 17. 바이퍼 삭제는 건틀렛의 강화 선택지가 막고 참조 버튼은 건틀렛의 강화 선택지 줄로 간다. 건틀렛 삭제는 성장 레지스트리의 시작 장비가 막는다
        yield return Select(Id(viper));
        Click("장비 삭제"); yield return Frames();
        string reference="참조/"+gauntletDoc+"/upgradeOptions";
        Require(WorkshopStatusCheck.Find(reference)?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(Draft(viper).files),"the gauntlet's upgrade options block deleting the viper");
        capture?.Invoke("17");
        Click(reference); yield return Frames();
        Require(Live()==gauntlet && ((RectTransform)Detail()).anchoredPosition.y>0 &&
            Mathf.Approximately(((RectTransform)Detail()).anchoredPosition.y,-Named("upgradeOptions").anchoredPosition.y),"the reference button opens the gauntlet on its upgrade options row");
        Click("장비 삭제"); yield return Frames();
        string growthDoc=ProjectParameterBindings.EntryFor(Id(growth)).Document;
        Require(WorkshopStatusCheck.Find("참조/"+growthDoc+"/startingEquipment")?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(Draft(gauntlet).files),
            "the growth registry's starting equipment blocks deleting the gauntlet");
        Debug.Log("[Workshop equipment] PASS delete blocks and the reference button");

        // 18. 'QA 빈 장비' 삭제 → 저장: removed.json, 목록·바인딩된 성장 목록에서 빠지고 세이브 키는 사본으로 풀린다(retired), 삭제 안내·영구 삭제 줄
        //     → 복원 → 저장 → 다시 목록. 정리: 두 새 장비 Forget + Purge(fresh) → 탭 왕복 → 없음
        yield return Select(blank.id);
        Click("장비 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string removedFile=Path.Combine(blankFolder,ProjectStructure.RemovedFile);
        Require(File.Exists(removedFile) && !ListRows().Any(r=>r.name=="장비/"+blank.id) && !Listed(blank.id) && growth.ResolveSavedEquipment("content_"+blank.id)?.name=="content_"+blank.id,
            "the deleted equipment leaves the list and the growth list and its save key still resolves");
        Require(Texts().Any(t=>t.text.StartsWith("삭제됨 · 강화 트리·장비 목록에서 빠졌습니다",StringComparison.Ordinal)) &&
            WorkshopStatusCheck.Find("장비 영구 삭제")?.gameObject.activeInHierarchy==true,"the detail says it was removed and offers the purge row");
        WorkshopStatusCheck.VerifyText("equipment removed");
        capture?.Invoke("18");
        Click("장비 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(removedFile) && Listed(blank.id) && ListRows().Any(r=>r.name=="장비/"+blank.id) && !DraftStore.Unsaved.Any(),"restoring saves without the mark and lists it again");
        yield return Select(Id(viper));
        // Purge가 체크아웃을 다시 묶으면 화면이 카탈로그를 다시 읽기 전까지 변형 목록이 비므로 둘을 먼저 찾는다
        var both=ProjectContentVariants.Entries.Where(e=>e.id==blank.id || e.id==copied.id).ToArray();
        Require(both.Length==2,"both new equipments are bound before the cleanup ("+both.Length+")");
        foreach(var entry in both){ DraftStore.Forget(entry.Document); ProjectContentVariants.Purge(entry,fresh:true); }
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/장비");
        Require(!ProjectContentVariants.Entries.Any(e=>e.id==blank.id || e.id==copied.id) && !Directory.Exists(blankFolder) && !Directory.Exists(copiedFolder) &&
            !Listed(blank.id) && !Listed(copied.id) && Live()==viper && ListRows().Length==6,"the new equipments are gone after the cleanup");
        Debug.Log("[Workshop equipment] PASS delete, save key, restore and cleanup");

        // 19. 바이퍼 시험 F6(경고가 있으면 두 번): 시험장, Loadout = (바이퍼, 1) → 착용 바이퍼·강화 레벨 1·몸 컨트롤러 = 바이퍼 손, 결과 줄 → 장비 실황 패널:
        //     지금 줄·선택지 버튼 SC·AS·[강화 −] → SC(강화 상점과 같은 UpgradeTo) → SC·단계 2·SC 손 → [강화 −] → 바이퍼·단계 1
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 알린다
        yield return WorkshopStatusCheck.Battle();
        Require(WorkshopTrial.Loadout.SequenceEqual(new[]{(Id(viper),1)}),"the trial equips the viper");
        var manager=EquipmentInventoryManager.Instance;
        float until=Time.realtimeSinceStartup+10;
        while((manager==null || manager.Weapon!=viper) && Time.realtimeSinceStartup<until){ yield return null; manager=EquipmentInventoryManager.Instance; }
        yield return Frames();
        Animator Body()=>GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<PlayerEquipmentVisualController>(true).GetComponent<Animator>();
        Require(manager!=null && manager.Weapon==viper && manager.EquippedEquipment.enhanceLevel==1 && Body().runtimeAnimatorController==viper.handAnimationOverride,
            "the viper is equipped at stage 1 and the body wears its hand");
        Require(Texts().Any(t=>t.text=="장비: "+viper.equipmentName+" · 단계 1") && !Texts().Any(t=>t.text.Contains("미저장 초안으로 시험 중")),
            "the toolbar result line names the viper and there is no unsaved draft");
        Click("장비 실황"); yield return Frames();
        var now=Label("장비/지금"); now.ForceMeshUpdate();
        Require(GameObject.Find("Trial equipment")!=null && now.text==viper.equipmentName+" · 단계 1 · 손 Viper" && !now.isTextOverflowing,"the panel shows the viper: "+now.text);
        Require(Label("장비/패시브").text==string.Join(" · ",viper.passives.Select(p=>p.Describe(1))),"the panel lists the viper's passives: "+Label("장비/패시브").text);
        Require(WorkshopStatusCheck.Find("강화 +/"+Id(sc))?.gameObject.activeInHierarchy==true && WorkshopStatusCheck.Find("강화 +/"+Id(viperAS))?.gameObject.activeInHierarchy==true &&
            WorkshopStatusCheck.Find("강화 −")?.interactable==true,"the panel offers SC, AS and a step down");
        Click("강화 +/"+Id(sc)); yield return Frames();
        Require(manager.Weapon==sc && manager.EquippedEquipment.enhanceLevel==2 && Body().runtimeAnimatorController==sc.handAnimationOverride &&
            Label("장비/결과").text=="강화: "+sc.equipmentName+" · 단계 2","upgrading to SC equips it at stage 2 with its hand: "+Label("장비/결과").text);
        capture?.Invoke("19");
        Click("강화 −"); yield return Frames();
        Require(manager.Weapon==viper && manager.EquippedEquipment.enhanceLevel==1 && Label("장비/결과").text=="강화 −: "+viper.equipmentName,
            "a step down equips the viper again: "+Label("장비/결과").text);
        Debug.Log("[Workshop equipment] PASS equipment trial: loadout, hand and the upgrade panel");

        // 20. 편집으로: 장비 화면·바이퍼, 미저장 없음
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        Require(window.CheckPage=="Equipment" && GameObject.Find("Equipment detail")!=null && Live()==viper,"returning reopens the viper on the equipment screen ("+window.CheckPage+")");
        Require(!DraftStore.Unsaved.Any(),"equipment check leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS return to the equipment screen");
    }
    // 목록 행의 요약 칸 글(오른쪽 정렬 라벨)과 막대 색.
    private static (string brief,Color stripe) Row(EquipmentSO data)=>RowOf(Id(data));
    private static (string brief,Color stripe) RowOf(string id)
    {
        var row=ListRows().Single(r=>r.name=="장비/"+id);
        return (row.GetComponentsInChildren<TMP_Text>().Single(t=>t.alignment==TextAlignmentOptions.MidlineRight).text,row.transform.Find("Stripe").GetComponent<Image>().color);
    }
    // 경고 줄의 첫 경고 제목(없으면 "").
    private static string FirstWarning()=>WorkshopStatusCheck.Find("경고/0") is Button b && b.gameObject.activeInHierarchy ? b.GetComponentInChildren<TMP_Text>().text : "";

    private static EquipmentSO Load(string name)
    {
        var data=AssetDatabase.LoadAssetAtPath<EquipmentSO>(Weapons+name+".asset");
        Require(data!=null,"equipment asset "+name);
        return data;
    }
    private static string Id(Object data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static ScriptableObject Live()=>DraftStore.All.SingleOrDefault(d=>d.live)?.entry.source;
    private static Transform Detail()=>GameObject.Find("Equipment detail").transform.Find("Content");
    // PlayerEquipmentVisualController.GetBaseController와 같은 판정(카탈로그 굽기와 같다).
    private static RuntimeAnimatorController BaseOf(RuntimeAnimatorController controller)
    {
        for(int depth=0;depth<32 && controller is AnimatorOverrideController;depth++) controller=((AnimatorOverrideController)controller).runtimeAnimatorController;
        return controller is AnimatorOverrideController ? null : controller;
    }
    // 목록 행("장비/<GUID>"), 위에서 아래 순.
    private static Button[] ListRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="장비 목록").OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();
    // 그 행이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다.
    private static IEnumerator Select(string id)
    {
        yield return WorkshopStatusCheck.Page("장비 이전 쪽","장비 다음 쪽",()=>ListRows().Any(r=>r.name=="장비/"+id));
        Click("장비/"+id); yield return Frames();
    }
    // 줄의 라벨(FieldRow가 줄의 첫 자식으로 만든다).
    private static TMP_Text Caption(string row)=>Named(row).Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null);
    private static string Text(string name)=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Single(t=>t.gameObject.activeInHierarchy && t.name==name).text;
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop equipment] "+message);
    }
}
#endif
