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

// 제작실 장비 화면 검사. WorkshopMinionCheck 다음에 같은 조건으로 부른다: 실제 DATA(BALANCE/EQUIPMENT)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// DraftStore·ProjectParameters·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopMinionCheck와 같다).
// P5-2: 1~8(탭/장비·강화 트리 목록·헤더 탭 여섯과 켜진 탭 이름표, 상세 줄 = 편집 칸 전부, 평타 한 칸·요약·실행 취소, 콤보 배율 Vector 칸,
// 손 AOC 카탈로그·선택기·미리보기, 패시브 카드 문구, 패시브 추가·순서·삭제(LISTS)·상태이상형 안내, 저장·원본·이름·탭 왕복과 뒤로가기).
// 원본 변경은 원본값으로 되돌려 저장한다. 캡처 equipment-<n>은 자동 점검이 Logs/Verification에 남긴다. 끝나면 미저장이 없다.
public static class WorkshopEquipmentCheck
{
    private const string Weapons="Assets/SOData/Equipment/Weapons/";

    public static IEnumerator Run(Action<string> capture=null)
    {
        // 앞 단계가 시험장에서 멈췄으면 제작실로 돌아와서 시작한다(이 검사의 실패로 번지지 않게)
        if(WorkshopTrial.Active){ Click("편집으로"); yield return WorkshopStatusCheck.Workshop(); }
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var gauntlet=Load("Gauntlet"); var viper=Load("Viper"); var sc=Load("ViperSC"); var serendipity=Load("Serendipity");
        var viperAS=Load("ViperAS"); var marionette=Load("Marionette");
        string gauntletId=Id(gauntlet);

        // 1. 처음 화면 → 게임 콘텐츠 → 탭/장비: 강화 트리 6행(제목 들여쓰기·행 그림 = icon), 탭 켜짐, 헤더 탭 여섯의 자리, 위치 표시는 숨고 켜진 탭 이름표 = 위치 전체
        Click("처음 화면"); yield return Frames();
        Click("게임 콘텐츠"); yield return Frames();
        Click("탭/장비"); yield return Frames();
        Require(window.CheckPage=="Equipment","the equipment tab opens the equipment screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        yield return Select(gauntletId);
        var tree=new[]{gauntlet,viper,sc,serendipity,viperAS,marionette};
        string[] titles={gauntlet.equipmentName,"└ "+viper.equipmentName,"  └ "+sc.equipmentName,"    └ "+serendipity.equipmentName,"  └ "+viperAS.equipmentName,"    └ "+marionette.equipmentName};
        var rows=ListRows();
        Require(rows.Select(r=>r.name).SequenceEqual(tree.Select(e=>"장비/"+Id(e))) && rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text).SequenceEqual(titles),
            "rows follow the upgrade tree: "+string.Join(" | ",rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text)));
        for(int i=0;i<tree.Length;i++)
            Require(rows[i].transform.Find("Icon")?.Find("Art")?.GetComponent<Image>()?.sprite==tree[i].icon,"row "+tree[i].name+" shows its icon");
        Require(WorkshopStatusCheck.Find("탭/장비")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink,"the header lights the equipment tab");
        var tabs=window.CheckHeaderTabs; float limit=((RectTransform)window.CheckButton("단축키").transform).anchoredPosition.x-4, end=0;
        foreach(var tab in tabs)
        {
            var r=(RectTransform)tab.transform;
            Require(r.anchoredPosition.x>=end,tab.name+" does not overlap the tab before it");
            end=r.anchoredPosition.x+r.sizeDelta.x;
        }
        Require(tabs.Length==6 && end<=limit,tabs.Length+" tabs end at x"+end+" before the help button (x"+limit+")");
        string tip=WorkshopStatusCheck.Find("탭/장비")?.GetComponent<WorkshopTip>()?.caption?.Invoke();
        Require(window.CheckText("위치")==null && tip==window.CheckLocation && tip=="게임 콘텐츠 › 장비 › "+gauntlet.equipmentName,
            "the location label hides and the lit tab tag reads the location ("+tip+" / "+window.CheckLocation+")");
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
        float perHit=gauntlet.basicDamagePerHit;
        Child<Button>("basicDamagePerHit","+").onClick.Invoke(); yield return Frames();
        Require(draft.values["basicDamagePerHit"]?.ToString()=="1.1" && Mathf.Abs(gauntlet.basicDamagePerHit-1.1f)<1e-4f && Caption("basicDamagePerHit").color==WorkshopUI.Mint,
            "+ steps the per-hit multiplier to 1.1 ("+draft.values["basicDamagePerHit"]+" · "+gauntlet.basicDamagePerHit+")");
        Require(!Text("요약 본문").Contains("타격당 ×1.1"),"one hit per contact keeps the per-hit line out: "+Text("요약 본문"));
        Child<Button>("basicHitsPerContact","+").onClick.Invoke(); yield return Frames();
        Require(Text("요약 본문").Contains("타격당 ×1.1"),"two hits per contact show the per-hit line: "+Text("요약 본문"));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(gauntlet.basicDamagePerHit==perHit && gauntlet.basicHitsPerContact==1 && !draft.Dirty,"two Ctrl+Z restore both values");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"a third Ctrl+Z says nothing is left");
        capture?.Invoke("3");

        // 4. 콤보 배율 z(라벨 3타 배율)에 2를 넣으면 z만 바뀌고, [원본]이 1.5와 키 없음으로 되돌린다
        var combo=gauntlet.comboMultipliers;
        Require(Caption("comboMultipliers/z").text=="3타 배율","the z row reads 3타 배율 ("+Caption("comboMultipliers/z").text+")");
        Child<Button>("comboMultipliers/z","값").onClick.Invoke(); yield return Frames();
        var typed=Child<TMP_InputField>("comboMultipliers/z","값 입력");
        typed.text="2"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Require(gauntlet.comboMultipliers.z==2f && gauntlet.comboMultipliers.x==combo.x && gauntlet.comboMultipliers.y==combo.y,"typing 2 sets z only ("+gauntlet.comboMultipliers+")");
        Child<Button>("comboMultipliers/z","원본").onClick.Invoke(); yield return Frames();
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
        Child<Button>("handAnimationOverride","값").onClick.Invoke(); yield return Frames();
        var choices=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid")
            .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ThenBy(b=>((RectTransform)b.transform).anchoredPosition.x).Select(b=>b.name).ToArray();
        Require(choices.SequenceEqual(new[]{"값/(없음)","값/Viper","값/ViperAS","값/ViperSC"}),"the hand picker offers none and the three hands: "+string.Join(", ",choices));
        Click("값/ViperSC"); yield return Frames();
        var scHand=hands.Single(a=>a.title=="ViperSC");
        Require(draft.values["handAnimationOverride"]?.ToString()==scHand.key && gauntlet.handAnimationOverride==sc.handAnimationOverride,"picking ViperSC writes its GUID and the live hand");
        Require(Named("handAnimationOverride").Find("손 미리보기/Fit/Art")?.GetComponent<Image>()?.sprite==scHand.preview,"the hand preview shows the baked ViperSC hand");
        Require(Text("요약 본문").Contains("손 ViperSC"),"the summary names the hand: "+Text("요약 본문"));
        capture?.Invoke("5");
        Child<Button>("handAnimationOverride","원본").onClick.Invoke(); yield return Frames();
        Require(gauntlet.handAnimationOverride==null && !draft.values.ContainsKey("handAnimationOverride"),"[원본] clears the hand and drops the key");
        Debug.Log("[Workshop equipment] PASS hand AOC catalog, picker and preview");

        // 6. 패시브 카드: 머리 "1. 스탯형", 칸 statType·value·isPercent·valuePerLevel·메모, 문구 "지금 단계 0: 공격 +5" → 수치 + 한 칸 → 문구가 따라간다 → Ctrl+Z
        var stat=(EquipmentStatPassive)gauntlet.passives[0]; string statId=stat.id, prefix="passives/@"+statId;
        var card=Named("패시브/"+statId);
        Require(card.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="1. 스탯형"),"the card head reads 1. 스탯형");
        foreach(string leaf in new[]{"effect/statType","effect/value","effect/isPercent","effect/valuePerLevel","label"}) Named(prefix+"/"+leaf);
        Require(Caption(prefix+"/label").text=="메모","the label row reads 메모");
        string phrase=Text("패시브/"+statId+"/문구");
        Require(phrase=="지금 단계 0: 공격 +5","the card phrase reads the stage-0 stat ("+phrase+")");
        float raised=stat.effect.value+.1f;   // 고정치 공격은 단위가 없어 한 칸 0.1(아이템 능력치 보정과 같은 Step)
        Child<Button>(prefix+"/effect/value","+").onClick.Invoke(); yield return Frames();
        Require(Text("패시브/"+statId+"/문구")=="지금 단계 0: 공격 +"+WorkshopUI.Shown(raised),"the phrase follows the draft: "+Text("패시브/"+statId+"/문구"));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Text("패시브/"+statId+"/문구")==phrase && !draft.Dirty,"Ctrl+Z restores the phrase");
        capture?.Invoke("6");

        // 7. 패시브 추가(조건형 버프) → LISTS 파일·능력치 칸·살아 있는 두 패시브 → ▲ → 두 파일 order → 새 카드 × → 파일 지움 → 원래 카드 × → 삭제 표시·'패시브 없음'
        // → Ctrl+Z 네 번 → 원래. 상태이상형 추가 → 안내 Note·경고 둘 → [변경 취소]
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
        Click("패시브 추가"); yield return Frames();
        Click("패시브 종류/상태이상형"); yield return Frames();
        var warnings=window.CheckEquipmentWarnings;
        Require(Texts().Any(t=>t.text.StartsWith("지금은 발동하지 않습니다",StringComparison.Ordinal)) &&
            warnings.Contains("상태이상형이 발동하지 않음") && warnings.Contains("상태이상 없음"),"the status passive card warns it never fires: "+string.Join(",",warnings));
        WorkshopStatusCheck.VerifyText("equipment passives");
        Click("변경 취소"); yield return Frames();
        Require(!DraftStore.Unsaved.Any() && gauntlet.passives.Count==1,"revert leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS passive cards, LISTS add·move·remove, undo and the status passive note");

        // 8. 저장: 접촉당 타격 2 → parameters.json에 그 키 하나·상태 줄 반영 시점 → 원본으로 저장 → 키 없음. 이름 "건틀렛Q" → 위치·행 글 → 되돌림.
        // 탭/아이템 → 탭/장비가 건틀렛을 되살리고 ← 뒤로가 아이템으로
        string folder=Path.Combine(ProjectContentStore.Root,draft.entry.Document), file=Path.Combine(folder,"parameters.json");
        bool existed=Directory.Exists(folder);
        Child<Button>("basicHitsPerContact","+").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        var saved=File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : new JObject();
        Require(saved.Count==1 && (string)saved["basicHitsPerContact"]=="2","parameters.json holds the hit count only ("+saved.ToString(Newtonsoft.Json.Formatting.None)+")");
        Require(window.CheckNotice.Contains("평타·손 모양"),"the status line says when it applies ("+window.CheckNotice+")");
        Child<Button>("basicHitsPerContact","원본").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("basicHitsPerContact"),"the original button and save drop the key");
        if(!existed && Directory.Exists(folder) && !Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Any()) Directory.Delete(folder,true);
        string renamed=gauntlet.equipmentName+"Q";
        Child<TMP_InputField>("equipmentName","값").text=renamed; yield return Frames();
        Require(gauntlet.equipmentName==renamed && window.CheckLocation.EndsWith(" › "+renamed,StringComparison.Ordinal),"the location follows the new name ("+window.CheckLocation+")");
        Click("장비/"+gauntletId); yield return Frames();
        Require(ListRows()[0].GetComponentInChildren<TMP_Text>().text==renamed,"the list row follows the new name");
        capture?.Invoke("8");
        Click("변경 취소"); yield return Frames();
        Click("탭/아이템"); yield return Frames();
        Click("탭/장비"); yield return Frames();
        Require(window.CheckPage=="Equipment" && Live()==gauntlet,"the equipment tab reopens the gauntlet");
        Click("뒤로"); yield return Frames();
        Require(window.CheckPage=="Items","back returns to the item screen ("+window.CheckPage+")");
        Require(!DraftStore.Unsaved.Any(),"equipment check leaves nothing unsaved");
        Debug.Log("[Workshop equipment] PASS save, original, name, tab round trip and back");
    }

    private static EquipmentSO Load(string name)
    {
        var data=AssetDatabase.LoadAssetAtPath<EquipmentSO>(Weapons+name+".asset");
        Require(data!=null,"equipment asset "+name);
        return data;
    }
    private static string Id(Object data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static DraftStore.Draft Draft(ScriptableObject data)=>DraftStore.All.Single(d=>d.entry.source==data);
    private static ScriptableObject Live()=>DraftStore.All.SingleOrDefault(d=>d.live)?.entry.source;
    private static Transform Detail()=>GameObject.Find("Equipment detail").transform.Find("Content");
    private static TMP_Text[] Texts()=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy).ToArray();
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
        bool Shown()=>ListRows().Any(r=>r.name=="장비/"+id);
        for(int n=0;n<5 && !Shown();n++){ Click("장비 이전 쪽"); yield return Frames(); }
        for(int n=0;n<5 && !Shown();n++){ Click("장비 다음 쪽"); yield return Frames(); }
        Click("장비/"+id); yield return Frames();
    }
    // 줄의 라벨(FieldRow가 줄의 첫 자식으로 만든다).
    private static TMP_Text Caption(string row)=>Named(row).Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null);
    private static string Text(string name)=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Single(t=>t.gameObject.activeInHierarchy && t.name==name).text;
    private static RectTransform Named(string name)
    {
        var found=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy && t.name==name).ToArray();
        Require(found.Length==1,found.Length+" active objects named '"+name+"'");
        return found[0];
    }
    private static T Child<T>(string parent,string child) where T:Component
    {
        var found=Named(parent).Cast<Transform>().Where(c=>c.name==child && c.gameObject.activeInHierarchy).Select(c=>c.GetComponent<T>()).Where(c=>c!=null).ToArray();
        Require(found.Length==1,found.Length+" '"+child+"' under '"+parent+"'");
        return found[0];
    }
    private static void Click(string name)=>WorkshopStatusCheck.Click(name);
    private static IEnumerator Frames(int count=2)=>WorkshopStatusCheck.Frames(count);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop equipment] "+message);
    }
}
#endif
