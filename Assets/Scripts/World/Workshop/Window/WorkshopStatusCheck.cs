#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 제작실 상태이상 화면 검사. 제작실 창이 열린 플레이 모드에서 부르면 처음 화면을 거쳐 게임 콘텐츠로 간다.
// 10~12단계가 실제 DATA에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop, Self Check 방 묶음 다음)에서만 부른다. 다음은 WorkshopItemCheck다.
// DraftStore·WorkshopTrial·ProjectParameters·RoomWorkshopWindow.StatusRows 같은 internal 멤버를 쓰므로 런타임 어셈블리에 둔다.
// 저장한 상태이상 문서는 지우지 않는다: 자동 점검의 Stage가 단계마다 DATA를 시작 전 바이트로 되돌린다(X08-04). 끝날 때 미저장은 없다.
// 아래쪽 internal 멤버(Click·Press·Page·Named·Child·Texts·Label·Draft·Json·Changed)는 일곱 화면 검사가 함께 쓰는 키트다.
public static class WorkshopStatusCheck
{
    // 게임 콘텐츠 [화면 고르기] 목록 행 id(허브 + 전용 화면, 위에서부터). 자동 점검 헤더 검사와 아이템 검사가 같은 기대값을 쓴다.
    internal static readonly string[] ScreenMenu={"게임 콘텐츠","탭/플레이어","탭/상태이상","탭/아이템","탭/몬스터","탭/소환수","탭/장비","탭/화면·연출","탭/사운드","탭/식당"};
    private static readonly string[] Tiles={"플레이어 수치","소환수","몬스터","아이템","장비","상태이상","화면·연출","사운드","식당","대사 편집","UI·보상 번역","아트 원본","플레이테스트","콘텐츠 수치"};

    // capture: 행마다 화면을 남기는 편집기 쪽 저장 함수(검토용 캡처). 없으면 건너뛴다.
    public static IEnumerator Run(Action<string> capture=null)
    {
        var balance=Resources.Load<StatusBalanceSO>(StatusRules.BalanceResourcePath);
        Require(balance!=null,"status balance asset");
        // 1. 첫 화면 카드(글리프·넘침) → 허브. 최근 항목은 사용자 데이터 이름이라 넘침 검사에서 뺀다.
        Click("처음 화면"); yield return Frames();
        VerifyText("home");
        yield return Tab("게임 콘텐츠");
        foreach(var tile in Tiles) Require(Find(tile)!=null,"hub tile "+tile);
        Require(Find("상태이상").interactable,"status tile opens in an authoring workspace");
        // 2. 화면이 보이는 필드 = SO 필드(이름이 바뀌거나 빠진 필드를 모두 잡는다)
        var shown=RoomWorkshopWindow.StatusRows.SelectMany(r=>r.fields).Append("defaultDuration").ToHashSet();
        var actual=ProjectParameters.Fields(balance).Select(f=>f.path).ToHashSet();
        Require(shown.SetEquals(actual),"status rows cover every StatusBalanceSO field; hidden: "+string.Join(",",actual.Except(shown))+
            " missing: "+string.Join(",",shown.Except(actual)));
        // 3. 열 행(반응 규칙 포함): 글리프와 넘침
        Click("상태이상"); yield return Frames();
        foreach(var row in RoomWorkshopWindow.StatusRows)
        {
            Click("상태이상/"+row.key); yield return Frames();
            Require(Find("상태이상/"+row.key)!=null,"status row "+row.key);
            VerifyText(row.key);
            capture?.Invoke(row.key);
        }
        Require(RoomWorkshopWindow.StatusRows.Length<=10,"status list fits the 220px list (10 rows of 22px): "+RoomWorkshopWindow.StatusRows.Length);
        Require(RoomWorkshopWindow.StatusRows.Any(r=>r.key=="reactive" && r.fields.Contains("reactiveStackCap")),"reactive row owns the stack rules");
        Debug.Log("[Workshop status] PASS hub, field coverage, glyphs and fitting labels on "+RoomWorkshopWindow.StatusRows.Length+" rows");
        // 4. 휠 한 칸 = 한 줄(22px), 정수 위치
        Click("상태이상/bloodpop"); yield return Frames();
        var view=Object.FindObjectsByType<ScrollRect>(FindObjectsSortMode.None).Single(s=>s.name=="Status detail");
        float top=view.content.anchoredPosition.y;
        float perTick=EventSystem.current.currentInputModule is InputSystemUIInputModule module && module.scrollDeltaPerTick>0 ? module.scrollDeltaPerTick : 6;
        ExecuteEvents.Execute(view.gameObject,new PointerEventData(EventSystem.current){scrollDelta=new Vector2(0,-perTick)},ExecuteEvents.scrollHandler);
        yield return Frames();
        float moved=view.content.anchoredPosition.y;
        Require(moved==top+22 && moved==Mathf.Round(moved),"one wheel tick scrolls one 22px row to a whole pixel ("+top+"→"+moved+")");
        // 5. 제자리 편집 · 실행 취소 묶음
        Click("상태이상/poison"); yield return Frames();
        var plus=Child<Button>("poisonTickDamage","+");
        float published=StatusRules.POISON_TICK_DAMAGE;
        Press(plus); Press(plus); yield return Frames();
        string Value()=>Child<Button>("poisonTickDamage","값").GetComponentInChildren<TMP_Text>().text;
        string Shown(float v)=>v.ToString("0.##",CultureInfo.InvariantCulture);
        Require(plus!=null && plus.isActiveAndEnabled,"stepper edits in place without redrawing the screen");
        Require(Value()==Shown(published+2),"stepper shows the edited value");
        Require(Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Single(t=>t.name=="결과/1회 피해")
            .GetComponentsInChildren<TMP_Text>().Any(t=>t.text==Shown(published+2)),"result card follows the draft");
        Require(Find("미저장")?.gameObject.activeSelf==true,"header counts the unsaved status draft");
        Require(StatusRules.POISON_TICK_DAMAGE==published,"draft is not applied before a trial");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Value()==Shown(published),"Ctrl+Z undoes consecutive steps on one field at once");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Y);
        Require(Value()==Shown(published+2),"Ctrl+Y redoes them");
        // 6~8. 시험장: 미리 적용, 허수아비, 도구막대 부여, 편집으로 복귀
        Click("시험 F6");
        yield return Battle();
        Require(WorkshopTrial.Active && DraftStore.Previewing && StatusRules.POISON_TICK_DAMAGE==published+2,"trial previews the unsaved draft");
        Require(CharacterStatus.ActiveEnemies.Any(s=>s!=null && s.GetComponentsInParent<Transform>().Any(t=>t.name.StartsWith(WorkshopCatalog.DummyName,StringComparison.Ordinal))),
            "arena dummy is an active enemy");
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("미저장 초안으로 시험 중")),"toolbar says the trial uses the draft");   // 마을 밖 시험은 안내 줄에 <color>로 합쳐진다
        Click("상태이상 부여"); Click("대상/가까운 적"); Click("부여/중독"); yield return Frames();
        Require(CharacterStatus.ActiveEnemies.Any(s=>s!=null && s.HasStatus(StatusType.Poison)),"toolbar poisons the dummy");
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text=="중독 → 1/1 걸림"),"toolbar reports the hit count");
        Click("상태 모두 풀기"); yield return Frames();
        Require(!CharacterStatus.ActiveEnemies.Any(s=>s!=null && s.HasAnyStatus),"[모두 풀기] clears the dummy's statuses");
        Click("부여/중독"); yield return Frames();
        Require(CharacterStatus.ActiveEnemies.Any(s=>s!=null && s.HasStatus(StatusType.Poison)),"a cleared target takes the status again");
        Click("편집으로");
        yield return Workshop();
        RequireRestored(published);
        // 9. 게임 오버로 돌아와도 같다
        Click("시험 F6");
        yield return Battle();
        GameManager.Instance.Gameover();
        yield return Workshop();
        RequireRestored(published);
        Debug.Log("[Workshop status] PASS in-place edit, grouped undo, draft trial, toolbar status and both return paths");
        // 10. 초안 디스크 복구: 메모리를 비우고 시험을 다녀오면 창 시작이 복구 파일을 팀원이 그사이 바꾼 DATA 위에 되살린다
        var draft=DraftStore.All.First(d=>d.entry.source is StatusBalanceSO);
        string document=draft.entry.Document, file=Path.Combine(ProjectContentStore.Root,document,"parameters.json");
        float saved=published+2;
        string recovery=DraftStore.RecoveryPath(document), mine=saved.ToString(CultureInfo.InvariantCulture), theirs=(published+5).ToString(CultureInfo.InvariantCulture);
        DraftStore.Flush();
        Require(File.Exists(recovery) && (string)JObject.Parse(File.ReadAllText(recovery))["values"]?["poisonTickDamage"]==mine,"unsaved draft is kept on disk");
        string interval=ProjectParameters.Original(balance,draft.byPath["poisonTickInterval"]);
        ProjectContentStore.Save(document,ProjectParameters.Snapshot(document),new Dictionary<string,string>
            {["parameters.json"]=ProjectContentStore.Json(new JObject{["poisonTickDamage"]=theirs,["poisonTickInterval"]=interval})},_=>{});
        string orphan=DraftStore.RecoveryPath(ProjectContentVariants.Folder+"/"+Guid.NewGuid().ToString("N"));
        File.Copy(recovery,orphan);
        DraftStore.Clear();
        Require(File.Exists(recovery),"clearing memory keeps the file");
        Click("시험 F6"); yield return Battle(); Click("편집으로"); yield return Workshop();
        var back=DraftStore.All.Single(d=>d.entry.source is StatusBalanceSO);
        Require(back!=draft && back.Dirty && !back.live,"window start restores the file as a non-live unsaved draft");
        Require((string)back.values["poisonTickDamage"]==mine && (string)back.published["poisonTickDamage"]==theirs && (string)back.values["poisonTickInterval"]==interval,
            "restored draft moves onto the new DATA and keeps my value where both changed");
        Require(Value()==Shown(saved),"screen shows the restored value");
        Require(Find("미저장")?.gameObject.activeSelf==true,"header counts the restored draft");
        Require(StatusRules.POISON_TICK_DAMAGE!=saved,"restored draft is not applied");
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("미저장 초안 1개를 되살렸습니다") && t.text.Contains("1개는 그사이 바뀐 칸")),
            "status line reports the restore and the overlap");
        VerifyText("recovered notice");
        Require(File.Exists(orphan),"a file for content this build lacks is kept");
        File.Delete(orphan);
        DraftStore.Undo(back);
        Require(!back.Dirty && !File.Exists(recovery),"one undo = saved state, file deleted");
        DraftStore.Redo(back); DraftStore.Flush();
        Require(File.Exists(recovery),"redo writes the file again");
        Debug.Log("[Workshop status] PASS draft disk recovery");
        // 11. 저장
        Click("프로젝트에 저장"); yield return Frames();
        Require(File.Exists(file) && (string)JObject.Parse(File.ReadAllText(file))["poisonTickDamage"]==saved.ToString(CultureInfo.InvariantCulture),"status value saved to DATA");
        Require(StatusRules.POISON_TICK_DAMAGE==saved,"saved value reaches StatusRules");
        Require(Find("미저장")?.gameObject.activeSelf!=true,"nothing left unsaved");
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("다음 부여부터")),"status line says when it applies");
        Require(!File.Exists(recovery) && JObject.Parse(File.ReadAllText(file)).ContainsKey("poisonTickInterval"),"save deletes the file and keeps the teammate's other field");
        Press(Child<Button>("poisonTickInterval","+")); yield return Frames(); DraftStore.Flush();   // 스테퍼 "+"는 줄(필드 경로) 아래 자식이다
        Require(File.Exists(recovery),"an edit writes the file");
        Click("변경 취소"); yield return Frames();
        Require(!File.Exists(recovery),"[변경 취소] deletes the file");
        Press(Child<Button>("poisonTickInterval","+")); yield return Frames(); DraftStore.Flush();
        DraftStore.Discard();
        Require(!File.Exists(recovery) && DraftStore.Find(document)==null,"'저장 안 함' (Discard) deletes the file and the draft");
        File.WriteAllText(recovery,"{");   // 되살리지 못한 복구 파일(git 충돌 표시 등)
        DraftStore.Clear(); DraftStore.Recover(d=>d==document ? draft.entry : null);
        var again=DraftStore.Open(draft.entry);
        DraftStore.Set(again,again.byPath["poisonTickDamage"],theirs); DraftStore.Flush();
        Require(File.ReadAllText(recovery)=="{","an edit does not overwrite a recovery file that could not be restored");
        DraftStore.Revert(again);
        Require(File.ReadAllText(recovery)=="{","a clean draft does not delete a recovery file that could not be restored");
        File.Delete(recovery); DraftStore.Clear();
        // 12. 다른 판의 키: 실행 중에는 건너뛰고, 화면은 저장을 막고 정리할 수 있다
        var json=JObject.Parse(File.ReadAllText(file)); json["futureField"]="1";
        File.WriteAllText(file,ProjectContentStore.Json(json));
        DraftStore.Clear();
        yield return Tab("게임 콘텐츠"); Click("상태이상"); yield return Frames();
        Require(!Find("프로젝트에 저장").interactable,"unknown key blocks saving");
        // 검사 키트의 음성 대조: 막힌 버튼을 누르면 Click이 예외를 던진다(전에는 onClick.Invoke로 눌러 거짓 통과했다, D1-012)
        bool refused=false;
        try { Click("프로젝트에 저장"); } catch(InvalidOperationException) { refused=true; }
        Require(refused,"Click refuses a button that is not interactable");
        Require(Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t=>t.text.Contains("이 판에 없는 항목")),"screen explains the version difference");
        ProjectParameters.Apply(balance,json);
        Require(StatusRules.POISON_TICK_DAMAGE==saved,"runtime skips the unknown key and applies the rest");
        Click("이 판에 없는 항목 지우기"); yield return Frames();
        Require(Find("프로젝트에 저장").interactable,"dropping unknown keys unblocks saving");
        Click("프로젝트에 저장"); yield return Frames();
        Require(!JObject.Parse(File.ReadAllText(file)).ContainsKey("futureField"),"saving removes the unknown key from DATA");
        Debug.Log("[Workshop status] PASS DATA save, live value and version-difference cleanup");
    }

    private static void RequireRestored(float published)
    {
        Require(TryNamed("poisonTickDamage")!=null,"returning reopens the poison row");
        Require(Find("미저장")?.gameObject.activeSelf==true,"draft survives the trial");
        Require(!WorkshopTrial.Active && !DraftStore.Previewing && StatusRules.POISON_TICK_DAMAGE==published,"returning ends the preview");
    }
    internal static IEnumerator Battle()
    {
        yield return Until(()=>SceneManager.GetActiveScene().name=="BattleScene" && !UnityNote.SceneLoader.IsLoading &&
            GameManager.Instance!=null && GameManager.Instance.IsPlayerReady,"the trial to reach a ready BattleScene");
        yield return Frames(30);   // 허수아비·도구막대가 켜질 때까지
    }
    internal static IEnumerator Workshop()
    {
        yield return Until(()=>SceneManager.GetActiveScene().name==WorkshopTrial.SceneName && !UnityNote.SceneLoader.IsLoading &&
            Object.FindFirstObjectByType<RoomWorkshopWindow>()!=null,"the return to the workshop window");
        yield return Frames();
    }
    // 제작실 캔버스의 글자: 고정 아틀라스에 없는 글자, 말줄임으로 잘린 칸, 마스크 가장자리에 1~2px 잘린 칸(EdgeCut)을 찾는다. 문제를 모두 모아 한 번에 실패한다.
    // 이름표(WorkshopTip)를 단 버튼은 가리키면 전체 이름이 보이므로 넘침만 뺀다(최근·고정 칩, 재료 칸 등).
    internal static void VerifyText(string row)
    {
        var canvas=GameObject.Find("Workshop canvas");
        var problems=new List<string>();
        foreach(var text in canvas.GetComponentsInChildren<TMP_Text>())
        {
            if(text.font!=null && text.font.atlasPopulationMode==AtlasPopulationMode.Static)
            {
                string plain=new string(Regex.Replace(text.text,"<[^>]*>","").Where(c=>c>=' ').ToArray());
                if(!text.font.HasCharacters(plain,out List<char> missing) && missing?.Count>0)
                    problems.Add("'"+text.text+"' has glyphs missing from "+text.font.name+": "+new string(missing.Distinct().ToArray()));
            }
            if(EdgeCut(text) is string cut) problems.Add("'"+text.text+"' "+cut);
            if(text.GetComponentInParent<Button>() is Button owner && owner.GetComponent<WorkshopTip>()!=null) continue;
            if(text.overflowMode==TextOverflowModes.Ellipsis && text.isTextOverflowing) problems.Add("'"+text.text+"' does not fit its box");
        }
        Require(problems.Count==0,row+": "+string.Join(" / ",problems.Take(6))+(problems.Count>6 ? " … +"+(problems.Count-6) : ""));
    }
    // 픽셀 글꼴 글자는 텍스트 칸보다 1px쯤 밖으로 나온다. 칸이 마스크(RectMask2D) 가장자리에 붙어 있으면 그 줄이 잘려 첫 글자 왼쪽(끝 글자 오른쪽)이 흐려진다.
    // 마스크의 왼쪽·오른쪽 가장자리를 3px 안쪽으로 걸친 글자를 찾는다. 세로(스크롤로 반쯤 가린 줄)와 입력칸(긴 글은 일부러 칸 안에서 밀린다)은 보지 않는다.
    internal static string EdgeCut(TMP_Text text)
    {
        if(!text.gameObject.activeInHierarchy || text.GetComponentInParent<TMP_InputField>()!=null) return null;
        var info=text.textInfo; if(info==null || info.characterCount==0) return null;
        float min=float.MaxValue, max=float.MinValue;
        for(int i=0;i<info.characterCount && i<info.characterInfo.Length;i++)
        {
            var glyph=info.characterInfo[i]; if(!glyph.isVisible) continue;
            min=Mathf.Min(min,glyph.bottomLeft.x); max=Mathf.Max(max,glyph.topRight.x);
        }
        if(min>max) return null;
        foreach(var mask in text.GetComponentsInParent<RectMask2D>())
        {
            if(!mask.enabled) continue;
            var area=(RectTransform)mask.transform; var r=area.rect;
            float left=r.xMin+mask.padding.x, right=r.xMax-mask.padding.z;
            float a=area.InverseTransformPoint(text.transform.TransformPoint(new Vector3(min,0,0))).x;
            float b=area.InverseTransformPoint(text.transform.TransformPoint(new Vector3(max,0,0))).x;
            if(b<=left || a>=right) continue;   // 통째로 밖(가로로 밀린 칸)은 잘림이 아니다
            if(a<left-.01f && a>left-3) return "is cut "+(left-a).ToString("0.#")+"px at the left edge of "+area.name;
            if(b>right+.01f && b<right+3) return "is cut "+(b-right).ToString("0.#")+"px at the right edge of "+area.name;
        }
        return null;
    }
    internal static Button Find(string name)=>Object.FindObjectsByType<Button>(FindObjectsInactive.Include,FindObjectsSortMode.None)
        .Where(b=>b.name==name).OrderByDescending(b=>b.gameObject.activeInHierarchy).FirstOrDefault();
    // 같은 이름의 활성 버튼이 둘이면 실패한다. 캡션이 바뀌는 버튼은 WorkshopUI.Button의 id로 이름을 고정한다.
    internal static void Click(string name)
    {
        var found=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.name==name).ToArray();
        Require(found.Length==1,found.Length+" active buttons named '"+name+"'");
        Press(found[0]);
    }
    // 버튼을 누른다. 화면이 막아 둔(interactable 꺼짐) 버튼은 눌러도 예외다: onClick.Invoke로 누르면 막힌 버튼이 눌려 검사가 거짓 통과한다(D1-012).
    // 막힌 버튼을 일부러 누르는 곳만 onClick.Invoke를 직접 쓰고 그 까닭을 주석으로 단다.
    internal static void Press(Button button)
    {
        Require(button!=null,"button missing");
        Require(button.IsInteractable(),"'"+button.name+"' is not interactable");
        button.onClick.Invoke();
    }
    // 목록의 쪽 넘김: 행이 보일 때까지 누를 수 있는 [이전 쪽]을, 그다음 [다음 쪽]을 넘긴다(첫·끝 쪽의 꺼진 버튼은 누르지 않는다).
    internal static IEnumerator Page(string previous,string next,Func<bool> shown)
    {
        bool Open(string id)=>Find(id) is Button b && b.gameObject.activeInHierarchy && b.IsInteractable();
        for(int n=0;n<20 && !shown() && Open(previous);n++){ Click(previous); yield return Frames(); }
        for(int n=0;n<20 && !shown() && Open(next);n++){ Click(next); yield return Frames(); }
    }
    // 이름으로 찾는 활성 RectTransform. 이름에 '/'가 든 칸(효과 경로·표/<id>/<경로>)은 GameObject.Find가 경로로 읽어 못 찾으므로 이름을 비교한다.
    internal static RectTransform TryNamed(string name)=>Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).FirstOrDefault(t=>t.gameObject.activeInHierarchy && t.name==name);
    internal static RectTransform Named(string name)
    {
        var found=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy && t.name==name).ToArray();
        Require(found.Length==1,found.Length+" active objects named '"+name+"'");
        return found[0];
    }
    // 그 이름의 줄 아래 자식("값"·"+"·"원본" 등은 줄마다 겹친다). 같은 이름의 줄이 둘이어도 그 자식이 하나면 된다.
    internal static T Child<T>(string parent,string child) where T:Component
    {
        var found=Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy && t.name==parent)
            .SelectMany(t=>t.Cast<Transform>()).Where(c=>c.name==child && c.gameObject.activeInHierarchy).Select(c=>c.GetComponent<T>()).Where(c=>c!=null).ToArray();
        Require(found.Length==1,found.Length+" '"+child+"' under '"+parent+"'");
        return found[0];
    }
    internal static TMP_Text[] Texts()=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy).ToArray();
    internal static TMP_Text Label(string name)
    {
        var found=Texts().Where(t=>t.name==name).ToArray();
        Require(found.Length==1,found.Length+" active labels named '"+name+"'");
        return found[0];
    }
    internal static DraftStore.Draft Draft(ScriptableObject data)=>DraftStore.All.Single(d=>d.entry.source==data);
    // DATA 값 파일(없으면 빈 객체). 검사는 'DATA가 비어 있음'을 가정하지 않고 시작 스냅숏과 비교한다(기획 값이 든 픽스처에서도 돈다).
    internal static JObject Json(string file)=>File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : new JObject();
    // 시작 스냅숏과 값이 다른 키(추가·삭제 포함), 이름 순. "키 하나만 바뀜"은 Changed(start,file).SequenceEqual(new[]{key})로 본다.
    internal static string[] Changed(JObject before,string file)
    {
        var now=Json(file); before??=new JObject();
        return before.Properties().Select(p=>p.Name).Union(now.Properties().Select(p=>p.Name))
            .Where(k=>!JToken.DeepEquals(before[k],now[k])).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
    }
    // 게임 콘텐츠 화면을 연다. 그 id의 버튼(처음 화면의 영역 카드 등)이 보이면 그것, 아니면 [화면 고르기] → 목록 행(행 id = 탭 id).
    internal static IEnumerator Tab(string id)
    {
        if(!(Find(id) is Button shown && shown.gameObject.activeInHierarchy)){ Click(RoomWorkshopWindow.ScreenPick); yield return Frames(); }
        Click(id); yield return Frames();
    }
    // [화면 고르기]의 캡션("몬스터 ▼"). 없으면 null.
    internal static string Screen()=>Find(RoomWorkshopWindow.ScreenPick) is Button b && b.gameObject.activeInHierarchy ? b.GetComponentInChildren<TMP_Text>().text : null;
    internal static IEnumerator Frames(int count=2)
    {
        int end=Time.frameCount+count;
        while(Time.frameCount<end) yield return null;
    }
    // 씬 전환 대기. 시험이 시작되지 않으면(시험 관문 모달 등) 단계 예산까지 멈추지 않고 무엇을 기다렸는지 남기고 실패한다.
    private static IEnumerator Until(Func<bool> done,string what,float seconds=90)
    {
        float end=Time.realtimeSinceStartup+seconds;
        while(!done())
        {
            if(Time.realtimeSinceStartup>end) throw new TimeoutException("[Workshop status] waited "+seconds+"s for "+what+" (scene "+SceneManager.GetActiveScene().name+")");
            yield return null;
        }
    }
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop status] "+message);
    }
}
#endif
