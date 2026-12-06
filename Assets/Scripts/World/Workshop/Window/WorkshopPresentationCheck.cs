#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Localization.Tables;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

// 제작실 화면·연출 화면 검사(이관 계획 P6 명세 9장, P6-2: 1~10·13, P6-3: 14~20, P6-6: 21). WorkshopEquipmentCheck 다음에 같은 조건으로 부른다:
// 실제 DATA(PRESENTATION/CAMERA)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다. internal 멤버를 쓰므로 런타임 어셈블리에 둔다.
// 1 헤더 넘침 메뉴(H2)·Esc·화면 열기, 2 보기 여섯(연출 효과 제목 "01 …", 연출 카탈로그 live 쓰기 시간 기록), 3 자리 검사(묶음 경로 합 = 문서 칸 전부, 연출은 소리 칸 뺌),
// 4 읽기 전용(렌즈·PPU·효과 번호), 5 색 칸(팔레트·알파·원본), 6 실수·정수 벡터 칸, 7 저장(키 하나·반영 시점·원본으로 저장), 8 바인딩 그룹,
// 9 UI 스타일(역할 20·쓰는 곳 표와 실제 프리팹·씬·견본 다시 칠하기), 10 글자 모션 견본 재생, 13 글자 모션 ID(빈 값·중복·번역 문구 <fx=…> 연결).
// 시험 F6의 튜닝 F7: 14 최근(시험 세계에 바로), 15 플레이어, 16 장면 조명 보존·저장(미저장 막힘·원본으로 저장·저장 칸 표·마을 기본값 복원·연결된 마을 읽기)·F7 Ctrl+S, 17 F8 → 조명 탭, 18 미리보기, 19 패널은 하나만·클릭 막힘, 20 돌아오면 초안.
// 21 허브 플레이테스트 카드(옛 11, 튜토리얼 완료 기록 지우기·남기기). 12(인스펙터 소유)는 Editor 어셈블리라 ProjectDataBakeCheck.Presentation(-Suite ProjectContent)이 본다.
// 원본 변경은 실행 취소하거나 원본값으로 되돌려 저장해 키를 남기지 않는다. PlayerPrefs TutorialCompleted는 시작 값으로 되돌린다. 끝나면 미저장이 없다. 캡처 presentation-<n>.
public static class WorkshopPresentationCheck
{
    public static IEnumerator Run(Action<string> capture=null)
    {
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var camera=Load<CameraSettingsSO>("Assets/Resources/CameraSettings.asset");
        var feedback=Load<FeedbackCatalog>("Assets/Resources/FeedbackCatalog.asset");
        var skin=Load<UISkinSettings>("Assets/Resources/UI/UISkinSettings.asset");
        var motion=Load<TextMotionLibrary>("Assets/Resources/UI/TextMotion.asset");
        string cameraDoc=Doc(camera), skinDoc=Doc(skin), motionDoc=Doc(motion), feedbackDoc=Doc(feedback);

        // 1. 허브 헤더: 탭 줄 없이 [화면 고르기](캡션 '전체 ▼') · 목록은 Esc로 닫힘 · 목록 행 탭/화면·연출 → 화면·연출, 그 화면의 캡션은 '화면·연출 ▼'이고 위치 표시가 보인다.
        Click("처음 화면"); yield return Frames();
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        RequireScreenPick(window,"전체");
        Click(RoomWorkshopWindow.ScreenPick); yield return Frames();
        Require(window.CheckTabMenu && Active("탭/화면·연출")!=null && window.CheckHeaderTabs.Length==0,"the screen list opens without adding header tabs");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(!window.CheckTabMenu && window.CheckPage=="Content" && Active("탭/화면·연출")==null,"Esc closes the screen list and stays on the hub ("+window.CheckPage+")");
        yield return WorkshopStatusCheck.Tab("탭/화면·연출");
        Require(window.CheckPage=="Presentation" && !window.CheckTabMenu,"the list row opens the presentation screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        RequireScreenPick(window,"화면·연출");
        Require(window.CheckLocation.StartsWith("게임 콘텐츠 › 화면·연출 › ",StringComparison.Ordinal),"the location reads the presentation screen ("+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("presentation");
        capture?.Invoke("1");
        Debug.Log("[Workshop presentation] PASS screen picker, Esc and the caption");

        // 2. 보기 여섯: 목록 행 ≥1, 고른 묶음의 상세에 '필드 없음' 없음, 글리프·넘침. 연출 보기의 효과 행 제목은 번호 + 이름이다.
        //    3의 자리 검사를 위해 보기마다 묶음 경로를 모은다. 연출 카탈로그 live 쓰기(칸 약 2,400 다시 만들기) 시간을 기록한다(명세 위험 3·18).
        var covered=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        foreach(var view in RoomWorkshopWindow.PresentationViews)
        {
            Click("연출 보기/"+view.name); yield return Frames();
            var groups=window.CheckGroups;
            Require(window.CheckView==view.name && groups.Length>0 && window.CheckGroup!=null,view.name+" view lists groups and selects one ("+groups.Length+")");
            Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),view.name+" detail has no missing field rows");
            foreach(var g in groups)
            {
                if(!covered.TryGetValue(g.document,out var set)) covered[g.document]=set=new HashSet<string>(StringComparer.Ordinal);
                Require(g.paths.All(set.Add),view.name+" lists "+g.document+"|"+g.key+" fields once");
            }
            WorkshopStatusCheck.VerifyText("presentation "+view.name);
            capture?.Invoke("2-"+view.name);
        }
        Click("연출 보기/연출"); yield return Frames();
        var first=window.CheckGroups.FirstOrDefault(g=>g.title=="01 타격 방향 파편");
        Require(first.key!=null && first.key.StartsWith("effects/@",StringComparison.Ordinal),"the effect row reads its number and title: "+string.Join(" | ",window.CheckGroups.Take(8).Select(g=>g.title)));
        yield return Select(feedbackDoc,first.key);
        var feedbackDraft=Draft(feedback);
        var clock=Stopwatch.StartNew();
        Press(Child<Button>(first.key+"/intensity","+"));
        clock.Stop();
        Require(feedbackDraft.Dirty,"+ on the effect intensity writes the feedback draft");
        Debug.Log("[Workshop presentation] live write on the feedback catalog took "+clock.ElapsedMilliseconds+" ms ("+ProjectParameters.Fields(feedback).Count+" fields)");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(!feedbackDraft.Dirty,"Ctrl+Z restores the effect intensity");
        Debug.Log("[Workshop presentation] PASS six views, effect titles and glyphs");

        // 3. 자리 검사: 화면·연출 문서 11개마다 보기들의 묶음 경로 합 = 그 문서의 칸 전부(연출 카탈로그는 소리 칸을 뺀 것, 소리 칸은 사운드 화면 몫).
        var settings=ProjectParameterBindings.All().Where(e=>e.group.StartsWith("PRESENTATION/",StringComparison.Ordinal) || e.group=="UI/STYLE").ToArray();
        Require(settings.Length==11,"11 presentation documents ("+string.Join(", ",settings.Select(e=>e.source.name))+")");
        foreach(var e in settings)
        {
            var expected=ProjectParameters.Fields(e.source).Where(f=>!(e.source is FeedbackCatalog && RoomWorkshopWindow.FeedbackSound(f))).Select(f=>f.path).ToHashSet();
            var got=covered.TryGetValue(e.Document,out var set) ? set : new HashSet<string>();
            Require(got.SetEquals(expected),e.source.name+" views cover its fields; missing "+string.Join(",",expected.Except(got).Take(5))+" extra "+string.Join(",",got.Except(expected).Take(5)));
        }
        Require(!covered[feedbackDoc].Any(p=>p=="soundsPerFrame" || p.EndsWith("/audio/clips",StringComparison.Ordinal) || p.EndsWith("/volume",StringComparison.Ordinal)),
            "sound fields stay out of the effect view");
        Debug.Log("[Workshop presentation] PASS every field of the 11 documents has one place");

        // 4. 읽기 전용: 화면 보기의 렌즈·PPU 줄 = '읽기 전용', 편집 칸이 아니다. 효과 번호(cue)도 읽기 전용이다(바꾸면 다른 효과).
        var editable=ProjectParameters.EditablePaths(camera);
        Require(!editable.Contains("orthographicSize") && !editable.Contains("assetsPPU") && !ProjectParameters.EditablePaths(feedback).Contains(first.key+"/cue"),
            "lens, PPU and the effect cue are read-only");
        Click("연출 보기/화면"); yield return Frames();
        foreach(var (group,path) in new[]{("#Lens (CinemachineCamera)","orthographicSize"),("#Pixel Art","assetsPPU")})
        {
            yield return Select(cameraDoc,group);
            Require(Named(path).GetComponentsInChildren<TMP_Text>().Any(t=>t.text=="읽기 전용") && Named(path).GetComponentsInChildren<Selectable>().All(s=>!s.interactable),
                path+" row is read-only");
        }
        capture?.Invoke("4");
        Debug.Log("[Workshop presentation] PASS read-only lens, PPU and cue");

        // 5. 색 칸: 방향 표시 외곽선 색 → 팔레트 칸(지금과 다른 색) → 초안 = 그 칸 RGB + 원래 알파, 살아 있는 색 같음(8비트) → 알파 0.5 → 끝 두 자리 80 → [원본으로] → 키 없음
        yield return Select(cameraDoc,"#벡터 이펙트");
        var cameraDraft=Draft(camera);
        Color32 stroke=camera.vectorIndicatorStroke;
        // 방향 표시가 쓰는 공용 재질은 외곽선 색을 따로 들고 있다. 하나 만들어 두고 초안 쓰기가 재질도 다시 칠하는지 본다(ProjectParameters.Reflect).
        var shape=PixelVectorShape.Create("QA vector stroke",PixelVectorShape.Kind.Locator,Color.white,0);
        Press(Child<Button>("vectorIndicatorStroke","값")); yield return Frames();
        var cell=PaletteCell(stroke);
        Color32 picked=cell.GetComponent<Image>().color;
        Press(cell); yield return Frames();
        string expectedColor="#"+ColorUtility.ToHtmlStringRGB((Color)picked)+stroke.a.ToString("X2");
        Color32 live=camera.vectorIndicatorStroke;
        Require((string)cameraDraft.values["vectorIndicatorStroke"]==expectedColor && live.r==picked.r && live.g==picked.g && live.b==picked.b && live.a==stroke.a,
            "a palette cell writes its RGB with the old alpha ("+cameraDraft.values["vectorIndicatorStroke"]+" / "+expectedColor+")");
        Color32 material=shape.sharedMaterial.GetColor("_IndicatorStroke");
        Object.Destroy(shape.gameObject);
        Require(material.Equals(live),"the shared vector material repaints the stroke color ("+material+" / "+live+")");
        Named("알파").GetComponent<Slider>().value=.5f; yield return Frames();
        Require(((string)cameraDraft.values["vectorIndicatorStroke"]).EndsWith("80",StringComparison.Ordinal),"the alpha slider writes 80 ("+cameraDraft.values["vectorIndicatorStroke"]+")");
        capture?.Invoke("5");
        Click("색 닫기"); yield return Frames();
        Press(Child<Button>("vectorIndicatorStroke","원본")); yield return Frames();
        Require(!cameraDraft.values.ContainsKey("vectorIndicatorStroke") && ((Color32)camera.vectorIndicatorStroke).Equals(stroke),"[원본으로] removes the color key");
        Debug.Log("[Workshop presentation] PASS color row, palette, alpha and revert");

        // 6. 실수 벡터(UI 스타일 큰 창 열림 시작 위치 y)와 정수 벡터(글자 모션 프리셋 견본 칸 x): + → 살아 있는 값이 오른다 → Ctrl+Z
        Click("연출 보기/UI 스타일"); yield return Frames();
        yield return Select(skinDoc,"windowOpen");
        float offset=skin.windowOpen.startOffset.y;
        Press(Child<Button>("windowOpen/startOffset/y","+")); yield return Frames();
        Require(skin.windowOpen.startOffset.y>offset,"+ raises windowOpen.startOffset.y ("+offset+" → "+skin.windowOpen.startOffset.y+")");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Mathf.Approximately(skin.windowOpen.startOffset.y,offset) && !Draft(skin).Dirty,"Ctrl+Z restores the float vector axis");
        Click("연출 보기/글자"); yield return Frames();
        var swatched=motion.presets.First(p=>p.swatches is {Length:>0});
        string presetKey="presets/@"+Uri.EscapeDataString(swatched.id);
        yield return Select(motionDoc,presetKey);
        int swatch=swatched.swatches[0].x;
        Press(Child<Button>(presetKey+"/swatches/0/x","+")); yield return Frames();
        Require(motion.Find(swatched.id).swatches[0].x==swatch+1,"+ steps the int vector element by one ("+swatch+" → "+motion.Find(swatched.id).swatches[0].x+")");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(motion.Find(swatched.id).swatches[0].x==swatch && !Draft(motion).Dirty,"Ctrl+Z restores the int vector element");
        capture?.Invoke("6");
        Debug.Log("[Workshop presentation] PASS float and int vector rows");

        // 10. 글자 모션 견본: 프리셋 묶음 → [▶] → 견본 라벨의 TMPTextEffectPlayer가 그 프리셋을 재생한다.
        Click("글자/재생"); yield return Frames();
        Require(Named("글자 견본").GetComponent<TMPTextEffectPlayer>().PlayingPreset?.id==swatched.id,"▶ plays "+swatched.id+" on the sample label");
        capture?.Invoke("10");
        Debug.Log("[Workshop presentation] PASS text motion sample");

        // 7. 저장: 화면 보기 연속 명중 줌 최대 + → [프로젝트에 저장] → parameters.json 키 하나, 상태 줄 '바로' → [원본으로] → 저장 → 키 없음
        Click("연출 보기/화면"); yield return Frames();
        yield return Select(cameraDoc,"#연속 명중 줌");
        string file=Path.Combine(ProjectContentStore.Root,cameraDoc,"parameters.json");
        var cameraStart=WorkshopStatusCheck.Json(file);   // 기획 값이 있을 수 있어 비어 있다고 가정하지 않는다
        Press(Child<Button>("comboZoomMaxPixels","+")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        var saved=WorkshopStatusCheck.Json(file);
        Require(WorkshopStatusCheck.Changed(cameraStart,file).SequenceEqual(new[]{"comboZoomMaxPixels"}) && (string)saved["comboZoomMaxPixels"]==(camera.comboZoomMaxPixels).ToString() && window.CheckStatusLine.Contains("바로"),
            "saving writes one key and says when it applies ("+saved.ToString(Newtonsoft.Json.Formatting.None)+" · "+window.CheckStatusLine+")");
        Press(Child<Button>("comboZoomMaxPixels","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("comboZoomMaxPixels"),"saving the original removes the key");
        capture?.Invoke("7");
        Debug.Log("[Workshop presentation] PASS save, when line and save back to the original");

        // 8. 그룹: 피해 숫자·상태이상 글자 색·히트박스 색 = PRESENTATION/COMBAT, UI 판·버튼 = UI/STYLE
        foreach(var (path,group) in new[]{("Assets/Resources/UI/CombatText.asset","PRESENTATION/COMBAT"),("Assets/Resources/StatusEffectPalette.asset","PRESENTATION/COMBAT"),
            ("Assets/Resources/HitBoxColorConfig.asset","PRESENTATION/COMBAT"),("Assets/Resources/UI/Chrome.asset","UI/STYLE")})
            Require(settings.Any(e=>e.group==group && AssetDatabase.GetAssetPath(e.source)==path),path+" binds to "+group);
        // 피해 숫자 떨어짐(26/12/04): 켜고 끄는 칸과 거리 배율이 제작실 칸으로 열린다.
        var combatText=settings.First(e=>AssetDatabase.GetAssetPath(e.source)=="Assets/Resources/UI/CombatText.asset").source;
        var combatPaths=ProjectParameters.Fields(combatText).Select(f=>f.path).ToHashSet();
        Require(combatPaths.Contains("fallFromCenter") && combatPaths.Contains("fallScale"),"the damage number library exposes fallFromCenter and fallScale");
        Debug.Log("[Workshop presentation] PASS binding groups");

        // 9. UI 스타일: 역할 묶음 20개, 쓰는 곳 표(SkinUses)가 실제 프리팹·씬의 UISkinPart 역할과 '0 / 1 이상'이 같다(플레이 중이라 씬을 열지 않고 YAML을 읽는다),
        //    큰 창 묶음의 견본(UISkinPart role = WindowFrame)이 색을 바꾸면 다시 칠해진다 → Ctrl+Z
        Click("연출 보기/UI 스타일"); yield return Frames();
        var roles=window.CheckGroups.Where(g=>g.document==skinDoc && RoomWorkshopWindow.SkinRole(g.key)!=null).Select(g=>RoomWorkshopWindow.SkinRole(g.key).Value).ToArray();
        Require(roles.Length==20 && roles.Distinct().Count()==20,"20 role groups ("+roles.Length+")");
        var used=UsedSkinRoles(out var places);
        var declared=RoomWorkshopWindow.SkinUses.Where(p=>p.Value!=RoomWorkshopWindow.SkinUnused).Select(p=>p.Key).ToHashSet();
        Require(RoomWorkshopWindow.SkinUses.Count==20 && used.SetEquals(declared),"SkinUses matches the prefabs and scenes: used "+string.Join(",",used.OrderBy(r=>r))+
            " · table "+string.Join(",",declared.OrderBy(r=>r))+" · files "+string.Join(", ",places));
        yield return Select(skinDoc,"windowFrame");
        var sample=Named("스킨 견본");
        Require(sample.TryGetComponent(out UISkinPart part) && part.role==UISkinRole.WindowFrame && Texts().Any(t=>t.text.StartsWith("쓰는 곳: ",StringComparison.Ordinal)),"the window frame group shows its sample and uses");
        Color32 frame=skin.windowFrame.color;
        Press(Child<Button>("windowFrame/color","값")); yield return Frames();
        var other=PaletteCell(frame);
        Color32 chosen=other.GetComponent<Image>().color;
        Press(other); yield return Frames();
        Color32 painted=sample.GetComponent<Image>().color;
        Require(painted.r==chosen.r && painted.g==chosen.g && painted.b==chosen.b,"the sample repaints with the new role color ("+painted+" / "+chosen+")");
        capture?.Invoke("9");
        Click("색 닫기"); yield return Frames();
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        painted=Named("스킨 견본").GetComponent<Image>().color;
        Require(((Color32)skin.windowFrame.color).Equals(frame) && painted.r==frame.r && painted.g==frame.g && painted.b==frame.b && !Draft(skin).Dirty,"Ctrl+Z restores the role color and the sample");
        Debug.Log("[Workshop presentation] PASS UI style roles, uses table and sample");

        // 13. 글자 모션 ID: 비거나 겹치지 않고, 번역 표(StringTable)의 <fx=…>·효과 태그가 가리키는 프리셋이 모두 있다(옛 TextMotionPreview.CheckReferences와 같은 규칙).
        var ids=new HashSet<string>(StringComparer.Ordinal);
        Require(motion.presets.All(p=>p!=null && !string.IsNullOrWhiteSpace(p.id) && ids.Add(p.id)),"text motion preset ids are present and unique");
        var broken=new List<string>(); var ranges=new List<TextEffectRange>();
        foreach(string guid in AssetDatabase.FindAssets("t:StringTable",new[]{"Assets"}))
        {
            var table=AssetDatabase.LoadAssetAtPath<StringTable>(AssetDatabase.GUIDToAssetPath(guid));
            if(table==null) continue;
            foreach(var entry in table.Values)
            {
                TextEffectParser.Parse(entry.LocalizedValue,ranges);
                foreach(var range in ranges)
                {
                    string id=range.preset ?? range.type.ToString();
                    if(!ids.Contains(id)) broken.Add(table.name+" / "+entry.Key+" → "+id);
                }
            }
        }
        Require(broken.Count==0,"translations point at missing presets: "+string.Join(" | ",broken.Distinct().Take(6)));
        Debug.Log("[Workshop presentation] PASS text motion ids and translation tags");

        // 14. F7 최근: 화면 보기 연속 명중 줌 최대 +(미저장) → 시험 F6 → [튜닝 F7] → 최근 줄 0 = 카메라·화면의 그 칸 → + → 시험 세계의 값이 또 오른다, 결과 줄 '미저장'
        Click("연출 보기/화면"); yield return Frames();
        yield return Select(cameraDoc,"#연속 명중 줌");
        int zoom=camera.comboZoomMaxPixels;
        Press(Child<Button>("comboZoomMaxPixels","+")); yield return Frames();
        Require(camera.comboZoomMaxPixels==zoom+1 && DraftStore.Recent.FirstOrDefault()==(cameraDoc,"comboZoomMaxPixels"),"the unsaved camera edit leads the recent fields");
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 알린다
        yield return WorkshopStatusCheck.Battle();
        Require(camera.comboZoomMaxPixels==zoom+1,"the trial previews the unsaved camera draft");
        Click("튜닝 F7"); yield return Frames();
        Require(GameObject.Find("Tuning F7")!=null && Label("튜닝/최근/0/이름").text.StartsWith("카메라·화면 › ",StringComparison.Ordinal),
            "[튜닝 F7] opens on the recent tab with the camera field first: "+Label("튜닝/최근/0/이름").text);
        Press(Child<Button>("튜닝/최근/0","+")); yield return Frames();
        Require(camera.comboZoomMaxPixels==zoom+2 && Draft(camera).Dirty && Label("튜닝/결과").text.Contains("미저장"),
            "+ on the recent row tunes the trial world and stays unsaved ("+camera.comboZoomMaxPixels+" · "+Label("튜닝/결과").text+")");
        capture?.Invoke("14");
        Debug.Log("[Workshop presentation] PASS F7 recent row tunes the trial");

        // 15. 플레이어: 대쉬 묶음 dashSpeed + → 지금 플레이어 컴포넌트 값이 오르고 DATA BALANCE/PLAYER는 그대로다(Ctrl+S 전)
        Click("튜닝 탭/플레이어"); yield return Frames();
        Click("튜닝 플레이어/대쉬"); yield return Frames();
        var dodge=GameManager.Instance.PLAYERCONTROLLER.GetComponentInChildren<MeleeDodgeController>(true);
        var dashField=ProjectPlayerTuning.Field(Array.FindIndex(ProjectPlayerTuning.Knobs,n=>n.key=="dashSpeed"));
        float dash=(float)dashField.GetValue(dodge);
        string playerFolder=Path.Combine(ProjectContentStore.Root,"BALANCE","PLAYER");
        string PlayerData()=>Directory.Exists(playerFolder) ? string.Join("|",Directory.GetFiles(playerFolder).OrderBy(f=>f,StringComparer.Ordinal).Select(f=>f+"="+File.ReadAllText(f))) : "";
        string playerData=PlayerData();
        Press(Child<Button>("튜닝/플레이어/dashSpeed","+")); yield return Frames();
        Require((float)dashField.GetValue(dodge)>dash && PlayerData()==playerData,"F7 player + changes the live dash speed and leaves BALANCE/PLAYER alone ("+dash+" → "+dashField.GetValue(dodge)+")");
        capture?.Invoke("15");
        Debug.Log("[Workshop presentation] PASS F7 player knob on the live player");

        // 15b. 입력 격리(D1-007, X14-1): 제작실 입력 칸에 포커스가 있는 동안 플레이어 입력(Player 맵 전체)이 꺼져 Space 교대·Esc 옵션·Tab 지도·WASD가 새지 않는다.
        //      대조군: 포커스 없이 Tab이 지도를 열고 닫는다. 가상 키가 오지 않으면(배치·포커스) 키 주입은 '입력 경로 미검증'으로만 남기고 상태 단언은 본다.
        var player=GameManager.Instance.PLAYERCONTROLLER;
        var pi=player.GetComponent<PlayerInput>();
        Require(pi!=null && pi.inputIsActive,"the player input starts active");
        var map=Object.FindFirstObjectByType<MapUIManager>();
        bool routed=false;
        if(map!=null && !map.IsMapOpen)
        {
            yield return WorkshopItemCheck.Press(Key.Tab);
            routed=map.IsMapOpen;
            if(routed){ yield return WorkshopItemCheck.Press(Key.Tab); Require(!map.IsMapOpen,"Tab closes the map again (control)"); }
        }
        if(!routed) Debug.LogWarning("[Workshop presentation] 15b 입력 경로 미검증: 포커스 없는 Tab이 지도를 열지 않았습니다. 상태 단언만 봅니다.");
        float typedFrom=(float)dashField.GetValue(dodge);
        Press(Child<Button>("튜닝/플레이어/dashSpeed","값")); yield return Frames(2);
        Require(!pi.inputIsActive,"a focused tuning field turns the player input off");
        var summons=InventoryManager.Instance;
        int slot=summons!=null ? summons.ActiveSummonSlot : -1;
        Vector3 standing=player.transform.position;
        // Esc는 TMP 입력 칸의 취소라 포커스를 끝낸다. 그 뒤의 키는 다시 게임 키이므로 Esc를 맨 끝에 누른다(2026-12-06 첫 실행: Esc 뒤 Tab이 지도를 열었다).
        yield return WorkshopItemCheck.Press(Key.Space);
        yield return WorkshopItemCheck.Press(Key.Tab);
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require((summons!=null ? summons.ActiveSummonSlot : -1)==slot && SceneOptionManager.Instance?.isOptionOpen!=true && map?.IsMapOpen!=true &&
            (player.transform.position-standing).sqrMagnitude<1e-4f,"Space, Esc and Tab do nothing while typing (slot "+slot+", option "+SceneOptionManager.Instance?.isOptionOpen+", map "+map?.IsMapOpen+")");
        UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); yield return Frames(2);
        Require(pi.inputIsActive && (float)dashField.GetValue(dodge)==typedFrom,"leaving the field turns the player input back on and keeps the value");
        Debug.Log("[Workshop presentation] PASS input isolation while typing"+(routed ? "" : " (input path unverified)"));

        // 15c. 키보드를 직접 읽는 창(X04-7): 상점의 F 닫기와 대화의 Space 넘기기도 입력 칸에 글을 치는 동안은 듣지 않는다(PlayerController.IsTypingInField).
        //      대조군: 포커스를 푼 뒤 같은 키가 상점을 닫고 대화를 넘긴다. 가상 키가 오지 않으면 대조군만 '입력 경로 미검증'으로 남긴다.
        var shopKeeper=new GameObject("Typing check shop").AddComponent<ShopNPC>();
        try
        {
            Require(ShopPopupUI.Open(shopKeeper),"the shop opens in the trial");
            yield return Frames(2);
            Press(Child<Button>("튜닝/플레이어/dashSpeed","값")); yield return Frames(2);
            Require(PlayerController.IsTypingInField,"the tuning field has focus");
            yield return WorkshopItemCheck.Press(Key.F);
            Require(ShopPopupUI.IsOpen,"F typed into a workshop field leaves the shop open");
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); yield return Frames(2);
            yield return WorkshopItemCheck.Press(Key.F);
            if(ShopPopupUI.IsOpen) Debug.LogWarning("[Workshop presentation] 15c 입력 경로 미검증: 포커스 없는 F가 상점을 닫지 않았습니다.");

            var dialogue=DialogueUI.Instance;
            Require(dialogue!=null,"the trial scene has a dialogue UI");
            dialogue.PlayGreeting("check","검사","첫 줄\n둘째 줄");
            yield return Frames(2);
            Press(Child<Button>("튜닝/플레이어/dashSpeed","값")); yield return Frames(2);
            Require(PlayerController.IsTypingInField,"the tuning field has focus again");
            yield return WorkshopItemCheck.Press(Key.Space);
            yield return WorkshopItemCheck.Press(Key.Space);
            Require(dialogue.IsPlaying && dialogue.Index==0,"Space typed into a workshop field does not advance the dialogue (line "+dialogue.Index+", playing "+dialogue.IsPlaying+")");
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null); yield return Frames(2);
            yield return WorkshopItemCheck.Press(Key.Space);
            yield return WorkshopItemCheck.Press(Key.Space);
            if(dialogue.IsPlaying && dialogue.Index==0) Debug.LogWarning("[Workshop presentation] 15c 입력 경로 미검증: 포커스 없는 Space가 대화를 넘기지 않았습니다.");
            Require((float)dashField.GetValue(dodge)==typedFrom,"typing keys leave the tuned value alone");
        }
        finally
        {
            if(DialogueUI.Instance!=null) DialogueUI.Instance.StopDialogue();
            if(ShopPopupUI.IsOpen) ShopPopupUI.Ensure().Close();
            Object.Destroy(shopKeeper.gameObject);
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }
        Debug.Log("[Workshop presentation] PASS shop and dialogue keys ignore typing");

        // 16. 장면 조명: 미리보기가 없을 때의 전역 값(빛 1·블룸 .53/1.35·하이라이트) → 미리보기(방위 +40, 햇빛 색, 빛 1.3) → [던전 조명 저장]은 카메라 초안의 미저장(14)이 막는다
        //     → 최근 줄 − 두 번으로 깨끗하게 → 저장 = 키 groundShadowAngle·sunColor·sunIntensity, 미리보기 없음, 전역 값이 저장 전 미리보기와 같다(1e-3)
        //     → 원본 그대로의 미리보기를 저장하면 키가 없어지고 전역 값이 처음과 같다 → Ctrl+S = 15의 플레이어 값만 저장(파일은 되돌림) → 최근 줄 + 한 번(20이 돌아와서 본다)
        Click("튜닝 탭/조명"); yield return Frames();
        LightingPreview.Active=null; yield return Frames();
        Require(WorldAtmosphere.Current!=null,"the trial has a world atmosphere");
        var atmosphere=WorldAtmosphere.Current.GetComponentsInChildren<MeshRenderer>().Single(r=>r.sharedMaterial.shader.name=="Necromancer/World Atmosphere").sharedMaterial;
        Vector4[] Globals()=>new[]{new Vector4(Shader.GetGlobalFloat("_GroundSunWeight"),0,0,0),Shader.GetGlobalVector("_GroundKey"),atmosphere.GetVector("_Sun"),atmosphere.GetVector("_BloomShape")};
        bool Same(Vector4[] a,Vector4[] b)=>a.Zip(b,(x,y)=>Mathf.Max(Mathf.Abs(x.x-y.x),Mathf.Abs(x.y-y.y),Mathf.Abs(x.z-y.z),Mathf.Abs(x.w-y.w))).All(d=>d<1e-3f);
        string Shown(Vector4[] v)=>string.Join(" ",v.Select(x=>x.ToString("F3")));
        var start=Globals();
        // 기대값은 카메라 설정의 장면 기본값에서 읽는다(기획 값이 바꿨을 수 있다)
        Require(Mathf.Abs(start[0].x-camera.sunIntensity)<1e-3f && Mathf.Abs(start[3].x-camera.bloomThreshold)<1e-3f && Mathf.Abs(start[3].y-camera.bloomRadius)<1e-3f &&
            Mathf.Abs(start[2].w-camera.sunHighlight*camera.sunIntensity)<1e-3f,
            "without a preview the renderers use the scene defaults: "+Shown(start));
        var original=LightingPreview.From(camera);
        // 16a. 저장 칸 표(X25-15): 칸 수 = LightingPreview의 공개 필드 수(새 필드를 빠뜨리면 실패), From → ToSettings가 카메라 값으로 돌아온다(1e-3, 방향은 각도 차).
        var fields=original.ToSettings();
        int fieldCount=typeof(LightingPreview).GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance).Length;
        Require(fields.Length==fieldCount && fields.Select(s=>s.path).Distinct().Count()==fieldCount,"ToSettings writes one key per lighting field ("+fields.Length+" / "+fieldCount+")");
        foreach(var (path,value) in fields)
        {
            object source=typeof(CameraSettingsSO).GetField(path)?.GetValue(camera);
            bool same=value is Color c && source is Color s ? Mathf.Max(Mathf.Abs(c.r-s.r),Mathf.Abs(c.g-s.g),Mathf.Abs(c.b-s.b),Mathf.Abs(c.a-s.a))<1e-3f :
                source!=null && (path=="groundShadowAngle" ? Mathf.Abs(Mathf.DeltaAngle(Convert.ToSingle(value),Convert.ToSingle(source)))<1e-3f :
                Mathf.Abs(Convert.ToSingle(value)-Convert.ToSingle(source))<1e-3f);
            Require(same,"From(camera).ToSettings() round-trips "+path+" ("+value+" / "+source+")");
        }
        var look=LightingPreview.From(camera); look.azimuth+=40; look.sun=new Color(1,.8f,.6f); look.intensity=1.3f;
        LightingPreview.Active=look; yield return Frames();
        var previewed=Globals();
        var beforeLight=WorkshopStatusCheck.Json(file);
        Click("튜닝/던전 조명 저장"); yield return Frames();
        Require(LightingPreview.Active==look && WorkshopStatusCheck.Changed(beforeLight,file).Length==0 && Label("튜닝/결과").text.Contains("저장하지 않은 변경"),
            "an unsaved camera draft blocks saving the scene lighting: "+Label("튜닝/결과").text);
        Click("튜닝 탭/최근"); yield return Frames();
        Press(Child<Button>("튜닝/최근/0","−")); Press(Child<Button>("튜닝/최근/0","−")); yield return Frames();
        Require(!Draft(camera).Dirty && camera.comboZoomMaxPixels==zoom,"two − steps clean the camera draft ("+camera.comboZoomMaxPixels+")");
        Click("튜닝 탭/조명"); yield return Frames();
        Click("튜닝/던전 조명 저장"); yield return Frames(3);
        var written=WorkshopStatusCheck.Json(file);
        Require(WorkshopStatusCheck.Changed(beforeLight,file).SequenceEqual(new[]{"groundShadowAngle","sunColor","sunIntensity"}) && LightingPreview.Active==null &&
            Label("튜닝/결과").text.StartsWith("던전 조명을 저장했습니다",StringComparison.Ordinal),
            "saving writes the changed lighting keys and drops the preview ("+written.ToString(Newtonsoft.Json.Formatting.None)+" · "+Label("튜닝/결과").text+")");
        var after=Globals();
        Require(Same(after,previewed),"the saved scene default renders like the preview: "+Shown(previewed)+" / "+Shown(after));
        capture?.Invoke("16");
        LightingPreview.Active=original;
        Click("튜닝/던전 조명 저장"); yield return Frames(3);
        Require(WorkshopStatusCheck.Changed(beforeLight,file).Length==0 && LightingPreview.Active==null && Same(Globals(),start),"saving the original look removes the keys and restores the start: "+Shown(Globals()));
        // 16b. 마을 기본값(X25-14, D1): Base가 있으면 F7 [장면 기본값으로]는 조정(Active)만 지우고 Base로 돌아간다. 렌더러도 Base를 그린다(미리보기 look과 같은 전역 값).
        LightingPreview.Base=look; LightingPreview.Active=original;
        Click("튜닝/조명 복원"); yield return new WaitForSecondsRealtime(.3f); yield return Frames();
        string lightState=Label("튜닝/조명 상태").text;
        Require(LightingPreview.Current==look && LightingPreview.Active==null && !lightState.Contains("조정 중") && lightState.Contains("마을 기본값") && Same(Globals(),previewed),
            "the reset returns to the village default ("+lightState+" · "+Shown(Globals())+" / "+Shown(previewed)+")");
        LightingPreview.Base=null; yield return Frames();
        Require(Same(Globals(),start),"clearing the village default restores the scene defaults: "+Shown(Globals()));
        // 16c. 연결된 마을 시험은 로컬 village.json을 읽지 않는다(X25-16): 크기 제한을 넘는 쓰레기 파일이 있어도 DATA 문서로 연다. 시험 개인 폴더(UseTestHome)라 사용자 파일이 아니다.
        string villageFile=Path.Combine(WorkshopWorkspace.Home,"village.json");
        Require(ProjectContentStore.Authoring,"the village load check runs connected");
        string keptVillage=File.Exists(villageFile) ? File.ReadAllText(villageFile) : null;
        Directory.CreateDirectory(WorkshopWorkspace.Home);
        File.WriteAllText(villageFile,new string('x',300*1024));
        try
        {
            string loadError=null;
            try{ WorkshopVillage.Load(); } catch(Exception e){ loadError=e.Message; }
            Require(loadError==null,"a connected village trial ignores a corrupt local village.json ("+loadError+")");
        }
        finally{ if(keptVillage!=null) File.WriteAllText(villageFile,keptVillage); else File.Delete(villageFile); }
        // F7 Ctrl+S: 미저장 최근 초안이 없으니 15의 플레이어 값만 BALANCE/PLAYER에 저장한다(파일은 자동 점검의 Stage가 단계 뒤에 되돌린다)
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.S);
        string dashFile=Path.Combine(playerFolder,"dash.json");
        var dashSaved=WorkshopStatusCheck.Json(dashFile);
        Require(Label("튜닝/결과").text=="저장됨 · 플레이어" && dashSaved["dashSpeed"]!=null && Math.Abs((double)dashSaved["dashSpeed"]-(float)dashField.GetValue(dodge))<1e-3,
            "F7 Ctrl+S saves the tuned player value ("+Label("튜닝/결과").text+" · "+dashSaved.ToString(Newtonsoft.Json.Formatting.None)+")");
        Click("튜닝 탭/최근"); yield return Frames();
        Press(Child<Button>("튜닝/최근/0","+")); yield return Frames();
        Require(camera.comboZoomMaxPixels==zoom+1 && Draft(camera).Dirty,"the recent row tunes the camera again");
        Debug.Log("[Workshop presentation] PASS scene lighting defaults, unsaved guard, save and save back");

        // 17. F8: 오버레이가 열린 채 F8 → 오버레이는 조명 탭, 패널 열림 → F8 → 패널 닫힘
        var panel=LightingDebugPanel.Instance;
        Require(panel!=null && !panel.IsOpen,"the trial has a closed lighting panel");
        yield return WorkshopItemCheck.Press(Key.F8);
        Require(Active("튜닝/조명 패널")!=null && panel.IsOpen,"F8 opens the panel and turns the overlay to its lighting tab");
        capture?.Invoke("17");
        yield return WorkshopItemCheck.Press(Key.F8);
        Require(!panel.IsOpen,"F8 closes the panel again");
        Debug.Log("[Workshop presentation] PASS F8 with the overlay");

        // 18. 미리보기: 연출 ▶(화면·연출에서 고른 01 효과) → 재생 결과, 피해 숫자 ▶ → TextFloating +1, 월드 패스 '월드 색' → 닫으면 합성
        Click("튜닝 탭/미리보기"); yield return Frames();
        Click("튜닝/연출 재생"); yield return Frames();
        Require(Label("튜닝/결과").text.StartsWith("연출 재생: ",StringComparison.Ordinal),"▶ plays the chosen effect: "+Label("튜닝/결과").text);
        int floating=Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None).Length;
        Click("튜닝/피해 숫자 재생"); yield return Frames();
        Require(Object.FindObjectsByType<TextFloating>(FindObjectsSortMode.None).Length>floating,"▶ shows a damage number over the player");
        Click("튜닝/월드 패스"); yield return Frames();
        Click("튜닝/월드 패스/월드 색"); yield return Frames();
        Require(WorldAtmosphere.Current.Preview==WorldAtmosphere.View.WorldColor,"the world pass picker shows the world color pass");
        capture?.Invoke("18");
        Click("튜닝/닫기"); yield return Frames();
        Require(GameObject.Find("Tuning F7")==null && WorldAtmosphere.Current.Preview==WorldAtmosphere.View.Composite,"closing the overlay returns to the composite pass");
        Debug.Log("[Workshop presentation] PASS F7 previews");

        // 19. 패널은 하나만: 장비 패널을 연 채 [튜닝 F7] → 패널이 닫힌다 · 틀 가운데의 포인터는 전투 클릭을 막는다 · 패널을 다시 열면 F7이 숨는다
        Click("장비 실황"); yield return Frames();
        Require(GameObject.Find("Trial equipment")!=null,"the equipment panel opens");
        Click("튜닝 F7"); yield return Frames();
        var tuningFrame=GameObject.Find("Tuning F7");
        Require(tuningFrame!=null && GameObject.Find("Trial equipment")==null,"opening F7 closes the open toolbar panel");
        bool captured;
        var previousInput=InputSystem.settings;
        var inputSettings=Object.Instantiate(previousInput);
        inputSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
        inputSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings=inputSettings;
        var mouse=InputSystem.AddDevice<Mouse>();
        try
        {
            var rect=(RectTransform)tuningFrame.transform;
            Vector2 logical=PixelViewport.CanvasToGamePoint(rect.GetComponentInParent<Canvas>(),rect.TransformPoint(rect.rect.center));
            InputSystem.QueueStateEvent(mouse,new MouseState{position=PixelViewport.GameToScreenPoint(logical,PixelViewport.CalculateDisplayRect(Screen.width,Screen.height))});
            yield return Frames();
            captured=WorkshopReturn.CapturesPointer;
        }
        finally { InputSystem.RemoveDevice(mouse); InputSystem.settings=previousInput; Object.Destroy(inputSettings); }
        Require(captured,"a pointer over the F7 frame blocks combat clicks");
        capture?.Invoke("19");
        Click("장비 실황"); yield return Frames();
        Require(GameObject.Find("Tuning F7")==null && GameObject.Find("Trial equipment")!=null,"opening a toolbar panel hides F7");
        Click("장비 실황"); yield return Frames();
        Debug.Log("[Workshop presentation] PASS one panel at a time and the pointer block");

        // 20. 편집으로: 화면·연출 화면의 같은 묶음, 연속 명중 줌 초안은 미저장(●)으로 남는다 → [변경 취소] → 미저장 없음
        Click("편집으로");
        yield return WorkshopStatusCheck.Workshop();
        window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        Require(window.CheckPage=="Presentation" && window.CheckGroup==cameraDoc+"|#연속 명중 줌" && Draft(camera).values.ContainsKey("comboZoomMaxPixels") && Draft(camera).Dirty &&
            camera.comboZoomMaxPixels==zoom+1,"returning reopens the zoom group with the tuned value unsaved ("+window.CheckPage+" · "+window.CheckGroup+")");
        Click("변경 취소"); yield return Frames();
        Require(!Draft(camera).Dirty && camera.comboZoomMaxPixels==zoom,"[변경 취소] drops the tuned value");
        capture?.Invoke("20");
        Debug.Log("[Workshop presentation] PASS return keeps the F7 draft");

        // 21. 플레이테스트 카드: 허브 타일 → [다시 보기] = 기록 없음·글 '없음' → [건너뛰기] = 기록 있음·글 '있음'(진행 여부 그대로) → [닫기].
        //     실패해도 기록이 남지 않게 finally에서 시작 값으로 되돌린다(격리 복사본은 회사·제품 이름이 달라 사용자의 PlayerPrefs와 따로다).
        bool completed=TutorialFlow.Completed, running=TutorialFlow.IsRunning;
        try
        {
            Click("처음 화면"); yield return Frames();
            yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
            Require(Active("플레이테스트")?.interactable==true,"the playtest tile opens");
            Click("플레이테스트"); yield return Frames();
            Click("플레이테스트/다시 보기"); yield return Frames();
            Require(!TutorialFlow.Completed && Label("튜토리얼 상태").text.Contains("없음"),"[다시 보기] clears the tutorial record: "+Label("튜토리얼 상태").text);
            Click("플레이테스트/건너뛰기"); yield return Frames();
            Require(TutorialFlow.Completed && TutorialFlow.IsRunning==running && Label("튜토리얼 상태").text.Contains("있음"),
                "[건너뛰기] records the tutorial and keeps the run state: "+Label("튜토리얼 상태").text);
            WorkshopStatusCheck.VerifyText("playtest card");
            capture?.Invoke("21");
            Click("플레이테스트/닫기"); yield return Frames();
            Require(Active("플레이테스트/닫기")==null && window.CheckPage=="Content","[닫기] closes the card on the hub");
        }
        finally
        {
            if(completed) TutorialFlow.Complete(); else TutorialFlow.ResetProgress();
            TutorialFlow.IsRunning=running;
        }
        Debug.Log("[Workshop presentation] PASS playtest card");

        Require(!DraftStore.Unsaved.Any(),"the presentation check leaves nothing unsaved: "+string.Join(", ",DraftStore.Unsaved.Select(d=>d.entry.Document)));
    }

    // 게임 콘텐츠 헤더: 탭 줄이 없고 [화면 고르기] 캡션이 '<화면> ▼'이며 [?] 앞(x−4)에서 끝나고, 위치 표시(이름 "위치")가 보인다. 다른 화면 검사도 쓴다.
    internal static void RequireScreenPick(RoomWorkshopWindow window,string screen)
    {
        var pick=Active(RoomWorkshopWindow.ScreenPick);
        Require(pick!=null && window.CheckHeaderTabs.Length==0,"the header has the screen picker and no tab row ("+window.CheckHeaderTabs.Length+" tabs)");
        var r=(RectTransform)pick.transform;
        float limit=((RectTransform)window.CheckButton("단축키").transform).anchoredPosition.x-4;
        Require(WorkshopStatusCheck.Screen()==screen+" ▼" && r.anchoredPosition.x+r.sizeDelta.x<=limit,"the picker reads '"+WorkshopStatusCheck.Screen()+"' and ends before x"+limit);
        Require(window.CheckText("위치")!=null,"the location label shows beside the picker");
    }
    // 지금 색과 RGB가 다른 팔레트 칸(색/3,2를 먼저). ColorPicker가 연 오버레이의 칸 버튼이다.
    private static Button PaletteCell(Color32 current)
    {
        var cells=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("색/",StringComparison.Ordinal) && b.name.Contains(','))
            .OrderBy(b=>b.name=="색/3,2" ? 0 : 1).ToArray();
        var cell=cells.FirstOrDefault(b=>{ Color32 c=b.GetComponent<Image>().color; return c.r!=current.r || c.g!=current.g || c.b!=current.b; });
        Require(cell!=null,"the color picker shows a palette cell different from "+current+" ("+cells.Length+" cells)");
        return cell;
    }
    // UISkinPart를 쓰는 프리팹·씬의 YAML에서 그 컴포넌트 블록의 role 값을 모은다. 프리팹 인스턴스의 role 덮어쓰기는 지금 0건이라 보지 않는다.
    private static HashSet<UISkinRole> UsedSkinRoles(out List<string> places)
    {
        string guid=AssetDatabase.AssetPathToGUID("Assets/Scripts/UI/Skin/UISkinPart.cs");
        Require(guid.Length==32,"UISkinPart script guid");
        var used=new HashSet<UISkinRole>(); places=new List<string>();
        var paths=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets"}).Concat(AssetDatabase.FindAssets("t:Scene",new[]{"Assets"})).Select(AssetDatabase.GUIDToAssetPath).Distinct();
        foreach(string path in paths)
        {
            string text=File.ReadAllText(path);
            if(!text.Contains("guid: "+guid)) continue;
            places.Add(Path.GetFileNameWithoutExtension(path));
            foreach(string block in text.Split(new[]{"\n--- "},StringSplitOptions.None))
                if(block.Contains("guid: "+guid) && Regex.Match(block,@"\n  role: (\d+)") is {Success:true} m) used.Add((UISkinRole)int.Parse(m.Groups[1].Value));
        }
        return used;
    }
    // 그 묶음 행("연출/<문서>|<키>")이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다.
    private static IEnumerator Select(string document,string key)
    {
        string id="연출/"+document+"|"+key;
        yield return WorkshopStatusCheck.Page("연출 이전 쪽","연출 다음 쪽",()=>Active(id)!=null);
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
    private static RectTransform Named(string name)=>WorkshopStatusCheck.Named(name);
    private static T Child<T>(string parent,string child) where T:Component=>WorkshopStatusCheck.Child<T>(parent,child);
    private static void Press(Button button)=>WorkshopStatusCheck.Press(button);
    private static void Click(string name)=>WorkshopStatusCheck.Click(name);
    private static IEnumerator Frames(int count=2)=>WorkshopStatusCheck.Frames(count);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop presentation] "+message);
    }
}
#endif
