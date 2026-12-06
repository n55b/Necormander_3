#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
// P4-2b: 7~14(허브 탭 '전체'와 탭/소환수·진화 트리 목록·헤더 탭 자리와 위치(켜진 탭 이름표, P5-2), 네 탭의 줄 = 편집 칸 전부, 자동 공격 한 칸·요약·실행 취소,
// 진화 형태 참조 목록(×·후보·원본과 같으면 키 없음·진화 전 열기), 표 보기의 공유 스킬 칸, 저장과 원본, 이름과 카드 제목, 탭 왕복과 보기 전환 뒤로가기·스킬 탭 그림 칸은 스킬 초안 값).
// P4-3: 15~19(스킬 탭의 공유 Note·전용 분리·스킬 초안만 미저장, 이 소환수 전용으로 분리와 정리, 스킬 보기 필터·복제·삭제·복원·파일까지 지우기,
// 쓰는 스킬의 삭제 막힘과 참조 버튼, 대쉬 배지(대쉬 탭·요약·DashState·표 상태 열의 live 아닌 행)).
// P4-4a: 20~23(현현 효과 카드의 확률 한 칸·입력, [+ 효과 추가]의 LISTS 파일과 대표 상태·▲·×·실행 취소, 행 없는 전사, 일괄 확률 미리보기·취소·적용).
// P4-4b: 24~29(새 소환수 생성 창의 꺼짐·켜짐과 DATA, 진화 형태가 막는 삭제·참조 버튼, 새 소환수 삭제·세이브 해석·복원, [시험 짝] 창과 F6 시험장의 두 칸·도구막대 소환수 실황,
// [활성 칸 바꾸기]는 스왑 경로가 아님, 시험 중 칸 고르기·같은 계열 맞바꾸기, 편집으로 복귀).
// 원본 소환수 변경은 원본값으로 되돌려 저장하고 만든 스킬 변형·새 소환수는 지운다.
// 캡처 minions-<n>은 자동 점검이 Logs/Verification에 남긴다. DATA는 시작 스냅숏과 비교하고(기획 값이 있어도 돈다) 단계 뒤 복원은 자동 점검의 Stage가 맡는다. 끝나면 미저장이 없다.
public static class WorkshopMinionCheck
{
    private static readonly string[] OldTitles={"클리어 방 질주 배율","피격 밀림 거리","조준 보정 각도","거리 보정 한도","공격 중 걷기 배율"};
    private static readonly string[] OldKeys={"movement.json/clearedRoomSprint","movement.json/hurtPushDistance","melee.json/aimAssistDegrees",
        "melee.json/reachAssistDistance","melee.json/attackWalkSpeedMultiplier"};

    public static IEnumerator Run(Action<string> capture=null)
    {
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var knobs=ProjectPlayerTuning.Knobs;
        var prefab=WorkshopCatalog.Shared.playerPrefab;
        string folder=Path.Combine(ProjectContentStore.Root,ProjectPlayerTuning.Document);
        string FileOf(string name)=>Path.Combine(folder,name);
        string Read(string name)=>File.Exists(FileOf(name)) ? File.ReadAllText(FileOf(name)) : null;
        string movement=Read("movement.json"), melee=Read("melee.json");
        // 기획 값(예: 12/04 교대 쿨 8초)이 있을 수 있어 비어 있다고 가정하지 않는다. 이 검사가 쓰는 두 파일의 시작 내용을 기억해 바뀐 키만 본다.
        var dashBase=WorkshopStatusCheck.Json(FileOf("dash.json")); var summonsBase=WorkshopStatusCheck.Json(FileOf("summons.json"));
        string[] Changed(JObject start,string name)=>WorkshopStatusCheck.Changed(start,FileOf(name));
        string[] summonKeys={"playerDashAttackSource","swapTriggersSkill"};
        // 1. 처음 화면 → 게임 콘텐츠 → 허브 타일 '플레이어': 플레이어 화면, 켜진 탭은 허브, 위치 "게임 콘텐츠 › 플레이어"
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Click("플레이어 수치"); yield return Frames();
        Require(window.CheckPage=="Balance","the player tile opens the player screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        Require(WorkshopStatusCheck.Screen()=="플레이어 ▼","the screen picker reads the player screen ("+WorkshopStatusCheck.Screen()+")");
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
        int[] counts={5,4,10,5};
        for(int g=0;g<ProjectPlayerTuning.Groups.Length;g++)
        {
            string group=ProjectPlayerTuning.Groups[g];
            Click("플레이어 묶음/"+group); yield return Frames();
            var expected=knobs.Where(n=>n.group==group).Select(n=>n.title).ToArray();
            var shown=Rows();
            Require(expected.Length==counts[g] && shown.SequenceEqual(expected),group+" rows follow the table ("+string.Join(",",shown)+")");
            WorkshopStatusCheck.VerifyText("player "+group);
        }
        Click("플레이어 묶음/소환수 규칙"); yield return Frames();
        Require(Value("스왑 때 대쉬 공격")=="켜짐" && Value("현현 효과 사용")=="켜짐","toggle rows show the prefab value");
        Require(Value("대쉬 공격을 내는 소환수")=="현현 소환수 ▼","the choice row is a picker on the prefab value ("+Value("대쉬 공격을 내는 소환수")+")");
        capture?.Invoke("2");
        Debug.Log("[Workshop minions] PASS player screen entry, location, table fields and rows");
        // 3. 대쉬 속도 + 한 칸 → 민트·[원본] → 원본 → 다시 +, 소환수 규칙: 고르기(대기 소환수)·켜기(끔), 파생 줄은 대쉬 묶음 값
        int speed=Index("dashSpeed"), duration=Index("dashDuration"), charges=Index("maxCharges");
        double prefabSpeed=Convert.ToDouble(ProjectPlayerTuning.Default(speed,prefab)), dashTime=Convert.ToDouble(ProjectPlayerTuning.Default(duration,prefab));
        // 첫 +는 지금 보이는 값(DATA dash.json에 기획 값이 있으면 그 값)에서 한 칸 오른다. [원본] 뒤의 +부터는 프리팹 값에서 오른다.
        var startSpeed=new ProjectPlayerTuning().Value(speed);
        string raised=WorkshopUI.Shown((startSpeed!=null ? (double)startSpeed : prefabSpeed)+.5);
        Click("플레이어 묶음/대쉬"); yield return Frames();
        Step("대쉬 속도"); yield return Frames();
        Require(Value("대쉬 속도")==raised && Caption("대쉬 속도").color==WorkshopUI.Mint && Child<Button>("대쉬 속도","원본")!=null,
            "+ raises the dash speed by one step ("+Value("대쉬 속도")+") and marks the row");
        Require(window.CheckButton("미저장")!=null,"the change counts as unsaved");
        Press(Child<Button>("대쉬 속도","원본")); yield return Frames();
        Require(Value("대쉬 속도")==WorkshopUI.Shown(prefabSpeed) && Caption("대쉬 속도").color==WorkshopUI.Paper && !Named("대쉬 속도").Find("원본").gameObject.activeSelf,
            "[원본] restores the prefab value and hides itself");
        Step("대쉬 속도"); yield return Frames();
        Click("플레이어 묶음/소환수 규칙"); yield return Frames();
        string reach=WorkshopUI.Shown((prefabSpeed+.5)*dashTime);
        string derived=Text("파생");
        Require(derived.Contains("= "+reach+" 유닛"),"the derived line uses the draft dash values ("+derived+")");
        Press(Child<Button>("대쉬 공격을 내는 소환수","값")); yield return Frames();
        Click("값/대기 소환수"); yield return Frames();
        Require(Value("대쉬 공격을 내는 소환수")=="대기 소환수 ▼" && Caption("대쉬 공격을 내는 소환수").color==WorkshopUI.Mint,"the picker writes the standby summon");
        Require(Text("파생")==derived,"picking a summon leaves the derived line");
        Press(Child<Button>("스왑 때 대쉬 공격","값")); yield return Frames();
        Require(Value("스왑 때 대쉬 공격")=="꺼짐" && Caption("스왑 때 대쉬 공격").color==WorkshopUI.Mint,"the toggle turns the swap attack off");
        capture?.Invoke("3");
        // 4. 저장: 새 파일 두 개에 바꾼 값만, 옛 두 파일은 그대로, 상태 줄 "다음 플레이어 생성부터"
        Click("프로젝트에 저장"); yield return Frames();
        var dash=WorkshopStatusCheck.Json(FileOf("dash.json"));
        Require(Changed(dashBase,"dash.json").SequenceEqual(new[]{"dashSpeed"}) && dash["dashSpeed"]?.Type is JTokenType.Float or JTokenType.Integer && Math.Abs((double)dash["dashSpeed"]-(prefabSpeed+.5))<1e-4,
            "saving changes the dash speed only in dash.json ("+dash.ToString(Newtonsoft.Json.Formatting.None)+")");
        var summons=WorkshopStatusCheck.Json(FileOf("summons.json"));
        Require(Changed(summonsBase,"summons.json").All(summonKeys.Contains) && (string)summons["playerDashAttackSource"]=="StandbySummon" && summons["swapTriggersSkill"]?.Type==JTokenType.Boolean &&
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
            // 필드는 ProjectPlayerTuning의 표(Knobs)가 가리키는 것을 읽는다: 필드 이름이 바뀌면 2의 표 검사가 먼저 잡는다
            object Tuned(Component owner,string key)=>ProjectPlayerTuning.Field(Index(key)).GetValue(owner);
            Require((float)Tuned(dodge,"dashSpeed")==(float)(prefabSpeed+.5),"ApplyTo writes the dash speed ("+Tuned(dodge,"dashSpeed")+")");
            Require(dodge.DashAttackSource==MeleeDodgeController.PlayerDashAttackSource.StandbySummon,"ApplyTo writes the dash attack source");
            Require(!(bool)Tuned(skills,"swapTriggersSkill"),"ApplyTo writes the swap toggle");
            Require(new ProjectPlayerTuning().Value(charges)!=null || (int)Tuned(dodge,"maxCharges")==(int)ProjectPlayerTuning.Default(charges,prefab),"values without DATA keep the prefab value");
        }
        finally { Object.Destroy(holder); }
        // 6. 모르는 키: 실행 중에는 그 값만 건너뛰고, 저장과 빌드 검증은 거부한다 → 키를 지우고 세 값을 원본으로 저장 → 새 파일 두 개 없음
        var unknown=(JObject)summons.DeepClone(); unknown["zzz"]=1;
        File.WriteAllText(FileOf("summons.json"),ProjectContentStore.Json(unknown));
        var lenient=new ProjectPlayerTuning();
        int source=Index("playerDashAttackSource"), trigger=Index("swapTriggersSkill");
        Require((string)lenient.Value(source)=="StandbySummon" && lenient.Value(trigger)?.Type==JTokenType.Boolean && lenient.Value(speed)!=null,
            "an unknown key is skipped at run time and the other values stay");
        string rejected=null;
        try{ ProjectWorldValidation.ValidatePublished(WorkshopCatalog.Shared); }
        catch(InvalidDataException error){ rejected=error.Message; }
        Require(rejected!=null && rejected.Contains("zzz"),"build validation rejects the unknown key ("+rejected+")");
        Click("프로젝트에 저장"); yield return Frames();
        Require(window.CheckNotice.Contains("제작판을 갱신하세요") && Read("summons.json").Contains("zzz"),"saving refuses and keeps the unknown key ("+window.CheckNotice+")");
        File.WriteAllText(FileOf("summons.json"),ProjectContentStore.Json(summons));
        Click("플레이어 묶음/대쉬"); yield return Frames();
        Press(Child<Button>("대쉬 속도","원본")); yield return Frames();
        Click("플레이어 묶음/소환수 규칙"); yield return Frames();
        Press(Child<Button>("대쉬 공격을 내는 소환수","원본")); yield return Frames();
        Press(Child<Button>("스왑 때 대쉬 공격","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        // [원본]은 프리팹 값이라 그 키를 지운다(기획 값이 있었어도). 다른 키는 시작 그대로다
        Require(!WorkshopStatusCheck.Json(FileOf("dash.json")).ContainsKey("dashSpeed") && Changed(dashBase,"dash.json").All(k=>k=="dashSpeed") &&
            !summonKeys.Any(WorkshopStatusCheck.Json(FileOf("summons.json")).ContainsKey) && Changed(summonsBase,"summons.json").All(summonKeys.Contains),
            "resetting the three values and saving drops their keys and keeps the rest of dash.json and summons.json");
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
        // 7. 처음 화면 → 게임 콘텐츠(화면 고르기 캡션 "전체") → 탭/소환수: 진화 트리 7행, 행 그림 = minionIcon, 캡션 '소환수 ▼', 위치 표시가 보인다
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Require(WorkshopStatusCheck.Screen()=="전체 ▼","the hub reads 전체 in the screen picker ("+WorkshopStatusCheck.Screen()+")");
        yield return WorkshopStatusCheck.Tab("탭/소환수");
        Require(window.CheckPage=="Minions","the minion tab opens the minion screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        var tree=new[]{dash,ice,fighter,knight,champion,warrior,warlord};
        string[] titles={dash.minionName,ice.minionName,fighter.minionName,"└ "+knight.minionName,"  └ "+champion.minionName,"└ "+warrior.minionName,"  └ "+warlord.minionName};
        var rows=ListRows();
        Require(rows.Select(r=>r.name).SequenceEqual(tree.Select(m=>"소환수/"+Id(m))) && rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text).SequenceEqual(titles),
            "rows follow the evolution tree: "+string.Join(" | ",rows.Select(r=>r.GetComponentInChildren<TMP_Text>().text)));
        for(int i=0;i<tree.Length;i++)
            Require((rows[i].transform.Find("Icon/Art") is Transform art && art.TryGetComponent(out Image picture) ? picture.sprite : null)==tree[i].minionIcon,"row "+tree[i].name+" shows its minion icon");
        yield return Select(Id(dash));
        WorkshopPresentationCheck.RequireScreenPick(window,"소환수");
        WorkshopStatusCheck.VerifyText("minions");
        capture?.Invoke("7");
        Debug.Log("[Workshop minions] PASS minion tree, icons, header tabs and location");
        // 8. 기본·자동 공격·대쉬·현현 효과 탭의 줄 = 전사 문서의 편집 칸 전부. 지운 필드·연출 배선 칸·필드 없음 줄이 없다
        yield return Select(fighterId);
        var editable=ProjectParameters.Fields(fighter).Where(f=>!f.readOnly).Select(f=>f.path).ToHashSet();
        var shown=new System.Collections.Generic.HashSet<string>();
        foreach(string tab in new[]{"기본","자동 공격","대쉬","현현 효과"})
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
        Press(Child<Button>("finisher/damageMultiplier","+")); yield return Frames();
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
        // 강화 줄 아래 '강화 카드'는 게임의 강화 카드 문구(MinionEnhance.DescribeNext)이고 게임이 곱하는 대쉬 배율 줄이 있다(X25-19)
        Require(Texts().Any(t=>t.name=="강화 카드" && t.text=="강화 카드: "+MinionEnhance.DescribeNext(fighter,0) && t.text.Contains("대쉬 피해")),
            "the enhance card line shows the game's card text with the dash line: "+string.Join(" | ",Texts().Where(t=>t.name=="강화 카드").Select(t=>t.text)));
        var draft=Draft(fighter); var field=draft.byPath["evolutions"];
        var list=Named("evolutions");
        Require(list.Cast<Transform>().Any(c=>c.name=="evolutions/×/0") && list.Find("값")==null,"evolutions is a reference list row, not a stepper");
        Require(draft.Value(field)==knightId+","+warriorId,"the fighter evolves into the knight and the warrior ("+draft.Value(field)+")");
        Click("evolutions/×/1"); yield return Frames();
        var caption=Named("evolutions").Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null);
        Require(draft.values["evolutions"]?.ToString()==knightId && caption.color==WorkshopUI.Mint,"× drops the warrior and marks the row");
        Press(Child<Button>("evolutions","추가")); yield return Frames();
        var options=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid").Select(b=>b.name).ToArray();
        Require(options.SequenceEqual(new[]{"추가/"+warrior.minionName}),"the add picker offers only the warrior: "+string.Join(", ",options));
        capture?.Invoke("10");
        Click("추가/"+warrior.minionName); yield return Frames();
        Require(!draft.Changed(field) && !draft.Dirty,"adding the warrior back matches the original and leaves no key");
        // 진화 형태 넷(미저장): 진화 보상 카드는 RewardSelectionUI.CardCount장이라 넷째부터 나오지 않는다는 경고. 기사를 골라 전사 초안이 live가 아니어도
        // 경고는 초안 값(DraftStore.Pending)으로 본다(X25-6·X25-1). 원소 넷은 후보 고르기로 넣을 수 없어(다른 진화 전이 있음) 초안에 바로 쓴다
        DraftStore.Set(draft,field,string.Join(",",knightId,warriorId,championId,Id(warlord)));
        yield return Select(knightId);
        string many="진화 형태 "+(RewardSelectionUI.CardCount+1)+"개 이상";
        Require(!draft.live && WarningTitles(draft.entry).Contains(many),"four unsaved evolutions warn that the fourth never shows: "+string.Join(",",WarningTitles(draft.entry)));
        DraftStore.Revert(draft);
        Require(!draft.Dirty && !WarningTitles(draft.entry).Contains(many),"reverting the fighter drops the warning");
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
        Press(Child<Button>("표/"+knightId+"/skill:cooldownTime","값")); yield return Frames();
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
        string file=Path.Combine(ProjectContentStore.Root,Draft(fighter).entry.Document,"parameters.json");
        Press(Child<Button>("finisher/damageMultiplier","값")); yield return Frames();
        var typed=Child<TMP_InputField>("finisher/damageMultiplier","값 입력");
        typed.text="0.6"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(file) && (string)JObject.Parse(File.ReadAllText(file))["finisher/damageMultiplier"]=="0.6","the auto attack multiplier is saved to DATA");
        Require(window.CheckNotice.Contains("바로"),"the status line says it applies right away ("+window.CheckNotice+")");
        Press(Child<Button>("finisher/damageMultiplier","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("finisher/damageMultiplier"),"the original button and save drop the key");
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
        // 기사는 용사와 스킬을 함께 써서 경고가 하나(P4-3 '스킬을 2곳이 함께 씀')이고, 카드 이름 경고(그보다 앞)는 없다
        Require(Text("요약 본문").StartsWith("카드 제목: "+renamed,StringComparison.Ordinal) && Warnings()==1 && FirstWarning().StartsWith("스킬을 2곳",StringComparison.Ordinal) &&
            !Texts().Any(t=>t.text.StartsWith("카드 이름은 번역",StringComparison.Ordinal)),"the knight card title follows its name: "+Text("요약 본문")+" ("+Warnings()+" · "+FirstWarning()+")");
        Click("변경 취소"); yield return Frames();
        Debug.Log("[Workshop minions] PASS save, original, names and card titles");
        // 14. 탭 왕복: 대쉬 탭에서 탭/아이템 → 탭/소환수가 기사·대쉬 탭을 되살린다. 보기 전환(소환수 → 스킬)은 뒤로가기 기록이다
        Click("소환수 탭/대쉬"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/소환수");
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
        Press(Child<Button>("icon","기본")); yield return Frames();
        Require(icon!=null && knight.minionSkill.icon==icon && Named("icon").GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="비어 있음"),
            "the skill tab icon row shows the skill draft while the skill keeps its saved icon");
        Click("변경 취소"); yield return Frames();
        Click("소환수 탭/기본"); yield return Frames();
        Require(!DraftStore.Unsaved.Any(),"minion check leaves nothing unsaved");
        Debug.Log("[Workshop minions] PASS tab round trip and view back history");
        yield return SkillsAndDash(window,capture,dash,ice,fighter,knight,champion);
    }

    // P4-3: 15~19(스킬 탭의 공유 Note·전용 분리 버튼·스킬 칸·스킬 초안만 미저장, 이 소환수 전용으로 분리와 정리, 스킬 보기의 필터·복제·삭제·복원·파일까지 지우기,
    // 쓰는 스킬의 삭제 막힘과 참조 버튼, 대쉬 배지(대쉬 탭·요약·DashState·표 상태 열의 live 아닌 행)). 만든 스킬 변형은 지우고 원본 변경은 원본으로 저장한다.
    private static IEnumerator SkillsAndDash(RoomWorkshopWindow window,Action<string> capture,MainMinionDataSO dash,MainMinionDataSO ice,MainMinionDataSO fighter,
        MainMinionDataSO knight,MainMinionDataSO champion)
    {
        string knightId=Id(knight), fighterId=Id(fighter), iceId=Id(ice);
        var breaker=knight.minionSkill;
        Require(breaker!=null && champion.minionSkill==breaker,"the knight and the champion share a skill");
        // 15. 기사 스킬 탭: 공유 Note(기사·용사)·[이 소환수 전용으로 분리]·스킬 칸 = 스킬 문서의 편집 칸, 스킬 칸 + → 스킬 초안만 미저장(● 켜짐) → Ctrl+Z
        yield return Select(knightId);
        Click("소환수 탭/스킬"); yield return Frames();
        string share=Texts().Select(t=>t.text).FirstOrDefault(t=>t.Contains("함께 씁니다")) ?? "";
        Require(share.Contains("2곳") && share.Contains(knight.minionName) && share.Contains(champion.minionName),"the skill tab names both users of the shared skill: "+share);
        Require(WorkshopStatusCheck.Find("스킬 전용 복제")?.gameObject.activeInHierarchy==true,"a shared skill offers the per-minion split");
        var skillFields=ProjectParameters.Fields(breaker);
        var skillEditable=skillFields.Where(f=>!f.readOnly).Select(f=>f.path).ToHashSet();
        var skillPaths=skillFields.Select(f=>f.path).ToHashSet();
        var skillRows=Detail().Cast<Transform>().Select(t=>t.name).Where(skillPaths.Contains).ToHashSet();
        Require(skillEditable.Count>0 && skillRows.SetEquals(skillEditable),"skill rows are its editable fields; missing: "+string.Join(",",skillEditable.Except(skillRows))+" extra: "+string.Join(",",skillRows.Except(skillEditable)));
        WorkshopStatusCheck.VerifyText("minion skill tab");
        Press(Child<Button>("cooldownTime","+")); yield return Frames();
        var skillDraft=DraftStore.All.Single(d=>d.entry.source==breaker);
        Require(skillDraft.Dirty && !skillDraft.live && !Draft(knight).Dirty && GameObject.Find("스킬 미저장")!=null,"skill edits go to the skill draft only and light the unsaved dot");
        capture?.Invoke("15");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!skillDraft.Dirty && GameObject.Find("스킬 미저장")==null,"Ctrl+Z on the skill tab undoes the skill edit and the dot goes out");
        Debug.Log("[Workshop minions] PASS skill tab sharing, skill rows and skill undo");
        // 16. 이 소환수 전용으로 분리: 소환수 초안이 미저장이면 막고 폴더를 만들지 않는다 → 스킬 변형(autoJoin false) + 기사 문서 minionSkill, 용사는 원래 스킬,
        //     공유 경고가 사라진다. 정리: 원래 스킬로 저장 → 변형 Purge(fresh)
        string variants=Path.Combine(ProjectContentStore.Root,ProjectContentVariants.Folder);
        string[] Folders()=>Directory.Exists(variants) ? Directory.GetDirectories(variants) : new string[0];
        var folders=Folders();
        var knightDraft=Draft(knight);
        DraftStore.Set(knightDraft,knightDraft.byPath["finisher/hitCount"],(knight.finisher.hitCount+1).ToString());
        Click("스킬 전용 복제"); yield return Frames();
        Require(Texts().Any(t=>t.text.Contains("소환수의 변경값을 저장한 뒤")) && Folders().Length==folders.Length,"an unsaved minion blocks the split and makes no folder");
        DraftStore.Revert(knightDraft); yield return Frames();
        string knightFile=Path.Combine(ProjectContentStore.Root,knightDraft.entry.Document,"parameters.json");
        Click("스킬 전용 복제"); yield return Frames();
        var made=Folders().Except(folders).ToArray();
        Require(made.Length==1,"the split makes one new content folder ("+made.Length+")");
        string splitId=Path.GetFileName(made[0]), splitTitle=knight.minionName+" 전용 스킬";
        var definition=JObject.Parse(File.ReadAllText(Path.Combine(made[0],"definition.json")));
        Require((string)definition["template"]==Id(breaker) && definition["autoJoin"]?.Type==JTokenType.Boolean && !(bool)definition["autoJoin"] && (string)definition["title"]==splitTitle,
            "the definition copies the shared skill without joining: "+definition.ToString(Newtonsoft.Json.Formatting.None));
        Require(File.Exists(knightFile) && (string)JObject.Parse(File.ReadAllText(knightFile))["minionSkill"]==splitId && knight.minionSkill!=breaker && champion.minionSkill==breaker,
            "the knight document points at the split skill and the champion keeps the shared one");
        Require(Texts().Any(t=>t.text.Contains("이 소환수만 씁니다")) && Child<TMP_InputField>("title","이름").text==splitTitle &&
            WorkshopStatusCheck.Find("스킬 전용 복제")?.gameObject.activeInHierarchy!=true,"the split skill is used by the knight only and shows its name row");
        Require(Warnings()==0,"the shared skill warning is gone ("+Warnings()+" · "+FirstWarning()+")");
        capture?.Invoke("16");
        Click("소환수 탭/기본"); yield return Frames();
        Press(Child<Button>("minionSkill","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(knight.minionSkill==breaker && (!File.Exists(knightFile) || !JObject.Parse(File.ReadAllText(knightFile)).ContainsKey("minionSkill")),"the shared skill is saved back");
        var split=ProjectContentVariants.Entries.Single(e=>e.id==splitId);
        DraftStore.Forget(split.Document); ProjectContentVariants.Purge(split,fresh:true);
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/소환수");   // 화면이 카탈로그를 다시 읽는다
        Require(!ProjectContentVariants.Entries.Any(e=>e.id==splitId) && !Directory.Exists(made[0]) && Live()==knight && Warnings()==1,"the split skill is gone after the cleanup");
        Debug.Log("[Workshop minions] PASS split a shared skill for one minion");
        // 17. 스킬 보기: 5행, 필터 공유 2행·안 씀 0행 → [복제](안 씀) → 삭제 저장(목록에서 빠짐) → 삭제됨 필터 → 복원 저장 → 다시 삭제 저장 → 파일까지 지우기
        //     (화면의 두 번 누름, 최근 작업에서 빠짐)
        Click("소환수 보기/스킬"); yield return Frames();
        Require(GameObject.Find("Skill detail")!=null && Live()==breaker,"the skill view opens the knight's skill");
        Require(SkillRows().Length==5,"the skill view lists five skills ("+SkillRows().Length+")");
        Click("소환수 필터/공유"); yield return Frames();
        Require(SkillRows().Length==2,"two skills are shared ("+SkillRows().Length+")");
        Click("소환수 필터/안 씀"); yield return Frames();
        Require(SkillRows().Length==0 && Texts().Any(t=>t.text=="맞는 스킬이 없습니다"),"no skill is unused");
        Click("소환수 필터/전체"); yield return Frames();
        WorkshopStatusCheck.VerifyText("minion skill view");
        var known=ProjectContentVariants.Entries.Select(e=>e.id).ToHashSet();
        Click("스킬 복제"); yield return Frames();
        var copy=ProjectContentVariants.Entries.Single(e=>!known.Contains(e.id));
        string copyFolder=Path.Combine(ProjectContentStore.Root,copy.Document), copyRemoved=Path.Combine(copyFolder,ProjectStructure.RemovedFile);
        Require(copy.title.EndsWith(" 복제",StringComparison.Ordinal) && Live()==copy.source &&
            SkillRows().SingleOrDefault(r=>r.name=="스킬/"+copy.id)?.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="안 씀")==true,"the copy ("+copy.title+") is used by no minion");
        Click("스킬 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(copyRemoved) && !SkillRows().Any(r=>r.name=="스킬/"+copy.id),"an unused skill is deleted and leaves the list");
        Click("소환수 필터/삭제됨"); yield return Frames();
        Require(SkillRows().Any(r=>r.name=="스킬/"+copy.id),"the deleted filter lists it");
        yield return Select(copy.id,"스킬/");
        Click("스킬 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(copyRemoved) && !ProjectStructure.IsRemoved(DraftStore.Find(copy.Document).files),"restoring the skill saves without the mark");
        Click("스킬 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        // 격리 복사본은 Workshop 실행 동안 DATA를 커밋한 Git 저장소라(ps1) 새 스킬은 막는 까닭이 없다. 화면의 두 번 누름 경로를 실제로 돈다(D1-015).
        string blocker=ProjectContentVariants.PurgeBlocker(copy.id);
        Require(blocker==null,"purge is open in the verification copy: "+blocker);
        capture?.Invoke("17");
        Click("스킬 영구 삭제"); yield return Frames();
        Click("스킬 영구 삭제"); yield return Frames();
        Require(!Directory.Exists(copyFolder) && !ProjectContentVariants.Entries.Any(e=>e.id==copy.id),"the purged folder is gone");
        Require(!PlayerPrefs.GetString("Workshop.Recent","").Contains("\t"+copy.Document+"\t"),"the purged skill leaves the recent list");
        Click("소환수 필터/전체"); yield return Frames();
        Debug.Log("[Workshop minions] PASS skill view filters, copy, delete, restore and purge");
        // 18. 쓰는 스킬(Dash Doll의 스킬) 삭제는 막히고 참조 버튼이 그 소환수를 연다(기본 탭)
        var dashSkill=dash.minionSkill;
        yield return Select(Id(dashSkill),"스킬/");
        Click("스킬 삭제"); yield return Frames();
        string reference="참조/"+ProjectParameterBindings.Group(AssetDatabase.GetAssetPath(dash))+"/"+Id(dash)+"/minionSkill";
        Require(WorkshopStatusCheck.Find(reference)?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(DraftStore.All.Single(d=>d.entry.source==dashSkill).files),
            "a used skill is not deleted and its blocker lists "+dash.name);
        capture?.Invoke("18");
        Click(reference); yield return Frames();
        Require(window.CheckPage=="Minions" && GameObject.Find("Minion detail")!=null && Live()==dash &&
            WorkshopStatusCheck.Find("소환수 탭/기본")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink,"the reference button opens "+dash.name+" on the basics tab");
        Require(!DraftStore.Unsaved.Any(),"blocked deletes leave nothing unsaved");
        Debug.Log("[Workshop minions] PASS used skill delete block and reference button");
        // 19. 대쉬 배지: 전사 발동 가능 → 타수 0이면 연출만(전사는 대쉬 연출 있음) → 얼음 마법사(출발점) 발동 가능 → DashState(기본 히트박스 없는 규칙) 히트박스 없음 →
        //     표 [대쉬] 상태 열은 live가 아닌 행(얼음 마법사)도 그 초안 값을 따른다(살아 있는 SO는 그대로)
        yield return Select(fighterId);
        Click("소환수 탭/대쉬"); yield return Frames();
        Require(Text("대쉬 배지")=="발동 가능" && Label("대쉬 배지").color==WorkshopUI.Mint && Text("요약 본문").StartsWith("대쉬 공격: 발동 가능",StringComparison.Ordinal),
            "the fighter's dash attack can hit: "+Text("대쉬 배지")+" · "+Text("요약 본문"));
        Press(Child<Button>("dashModifier/hitCount","값")); yield return Frames();
        var hits=Child<TMP_InputField>("dashModifier/hitCount","값 입력");
        hits.text="0"; hits.onEndEdit.Invoke(hits.text); yield return Frames();
        Require(fighter.dashModifier.hitCount==0 && Text("대쉬 배지")=="연출만" && Text("요약 본문").StartsWith("대쉬 공격: 연출만",StringComparison.Ordinal),
            "no hits leaves the dash visual only: "+Text("대쉬 배지"));
        WorkshopStatusCheck.VerifyText("minion dash badge");
        capture?.Invoke("19");
        Click("변경 취소"); yield return Frames();
        yield return Select(iceId);
        Require(ice.dashModifier.hitAtOrigin && Text("대쉬 배지")=="발동 가능","the ice mage's origin dash can hit: "+Text("대쉬 배지"));
        var holder=new GameObject("QA dash rules");
        holder.SetActive(false);
        try
        {
            var bare=holder.AddComponent<MeleeDodgeController>();   // 비활성이라 Awake 없음, 기본 히트박스 두 칸이 비어 있다
            var rules=WorkshopCatalog.Shared.playerPrefab.GetComponentInChildren<MeleeDodgeController>(true);
            Require(RoomWorkshopWindow.DashState(fighter,true,false,bare)=="히트박스 없음" && RoomWorkshopWindow.DashState(ice,true,true,bare)=="히트박스 없음" &&
                RoomWorkshopWindow.DashState(fighter,true,false,rules)=="발동 가능" && RoomWorkshopWindow.DashState(fighter,false,false,bare)=="연출만",
                "DashState follows the default hit boxes of the rules it is given");
        }
        finally { Object.Destroy(holder); }
        yield return Select(fighterId);
        Click("표 보기"); yield return Frames();
        Click("표 묶음/대쉬"); yield return Frames();
        Require(Label("표/"+iceId+"/상태").text=="발동 가능" && Label("표/"+fighterId+"/상태").text=="발동 가능","the dash table shows each row's state");
        var iceDraft=Draft(ice);
        foreach(var (typed,state) in new[]{("0","연출만"),("1","발동 가능")})
        {
            Press(Child<Button>("표/"+iceId+"/dashModifier/hitCount","값")); yield return Frames();
            var cell=Child<TMP_InputField>("표/"+iceId+"/dashModifier/hitCount","값 입력");
            cell.text=typed; cell.onEndEdit.Invoke(cell.text); yield return Frames();
            Require(!iceDraft.live && ice.dashModifier.hitCount==1 && Label("표/"+iceId+"/상태").text==state,
                "a row that is not live follows its draft ("+typed+" → "+Label("표/"+iceId+"/상태").text+", live hits "+ice.dashModifier.hitCount+")");
        }
        DraftStore.Revert(iceDraft);
        Click("상세 보기"); yield return Frames();
        Click("소환수 탭/기본"); yield return Frames();
        Require(!DraftStore.Unsaved.Any(),"minion check leaves nothing unsaved");
        Debug.Log("[Workshop minions] PASS dash badge on the dash tab, summary, DashState and the table state column");
        yield return Standby(window,capture,fighter,knight,new[]{dash,ice,knight,champion,Minion("Warrior"),Minion("Warlord")});
        yield return Lifecycle(capture,dash,ice,fighter,knight);
    }

    // P4-4a: 20~23(기사 현현 효과 카드의 확률, [+ 효과 추가]·▲·×와 실행 취소, 행 없는 전사, 일괄 확률 미리보기·취소·적용). 원본은 바꾸지 않고 초안만 되돌린다.
    private static IEnumerator Standby(RoomWorkshopWindow window,Action<string> capture,MainMinionDataSO fighter,MainMinionDataSO knight,MainMinionDataSO[] withRows)
    {
        // 20. 기사 현현 효과 카드 하나: 확률 + 한 칸 = 1%p(50 → 51) → 40 직접 입력 → 초안 값 "0.4", 카드 머리가 따른다
        yield return Select(Id(knight));
        Click("소환수 탭/현현 효과"); yield return Frames();
        Require(knight.standbyInfusions.Count==1 && !string.IsNullOrEmpty(knight.standbyInfusions[0].id),"the knight has one keyed standby effect");
        string orig=knight.standbyInfusions[0].id, chance="standbyInfusions/@"+orig+"/chance";
        Require(Named("대기/"+orig)!=null && !Texts().Any(t=>t.text.StartsWith("현현 효과 없음",StringComparison.Ordinal)),"the knight shows its one standby card");
        Require(Texts().Any(t=>t.text.StartsWith("대표 상태 취약(스킬)",StringComparison.Ordinal)),"the representative status is the Breaker's 취약: "+
            (Texts().FirstOrDefault(t=>t.text.StartsWith("대표 상태",StringComparison.Ordinal))?.text ?? "(none)"));
        WorkshopStatusCheck.VerifyText("minion standby");
        var draft=Draft(knight);
        float chance0=knight.standbyInfusions[0].chance;
        Press(Child<Button>(chance,"+")); yield return Frames();
        Require(Mathf.Abs(knight.standbyInfusions[0].chance-(chance0+.01f))<1e-4f,"+ steps the chance by one percent point ("+chance0+"→"+knight.standbyInfusions[0].chance+")");
        Press(Child<Button>(chance,"값")); yield return Frames();
        var typed=Child<TMP_InputField>(chance,"값 입력");
        typed.text="40"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Require(draft.values[chance]?.ToString()=="0.4" && Named("대기/"+orig).GetComponentInChildren<TMP_Text>().text=="효과 1 · 평타 40% 취약",
            "typing 40 writes 0.4 and the card head follows ("+draft.values[chance]+")");
        capture?.Invoke("20");
        Click("변경 취소"); yield return Frames();
        Require(!draft.Dirty,"revert leaves the knight clean");
        // 21. [+ 효과 추가] → LISTS 파일 하나(type, order 1)·대표 상태 → ▲ 순서(두 파일에 order) → 새 카드 × 파일 지움 → 원래 카드 × 삭제 표시 → Ctrl+Z 네 번 → 원래
        Click("현현 효과 추가"); yield return Frames();
        var lists=draft.files.Where(p=>p.Key.StartsWith("LISTS/standbyInfusions/",StringComparison.Ordinal)).ToArray();
        Require(lists.Length==1 && (string)JObject.Parse(lists[0].Value)["type"]==nameof(MinionStandbyInfusion) && (int)JObject.Parse(lists[0].Value)["order"]==1,
            "add writes one list file of the effect type at order 1: "+string.Join(" | ",lists.Select(p=>p.Key+" "+p.Value)));
        string added=Path.GetFileNameWithoutExtension(lists[0].Key);
        Require(knight.standbyInfusions.Count==2 && knight.standbyInfusions[1].id==added && knight.standbyInfusions[1].status==StatusType.Vulnerable,
            "the new card starts with the representative status");
        Click("대기/"+added+"/위"); yield return Frames();
        Require(knight.standbyInfusions[0].id==added && draft.files.Keys.Count(k=>k.StartsWith("LISTS/standbyInfusions/",StringComparison.Ordinal))==2 &&
            (int)JObject.Parse(draft.files["LISTS/standbyInfusions/"+orig+".json"])["order"]==1,"▲ moves the new card first and writes both orders");
        capture?.Invoke("21");
        Click("대기/"+added+"/삭제"); yield return Frames();
        Require(!draft.files.ContainsKey("LISTS/standbyInfusions/"+added+".json") && knight.standbyInfusions.Count==1,"× on the new card deletes its file");
        Click("대기/"+orig+"/삭제"); yield return Frames();
        Require(JToken.DeepEquals(JObject.Parse(draft.files["LISTS/standbyInfusions/"+orig+".json"]),new JObject{["removed"]=true}) && knight.standbyInfusions.Count==0 &&
            Texts().Any(t=>t.text.StartsWith("현현 효과 없음",StringComparison.Ordinal)),"× on the original card marks it removed and the tab says there is none");
        for(int i=0;i<4;i++) yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!draft.Dirty && knight.standbyInfusions.Count==1 && knight.standbyInfusions[0].id==orig,"four Ctrl+Z restore the original card");
        Debug.Log("[Workshop minions] PASS standby cards: chance step, add, move, remove and undo");
        // 22. 전사: 카드 없음, '현현 효과 없음' Note(사용자 결정으로 비워 둔다)
        yield return Select(Id(fighter));
        Click("소환수 탭/현현 효과"); yield return Frames();
        Require(fighter.standbyInfusions.Count==0 && !Texts().Any(t=>t.transform.parent.name.StartsWith("대기/",StringComparison.Ordinal)) &&
            Texts().Any(t=>t.text=="현현 효과 없음 · 현현해 있어도 평타에 묻는 효과가 없습니다"),"the fighter has no standby card and says so");
        capture?.Invoke("22");
        // 23. 일괄 30% → 미리보기 줄 = 행 있는 소환수의 행(6) → Esc는 미리보기를 떠나지 않음 → [취소]는 아무것도 바꾸지 않음 → 다시 미리보기 → [적용]: 그 6개 초안만 "0.3", 전사는 깨끗 → 모두 되돌림
        Press(Child<Button>("일괄 확률","값")); yield return Frames();
        var bulk=Child<TMP_InputField>("일괄 확률","값 입력");
        bulk.text="30"; bulk.onEndEdit.Invoke(bulk.text); yield return Frames();
        Click("일괄 미리보기"); yield return Frames();
        int lines=Texts().Count(t=>t.name=="일괄 줄");
        Require(GameObject.Find("Standby bulk")!=null && lines==withRows.Sum(m=>m.standbyInfusions.Count),"the preview lists every standby row ("+lines+")");
        WorkshopStatusCheck.VerifyText("minion standby bulk");
        capture?.Invoke("23");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(GameObject.Find("Standby bulk")!=null,"Esc does not leave the bulk preview (like the create windows)");
        Click("일괄 취소"); yield return Frames();
        Require(GameObject.Find("Standby bulk")==null && GameObject.Find("Minion detail")!=null && !DraftStore.Unsaved.Any(),"cancel changes nothing");
        Click("일괄 미리보기"); yield return Frames();
        Click("일괄 적용"); yield return Frames();
        var dirty=DraftStore.Unsaved.Select(d=>d.entry.source).ToHashSet();
        Require(dirty.SetEquals(withRows) && !Draft(fighter).Dirty && window.CheckNotice.StartsWith("6개 소환수 초안에 넣었습니다",StringComparison.Ordinal),
            "apply writes the six minions with rows and leaves the fighter clean ("+dirty.Count+" · "+window.CheckNotice+")");
        foreach(var m in withRows)
            Require(m.standbyInfusions.All(x=>Draft(m).values["standbyInfusions/@"+x.id+"/chance"]?.ToString()=="0.3"),m.name+" drafts 0.3 for every row");
        foreach(var d in DraftStore.Unsaved.ToArray()) DraftStore.Revert(d);
        Click("소환수 탭/기본"); yield return Frames();
        Require(!DraftStore.Unsaved.Any(),"minion check leaves nothing unsaved");
        Debug.Log("[Workshop minions] PASS standby: empty fighter and bulk chance preview, cancel and apply");
    }

    // P4-4b: 24~29(새 소환수 생성 창의 꺼짐·켜짐과 DATA, 진화 형태가 막는 삭제와 참조 버튼, 새 소환수 삭제 저장·세이브 해석·복원, 얼음 마법사 F6의 칸과 짝·
    // 도구막대 소환수 실황, [활성 칸 바꾸기]는 스왑 경로가 아님, 편집으로 같은 소환수·하위 탭). 만든 새 소환수는 지운다.
    private static IEnumerator Lifecycle(Action<string> capture,MainMinionDataSO dash,MainMinionDataSO ice,MainMinionDataSO fighter,MainMinionDataSO knight)
    {
        string fighterId=Id(fighter), iceId=Id(ice), dashId=Id(dash);
        var growth=ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().First();
        bool Listed(string id)=>growth.minionDatas.Any(m=>m!=null && m.name=="content_"+id);
        string Toggle()=>WorkshopStatusCheck.Find("마을·보상에 나옴")?.GetComponentInChildren<TMP_Text>().text;
        var known=ProjectContentVariants.Entries.Select(e=>e.id).ToHashSet();
        ProjectParameterBindings.Entry Made()=>ProjectContentVariants.Entries.Single(e=>!known.Contains(e.id));
        // 24. 전사 [새 소환수](복제 버튼은 없다) → 'QA 새 소환수', 마을·보상 꺼짐 → 만들기: 폴더 하나(바탕 전사, autoJoin false, isEvolvedForm "True"·evolutions "",
        //     JSON null 없음), 살아 있는 복사본의 카드 이름·번역 이름이 비어 있음, 세이브 키 Note, 얻을 수 없음, 카드 제목 = 이름, 목록 요약은 공유 스킬 경고
        yield return Select(fighterId);
        Require(WorkshopStatusCheck.Find("새 소환수")?.gameObject.activeInHierarchy==true &&
            !Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Any(b=>b.gameObject.activeInHierarchy && b.name.Contains("복제")),
            "the minion view has one new-minion button and no separate copy button");
        Click("새 소환수"); yield return Frames();
        Require(GameObject.Find("Minion create")!=null && Toggle()=="꺼짐" && Texts().Any(t=>t.text.StartsWith("진화로만 얻는 형태로 만듭니다",StringComparison.Ordinal)),
            "the create window starts with the village and reward toggle off and says how the minion is reached");
        GameObject.Find("새 소환수 이름").GetComponent<TMP_InputField>().text="QA 새 소환수";
        WorkshopStatusCheck.VerifyText("minion create");
        capture?.Invoke("24");
        Click("소환수 만들기"); yield return Frames();
        var made=Made(); known.Add(made.id);
        string folder=Path.Combine(ProjectContentStore.Root,made.Document);
        var definition=JObject.Parse(File.ReadAllText(Path.Combine(folder,"definition.json")));
        var values=JObject.Parse(File.ReadAllText(Path.Combine(folder,"parameters.json")));
        Require((string)definition["template"]==fighterId && definition["autoJoin"]?.Type==JTokenType.Boolean && !(bool)definition["autoJoin"] && (string)definition["title"]=="QA 새 소환수",
            "the definition copies the fighter without joining: "+definition.ToString(Newtonsoft.Json.Formatting.None));
        Require((string)values["isEvolvedForm"]=="True" && (string)values["evolutions"]=="" && !values.Descendants().Any(t=>t.Type==JTokenType.Null),
            "the new minion starts evolved-only with no evolutions and no null value: "+values.ToString(Newtonsoft.Json.Formatting.None));
        var copy=(MainMinionDataSO)made.source;
        Require(Live()==copy && copy.evolutions.Length==0 && copy.rewardItemData!=null && string.IsNullOrEmpty(copy.rewardItemData.itemName) &&
            (copy.rewardItemData.localizedItemName==null || copy.rewardItemData.localizedItemName.IsEmpty),"the live copy has no evolutions, card name or translated name");
        Require(Texts().Any(t=>t.text.Contains("세이브 키 content_"+made.id)) && Texts().Any(t=>t.text=="진화 전이 없어 얻을 수 없습니다") &&
            Text("요약 본문").StartsWith("카드 제목: QA 새 소환수",StringComparison.Ordinal),"the basics tab shows the save key, that it cannot be reached yet and the card title: "+Text("요약 본문"));
        // 바탕의 스킬을 함께 쓰므로 목록 요약은 '꺼짐'보다 앞서는 경고(⚠1, 공유 스킬)다
        Require(ListRows().Single(r=>r.name=="소환수/"+made.id).GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="⚠1") && FirstWarning().StartsWith("스킬을 2곳",StringComparison.Ordinal),
            "the new row warns that it shares the fighter's skill ("+FirstWarning()+")");
        Debug.Log("[Workshop minions] PASS new minion off: definition, values, card name and save key");
        // 25. 켜고 만든 'QA 새 기본형': isEvolvedForm 키 없음, 필터 기본형에 보이고 바인딩된 성장 목록에 있다
        yield return Select(fighterId);
        Click("새 소환수"); yield return Frames();
        GameObject.Find("새 소환수 이름").GetComponent<TMP_InputField>().text="QA 새 기본형";
        Click("마을·보상에 나옴"); yield return Frames();
        Require(Toggle()=="켜짐" && GameObject.Find("새 소환수 이름").GetComponent<TMP_InputField>().text=="QA 새 기본형" &&
            Texts().Any(t=>t.text.StartsWith("켜짐: 보상 카드에 나옵니다",StringComparison.Ordinal)),"the toggle turns on, keeps the name and says the reward cards show it");
        Click("소환수 만들기"); yield return Frames();
        var shown=Made(); known.Add(shown.id);
        values=JObject.Parse(File.ReadAllText(Path.Combine(ProjectContentStore.Root,shown.Document,"parameters.json")));
        Require(!values.ContainsKey("isEvolvedForm") && (string)values["evolutions"]=="" && !((MainMinionDataSO)shown.source).isEvolvedForm,
            "the shown minion keeps the fighter's basic form: "+values.ToString(Newtonsoft.Json.Formatting.None));
        // 새 기본형은 성장 목록 끝이라 마을 소환수 선택(기본형 앞 CardCount개, MinionSelectNPC.VillagePool)에 들지 않는다. 요약 문장과 경고가 그렇게 말한다(X25-6)
        Require(!MinionSelectNPC.VillagePool(growth).Contains((MainMinionDataSO)shown.source) && Texts().Any(t=>t.text.StartsWith("보상 카드에만 나옵니다",StringComparison.Ordinal)) &&
            !Texts().Any(t=>t.text=="마을 소환수 선택·보상 카드에 나옵니다") && WarningTitles(shown).Contains("마을 소환수 선택에 안 나옴"),
            "the new basic minion does not claim the village pick: "+string.Join(",",WarningTitles(shown)));
        // 카드 수 상수 = 보상창 프리팹의 카드 수(마을·보상·강화 상점이 같은 프리팹, X20-8·X25-6)
        var rewardUI=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Reward Selection/RewardSelectionUI.prefab").GetComponentInChildren<RewardSelectionUI>(true);
        int cards=new SerializedObject(rewardUI).FindProperty("cards").arraySize;
        Require(cards==RewardSelectionUI.CardCount,"the reward selection prefab has CardCount cards ("+cards+" vs "+RewardSelectionUI.CardCount+")");
        Click("소환수 필터/기본형"); yield return Frames();
        Require(ListRows().Any(r=>r.name=="소환수/"+shown.id) && !ListRows().Any(r=>r.name=="소환수/"+made.id) && Listed(shown.id) && Listed(made.id),
            "the basic filter lists the shown minion and the growth list holds both new minions");
        Click("소환수 필터/전체"); yield return Frames();
        Debug.Log("[Workshop minions] PASS new minion on: basic form and growth list");
        // 26. 기사 삭제는 전사의 진화 형태가 막고 참조 버튼은 전사 기본 탭의 진화 줄 → 새 소환수 삭제 저장(성장 목록에서 빠지고 세이브 키는 해석) → 복원 저장
        yield return Select(Id(knight));
        Click("소환수 삭제"); yield return Frames();
        string reference="참조/"+Draft(fighter).entry.Document+"/evolutions";
        Require(WorkshopStatusCheck.Find(reference)?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(Draft(knight).files),"the fighter's evolutions block deleting the knight");
        capture?.Invoke("26");
        Click(reference); yield return Frames();
        Require(Live()==fighter && WorkshopStatusCheck.Find("소환수 탭/기본")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink && Named("evolutions")!=null,
            "the reference button opens the fighter's basics tab on the evolutions row");
        yield return Select(made.id);
        Click("소환수 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string removed=Path.Combine(folder,ProjectStructure.RemovedFile);
        Require(File.Exists(removed) && !ListRows().Any(r=>r.name=="소환수/"+made.id) && !Listed(made.id) && growth.ResolveSavedMinion("content_"+made.id)?.name=="content_"+made.id,
            "the deleted new minion leaves the list and the growth list and its save key still resolves");
        Require(Texts().Any(t=>t.text.StartsWith("삭제됨 · 마을·보상·진화 목록에서 빠졌습니다",StringComparison.Ordinal)) &&
            WorkshopStatusCheck.Find("소환수 영구 삭제")?.gameObject.activeInHierarchy==true,"the basics tab says it was removed and offers the purge row");
        Click("소환수 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(removed) && Listed(made.id) && !DraftStore.Unsaved.Any(),"restoring saves without the mark and the growth list holds it again");
        // 만든 새 소환수 정리(Forget + Purge(fresh). 화면의 영구 삭제 경로는 17의 스킬이 본다)
        yield return Select(iceId);
        // Purge가 체크아웃을 다시 묶으면 화면이 카탈로그를 다시 읽기 전까지 변형 목록이 비므로 둘을 먼저 찾는다(Purge는 id·문서만 쓴다)
        var both=ProjectContentVariants.Entries.Where(e=>e.id==made.id || e.id==shown.id).ToArray();
        Require(both.Length==2,"both new minions are bound before the cleanup ("+both.Length+")");
        foreach(var entry in both)
        {
            DraftStore.Forget(entry.Document); ProjectContentVariants.Purge(entry,fresh:true);
        }
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/소환수");   // 화면이 카탈로그를 다시 읽는다
        Require(!ProjectContentVariants.Entries.Any(e=>e.id==made.id || e.id==shown.id) && !Directory.Exists(folder) && !Listed(made.id) && !Listed(shown.id) && Live()==ice,
            "the new minions are gone after the cleanup");
        Debug.Log("[Workshop minions] PASS delete block, reference button, delete, save key, restore and cleanup");
        // 27. [시험 짝] 창: 칸 1 기본 = 고른 얼음 마법사, 칸 2 기본 = 자동 짝 Dash Doll, 같은 계열은 고를 수 없다 → Esc.
        //     얼음 마법사(대쉬 탭에서) F6: 시험장, 칸 1 얼음 마법사(활성)·칸 2 Dash Doll → 도구막대 소환수 실황
        Click("소환수 탭/기본"); yield return Frames();
        Require(Text("요약 본문").Contains("시험 짝: "+ice.minionName+" · "+dash.minionName),"the summary names both trial slots: "+Text("요약 본문"));
        Require(WorkshopTrial.Pair[0]==null && WorkshopTrial.Pair[1]==null,"the trial pair starts on the defaults");
        Click("시험 짝"); yield return Frames();
        Require(GameObject.Find("Trial pair")!=null && ButtonText("시험 짝/1")=="고른 소환수 · "+ice.minionName+" ▼" && ButtonText("시험 짝/2")=="자동 짝 · "+dash.minionName+" ▼",
            "the pair box shows the defaults: "+ButtonText("시험 짝/1")+" / "+ButtonText("시험 짝/2"));
        Click("시험 짝/2"); yield return Frames();
        Require(WorkshopStatusCheck.Find("시험 짝/2/"+ice.minionName)?.GetComponentInChildren<TMP_Text>().alpha<1,"slot 2 cannot take slot 1's family");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(GameObject.Find("Trial pair")!=null,"Esc closes the picker first");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(GameObject.Find("Trial pair")==null && Object.FindFirstObjectByType<RoomWorkshopWindow>().CheckPage=="Minions","Esc then closes the pair box and stays on the minion screen");
        Click("소환수 탭/대쉬"); yield return Frames();
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 알린다
        yield return WorkshopStatusCheck.Battle();
        Require(WorkshopTrial.Loadout.SequenceEqual(new[]{(iceId,1),(dashId,2)}),"the trial equips the ice mage in slot 1 and its partner in slot 2");
        var inventory=InventoryManager.Instance;
        float until=Time.realtimeSinceStartup+10;
        while((inventory==null || inventory.GetSummonAt(0)!=ice || inventory.GetSummonAt(1)!=dash) && Time.realtimeSinceStartup<until){ yield return null; inventory=InventoryManager.Instance; }
        Require(inventory!=null && inventory.GetSummonAt(0)==ice && inventory.GetSummonAt(1)==dash && inventory.ActiveSummonSlot==0,"slot 1 holds the active ice mage and slot 2 Dash Doll");
        // 결과 줄(140px)은 두 칸을 잘리지 않고 보인다(VerifyText는 도구막대 캔버스를 보지 않는다)
        var given=Texts().FirstOrDefault(t=>t.text=="칸1 "+ice.minionName+" · 칸2 "+dash.minionName);
        given?.ForceMeshUpdate();
        Require(given!=null && !given.isTextOverflowing && !Texts().Any(t=>t.text.Contains("미저장 초안으로 시험 중")),
            "the toolbar result line names both slots within its box and there is no unsaved draft: "+given?.text);
        Click("소환수 실황"); yield return Frames();
        Require(GameObject.Find("Trial summons")!=null && Label("실황/슬롯").text=="칸1 "+ice.minionName+"(활성) · 칸2 "+dash.minionName,"the panel shows the slots: "+Label("실황/슬롯").text);
        Require(Label("실황/대쉬").text=="다음 대쉬 공격: "+ice.minionName,"the active ice mage makes the next dash attack: "+Label("실황/대쉬").text);
        Require(Label("실황/대기").text.StartsWith(Riding(ice),StringComparison.Ordinal),"the active ice mage's effect rides on the swings: "+Label("실황/대기").text);
        capture?.Invoke("27");
        // 28. [활성 칸 바꾸기]: 칸 2(Dash Doll)가 현현해 평타 50% 기절·다음 대쉬 공격 → 다시 칸 1. 스왑 재사용 시각이 그대로다(Space 교대 경로가 아님)
        var skills=GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<PlayerSkillController>();
        float ready=skills.SwapReadyTime;
        Click("활성 칸 바꾸기"); yield return Frames();
        Require(inventory.ActiveSummonSlot==1 && Label("실황/대기").text.StartsWith(Riding(dash),StringComparison.Ordinal) &&
            Label("실황/대쉬").text=="다음 대쉬 공격: "+dash.minionName,"switching makes slot 2 active: "+Label("실황/대기").text+" · "+Label("실황/대쉬").text);
        capture?.Invoke("28");
        Click("활성 칸 바꾸기"); yield return Frames();
        Require(inventory.ActiveSummonSlot==0 && skills.SwapReadyTime==ready,"switching back restores slot 1 without the swap cooldown");
        // 28b. 시험 중 칸 고르기: 칸 2에 다른 계열 → 칸 2에 얼음 마법사(칸 1과 같은 계열이면 맞바꿈) → 원래대로. 시험 짝·지급 목록이 따라오고 활성 칸은 1 그대로다
        var third=ProjectParameterBindings.Registries().OfType<GrowthRegistrySO>().SelectMany(g=>g.minionDatas).OfType<MainMinionDataSO>()
            .First(m=>m!=null && !InventoryManager.IsSameFamily(m,ice) && !InventoryManager.IsSameFamily(m,dash));
        string thirdId=ProjectParameterBindings.EntryOf(third).id;
        Click("교체/2"); yield return Frames(); Click("교체/2/"+third.minionName); yield return Frames();
        Require(inventory.GetSummonAt(0)==ice && inventory.GetSummonAt(1)==third && inventory.ActiveSummonSlot==0 && WorkshopTrial.Pair[1]==thirdId &&
            WorkshopTrial.Loadout.SequenceEqual(new[]{(iceId,1),(thirdId,2)}),"slot 2 takes another minion and the pair follows");
        Click("교체/2"); yield return Frames(); Click("교체/2/"+ice.minionName); yield return Frames();
        Require(inventory.GetSummonAt(0)==third && inventory.GetSummonAt(1)==ice && inventory.ActiveSummonSlot==0,"picking slot 1's family swaps the slots");
        Click("교체/1"); yield return Frames(); Click("교체/1/"+ice.minionName); yield return Frames();
        Click("교체/2"); yield return Frames(); Click("교체/2/"+dash.minionName); yield return Frames();
        Require(inventory.GetSummonAt(0)==ice && inventory.GetSummonAt(1)==dash && inventory.ActiveSummonSlot==0 && WorkshopTrial.Pair[0]==iceId && WorkshopTrial.Pair[1]==dashId &&
            Label("실황/슬롯").text=="칸1 "+ice.minionName+"(활성) · 칸2 "+dash.minionName,"the slots return to the ice mage and Dash Doll: "+Label("실황/슬롯").text);
        Debug.Log("[Workshop minions] PASS minion trial: slots, partner, live panel, active slot switch and in-trial slot picks");
        // 29. 편집으로: 소환수 화면·얼음 마법사·대쉬 탭, 미저장 없음
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        Require(window.CheckPage=="Minions" && GameObject.Find("Minion detail")!=null && Live()==ice &&
            WorkshopStatusCheck.Find("소환수 탭/대쉬")?.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink,"returning reopens the ice mage on the dash tab");
        Click("소환수 탭/기본"); yield return Frames();
        Require(!DraftStore.Unsaved.Any(),"minion check leaves nothing unsaved");
        // 시험 중에 고른 두 칸이 [시험 짝]에 남는다 → 기본(고른 소환수·자동 짝)으로 돌린다
        Click("시험 짝"); yield return Frames();
        Require(ButtonText("시험 짝/1")==ice.minionName+" ▼" && ButtonText("시험 짝/2")==dash.minionName+" ▼","the pair box keeps the slots picked in the trial");
        Click("시험 짝/1"); yield return Frames(); Click("시험 짝/1/고른 소환수 · "+ice.minionName); yield return Frames();
        Click("시험 짝/2"); yield return Frames(); Click("시험 짝/2/자동 짝 · "+dash.minionName); yield return Frames();
        Require(WorkshopTrial.Pair[0]==null && WorkshopTrial.Pair[1]==null,"the pair box returns to the defaults");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Debug.Log("[Workshop minions] PASS return to the minion screen and the pair setting");
    }
    private static MainMinionDataSO Minion(string name)
    {
        var data=AssetDatabase.LoadAssetAtPath<MainMinionDataSO>(MainMinions+name+" Minion.asset");
        Require(data!=null,"minion asset "+name);
        return data;
    }
    private static string Id(ScriptableObject data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static DraftStore.Draft Draft(ScriptableObject data)=>WorkshopStatusCheck.Draft(data);
    private static ScriptableObject Live()=>DraftStore.All.SingleOrDefault(d=>d.live)?.entry.source;
    private static Transform Detail()=>GameObject.Find("Minion detail").transform.Find("Content");
    private static TMP_Text[] Texts()=>WorkshopStatusCheck.Texts();
    private static TMP_Text Label(string name)=>WorkshopStatusCheck.Label(name);
    private static string ButtonText(string button)=>WorkshopStatusCheck.Find(button)?.GetComponentInChildren<TMP_Text>().text;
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
    // 스킬 보기의 목록 행("스킬/<id>").
    private static Button[] SkillRows()=>ListRows().Where(r=>r.name.StartsWith("스킬/",StringComparison.Ordinal)).ToArray();
    // 그 소환수의 경고 제목 전부(경고 줄은 첫 경고만 보인다). MinionWarnings는 창의 비공개 메서드라 리플렉션으로 부른다(고르지 않은 소환수도 된다).
    private static string[] WarningTitles(ProjectParameterBindings.Entry e)
    {
        var method=typeof(RoomWorkshopWindow).GetMethod("MinionWarnings",BindingFlags.NonPublic|BindingFlags.Instance);
        Require(method!=null,"RoomWorkshopWindow.MinionWarnings exists");
        var list=(List<(string field,string title,string text)>)method.Invoke(Object.FindFirstObjectByType<RoomWorkshopWindow>(),new object[]{e});
        return list.Select(w=>w.title).ToArray();
    }
    // 경고 줄의 첫 경고 제목(없으면 "").
    private static string FirstWarning()=>WorkshopStatusCheck.Find("경고/0") is Button b && b.gameObject.activeInHierarchy ? b.GetComponentInChildren<TMP_Text>().text : "";
    // 그 행이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다. prefix는 보기의 행 이름 앞부분(소환수 보기 "소환수/", 스킬 보기 "스킬/").
    private static IEnumerator Select(string id,string prefix="소환수/")
    {
        yield return WorkshopStatusCheck.Page("소환수 이전 쪽","소환수 다음 쪽",()=>ListRows().Any(r=>r.name==prefix+id));
        Click(prefix+id); yield return Frames();
    }

    private static int Index(string key)=>Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key==key);
    // 도구막대 소환수 실황의 현현 효과 줄 머리(WorkshopReturn과 같은 꼴, 문구는 데이터의 DescribeShort).
    private static string Riding(MainMinionDataSO m)=>"현현 효과: "+string.Join(", ",m.standbyInfusions.Where(x=>x!=null && x.IsActive).Select(x=>x.DescribeShort()));
    // 플레이어 화면의 줄 이름(= 제목), 위에서 아래 순.
    private static string[] Rows()
    {
        var titles=ProjectPlayerTuning.Knobs.Select(n=>n.title).ToHashSet();
        return Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy && titles.Contains(t.name))
            .OrderBy(t=>-t.anchoredPosition.y).Select(t=>t.name).ToArray();
    }
    private static void Step(string row)=>Press(Child<Button>(row,"+"));
    private static string Value(string row)=>Child<Button>(row,"값").GetComponentInChildren<TMP_Text>().text;
    private static TMP_Text Caption(string row)=>Named(row).Cast<Transform>().Select(c=>c.GetComponent<TMP_Text>()).First(t=>t!=null && t.text==row);
    private static string Text(string name)=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Single(t=>t.gameObject.activeInHierarchy && t.name==name).text;
    private static RectTransform Named(string name)=>WorkshopStatusCheck.Named(name);
    private static T Child<T>(string parent,string child) where T:Component=>WorkshopStatusCheck.Child<T>(parent,child);
    private static void Press(Button button)=>WorkshopStatusCheck.Press(button);
    private static void Click(string name)=>WorkshopStatusCheck.Click(name);
    private static IEnumerator Frames(int count=2)=>WorkshopStatusCheck.Frames(count);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop minions] "+message);
    }
}
#endif
