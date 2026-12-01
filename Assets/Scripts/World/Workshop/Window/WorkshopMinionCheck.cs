#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 제작실 플레이어·소환수 화면 검사. WorkshopMonsterCheck 다음에 같은 조건으로 부른다: 실제 DATA(BALANCE/PLAYER)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// ProjectPlayerTuning·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopItemCheck와 같다).
// P4-1: 1~6(허브 타일로 여는 플레이어 화면과 위치, 묶음 셋의 줄과 표의 필드·종류, 한 칸·원본·고르기·켜기, 저장한 파일, 새 플레이어에 적용,
// 모르는 키는 실행 중 건너뛰고 저장·빌드 검증은 거부).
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
