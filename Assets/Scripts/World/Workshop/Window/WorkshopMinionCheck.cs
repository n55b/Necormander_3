#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 제작실 플레이어·소환수 화면 검사. WorkshopMonsterCheck 다음에 같은 조건으로 부른다: 실제 DATA(BALANCE/PLAYER·BALANCE/MINION)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// ProjectPlayerTuning·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopItemCheck와 같다).
// P4-1: 1~6(허브 타일로 여는 플레이어 화면과 위치, 묶음 셋의 줄과 표의 필드·종류, 한 칸·원본·고르기·켜기, 저장한 파일, 새 플레이어에 적용,
// 모르는 키는 실행 중 건너뛰고 저장·빌드 검증은 거부).
// P4-2b: 7~14(허브 탭 '전체'와 탭/소환수·진화 트리 목록·헤더 탭 자리와 위치 표시, 네 탭의 줄 = 편집 칸 전부, 자동 공격 한 칸·요약·실행 취소,
// 진화 형태 참조 목록(×·후보·원본과 같으면 키 없음·진화 전 열기), 표 보기의 공유 스킬 칸, 저장과 원본, 이름과 카드 제목, 탭 왕복과 보기 전환 뒤로가기·스킬 탭 그림 칸은 스킬 초안 값).
// 원본 소환수 변경은 원본값으로 되돌려 저장한다.
// 캡처 minions-<n>은 자동 점검이 Logs/Verification에 남긴다. 끝나면 새 파일 두 개(dash.json·summons.json)가 없고 미저장이 없다.
public static class WorkshopMinionCheck
{
    private static readonly string[] OldTitles={"클리어 방 질주 배율","피격 밀림 거리","조준 보정 각도","거리 보정 한도","공격 중 걷기 배율"};
    private static readonly string[] OldKeys={"movement.json/clearedRoomSprint","movement.json/hurtPushDistance","melee.json/aimAssistDegrees",
        "melee.json/reachAssistDistance","melee.json/attackWalkSpeedMultiplier"};

    public static IEnumerator Run(Action<string> capture=null)
    {
        // 앞 단계(몬스터 시험)가 시험장에서 멈췄으면 제작실로 돌아와서 시작한다(이 검사의 실패로 번지지 않게)
        if(WorkshopTrial.Active){ Click("편집으로"); yield return WorkshopStatusCheck.Workshop(); }
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var knobs=ProjectPlayerTuning.Knobs;
        var prefab=WorkshopCatalog.Shared.playerPrefab;
        string folder=Path.Combine(ProjectContentStore.Root,ProjectPlayerTuning.Document);
        string FileOf(string name)=>Path.Combine(folder,name);
        string Read(string name)=>File.Exists(FileOf(name)) ? File.ReadAllText(FileOf(name)) : null;
        string movement=Read("movement.json"), melee=Read("melee.json");
        Require(Read("dash.json")==null && Read("summons.json")==null,"starts without the new player files");
        // 1. 처음 화면 → 게임 콘텐츠 → 허브 타일 '플레이어': 플레이어 화면, 켜진 탭은 허브, 위치 "게임 콘텐츠 › 플레이어"
        Click("처음 화면"); yield return Frames();
        Click("게임 콘텐츠"); yield return Frames();
        Click("플레이어 수치"); yield return Frames();
        Require(window.CheckPage=="Balance","the player tile opens the player screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        Require(WorkshopStatusCheck.Find("게임 콘텐츠")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink,"the header keeps the hub tab lit");
        Require(window.CheckLocation=="게임 콘텐츠 › 플레이어","location reads 게임 콘텐츠 › 플레이어 ("+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("player");
        capture?.Invoke("1");
        // 2. 표의 모든 줄이 owner의 직렬화 필드·종류와 맞고 프리팹 값이 있다. 묶음마다 줄 이름 = 표의 제목(옛 5줄은 키·제목 그대로)
        for(int k=0;k<knobs.Length;k++)
        {
            var n=knobs[k];
            Require(ProjectPlayerTuning.Field(k)!=null,n.key+" is a serialized "+n.kind+" field of "+n.owner.Name);
            Require(ProjectPlayerTuning.Default(k,prefab)!=null,"the player prefab has "+n.owner.Name+"."+n.key);
            Require(ProjectPlayerTuning.Groups.Contains(n.group) && n.file.EndsWith(".json",StringComparison.Ordinal),n.key+" sits in a known group and file");
        }
        Require(knobs.Select(n=>n.key).Distinct().Count()==knobs.Length,"knob keys are unique");
        Require(knobs.Take(5).Select(n=>n.title).SequenceEqual(OldTitles) && knobs.Take(5).Select(n=>n.file+"/"+n.key).SequenceEqual(OldKeys),
            "the first five rows keep the old files, keys and titles");
        int[] counts={5,4,8};
        for(int g=0;g<ProjectPlayerTuning.Groups.Length;g++)
        {
            string group=ProjectPlayerTuning.Groups[g];
            Click("플레이어 묶음/"+group); yield return Frames();
            var expected=knobs.Where(n=>n.group==group).Select(n=>n.title).ToArray();
            var shown=Rows();
            Require(expected.Length==counts[g] && shown.SequenceEqual(expected),group+" rows follow the table ("+string.Join(",",shown)+")");
            WorkshopStatusCheck.VerifyText("player "+group);
        }
        Require(Value("스왑 때 대쉬 공격")=="켜짐" && Value("대기 효과 사용")=="켜짐","toggle rows show the prefab value");
        Require(Value("대쉬 공격을 내는 소환수")=="대기 소환수 ▼","the choice row is a picker on the prefab value ("+Value("대쉬 공격을 내는 소환수")+")");
        capture?.Invoke("2");
        Debug.Log("[Workshop minions] PASS player screen entry, location, table fields and rows");
        // 3. 대쉬 속도 + 한 칸 → 민트·[원본] → 원본 → 다시 +, 소환수 규칙: 고르기(활성 소환수)·켜기(끔), 파생 줄은 대쉬 묶음 값
        int speed=Index("dashSpeed"), duration=Index("dashDuration"), charges=Index("maxCharges");
        double prefabSpeed=Convert.ToDouble(ProjectPlayerTuning.Default(speed,prefab)), dashTime=Convert.ToDouble(ProjectPlayerTuning.Default(duration,prefab));
        string raised=WorkshopUI.Shown(prefabSpeed+.5);
        Click("플레이어 묶음/대쉬"); yield return Frames();
        Press("대쉬 속도"); yield return Frames();
        Require(Value("대쉬 속도")==raised && Caption("대쉬 속도").color==WorkshopUI.Mint && Child<Button>("대쉬 속도","원본")!=null,
            "+ raises the dash speed by one step ("+Value("대쉬 속도")+") and marks the row");
        Require(window.CheckButton("미저장")!=null,"the change counts as unsaved");
        Child<Button>("대쉬 속도","원본").onClick.Invoke(); yield return Frames();
        Require(Value("대쉬 속도")==WorkshopUI.Shown(prefabSpeed) && Caption("대쉬 속도").color==WorkshopUI.Paper && !Named("대쉬 속도").Find("원본").gameObject.activeSelf,
            "[원본] restores the prefab value and hides itself");
        Press("대쉬 속도"); yield return Frames();
        Click("플레이어 묶음/소환수 규칙"); yield return Frames();
        string reach=WorkshopUI.Shown((prefabSpeed+.5)*dashTime);
        string derived=Text("파생");
        Require(derived.Contains("= "+reach+" 유닛"),"the derived line uses the draft dash values ("+derived+")");
        Child<Button>("대쉬 공격을 내는 소환수","값").onClick.Invoke(); yield return Frames();
        Click("값/활성 소환수"); yield return Frames();
        Require(Value("대쉬 공격을 내는 소환수")=="활성 소환수 ▼" && Caption("대쉬 공격을 내는 소환수").color==WorkshopUI.Mint,"the picker writes the active summon");
        Require(Text("파생")==derived,"picking a summon leaves the derived line");
        Child<Button>("스왑 때 대쉬 공격","값").onClick.Invoke(); yield return Frames();
        Require(Value("스왑 때 대쉬 공격")=="꺼짐" && Caption("스왑 때 대쉬 공격").color==WorkshopUI.Mint,"the toggle turns the swap attack off");
        capture?.Invoke("3");
        // 4. 저장: 새 파일 두 개에 바꾼 값만, 옛 두 파일은 그대로, 상태 줄 "다음 플레이어 생성부터"
        Click("프로젝트에 저장"); yield return Frames();
        var dash=JObject.Parse(Read("dash.json") ?? "{}");
        Require(dash.Count==1 && dash["dashSpeed"]?.Type is JTokenType.Float or JTokenType.Integer && Math.Abs((double)dash["dashSpeed"]-(prefabSpeed+.5))<1e-4,
            "dash.json holds the dash speed only ("+dash.ToString(Newtonsoft.Json.Formatting.None)+")");
        var summons=JObject.Parse(Read("summons.json") ?? "{}");
        Require(summons.Count==2 && (string)summons["playerDashAttackSource"]=="ActiveSummon" && summons["swapTriggersSkill"]?.Type==JTokenType.Boolean &&
            !(bool)summons["swapTriggersSkill"],"summons.json holds the picked source by name and the toggle as a bool ("+summons.ToString(Newtonsoft.Json.Formatting.None)+")");
        Require(Read("movement.json")==movement && Read("melee.json")==melee,"saving leaves movement.json and melee.json as they were");
        Require(window.CheckNotice.Contains("다음 플레이어 생성부터") && window.CheckButton("미저장")==null,"the status line says when it applies ("+window.CheckNotice+")");
        capture?.Invoke("4");
        Debug.Log("[Workshop minions] PASS player steps, reset, picker, toggle and save");
        // 5. 비활성 부모 아래의 새 플레이어(Awake 없음)에 적용: 바꾼 세 값만 들어가고 나머지는 프리팹 값
        var holder=new GameObject("QA player holder");
        holder.SetActive(false);
        try
        {
            var clone=Object.Instantiate(prefab,holder.transform);
            new ProjectPlayerTuning().ApplyTo(clone);
            var dodge=clone.GetComponentInChildren<MeleeDodgeController>(true);
            var skills=clone.GetComponentInChildren<PlayerSkillController>(true);
            Require((float)Field(dodge,"dashSpeed")==(float)(prefabSpeed+.5),"ApplyTo writes the dash speed ("+Field(dodge,"dashSpeed")+")");
            Require(dodge.DashAttackSource==MeleeDodgeController.PlayerDashAttackSource.ActiveSummon,"ApplyTo writes the dash attack source");
            Require(!(bool)Field(skills,"swapTriggersSkill"),"ApplyTo writes the swap toggle");
            Require((int)Field(dodge,"maxCharges")==(int)ProjectPlayerTuning.Default(charges,prefab),"values without DATA keep the prefab value");
        }
        finally { Object.Destroy(holder); }
        // 6. 모르는 키: 실행 중에는 그 값만 건너뛰고, 저장과 빌드 검증은 거부한다 → 키를 지우고 세 값을 원본으로 저장 → 새 파일 두 개 없음
        var unknown=(JObject)summons.DeepClone(); unknown["zzz"]=1;
        File.WriteAllText(FileOf("summons.json"),ProjectContentStore.Json(unknown));
        var lenient=new ProjectPlayerTuning();
        int source=Index("playerDashAttackSource"), trigger=Index("swapTriggersSkill");
        Require((string)lenient.Value(source)=="ActiveSummon" && lenient.Value(trigger)?.Type==JTokenType.Boolean && lenient.Value(speed)!=null,
            "an unknown key is skipped at run time and the other values stay");
        string rejected=null;
        try{ ProjectWorldValidation.ValidatePublished(WorkshopCatalog.Shared); }
        catch(InvalidDataException error){ rejected=error.Message; }
        Require(rejected!=null && rejected.Contains("zzz"),"build validation rejects the unknown key ("+rejected+")");
        Click("프로젝트에 저장"); yield return Frames();
        Require(window.CheckNotice.Contains("제작판을 갱신하세요") && Read("summons.json").Contains("zzz"),"saving refuses and keeps the unknown key ("+window.CheckNotice+")");
        File.WriteAllText(FileOf("summons.json"),ProjectContentStore.Json(summons));
        Click("플레이어 묶음/대쉬"); yield return Frames();
        Child<Button>("대쉬 속도","원본").onClick.Invoke(); yield return Frames();
        Click("플레이어 묶음/소환수 규칙"); yield return Frames();
        Child<Button>("대쉬 공격을 내는 소환수","원본").onClick.Invoke(); yield return Frames();
        Child<Button>("스왑 때 대쉬 공격","원본").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(Read("dash.json")==null && Read("summons.json")==null,"resetting the three values and saving removes both new files");
        Require(Read("movement.json")==movement && Read("melee.json")==melee && window.CheckButton("미저장")==null,"the old files stay and nothing is unsaved");
        Click("플레이어 묶음/이동·공격"); yield return Frames();   // 다음 검사·화면 묶음이 첫 묶음에서 시작하게
        Debug.Log("[Workshop minions] PASS ApplyTo, lenient read and strict validation");
        yield return MinionScreen(window,capture);
    }

    private const string MainMinions="Assets/SOData/Minion/Main/";
    private static IEnumerator MinionScreen(RoomWorkshopWindow window,Action<string> capture)
    {
        var dash=Minion("DashDoll"); var ice=Minion("IceMage"); var fighter=Minion("Fighter"); var knight=Minion("Knight");
        var champion=Minion("Champion"); var warrior=Minion("Warrior"); var warlord=Minion("Warlord");
        string fighterId=Id(fighter), knightId=Id(knight), warriorId=Id(warrior), championId=Id(champion);
        // 7. 처음 화면 → 게임 콘텐츠(허브 탭 캡션 "전체") → 탭/소환수: 진화 트리 7행, 행 그림 = minionIcon, 탭 켜짐, 헤더 탭 다섯의 자리와 위치 표시
        Click("처음 화면"); yield return Frames();
        Click("게임 콘텐츠"); yield return Frames();
        Require(WorkshopStatusCheck.Find("게임 콘텐츠")?.GetComponentInChildren<TMP_Text>().text=="전체","the hub tab reads 전체 under its fixed id");
        Click("탭/소환수"); yield return Frames();
        Require(window.CheckPage=="Minions","the minion tab opens the minion screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        var tree=new[]{dash,ice,fighter,knight,champion,warrior,warlord};
        string[] titles={dash.minionName,ice.minionName,fighter.minionName,"└ "+knight.minionName,"  └ "+champion.minionName,"└ "+warrior.minionName,"  └ "+warlord.minionName};
        var rows=ListRows();
        Require(rows.Select(r=>r.name).SequenceEqual(tree.Select(m=>"소환수/"+Id(m))) && rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text).SequenceEqual(titles),
            "rows follow the evolution tree: "+string.Join(" | ",rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text)));
        for(int i=0;i<tree.Length;i++)
            Require(rows[i].transform.Find("Icon")?.Find("Art")?.GetComponent<Image>()?.sprite==tree[i].minionIcon,"row "+tree[i].name+" shows its minion icon");
        Require(WorkshopStatusCheck.Find("탭/소환수")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink,"the header lights the minion tab");
        yield return Select(Id(dash));
        var tabs=window.CheckHeaderTabs; float limit=((RectTransform)window.CheckButton("단축키").transform).anchoredPosition.x-4, end=0;
        foreach(var tab in tabs)
        {
            var r=(RectTransform)tab.transform;
            Require(r.anchoredPosition.x>=end,tab.name+" does not overlap the tab before it");
            end=r.anchoredPosition.x+r.sizeDelta.x;
        }
        Require(tabs.Length==5 && end<=limit,tabs.Length+" tabs end at x"+end+" before the help button (x"+limit+")");
        Require(window.CheckText("위치")!=null,"the location label stays on the minion screen ("+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("minions");
        capture?.Invoke("7");
        Debug.Log("[Workshop minions] PASS minion tree, icons, header tabs and location");
        // 8. 기본·자동 공격·대쉬·대기 효과 탭의 줄 = 전사 문서의 편집 칸 전부. 지운 필드·연출 배선 칸·필드 없음 줄이 없다
        yield return Select(fighterId);
        var editable=ProjectParameters.Fields(fighter).Where(f=>!f.readOnly).Select(f=>f.path).ToHashSet();
        var shown=new System.Collections.Generic.HashSet<string>();
        foreach(string tab in new[]{"기본","자동 공격","대쉬","대기 효과"})
        {
            Click("소환수 탭/"+tab); yield return Frames();
            shown.UnionWith(Detail().Cast<Transform>().Select(t=>t.name).Where(editable.Contains));
            Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),tab+" tab has no missing field rows");
            WorkshopStatusCheck.VerifyText("minion "+tab);
        }
        Require(shown.SetEquals(editable),"the four tabs cover every editable field; missing: "+string.Join(",",editable.Except(shown)));
        Require(!editable.Any(p=>p.Contains("lengthMultiplier") || p.Contains("internalCooldown") || p=="finisher/minionOffsetFromHitBox" ||
            p.StartsWith("skillAnim/sequence",StringComparison.Ordinal) || p.EndsWith("hitEvent",StringComparison.Ordinal)),"deleted fields and animation wiring stay out: "+string.Join(",",editable));
        capture?.Invoke("8");
        // 9. 자동 공격 탭: 피해 배율 + 한 칸 = +0.1, 요약 본문의 1타 줄이 초안을 따른다, Ctrl+Z 두 번
        Click("소환수 탭/자동 공격"); yield return Frames();
        float multiplier=fighter.finisher.damageMultiplier;
        Child<Button>("finisher/damageMultiplier","+").onClick.Invoke(); yield return Frames();
        Require(Mathf.Abs(fighter.finisher.damageMultiplier-(multiplier+.1f))<1e-4f,"+ steps the auto attack multiplier by 0.1 ("+multiplier+"→"+fighter.finisher.damageMultiplier+")");
        Require(Text("요약 본문").Contains("1타 = 공격력 × "+WorkshopUI.Shown(multiplier+.1)),"the summary follows the draft: "+Text("요약 본문"));
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(fighter.finisher.damageMultiplier==multiplier,"Ctrl+Z restores the multiplier");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"a second Ctrl+Z says nothing is left");
        capture?.Invoke("9");
        Debug.Log("[Workshop minions] PASS tab rows cover the fields, one step, summary and undo");
        // 10. 진화: 전사 기본 탭의 진화 형태는 참조 목록 줄(스테퍼 아님) → 무사 × → 후보는 무사 하나(용사·장수는 다른 진화 전이 있음)
        // → 다시 넣으면 원본과 같아 키 없음 → 기사의 진화 전 [열기] → 전사
        Click("소환수 탭/기본"); yield return Frames();
        var draft=Draft(fighter); var field=draft.byPath["evolutions"];
        var list=Named("evolutions");
        Require(list.Cast<Transform>().Any(c=>c.name=="evolutions/×/0") && list.Find("값")==null,"evolutions is a reference list row, not a stepper");
        Require(draft.Value(field)==knightId+","+warriorId,"the fighter evolves into the knight and the warrior ("+draft.Value(field)+")");
        Click("evolutions/×/1"); yield return Frames();
        var caption=Named("evolutions").Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null);
        Require(draft.values["evolutions"]?.ToString()==knightId && caption.color==WorkshopUI.Mint,"× drops the warrior and marks the row");
        Child<Button>("evolutions","추가").onClick.Invoke(); yield return Frames();
        var options=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid").Select(b=>b.name).ToArray();
        Require(options.SequenceEqual(new[]{"추가/"+warrior.minionName}),"the add picker offers only the warrior: "+string.Join(", ",options));
        capture?.Invoke("10");
        Click("추가/"+warrior.minionName); yield return Frames();
        Require(!draft.Changed(field) && !draft.Dirty,"adding the warrior back matches the original and leaves no key");
        yield return Select(knightId);
        Click("진화 전/"+draft.entry.Document); yield return Frames();
        Require(Live()==fighter,"the evolves-from button opens the fighter");
        Debug.Log("[Workshop minions] PASS evolution reference list, candidates and evolves-from");
        // 11. 표 보기: 7행·묶음 셋, [스킬] 기사·용사의 공유 스킬 칸은 노란색, 기사 쿨타임 8 → 스킬 초안만 미저장이고 용사 칸도 8 → 스킬 초안 되돌림
        Click("표 보기"); yield return Frames();
        Require(TableRows().Length==7,"the table shows the seven minions ("+TableRows().Length+")");
        foreach(string group in new[]{"자동 공격","대쉬","스킬"}){ Click("표 묶음/"+group); yield return Frames(); WorkshopStatusCheck.VerifyText("minion table "+group); }
        Color warn=new Color32(255,176,64,255);
        Require(Label("표/"+knightId+"/skill").color==warn && Label("표/"+championId+"/skill").color==warn && Label("표/"+fighterId+"/skill").color!=warn,
            "the shared knight·champion skill is yellow and the fighter's is not");
        var breaker=knight.minionSkill; float cooldown=breaker.cooldownTime;
        Child<Button>("표/"+knightId+"/skill:cooldownTime","값").onClick.Invoke(); yield return Frames();
        var cell=Child<TMP_InputField>("표/"+knightId+"/skill:cooldownTime","값 입력");
        cell.text="8"; cell.onEndEdit.Invoke(cell.text); yield return Frames();
        var skill=DraftStore.All.Single(d=>d.entry.source==breaker);
        Require(skill.Dirty && skill.values["cooldownTime"]?.ToString()=="8" && !skill.live && !Draft(knight).Dirty,"the knight row writes the shared skill draft only");
        Require(Value("표/"+championId+"/skill:cooldownTime")=="8","the champion row shows the same skill draft");
        capture?.Invoke("11");
        DraftStore.Revert(skill);
        Click("표 묶음/스킬"); yield return Frames();
        Require(Value("표/"+championId+"/skill:cooldownTime")==WorkshopUI.Shown(cooldown) && !DraftStore.Unsaved.Any(),"reverting the skill draft restores both rows");
        Click("상세 보기"); yield return Frames();
        Debug.Log("[Workshop minions] PASS table groups and the shared skill cell");
        // 12. 저장: 전사 자동 공격 피해 배율 0.6 → DATA에 그 키, 상태 줄 "바로" → 원본으로 저장 → 키 없음
        yield return Select(fighterId);
        Click("소환수 탭/자동 공격"); yield return Frames();
        string folder=Path.Combine(ProjectContentStore.Root,Draft(fighter).entry.Document), file=Path.Combine(folder,"parameters.json");
        bool existed=Directory.Exists(folder);
        Child<Button>("finisher/damageMultiplier","값").onClick.Invoke(); yield return Frames();
        var typed=Child<TMP_InputField>("finisher/damageMultiplier","값 입력");
        typed.text="0.6"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(file) && (string)JObject.Parse(File.ReadAllText(file))["finisher/damageMultiplier"]=="0.6","the auto attack multiplier is saved to DATA");
        Require(window.CheckNotice.Contains("바로"),"the status line says it applies right away ("+window.CheckNotice+")");
        Child<Button>("finisher/damageMultiplier","원본").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("finisher/damageMultiplier"),"the original button and save drop the key");
        if(!existed && Directory.Exists(folder) && !Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Any()) Directory.Delete(folder,true);
        capture?.Invoke("12");
        // 13. 이름: 전사(번역 있음)는 번역 Note가 보이고 [번역 열기]가 없다. 이름 칸 → 경고 없음, 위치 끝이 새 이름.
        // 기사(번역·itemName 없음)는 이름 칸이 카드 제목이 되고 '카드 이름이 이름과 다름' 경고가 없다
        Click("소환수 탭/기본"); yield return Frames();
        Require(Texts().Any(t=>t.text.StartsWith("카드 이름은 번역 표가 정합니다",StringComparison.Ordinal)) && WorkshopStatusCheck.Find("번역 열기")==null,
            "a translated card name shows the note and no open-translation button");
        string renamed=fighter.minionName+"Q";
        Child<TMP_InputField>("minionName","값").text=renamed; yield return Frames();
        Require(fighter.minionName==renamed && Warnings()==0 && window.CheckLocation.EndsWith(" › "+renamed,StringComparison.Ordinal),
            "renaming the fighter warns nothing and the location follows ("+window.CheckLocation+", "+Warnings()+")");
        capture?.Invoke("13");
        Click("변경 취소"); yield return Frames();
        yield return Select(knightId);
        renamed=knight.minionName+"Q";
        Child<TMP_InputField>("minionName","값").text=renamed; yield return Frames();
        Require(Text("요약 본문").StartsWith("카드 제목: "+renamed,StringComparison.Ordinal) && Warnings()==0 && !Texts().Any(t=>t.text.StartsWith("카드 이름은 번역",StringComparison.Ordinal)),
            "the knight card title follows its name: "+Text("요약 본문"));
        Click("변경 취소"); yield return Frames();
        Debug.Log("[Workshop minions] PASS save, original, names and card titles");
        // 14. 탭 왕복: 대쉬 탭에서 탭/아이템 → 탭/소환수가 기사·대쉬 탭을 되살린다. 보기 전환(소환수 → 스킬)은 뒤로가기 기록이다
        Click("소환수 탭/대쉬"); yield return Frames();
        Click("탭/아이템"); yield return Frames();
        Click("탭/소환수"); yield return Frames();
        bool DashLit()=>WorkshopStatusCheck.Find("소환수 탭/대쉬")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink;
        Require(Live()==knight && GameObject.Find("Minion detail")!=null && DashLit(),"the minion tab reopens the knight on the dash tab");
        Click("소환수 보기/스킬"); yield return Frames();
        Require(GameObject.Find("Skill detail")!=null && Live()==knight.minionSkill && window.CheckLocation.Contains(" › 스킬 › "),
            "the skill view opens the knight's skill ("+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("minion skills");
        capture?.Invoke("14");
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Minion detail")!=null && Live()==knight && DashLit(),"back returns to the minion view on the knight and its dash tab");
        // 스킬 탭의 그림 칸은 live가 아닌 스킬 초안의 값을 보인다(살아 있는 스킬은 저장값 그대로): [기본] → '비어 있음' → 변경 취소(스킬 초안)
        Click("소환수 탭/스킬"); yield return Frames();
        var icon=knight.minionSkill.icon;
        Child<Button>("icon","기본").onClick.Invoke(); yield return Frames();
        Require(icon!=null && knight.minionSkill.icon==icon && Named("icon").GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="비어 있음"),
            "the skill tab icon row shows the skill draft while the skill keeps its saved icon");
        Click("변경 취소"); yield return Frames();
        Click("소환수 탭/기본"); yield return Frames();
        Require(!DraftStore.Unsaved.Any(),"minion check leaves nothing unsaved");
        Debug.Log("[Workshop minions] PASS tab round trip and view back history");
    }
    private static MainMinionDataSO Minion(string name)
    {
        var data=AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(MainMinions+name+" Minion.asset");
        Require(data!=null,"minion asset "+name);
        return data;
    }
    private static string Id(ScriptableObject data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static DraftStore.Draft Draft(ScriptableObject data)=>DraftStore.All.Single(d=>d.entry.source==data);
    private static ScriptableObject Live()=>DraftStore.All.SingleOrDefault(d=>d.live)?.entry.source;
    private static Transform Detail()=>GameObject.Find("Minion detail").transform.Find("Content");
    private static TMP_Text[] Texts()=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy).ToArray();
    private static TMP_Text Label(string name)=>Texts().Single(t=>t.name==name);
    // 목록 행("소환수/<GUID>"), 위에서 아래 순.
    private static Button[] ListRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="소환수 목록").OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();
    // 표 보기의 이름 칸 버튼("표/<GUID>").
    private static Button[] TableRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("표/",StringComparison.Ordinal) && b.name.Count(c=>c=='/')==1).ToArray();
    // 경고 줄의 "⚠ n"(없으면 0).
    private static int Warnings()
    {
        var count=GameObject.Find("경고 줄").GetComponentsInChildren<TMP_Text>().FirstOrDefault(t=>t.text.StartsWith("⚠ ",StringComparison.Ordinal));
        return count!=null ? int.Parse(count.text.Substring(2)) : 0;
    }
    // 그 행이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다.
    private static IEnumerator Select(string id)
    {
        bool Shown()=>ListRows().Any(r=>r.name=="소환수/"+id);
        for(int n=0;n<5 && !Shown();n++){ Click("소환수 이전 쪽"); yield return Frames(); }
        for(int n=0;n<5 && !Shown();n++){ Click("소환수 다음 쪽"); yield return Frames(); }
        Click("소환수/"+id); yield return Frames();
    }

    private static int Index(string key)=>Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key==key);
    private static object Field(Component owner,string name)=>owner.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(owner);
    // 플레이어 화면의 줄 이름(= 제목), 위에서 아래 순.
    private static string[] Rows()
    {
        var titles=ProjectPlayerTuning.Knobs.Select(n=>n.title).ToHashSet();
        return Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy && titles.Contains(t.name))
            .OrderBy(t=>-t.anchoredPosition.y).Select(t=>t.name).ToArray();
    }
    private static void Press(string row)=>Child<Button>(row,"+").onClick.Invoke();
    private static string Value(string row)=>Child<Button>(row,"값").GetComponentInChildren<TMP_Text>().text;
    private static TMP_Text Caption(string row)=>Named(row).Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null && t.text==row);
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
        if(!condition) throw new InvalidOperationException("[Workshop minions] "+message);
    }
}
#endif
