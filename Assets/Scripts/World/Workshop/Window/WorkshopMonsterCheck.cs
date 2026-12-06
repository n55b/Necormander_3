#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 제작실 몬스터 화면 검사. WorkshopItemCheck 다음에 같은 조건으로 부른다: 원본 적 문서를 실제 DATA에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다.
// DraftStore·ProjectParameters·WorkshopUI 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다(WorkshopItemCheck와 같다).
// P3-1: 1~8(목록·능력치 필드·스테퍼 한 칸과 실행 취소·계산식·글꼴 경고·같은 등급 평균·표 보기·저장과 원본 되돌리기·탭 왕복과 위치).
// P3-2: 9~13(AI 탭의 공유 표시·패턴 칸, 패턴 초안의 미저장 ●와 Ctrl+Z, 도식, 이 적 전용으로 복제, 패턴·외형 선택기).
// P3-3a: 14~18(등장 탭과 소속 군집·뒤로, 일반 ↔ 엘리트, 엘리트 후보, 군집 카드, 군집 후보). P3-3b: 19~22(새 군집·삭제, 적 복제·군집에 넣기·참조 막힘·삭제,
// 층 보스·2페이즈 삭제 막힘, 패턴 보기). P3-4: 23~26(일반 적 시험장 소환과 도구막대 적 패널·걷기 모드 무시, 엘리트·보스 방 시험, 층 보스 배정과 층 요약).
// 캡처 monsters-<n>은 자동 점검이 Logs/Verification에 남긴다(23은 도구막대 적 패널이 열린 화면).
// 검사가 만든 변형은 폴더를 지우고, 원본 변경은 원본값으로 되돌려 저장한다. 끝나면 미저장이 없다.
public static class WorkshopMonsterCheck
{
    private const string Enemies="Assets/SOData/Enemy/Enemy Minion Data/";

    public static IEnumerator Run(Action<string> capture=null)
    {
        var charger=Load("Elites/Charger/Charger Elite Data"); var lion=Load("Enemy Small Lion"); var melee=Load("Monster Doll Melee");
        var all=AssetDatabase.FindAssets("t:EnemyMinionDataSO",new[]{"Assets/SOData/Enemy"}).Select(g=>Load(AssetDatabase.GUIDToAssetPath(g),true)).ToArray();
        // 1. 처음 화면 → 게임 콘텐츠 → 몬스터: 첫 쪽 10행, 등급 색 막대, 프리팹 그림. 정렬상 첫 항목은 허수아비이고 체력이 지수 꼴로 보인다
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Click("몬스터"); yield return Frames();
        var rows=Rows();
        Require(rows.Length==10,"first page lists ten monster rows of "+all.Length+" ("+rows.Length+")");
        foreach(var row in rows)
        {
            var data=Load(AssetDatabase.GUIDToAssetPath(row.name.Substring("몬스터/".Length)),true);
            Require(Close(row.transform.Find("Stripe").GetComponent<Image>().color,TierColor(data.tier)),"row "+data.name+" stripe is the tier color");
            var sprite=data.minionPrefab!=null ? data.minionPrefab.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r=>r.sprite!=null)?.sprite : null;
            if(sprite!=null) Require(row.transform.Find("Icon/Art") is Transform art && art.TryGetComponent(out Image picture) && picture.sprite==sprite,"row "+data.name+" shows the first prefab sprite");
        }
        Require(WorkshopStatusCheck.Screen()=="몬스터 ▼","the screen picker reads the monster screen ("+WorkshopStatusCheck.Screen()+")");
        var opened=(EnemyMinionDataSO)DraftStore.All.Single(d=>d.live).entry.source;
        Require(opened.name==WorkshopCatalog.DummyName && Value("maxHP")=="1E+20","first row is the scarecrow and its health fits as 1E+20 ("+opened.name+" "+Value("maxHP")+")");
        WorkshopStatusCheck.VerifyText("monsters");
        capture?.Invoke("1");
        // 2. 능력치 탭의 행 = SO 필드(적에게 숨긴 공용 칸과 지운 필드는 없다), 참조는 선택기
        yield return Select(Id(charger));
        var expected=ProjectParameters.Fields(charger).Select(f=>f.path).ToHashSet();
        var shown=Detail().Cast<Transform>().Select(t=>t.name).Where(expected.Contains).ToHashSet();
        Require(shown.SetEquals(expected),"monster stats cover every field; hidden: "+string.Join(",",expected.Except(shown)));
        Require(!expected.Any(p=>p is "minionType" or "minionIcon" or "baseEffectValue" || p.StartsWith("rewardItemData",StringComparison.Ordinal)),
            "fields an enemy does not use stay out: "+string.Join(",",expected));
        Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),"no missing field rows");
        Child<Button>("aiPattern","값");
        capture?.Invoke("2");
        // 3. 체력 + 한 칸 = 1(단위 체력), 비교 본문이 초안을 따른다, Ctrl+Z 두 번
        float hp=charger.maxHP;
        Press(Child<Button>("maxHP","+")); yield return Frames();
        Require(charger.maxHP==hp+1,"maxHP + steps by one ("+hp+"→"+charger.maxHP+")");
        Require(Body().Contains("실질 체력 "+Ehp(charger.maxHP,charger.defense)+" "),"comparison follows the draft: "+Body());
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(charger.maxHP==hp,"Ctrl+Z restores the health");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Texts().Any(t=>t.text=="더 되돌릴 것이 없습니다."),"a second Ctrl+Z says nothing is left");
        // 4. 값 칸은 계산식이다
        Press(Child<Button>("maxHP","값"));
        var typed=Child<TMP_InputField>("maxHP","값 입력");
        typed.text="100*2"; typed.onEndEdit.Invoke(typed.text); yield return Frames();
        Require(charger.maxHP==200,"typing 100*2 writes 200 ("+charger.maxHP+")");
        Click("변경 취소"); yield return Frames();
        Require(charger.maxHP==hp,"discarding restores the health");
        Debug.Log("[Workshop monsters] PASS rows, field coverage, one-step health, undo and formula input");
        // 5. 글꼴에 없는 글자: 이름 칸 경고와 경고 줄
        int before=Warnings();
        string missing="QA"+(char)0xBDC1;
        Child<TMP_InputField>("minionName","값").text=missing; yield return Frames();
        var glyphs=Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).SingleOrDefault(t=>t.name=="글꼴 경고" && t.transform.parent.name=="minionName");
        Require(glyphs!=null && glyphs.gameObject.activeInHierarchy && glyphs.text.Contains((char)0xBDC1),"name input warns about a glyph missing from the atlas");
        Require(charger.minionName==missing && Warnings()==before+1,"the warning line counts it ("+before+"→"+Warnings()+")");
        capture?.Invoke("5");
        Click("변경 취소"); yield return Frames();
        // 6. 같은 등급 평균: 일반·2페이즈 아님·자기 제외·허수아비 제외
        yield return Select(Id(melee));
        var peers=all.Concat(ProjectContentVariants.Entries.Select(e=>e.source).OfType<EnemyMinionDataSO>())
            .Where(m=>m!=melee && m.tier==EnemyTier.Normal && !m.isPhaseVariant && m.name!=WorkshopCatalog.DummyName).ToArray();
        string mean=peers.Average(p=>(double)p.maxHP).ToString("0.#",CultureInfo.InvariantCulture);
        Require(Body().Contains("일반 평균 ("+peers.Length+"종)") && Body().Contains("\n체력 "+mean+" ") && !Body().Contains("1E"),
            "normal average leaves out the scarecrow ("+peers.Length+" kinds, health "+mean+"): "+Body());
        capture?.Invoke("6");
        Debug.Log("[Workshop monsters] PASS glyph warning and same-tier average");
        // 7. 표 보기: 9행, 체력 정렬(다시 누르면 내림차순), 파생 묶음, 칸 입력은 그 행 초안이고 파생 열도 그 값을 쓴다
        Click("표 보기"); yield return Frames();
        Require(TableRows().Length==9,"table shows nine rows ("+TableRows().Length+")");
        Click("정렬/maxHP"); yield return Frames();
        Require(Row(0).maxHP==all.Min(m=>m.maxHP),"health sort starts at the lowest ("+Row(0).name+")");
        Click("정렬/maxHP"); yield return Frames();
        Require(Row(0).maxHP==all.Max(m=>m.maxHP),"the same header again starts at the highest ("+Row(0).name+")");
        WorkshopStatusCheck.VerifyText("monster table");
        Click("표 묶음/파생"); yield return Frames();
        Require(WorkshopStatusCheck.Find("정렬/dps")?.GetComponentInChildren<TMP_Text>().text.StartsWith("초당 피해",StringComparison.Ordinal)==true,"derived group has a damage per second column");
        WorkshopStatusCheck.VerifyText("monster derived table");
        Click("표 묶음/능력치"); yield return Frames();
        Click("정렬/maxHP"); yield return Frames();   // 오름차순: 작은 사자가 첫 쪽에 온다
        string lionId=Id(lion);
        Press(Child<Button>("표/"+lionId+"/maxHP","값")); yield return Frames();
        var cell=Child<TMP_InputField>("표/"+lionId+"/maxHP","값 입력");
        cell.text="50"; cell.onEndEdit.Invoke(cell.text); yield return Frames();
        var lionDraft=Draft(lion);
        Require(lionDraft.Dirty && (string)lionDraft.values["maxHP"]=="50" && !lionDraft.live,"a table cell writes that row's draft");
        Require(TableRows().Single(b=>b.name=="표/"+lionId).transform.Find("●").gameObject.activeSelf,"the edited row is marked unsaved");
        Click("표 묶음/파생"); yield return Frames();
        string ehp=Ehp(50,lion.defense);
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Single(t=>t.name=="표/"+lionId+"/ehp").text==ehp,"derived columns use the row draft ("+ehp+")");
        // 경고와 같은 등급 평균도 초안 값이다(X25-2): 고르지 않은 행(작은 사자)의 공속을 저장 없이 0으로 → 그 행 ⚠ +1, 다른 일반 행의 피해 대비가 바뀐다
        var others=TableRows().Select(b=>b.name.Substring(2)).Where(id=>id!=lionId && Load(AssetDatabase.GUIDToAssetPath(id),true).tier==EnemyTier.Normal).ToArray();
        string[] DpsShare()=>others.Select(id=>Cell(id,"dps%")).ToArray();
        var dpsBefore=DpsShare();
        Click("표 묶음/능력치"); yield return Frames();
        int lionWarnings=TableWarnings(lionId);
        Press(Child<Button>("표/"+lionId+"/attackSpeed","값")); yield return Frames();
        cell=Child<TMP_InputField>("표/"+lionId+"/attackSpeed","값 입력");
        cell.text="0"; cell.onEndEdit.Invoke(cell.text); yield return Frames();
        Require(!lionDraft.live && lion.attackSpeed>0 && TableWarnings(lionId)==lionWarnings+1,
            "an unsaved attack speed of 0 adds a warning to that row ("+lionWarnings+"→"+TableWarnings(lionId)+")");
        Click("표 묶음/파생"); yield return Frames();
        Require(others.Length>0 && !DpsShare().SequenceEqual(dpsBefore),"same-tier averages follow the unsaved draft: "+string.Join(",",dpsBefore)+" → "+string.Join(",",DpsShare()));
        capture?.Invoke("7");
        Click("표 묶음/능력치"); yield return Frames();
        Click("상세 보기"); yield return Frames();
        DraftStore.Revert(lionDraft);
        Require(!DraftStore.Unsaved.Any(),"table check leaves nothing unsaved");
        Debug.Log("[Workshop monsters] PASS table rows, sort, derived group and cell input");
        // 8. 저장 → DATA에 값 → 원본으로 → 저장 → 값 없음. 탭 왕복에도 초안이 남고 위치는 그 적 이름으로 끝난다
        yield return Select(lionId);
        string file=Path.Combine(ProjectContentStore.Root,Draft(lion).entry.Document,"parameters.json");
        float attack=lion.attack;
        Press(Child<Button>("attack","+")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(file) && JObject.Parse(File.ReadAllText(file)).ContainsKey("attack") && lion.attack==attack+1,"attack saved to DATA");
        Require(Texts().Any(t=>t.text.Contains("다음에 나오는 적부터")),"status line says when it applies");
        Press(Child<Button>("attack","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require((!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("attack")) && lion.attack==attack,"the original button and save drop the key");
        Press(Child<Button>("attack","+")); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/몬스터");
        var lionRow=Rows().SingleOrDefault(r=>r.name=="몬스터/"+lionId);
        Require(lionRow!=null && lionRow.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="●") && Draft(lion).Dirty && Draft(lion).live,"tabs keep the unsaved monster draft");   // 목록 행의 미저장 ●(꺼진 칸은 비활성)
        string location=Object.FindFirstObjectByType<RoomWorkshopWindow>().CheckLocation;
        Require(location.EndsWith(" › "+lion.minionName,StringComparison.Ordinal),"header location ends with the monster name ("+location+")");
        WorkshopStatusCheck.VerifyText("monster location");
        capture?.Invoke("8");
        Click("변경 취소"); yield return Frames();
        Require(!DraftStore.Unsaved.Any() && lion.attack==attack,"monster check leaves nothing unsaved");
        Debug.Log("[Workshop monsters] PASS save, original, tab round trip and location");

        // 9. AI 탭: 공유 Note(이름이 같은 두 적은 에셋 이름으로 구분)·전용 복제 버튼·패턴 칸 = Fields의 편집 칸(실행 상태 칸 없음)
        var mask=Load("Enemy Small Mask"); var pattern=lion.aiPattern;
        Require(pattern!=null && mask.aiPattern==pattern,"small lion and small mask share a pattern");
        Click("몬스터 탭/AI"); yield return Frames();
        string share=Texts().Select(t=>t.text).FirstOrDefault(t=>t.Contains("함께 씁니다")) ?? "";
        Require(share.Contains("2곳") && share.Contains(mask.minionName+" ("+mask.name+")"),"AI tab names both users of the shared pattern: "+share);
        Require(WorkshopStatusCheck.Find("패턴 전용 복제")?.gameObject.activeInHierarchy==true,"a shared pattern offers the per-enemy copy");
        var patternFields=ProjectParameters.Fields(pattern);
        var editable=patternFields.Where(f=>!f.readOnly).Select(f=>f.path).ToHashSet();
        var patternPaths=patternFields.Select(f=>f.path).ToHashSet();
        var patternRows=Detail().Cast<Transform>().Select(t=>t.name).Where(patternPaths.Contains).ToHashSet();
        Require(editable.Count>0 && patternRows.SetEquals(editable),"pattern rows are its editable fields; missing: "+string.Join(",",editable.Except(patternRows))+" extra: "+string.Join(",",patternRows.Except(editable)));
        // 물려받았지만 그 패턴이 읽지 않는 칸은 AI 탭에 없다(T21, ProjectParameters.HiddenFor): 선딜 장판(spawnTelegraph)은 OnWindupStart를 그대로 쓰는 패턴만,
        // Execute를 덮어쓰는 돌진 엘리트·궁수에는 사거리 여유·후퇴·대체 선딜·모션 배율 칸이 없고, 경로 갱신 간격은 돌진 엘리트만 읽는다
        foreach(var p in AssetDatabase.FindAssets("t:BaseAIPatternSO",new[]{"Assets/SOData"}).Select(g=>AssetDatabase.LoadAssetAtPath<BaseAIPatternSO>(AssetDatabase.GUIDToAssetPath(g))))
        {
            var paths=ProjectParameters.Fields(p).Select(f=>f.path).ToHashSet();
            bool windup=p.GetType()==typeof(BaseAIPatternSO) || p is DualSplitAIPatternSO;
            Require(paths.Contains("spawnTelegraph")==windup,p.name+" shows the windup telegraph only when it reads it ("+p.GetType().Name+")");
            bool ownExecute=p is EliteChargerAIPatternSO or ArcherBossAIPatternSO;
            Require(ProjectParameters.ExecuteOverrideUnread.All(f=>paths.Contains(f)!=ownExecute),
                p.name+" shows the inherited retreat/windup rows only when it runs the base Execute ("+p.GetType().Name+")");
            Require(paths.Contains("chasePathRefreshInterval")==!(p is ArcherBossAIPatternSO),p.name+" shows the chase path interval only when it reads it");
        }
        WorkshopStatusCheck.VerifyText("monster ai");
        capture?.Invoke("9");
        // 10. 패턴 칸 + → 패턴 초안만 미저장(live 아님), 탭 라벨은 그대로이고 ● 라벨이 켜진다 → Ctrl+Z로 되돌리면 꺼진다
        Press(Child<Button>("spawnSearchRadius","+")); yield return Frames();
        var patternDraft=DraftStore.All.Single(d=>d.entry.source==pattern);
        Require(patternDraft.Dirty && !patternDraft.live && !Draft(lion).Dirty,"pattern edits go to the pattern draft only");
        Require(GameObject.Find("AI 미저장")!=null && Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Count(b=>b.gameObject.activeInHierarchy && b.name=="몬스터 탭/AI")==1,
            "the unsaved dot lights and the AI tab keeps its fixed name");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!patternDraft.Dirty && GameObject.Find("AI 미저장")==null,"Ctrl+Z on the AI tab undoes the pattern edit and the dot goes out");
        Debug.Log("[Workshop monsters] PASS AI tab sharing, pattern rows and pattern undo");
        // 11. 도식: 감지·사거리 줄, 30 넘는 값(마법사 감지 10000)은 "넓음"
        Click("미리보기/도식"); yield return Frames();
        Require(Named("도식/attackRange")!=null && Named("도식/detectRange")!=null,"diagram draws the range and detection lines");
        capture?.Invoke("11");
        var magician=Load("Enemy Magician Minion");
        yield return Select(Id(magician));
        Require(Named("도식/detectRange")?.GetComponentsInChildren<TMP_Text>().Any(t=>t.text.Contains("넓음"))==true,"a detection range past 30 is drawn as wide");
        Click("미리보기/비교"); yield return Frames();
        // 12. 이 적 전용으로 복제: 적 초안이 미저장이면 막고, 아니면 패턴 변형 + 적 문서의 aiPattern. 다른 적은 원래 패턴이다. 정리: 원본으로 저장 → 변형 폴더 삭제·재바인딩
        yield return Select(lionId);
        string variants=Path.Combine(ProjectContentStore.Root,ProjectContentVariants.Folder);
        string[] Folders()=>Directory.Exists(variants) ? Directory.GetDirectories(variants) : new string[0];
        var folders=Folders();
        var enemyDraft=Draft(lion);
        DraftStore.Set(enemyDraft,enemyDraft.byPath["attack"],(lion.attack+1).ToString(CultureInfo.InvariantCulture));
        Click("패턴 전용 복제"); yield return Frames();
        Require(Texts().Any(t=>t.text.Contains("적의 변경값을 저장한 뒤")) && Folders().Length==folders.Length,"an unsaved enemy blocks the copy and makes no folder");
        DraftStore.Revert(enemyDraft); yield return Frames();
        Click("패턴 전용 복제"); yield return Frames();
        var made=Folders().Except(folders).ToArray();
        Require(made.Length==1,"the copy makes one new content folder ("+made.Length+")");
        string copyId=Path.GetFileName(made[0]), copyDocument=ProjectContentVariants.Folder+"/"+copyId;
        var definition=JObject.Parse(File.ReadAllText(Path.Combine(made[0],"definition.json")));
        Require((string)definition["template"]==AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pattern)) && definition["autoJoin"]?.Type==JTokenType.Boolean && !(bool)definition["autoJoin"],
            "the definition copies the shared pattern without joining: "+definition.ToString(Newtonsoft.Json.Formatting.None));
        Require(File.Exists(file) && (string)JObject.Parse(File.ReadAllText(file))["aiPattern"]==copyId && lion.aiPattern!=pattern && mask.aiPattern==pattern,
            "the enemy document points at the copy and the other user keeps the original");
        Require(Texts().Any(t=>t.text.Contains("이 적만 씁니다")) && Child<TMP_InputField>("title","이름").text==lion.minionName+" 전용 패턴",
            "the copy is used by this enemy only and shows its name row");
        capture?.Invoke("12");
        Click("몬스터 탭/능력치"); yield return Frames();
        Press(Child<Button>("aiPattern","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(lion.aiPattern==pattern && (!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("aiPattern")),"the original pattern is saved back");
        // 삭제 표시가 없는 변형이라 화면에 파일까지 지우기 버튼이 없다. 화면이 하는 정리(R21)를 같은 순서로 한다
        Directory.Delete(made[0],true);
        ProjectParameterBindings.ReloadCheckout(); DraftStore.Forget(copyDocument);
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/몬스터");   // 화면이 카탈로그를 다시 읽는다
        Require(!ProjectContentVariants.Entries.Any(e=>e.id==copyId) && lion.aiPattern==pattern,"the copy is gone after the cleanup");
        Debug.Log("[Workshop monsters] PASS diagram and the per-enemy pattern copy");
        // 13. 능력치 탭의 AI 패턴 선택기: 일반 적(작은 사자)은 (없음) + 보스 패턴이 아닌 모든 패턴 → Esc.
        //     외형 선택기는 (없음) + 구운 적 몸(Prefabs/Enemy)이고, 몸을 바꾸면 살아 있는 적의 minionPrefab이 바뀐다 → [원본으로].
        //     보스 패턴 적(본마스터)은 같은 종류 패턴만 고르고 외형은 읽기 전용이다.
        Press(Child<Button>("aiPattern","값")); yield return Frames();
        var options=PickerOptions();
        Require(options.SetEquals(PlainPatterns()),"the pattern picker offers every non-boss pattern: "+string.Join(", ",options));
        capture?.Invoke("13");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(GameObject.Find("값 선택")==null && GameObject.Find("Monster detail")!=null,"Esc closes the pattern picker");
        var body=lion.minionPrefab; var other=AssetDatabase.LoadAssetAtPath<GameObject>(WorkshopCatalog.BodyFolder+"/Monster Range_Doll.prefab");
        Require(body!=null && other!=null && body!=other,"the small lion has a body and the ranged doll body exists");
        Require(Child<Button>("minionPrefab","값").interactable,"a normal enemy can pick its look");
        Press(Child<Button>("minionPrefab","값")); yield return Frames();
        options=PickerOptions();
        Require(options.Contains("값/(없음)") && options.Contains("값/"+other.name) && options.Contains("값/"+body.name) && !options.Any(o=>o.Contains("Bone Master") || o.Contains("Elite")),
            "the look picker offers the normal enemy bodies: "+string.Join(", ",options));
        Click("값/"+other.name); yield return Frames();
        Require(lion.minionPrefab==other && Draft(lion).Dirty,"picking a look swaps the live body and marks the draft");
        Press(Child<Button>("minionPrefab","원본")); yield return Frames();
        Require(lion.minionPrefab==body && !Draft(lion).Dirty,"[원본으로] restores the body");
        // 돌진 엘리트는 Execute를 덮어써 물려받은 후퇴·선딜 칸을 읽지 않는다(HiddenFor). 화면에도 그 줄이 없어야 한다.
        yield return Select(Id(charger));
        Click("몬스터 탭/AI"); yield return Frames();
        var eliteRows=Detail().Cast<Transform>().Select(t=>t.name).ToHashSet();
        Require(eliteRows.Contains("chasePathRefreshInterval") && !eliteRows.Overlaps(ProjectParameters.ExecuteOverrideUnread.Append("spawnTelegraph")),
            "the elite AI tab hides the inherited rows its Execute never reads");
        var boss=Load("Boss/Bone Master Data");
        yield return Select(Id(boss));
        Click("몬스터 탭/AI"); yield return Frames();
        Require(!Detail().Cast<Transform>().Any(t=>t.name=="spawnTelegraph"),"the boss AI tab hides the rows its pattern never reads");
        Click("몬스터 탭/능력치"); yield return Frames();
        Require(!Child<Button>("minionPrefab","값").interactable,"a boss pattern enemy keeps its body read-only");
        Press(Child<Button>("aiPattern","값")); yield return Frames();
        options=PickerOptions();
        Require(options.SetEquals(new[]{"값/(없음)","값/"+boss.aiPattern.name}),"a boss pattern enemy picks only the same kind: "+string.Join(", ",options));
        yield return WorkshopItemCheck.Press(Key.Escape);
        yield return Select(Id(lion));
        Require(!DraftStore.Unsaved.Any(),"monster check leaves nothing unsaved");
        Debug.Log("[Workshop monsters] PASS pattern and look pickers");

        // 14. 등장 탭의 소속 군집 버튼 → 군집 보기·그 군집 → ← 뒤로 → 적 보기·등장 탭
        var minions=AssetDatabase.LoadAssetAtPath<MinionRegistrySO>("Assets/SOData/Registry/Minion Registry.asset");
        var clusters=AssetDatabase.LoadAssetAtPath<EnemyClusterRegistrySO>("Assets/SOData/Registry/EnemyClusterRegistry.asset");
        const string BasicPath="Assets/SOData/Enemy/Enemy Clusters/Basic Enemy Cluster.asset";
        var basic=AssetDatabase.LoadAssetAtPath<EnemyClusterSO>(BasicPath);
        Require(minions!=null && clusters!=null && basic!=null && clusters.enemyClusters.Contains(basic),"minion registry, cluster registry and the Basic cluster");
        string basicId=AssetDatabase.AssetPathToGUID(BasicPath), basicDocument=ProjectParameterBindings.Group(BasicPath)+"/"+basicId;
        var chargerMinion=Load("Enemy Charger Minion");
        yield return Select(Id(chargerMinion));
        Click("몬스터 탭/등장"); yield return Frames();
        var member=WorkshopStatusCheck.Find("소속 군집/"+basicDocument);
        Require(member!=null && member.gameObject.activeInHierarchy && member.GetComponentInChildren<TMP_Text>().text.StartsWith(basic.clusterName+" ×1",StringComparison.Ordinal),
            "uses tab lists the Basic cluster with one charger: "+member?.GetComponentInChildren<TMP_Text>().text);
        WorkshopStatusCheck.VerifyText("monster uses");
        capture?.Invoke("14");
        Click("소속 군집/"+basicDocument); yield return Frames();
        Require(GameObject.Find("Cluster detail")!=null && Live()==basic,"the cluster button opens the cluster view on Basic");
        WorkshopStatusCheck.VerifyText("monster clusters");
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Monster detail")!=null && Live()==chargerMinion && WorkshopStatusCheck.Find("소속 군집/"+basicDocument)?.gameObject.activeInHierarchy==true,
            "back returns to the enemy view on the uses tab");
        // 15. 일반 → 엘리트: tier와 몬스터 등록부 MEMBERS 둘이 한 초안에, 살아 있는 엘리트 후보, 군집 안내·경고 → 저장 → 다시 열어도 엘리트 → 일반 → 구조 파일 없음
        yield return Select(Id(melee));
        string meleeMembers=Path.Combine(ProjectContentStore.Root,Draft(melee).entry.Document,"MEMBERS");
        int membersBefore=Directory.Exists(meleeMembers) ? Directory.GetFiles(meleeMembers,"*",SearchOption.AllDirectories).Length : 0;
        string minionsId=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(minions));
        string EliteFile="MEMBERS/"+minionsId+"/eliteMinionData.json", NormalFile="MEMBERS/"+minionsId+"/enemyMinionData.json";
        Click("tier/엘리트"); yield return Frames();
        var meleeDraft=Draft(melee);
        bool Included(string file,bool on)=>meleeDraft.files.TryGetValue(file,out var json) && JObject.Parse(json)["included"]?.Value<bool>()==on;
        Require((string)meleeDraft.values["tier"]=="Elite" && Included(EliteFile,true) && Included(NormalFile,false) && melee.tier==EnemyTier.Elite,
            "elite tier writes the tier and both minion registry memberships in one draft: "+string.Join(",",meleeDraft.files.Keys));
        Require(WorkshopCatalog.Shared.Elites.Contains(melee),"the live floor elite candidates include the converted enemy");
        Require(Texts().Any(t=>t.text.Contains("군집 1개에 들어 있어")) && Texts().Any(t=>t.text=="엘리트가 일반 군집에 있음"),"the uses tab and the warning line say it is still in a normal cluster");
        capture?.Invoke("15");
        Click("프로젝트에 저장"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/몬스터");
        Require(melee.tier==EnemyTier.Elite && WorkshopCatalog.Shared.Elites.Contains(melee) && !Draft(melee).Dirty,"the saved elite stays elite when reopened");
        Click("tier/일반"); yield return Frames();
        Require(!Draft(melee).files.Keys.Any(k=>k.StartsWith("MEMBERS/",StringComparison.Ordinal)) && !Draft(melee).values.ContainsKey("tier") && !WorkshopCatalog.Shared.Elites.Contains(melee),
            "back to normal leaves no membership files (the original state)");
        Click("프로젝트에 저장"); yield return Frames();
        Require(melee.tier==EnemyTier.Normal && (Directory.Exists(meleeMembers) ? Directory.GetFiles(meleeMembers,"*",SearchOption.AllDirectories).Length : 0)==membersBefore,
            "saving the original tier leaves no membership files");
        Debug.Log("[Workshop monsters] PASS uses tab, cluster link and back, normal ↔ elite with membership");
        // 16. 엘리트 후보 끄기 → 후보에서 빠짐 → 변경 취소 → 다시 후보
        yield return Select(Id(charger));
        Require(WorkshopCatalog.Shared.Elites.Contains(charger),"the charger elite is a floor elite candidate");
        Press(Child<Button>("엘리트 후보","값")); yield return Frames();
        Require(!WorkshopCatalog.Shared.Elites.Contains(charger),"turning the candidate off removes it from the live candidates");
        Click("변경 취소"); yield return Frames();
        Require(WorkshopCatalog.Shared.Elites.Contains(charger) && !Draft(charger).Dirty,"discarding puts the candidate back");
        // 17. 군집 보기: 카드 3개 → 적 추가(LISTS 한 파일) → 새 카드 마릿수 + → 카드 삭제 → Ctrl+Z → 변경 취소
        Click("몬스터 보기/군집"); yield return Frames();
        Click("군집/"+basicId); yield return Frames();
        int cardCount=basic.enemies.Count;   // 원소 카드 수 = 살아 있는 군집의 원소 수(기획 값이 원소를 더했을 수 있다)
        Require(Cards().Length==cardCount && Live()==basic,"Basic shows one card per element ("+Cards().Length+" / "+cardCount+")");
        Click("적 추가"); yield return Frames();
        Click("적 추가/일반 · "+Load("Enemy Magician Minion").minionName); yield return Frames();
        var basicDraft=DraftStore.All.Single(d=>d.entry.source==basic);
        var lists=basicDraft.files.Keys.Where(k=>k.StartsWith("LISTS/enemies/",StringComparison.Ordinal)).ToArray();
        Require(Cards().Length==cardCount+1 && lists.Length==1,"adding an enemy makes one more card and one LISTS file ("+Cards().Length+", "+lists.Length+")");
        string added=Path.GetFileNameWithoutExtension(lists[0]);
        Press(Child<Button>("enemies/@"+added+"/count","+")); yield return Frames();
        Require(basic.enemies.Any(r=>r.id==added && r.count==2) && (string)basicDraft.values["enemies/@"+added+"/count"]=="2","the new card's count steps to two");
        WorkshopStatusCheck.VerifyText("monster cluster cards");
        capture?.Invoke("17");
        Click("군집 원소/"+added+"/삭제"); yield return Frames();
        Require(Cards().Length==cardCount,"the delete button removes the new card");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Cards().Length==cardCount+1,"Ctrl+Z brings the card back");
        Click("변경 취소"); yield return Frames();
        Require(!basicDraft.Dirty && !basicDraft.files.Keys.Any(ProjectStructure.IsStructure) && Cards().Length==cardCount,"discarding leaves no structure files");
        // 18. 군집 후보 끄기 → 등록부에서 빠짐·막대 회색 → 변경 취소
        Press(Child<Button>("군집 후보","값")); yield return Frames();
        var stripe=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b=>b.gameObject.activeInHierarchy && b.name=="군집/"+basicId).transform.Find("Stripe").GetComponent<Image>().color;
        Require(!clusters.enemyClusters.Contains(basic) && Close(stripe,TierColor(EnemyTier.Normal)),"turning the candidate off leaves the live registry and greys the row");
        Click("변경 취소"); yield return Frames();
        Require(clusters.enemyClusters.Contains(basic) && !basicDraft.Dirty,"discarding puts the cluster back in the registry");
        Click("몬스터 보기/적"); yield return Frames();
        Require(GameObject.Find("Monster detail")!=null && !DraftStore.Unsaved.Any(),"monster check leaves nothing unsaved");
        Debug.Log("[Workshop monsters] PASS elite candidate toggle, cluster cards and cluster candidate");

        // 19. 새 군집 → 빈 군집·만들 때 등장 → 만들기: 카드 0개, 군집 등록부에 있음 → 적 추가 → 저장 → 군집 삭제 → 저장 → 등록부에서 빠지고 삭제됨 필터에 있음 → 폴더 정리
        Click("몬스터 보기/군집"); yield return Frames();
        Click("새 군집"); yield return Frames();
        GameObject.Find("새 군집 이름").GetComponent<TMP_InputField>().text="QA 군집";
        Click("시작/빈 군집"); yield return Frames();
        Click("만들 때 등장"); yield return Frames();
        Require(GameObject.Find("Cluster create")!=null && GameObject.Find("만들 때 등장").GetComponentInChildren<TMP_Text>().text=="켜짐","the cluster create window turns appearance on");
        WorkshopStatusCheck.VerifyText("monster cluster create");
        Click("만들기"); yield return Frames();
        var qaCluster=ProjectContentVariants.Entries.Single(e=>e.title=="QA 군집");
        var qa=(EnemyClusterSO)qaCluster.source;
        Require(Rows().Any(r=>r.name=="군집/"+qaCluster.id) && Live()==qa && Cards().Length==0 && clusters.enemyClusters.Contains(qa),
            "a blank new cluster has no cards and joins the cluster registry");
        Click("적 추가"); yield return Frames();
        Click("적 추가/일반 · "+melee.minionName); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(qa.enemies.Count==1 && qa.enemies[0].enemyData==melee && !DraftStore.Find(qaCluster.Document).Dirty,"the new cluster saves one melee row");
        Click("군집 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string qaFolder=Path.Combine(ProjectContentStore.Root,qaCluster.Document);
        Require(File.Exists(Path.Combine(qaFolder,ProjectStructure.RemovedFile)) && !clusters.enemyClusters.Contains(qa) && !Rows().Any(r=>r.name=="군집/"+qaCluster.id),
            "a deleted cluster leaves the registry and the list");
        Click("몬스터 필터/삭제됨"); yield return Frames();
        Require(Rows().Any(r=>r.name=="군집/"+qaCluster.id),"the deleted filter lists the cluster");
        capture?.Invoke("19");
        yield return Purge(qaCluster,"군집 영구 삭제");
        Click("몬스터 필터/전체"); yield return Frames();
        Debug.Log("[Workshop monsters] PASS new blank cluster, delete and purge");

        // 20. 적 복제 → QA 인형(어디에도 없음) → 군집에 넣기(Slime, 즉시 저장) → 삭제는 그 군집 행이 막고 참조 버튼은 군집 보기로 → 그 카드 삭제·저장 → 뒤로 → 삭제 → 저장 → 삭제됨 필터 → 폴더 정리
        const string SlimePath="Assets/SOData/Enemy/Enemy Clusters/Slime Enemy Cluster.asset";
        var slime=AssetDatabase.LoadAssetAtPath<EnemyClusterSO>(SlimePath);
        string slimeDocument=ProjectParameterBindings.Group(SlimePath)+"/"+AssetDatabase.AssetPathToGUID(SlimePath), slimeFolder=Path.Combine(ProjectContentStore.Root,slimeDocument);
        Click("몬스터 보기/적"); yield return Frames();
        yield return Select(Id(melee));
        Click("몬스터 복제"); yield return Frames();
        Require(GameObject.Find("Monster create")!=null && Texts().Any(t=>t.text.Contains("새 몬스터는 방에 직접 놓을 수 없습니다")),"the enemy create window says new monsters cannot be placed in rooms");
        GameObject.Find("새 적 이름").GetComponent<TMP_InputField>().text="QA 인형";
        WorkshopStatusCheck.VerifyText("monster create");
        capture?.Invoke("20");
        Click("만들기"); yield return Frames();
        var doll=ProjectContentVariants.Entries.Single(e=>e.title=="QA 인형");
        var dollRow=Rows().SingleOrDefault(r=>r.name=="몬스터/"+doll.id);
        Require(dollRow!=null && dollRow.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="꺼짐") && Live()==doll.source,"the new enemy appears nowhere yet");
        Click("몬스터 탭/등장"); yield return Frames();
        Click("군집에 넣기"); yield return Frames();
        Click("군집에 넣기/"+slime.clusterName); yield return Frames();
        string slimeRow=slime.enemies.Where(r=>r.enemyData==doll.source).Select(r=>r.id).SingleOrDefault();
        Require(slimeRow!=null && File.Exists(Path.Combine(slimeFolder,"LISTS","enemies",slimeRow+".json")) &&
            (string)JObject.Parse(File.ReadAllText(Path.Combine(slimeFolder,"parameters.json")))["enemies/@"+slimeRow+"/enemyData"]==doll.id,"adding to a cluster saves that cluster's row at once");
        Require(WorkshopStatusCheck.Find("소속 군집/"+slimeDocument)?.gameObject.activeInHierarchy==true,"the uses tab lists the new membership");
        Click("몬스터 삭제"); yield return Frames();
        string reference="참조/"+slimeDocument+"/enemies/@"+slimeRow+"/enemyData";
        Require(WorkshopStatusCheck.Find(reference)?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(DraftStore.Find(doll.Document).files),"the cluster row blocks the delete and lists it");
        Click(reference); yield return Frames();
        Require(GameObject.Find("Cluster detail")!=null && Live()==slime,"the reference opens the cluster view on that cluster");
        Click("군집 원소/"+slimeRow+"/삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!slime.enemies.Any(r=>r.id==slimeRow) && !DraftStore.Find(slimeDocument).Dirty,"the row is removed and saved");
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Monster detail")!=null && Live()==doll.source,"back returns to the new enemy");
        Click("몬스터 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(Path.Combine(ProjectContentStore.Root,doll.Document,ProjectStructure.RemovedFile)) && !Rows().Any(r=>r.name=="몬스터/"+doll.id),"the unreferenced enemy is deleted and leaves the list");
        Click("몬스터 필터/삭제됨"); yield return Frames();
        Require(Rows().Any(r=>r.name=="몬스터/"+doll.id),"the deleted filter lists the enemy");
        yield return Purge(doll,"몬스터 영구 삭제");
        Click("몬스터 필터/전체"); yield return Frames();
        Debug.Log("[Workshop monsters] PASS enemy copy, add to cluster, reference block, delete and purge");

        // 21. 층 보스는 맵 생성 설정의 참조가 막고, 2페이즈 데이터는 늘 막는다. 2페이즈 사용처는 프리팹 컴포넌트와 패턴이다
        var boneMaster=Load("Boss/Bone Master Data"); var bonePhase=Load("Boss/Bone Master Phase 2 Data"); var archerPhase=Load("Elites/Archer/Archer Elite Phase 2 Data");
        const string MapPath="Assets/SOData/Map/MapGenerationData.asset";
        var map=AssetDatabase.LoadAssetAtPath<MapGenerationDataSO>(MapPath);
        string bossId=map.floorBosses.First(b=>b.boss==boneMaster).id;
        string bossReference="참조/"+ProjectParameterBindings.Group(MapPath)+"/"+AssetDatabase.AssetPathToGUID(MapPath)+"/floorBosses/@"+bossId+"/boss";
        yield return Select(Id(boneMaster));
        Click("몬스터 삭제"); yield return Frames();
        Require(WorkshopStatusCheck.Find(bossReference)?.gameObject.activeInHierarchy==true && !ProjectStructure.IsRemoved(Draft(boneMaster).files),"the floor boss entry blocks deleting the boss");
        capture?.Invoke("21");
        yield return Select(Id(bonePhase));
        Click("몬스터 탭/등장"); yield return Frames();
        Require(Texts().Any(t=>t.text.Contains("BoneMasterController")),"the phase-two uses list the boss prefab controller");
        Click("몬스터 삭제"); yield return Frames();
        Require(Texts().Any(t=>t.text.Contains("2페이즈 데이터는 삭제하지 않습니다")) && !ProjectStructure.IsRemoved(Draft(bonePhase).files),"phase-two data is never deleted");
        yield return Select(Id(archerPhase));
        Require(Texts().Any(t=>t.text.Contains("Archer Elite Pattern · 2페이즈 데이터")),"the archer phase-two uses list its pattern");
        Require(!DraftStore.Unsaved.Any(),"blocked deletes leave nothing unsaved");
        Debug.Log("[Workshop monsters] PASS floor boss and phase-two delete blocks");

        // 22. 패턴 보기: 첫 쪽 10행·쪽 1/2, 공유 패턴은 쓰는 두 적이 삭제를 막는다 → 복제 QA 패턴(안 씀) → 이름 QA 패턴 2 저장 → 삭제 저장 →
        //     작은 사자의 AI 패턴 선택지에 없음 → 삭제됨 필터 → 복원 저장 → 뒤로는 적 보기 → 폴더 정리
        Click("몬스터 보기/패턴"); yield return Frames();
        Require(Rows().Count(r=>r.name.StartsWith("패턴/",StringComparison.Ordinal))==10 && Texts().Any(t=>t.text=="1/2"),"the pattern view lists ten rows on page 1/2");
        yield return Select(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pattern)),"패턴/");
        Require(Live()==pattern && Texts().Any(t=>t.text.Contains("함께 씁니다") && t.text.Contains("2곳")),"the pattern detail says two enemies share it");
        WorkshopStatusCheck.VerifyText("monster patterns");
        Click("패턴 삭제"); yield return Frames();
        foreach(var user in new[]{lion,mask})
            Require(WorkshopStatusCheck.Find("참조/"+ProjectParameterBindings.Group(AssetDatabase.GetAssetPath(user))+"/"+Id(user)+"/aiPattern")?.gameObject.activeInHierarchy==true,
                "the shared pattern's delete lists "+user.name);
        Require(!ProjectStructure.IsRemoved(DraftStore.All.Single(d=>d.entry.source==pattern).files),"a used pattern is not deleted");
        capture?.Invoke("22");
        Click("패턴 복제"); yield return Frames();
        GameObject.Find("새 패턴 이름").GetComponent<TMP_InputField>().text="QA 패턴";
        Click("만들기"); yield return Frames();
        var qaPattern=ProjectContentVariants.Entries.Single(e=>e.title=="QA 패턴");
        Require(Rows().SingleOrDefault(r=>r.name=="패턴/"+qaPattern.id)?.GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="안 씀")==true && Live()==qaPattern.source,
            "the new pattern is used by no enemy");
        Child<TMP_InputField>("title","이름").text="QA 패턴 2"; yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        string qaPatternFolder=Path.Combine(ProjectContentStore.Root,qaPattern.Document);
        Require((string)JObject.Parse(File.ReadAllText(Path.Combine(qaPatternFolder,"definition.json")))["title"]=="QA 패턴 2","renaming the pattern saves its title");
        Click("패턴 삭제"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(Path.Combine(qaPatternFolder,ProjectStructure.RemovedFile)) && !Rows().Any(r=>r.name=="패턴/"+qaPattern.id),"an unused pattern is deleted and leaves the list");
        Click("몬스터 보기/적"); yield return Frames();
        yield return Select(lionId);
        Click("몬스터 탭/능력치"); yield return Frames();
        Press(Child<Button>("aiPattern","값")); yield return Frames();
        options=PickerOptions();
        Require(options.SetEquals(PlainPatterns()) && !options.Contains("값/"+qaPattern.Title),"a deleted pattern leaves the pattern picker: "+string.Join(", ",options));
        yield return WorkshopItemCheck.Press(Key.Escape);
        Click("몬스터 보기/패턴"); yield return Frames();
        Click("몬스터 필터/삭제됨"); yield return Frames();
        yield return Select(qaPattern.id,"패턴/");
        Click("패턴 복원"); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(Path.Combine(qaPatternFolder,ProjectStructure.RemovedFile)) && !ProjectStructure.IsRemoved(DraftStore.Find(qaPattern.Document).files),"restoring the pattern saves without the mark");
        Click("몬스터 필터/전체"); yield return Frames();
        Click("뒤로"); yield return Frames();
        Require(GameObject.Find("Monster detail")!=null && Live()==lion,"back from the pattern view returns to the enemy view");
        // 복원해서 삭제 표시가 없으니 파일까지 지우기 버튼도 없다. 화면이 하는 정리(R21)를 같은 순서로 한다
        Directory.Delete(qaPatternFolder,true);
        ProjectParameterBindings.ReloadCheckout(); DraftStore.Forget(qaPattern.Document);
        yield return WorkshopStatusCheck.Tab("탭/아이템");
        yield return WorkshopStatusCheck.Tab("탭/몬스터");
        Require(!ProjectContentVariants.Entries.Any(e=>e.id==qaPattern.id) && GameObject.Find("Monster detail")!=null && !DraftStore.Unsaved.Any(),"the pattern copy is gone and nothing is unsaved");
        Debug.Log("[Workshop monsters] PASS pattern view, pattern copy, rename, delete block, delete and restore");

        // 23. 일반 적 F6(걷기 모드를 켜도 같다): 시험장에 그 적 → 도구막대 '적'으로 다른 일반 적 하나 → 모두 제거(허수아비는 남음) → 편집으로 같은 적·같은 하위 탭
        bool walk=WorkshopTrial.WalkMode;
        WorkshopTrial.WalkMode=true;
        try
        {
            yield return Select(Id(melee));
            Click("몬스터 탭/등장"); yield return Frames();
            Click("시험 F6");
            if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 알린다
            yield return WorkshopStatusCheck.Battle();
            Require(WorkshopTrial.Active && WorkshopTrial.WalkMode && !WorkshopTrial.Walking,"the arena ignores walk mode");
            float until=Time.realtimeSinceStartup+10;
            while(Alive(melee,6)==0 && Time.realtimeSinceStartup<until) yield return null;
            Require(Alive(melee,6)==1,"F6 spawns the enemy within six units of the player ("+Alive(melee,6)+")");
            Require(Texts().Any(t=>t.text=="소환: "+Shown(melee)+" ×1"),"the toolbar reports the spawn");
            Click("적 소환"); yield return Frames();
            Require(GameObject.Find("Trial foes")!=null && WorkshopStatusCheck.Find("소환/"+Id(charger))==null,"the foe panel opens and lists normal enemies only");
            string chargerMinionId=Id(chargerMinion);
            for(int n=0;n<5 && WorkshopStatusCheck.Find("소환/"+chargerMinionId)?.gameObject.activeInHierarchy!=true;n++){ Click("소환 다음 쪽"); yield return Frames(); }
            Click("소환/"+chargerMinionId);
            until=Time.realtimeSinceStartup+10;   // F6 소환과 같이 나타날 때까지 기다린다(2프레임만 기다리면 배치 실행에서 가끔 세지 못했다, P4-1)
            while(Alive(chargerMinion,6)==0 && Time.realtimeSinceStartup<until) yield return null;
            Require(Alive(chargerMinion,6)==1,"the foe panel spawns one more enemy next to the player ("+Alive(chargerMinion,6)+")");
            capture?.Invoke("23");
            Click("적 모두 제거"); yield return Frames();
            Require(Alive(melee)==0 && Alive(chargerMinion)==0,"remove all clears the spawned enemies");
            Require(CharacterStatus.ActiveEnemies.Any(s=>s!=null && s.GetComponentsInParent<Transform>().Any(t=>t.name.StartsWith(WorkshopCatalog.DummyName,StringComparison.Ordinal))),
                "the arena scarecrow stays");
            Click("편집으로");
            yield return WorkshopStatusCheck.Workshop();
            Require(GameObject.Find("Monster detail")!=null && Live()==melee && WorkshopStatusCheck.Find("소속 군집/"+basicDocument)?.gameObject.activeInHierarchy==true,
                "returning reopens the same enemy on the uses tab");
        }
        finally { WorkshopTrial.WalkMode=walk; }
        Debug.Log("[Workshop monsters] PASS normal enemy trial, toolbar foe panel and return");
        // 24·25. 엘리트·보스 F6: 그 종류의 방 원본에서 그 적이 상대(TrialFoe·PrepareFoe) → 편집으로
        yield return Select(Id(charger));
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");
        yield return WorkshopStatusCheck.Battle();
        var eliteRoom=Object.FindFirstObjectByType<EliteRoomEvent>();
        Require(WorkshopTrial.Stage?.id==WorkshopTrial.ArenaId && eliteRoom!=null && eliteRoom.PrewarmEliteData==charger,
            "the elite trial plays an elite room against the charger elite ("+(eliteRoom!=null && eliteRoom.PrewarmEliteData!=null ? eliteRoom.PrewarmEliteData.name : "none")+")");
        capture?.Invoke("24");
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        Require(GameObject.Find("Monster detail")!=null && Live()==charger,"returning reopens the elite");
        yield return Select(Id(boneMaster));
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");
        yield return WorkshopStatusCheck.Battle();
        var bossRoom=Object.FindFirstObjectByType<BossRoomEvent>();
        Require(WorkshopTrial.Stage?.id==WorkshopTrial.ArenaId && bossRoom!=null && bossRoom.PrewarmBossData==boneMaster,
            "the boss trial plays a boss room against the bone master ("+(bossRoom!=null && bossRoom.PrewarmBossData!=null ? bossRoom.PrewarmBossData.name : "none")+")");
        capture?.Invoke("25");
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        Require(GameObject.Find("Monster detail")!=null && Live()==boneMaster && !DraftStore.Unsaved.Any(),"returning reopens the boss");
        Debug.Log("[Workshop monsters] PASS elite and boss room trials");
        // 26. 층 보스 배정: 본 마스터를 5층 보스로 → 맵 생성 설정 문서에 LISTS 원소 하나·값 둘이 바로 저장, 층 요약 '5층 보스' → 해제 → 파일 없음
        Click("몬스터 탭/등장"); yield return Frames();
        string mapDocument=ProjectParameterBindings.Group(MapPath)+"/"+AssetDatabase.AssetPathToGUID(MapPath), mapFolder=Path.Combine(ProjectContentStore.Root,mapDocument);
        string listFolder=Path.Combine(mapFolder,"LISTS","floorBosses"), mapValuesFile=Path.Combine(mapFolder,"parameters.json");
        string[] MapFiles()=>Directory.Exists(mapFolder) ? Directory.GetFiles(mapFolder,"*",SearchOption.AllDirectories).Select(f=>Path.GetRelativePath(mapFolder,f)).OrderBy(f=>f,StringComparer.Ordinal).ToArray() : new string[0];
        var mapStart=MapFiles(); var mapValues=WorkshopStatusCheck.Json(mapValuesFile);
        var thirdBoss=map.GetBossForFloor(3);   // 기획 값이 3층 보스를 바꿨을 수 있다. 5층 배정·해제가 3층을 건드리지 않는지만 본다
        Require(map.GetBossForFloor(5)==null,"floor 5 has no boss");
        // 최종 보스 표시는 런타임과 같은 LastBossFloor 규칙이다. 지금 데이터는 3층(본 마스터)이 마지막 보스 층이다.
        string BossRow(int floor)
        {
            var row=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(r=>r.name=="층 보스/"+floor);
            var label=row!=null ? row.GetComponentInChildren<TMP_Text>() : null;
            return label!=null ? label.text : "";
        }
        const string FinalMark="최종(게임 클리어)";
        int lastFloor=map.LastBossFloor;   // 지금 데이터: 3층 본 마스터
        Require(map.GetBossForFloor(lastFloor)!=boneMaster || BossRow(lastFloor).Contains(FinalMark),
            "the last boss floor row is marked final: "+lastFloor+"='"+BossRow(lastFloor)+"'");
        Press(Child<Button>("층 배정","값")); yield return Frames();
        var floorInput=Child<TMP_InputField>("층 배정","값 입력");
        floorInput.text="5"; floorInput.onEndEdit.Invoke(floorInput.text); yield return Frames();
        Click("층 보스 지정"); yield return Frames();
        var bossFiles=(Directory.Exists(listFolder) ? Directory.GetFiles(listFolder,"*.json") : new string[0]).Where(f=>!mapStart.Contains(Path.GetRelativePath(mapFolder,f))).ToArray();
        Require(bossFiles.Length==1,"assigning a floor boss saves one floorBosses element ("+bossFiles.Length+")");
        string bossRow=Path.GetFileNameWithoutExtension(bossFiles[0]);
        var bossValues=WorkshopStatusCheck.Json(mapValuesFile);
        Require((string)bossValues["floorBosses/@"+bossRow+"/floor"]=="5" && (string)bossValues["floorBosses/@"+bossRow+"/boss"]==Id(boneMaster),
            "the element saves its floor and boss: "+bossValues.ToString(Newtonsoft.Json.Formatting.None));
        Require(map.GetBossForFloor(5)==boneMaster && map.GetBossForFloor(3)==thirdBoss && WorkshopStatusCheck.Find("층 보스 해제/5")?.gameObject.activeInHierarchy==true &&
            Texts().Any(t=>t.text.Split('\n').Any(l=>l.Contains("5층 보스") && (thirdBoss!=boneMaster || l.Contains("3층 보스")))) && !DraftStore.Unsaved.Any(),
            "the live map has the floor 5 boss and the floor summary lists both floors");
        Require(BossRow(5).Contains(FinalMark) && !BossRow(3).Contains(FinalMark),
            "only the new highest boss floor is final: 5='"+BossRow(5)+"' 3='"+BossRow(3)+"'");
        WorkshopStatusCheck.VerifyText("monster boss floors");
        capture?.Invoke("26");
        Click("층 보스 해제/5"); yield return Frames();
        Require(!File.Exists(bossFiles[0]) && map.GetBossForFloor(5)==null && map.GetBossForFloor(3)==thirdBoss,"releasing the floor removes only that element");
        Require(MapFiles().SequenceEqual(mapStart) && WorkshopStatusCheck.Changed(mapValues,mapValuesFile).Length==0,"the map document is back to its start: "+string.Join(",",MapFiles()));
        Require(!DraftStore.Unsaved.Any(),"monster check leaves nothing unsaved");
        Debug.Log("[Workshop monsters] PASS floor boss assign, floor summary and release");
    }
    // 살아 있는 그 적의 수(within: 플레이어와의 거리, 유닛).
    private static int Alive(EnemyMinionDataSO data,float within=float.MaxValue)
    {
        var game=GameManager.Instance; var player=game!=null ? game.PLAYERCONTROLLER : null;
        return Object.FindObjectsByType<BaseEntity>(FindObjectsSortMode.None).Count(b=>b.isActiveAndEnabled && b.MinionData==data &&
            b.GetComponentInChildren<CharacterHealth>()?.IsDead!=true && (player==null || Vector2.Distance(b.transform.position,player.transform.position)<=within));
    }
    private static string Shown(EnemyMinionDataSO m)=>string.IsNullOrWhiteSpace(m.minionName) ? m.name : m.minionName;
    // 파일까지 지우기: 격리 복사본은 Workshop 실행 동안 DATA를 커밋한 Git 저장소라(ps1) 새 콘텐츠는 막는 까닭이 없다. 화면의 두 번 누름 경로를 실제로 돈다(D1-015).
    private static IEnumerator Purge(ProjectParameterBindings.Entry entry,string button)
    {
        string folder=Path.Combine(ProjectContentStore.Root,entry.Document), blocker=ProjectContentVariants.PurgeBlocker(entry.id);
        Require(blocker==null,"purge is open in the verification copy: "+blocker);
        Click(button); yield return Frames(); Click(button); yield return Frames();
        Require(!Directory.Exists(folder) && !ProjectContentVariants.Entries.Any(e=>e.id==entry.id),"the purged folder "+entry.id+" is gone");
    }
    // 화면이 연(live) 초안의 SO.
    private static ScriptableObject Live()=>DraftStore.All.SingleOrDefault(d=>d.live)?.entry.source;
    // 군집 보기의 원소 카드("군집 원소/<id>", [×]는 그 안의 "…/삭제").
    private static RectTransform[] Cards()=>Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
        .Where(t=>t.gameObject.activeInHierarchy && t.name.StartsWith("군집 원소/",StringComparison.Ordinal) && t.name.Count(c=>c=='/')==1).ToArray();
    // 이름에 '/'가 든 칸(도식/<경로>)은 GameObject.Find가 경로로 읽는다. 이름으로 찾는다(없으면 null).
    private static RectTransform Named(string name)=>WorkshopStatusCheck.TryNamed(name);

    // 몬스터 화면의 등급 색(일반 회색·엘리트 보라·보스 빨강).
    private static Color TierColor(EnemyTier tier)=>tier switch
        { EnemyTier.Boss=>new Color32(255,90,77,255), EnemyTier.Elite=>new Color32(190,115,255,255), _=>new Color32(180,180,180,255) };
    // 실질 체력 = 체력 / (1 - 방어%), 방어는 런타임 상한(CharacterStat.MAX_DEF_PERCENT)에서 잘린다. 화면과 같은 꼴(소수 한 자리)로.
    private static string Ehp(double hp,double defense)=>(hp/(1-Math.Clamp(defense,0,CharacterStat.MAX_DEF_PERCENT)/100)).ToString("0.#",CultureInfo.InvariantCulture);
    private static string Body()=>GameObject.Find("비교 본문").GetComponent<TMP_Text>().text;
    private static string Value(string path)=>GameObject.Find(path+"/값").GetComponentInChildren<TMP_Text>().text;
    // 경고 줄의 "⚠ n"(없으면 0).
    private static int Warnings()
    {
        var count=GameObject.Find("경고 줄").GetComponentsInChildren<TMP_Text>().FirstOrDefault(t=>t.text.StartsWith("⚠ ",StringComparison.Ordinal));
        return count!=null ? int.Parse(count.text.Substring(2),CultureInfo.InvariantCulture) : 0;
    }
    // 열린 고르기 창(WorkshopUI.Picker)의 선택지 버튼 이름("값/<라벨>").
    private static HashSet<string> PickerOptions()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="Grid").Select(b=>b.name).ToHashSet();
    // 일반 적의 패턴 선택지: (없음) + 원본 패턴 중 보스 패턴이 아닌 것(삭제 표시 없음).
    private static HashSet<string> PlainPatterns()=>AssetDatabase.FindAssets("t:AIPatternSO",new[]{"Assets/SOData"})
        .Select(g=>AssetDatabase.LoadAssetAtPath<AIPatternSO>(AssetDatabase.GUIDToAssetPath(g))).Where(p=>p!=null && p is not BossAIPatternSO)
        .Select(p=>"값/"+p.name).Append("값/(없음)").ToHashSet();
    private static EnemyMinionDataSO Load(string name,bool path=false)
    {
        var data=AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(path ? name : Enemies+name+".asset");
        Require(data!=null,"enemy asset "+name);
        return data;
    }
    private static Transform Detail()=>GameObject.Find("Monster detail").transform.Find("Content");
    private static string Id(EnemyMinionDataSO data)=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static DraftStore.Draft Draft(EnemyMinionDataSO data)=>WorkshopStatusCheck.Draft(data);
    private static Button[] Rows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.transform.parent.name=="몬스터 목록").ToArray();
    // 표 보기의 이름 칸 버튼("표/<GUID>"), 위에서 아래 순.
    private static Button[] TableRows()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
        .Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("표/",StringComparison.Ordinal) && b.name.Count(c=>c=='/')==1)
        .OrderBy(b=>-((RectTransform)b.transform).anchoredPosition.y).ToArray();
    private static EnemyMinionDataSO Row(int n)=>Load(AssetDatabase.GUIDToAssetPath(TableRows()[n].name.Substring(2)),true);
    // 표 보기 칸 글("표/<GUID>/<열>")과 그 행의 ⚠ 수(빈 칸은 0).
    private static string Cell(string id,string column)=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Single(t=>t.name=="표/"+id+"/"+column).text;
    private static int TableWarnings(string id)=>Cell(id,"⚠") is {Length:>0} n ? int.Parse(n,CultureInfo.InvariantCulture) : 0;
    private static TMP_Text[] Texts()=>WorkshopStatusCheck.Texts();
    private static bool Close(Color a,Color b)=>Mathf.Abs(a.r-b.r)<.01f && Mathf.Abs(a.g-b.g)<.01f && Mathf.Abs(a.b-b.b)<.01f;
    // 그 행이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다. prefix는 보기의 행 이름(적 "몬스터/", 패턴 "패턴/").
    private static IEnumerator Select(string id,string prefix="몬스터/")
    {
        yield return WorkshopStatusCheck.Page("몬스터 이전 쪽","몬스터 다음 쪽",()=>Rows().Any(r=>r.name==prefix+id));
        Click(prefix+id); yield return Frames();
    }
    private static T Child<T>(string parent,string child) where T:Component=>WorkshopStatusCheck.Child<T>(parent,child);
    private static void Press(Button button)=>WorkshopStatusCheck.Press(button);
    private static void Click(string name)=>WorkshopStatusCheck.Click(name);
    private static IEnumerator Frames(int count=2)=>WorkshopStatusCheck.Frames(count);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop monsters] "+message);
    }
}
#endif
