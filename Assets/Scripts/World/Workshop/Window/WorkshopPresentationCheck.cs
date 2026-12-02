#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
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
// 시험 F6의 튜닝 F7: 14 최근(시험 세계에 바로), 15 플레이어, 16 장면 조명 보존·저장(미저장 막힘·원본으로 저장)·F7 Ctrl+S, 17 F8 → 조명 탭, 18 미리보기, 19 패널은 하나만·클릭 막힘, 20 돌아오면 초안.
// 21 허브 플레이테스트 카드(옛 11, 튜토리얼 완료 기록 지우기·남기기). 12(인스펙터 소유)는 Editor 어셈블리라 ProjectDataBakeCheck.Presentation(-Suite ProjectContent)이 본다.
// 원본 변경은 실행 취소하거나 원본값으로 되돌려 저장해 키를 남기지 않는다. PlayerPrefs TutorialCompleted는 시작 값으로 되돌린다. 끝나면 미저장이 없다. 캡처 presentation-<n>.
public static class WorkshopPresentationCheck
{
    public static IEnumerator Run(Action<string> capture=null)
    {
        if(WorkshopTrial.Active){ Click("편집으로"); yield return WorkshopStatusCheck.Workshop(); }
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var camera=Load<CameraSettingsSO>("Assets/Resources/CameraSettings.asset");
        var feedback=Load<FeedbackCatalog>("Assets/Resources/FeedbackCatalog.asset");
        var skin=Load<UISkinSettings>("Assets/Resources/UI/UISkinSettings.asset");
        var motion=Load<TextMotionLibrary>("Assets/Resources/UI/TextMotion.asset");
        string cameraDoc=Doc(camera), skinDoc=Doc(skin), motionDoc=Doc(motion), feedbackDoc=Doc(feedback);

        // 1. 허브 헤더: 탭 여섯 + [탭 더 보기](마지막 탭 뒤, ? 앞, 이름표 = 숨은 탭 '화면·연출 · 사운드') · 메뉴는 Esc로 닫힘 · 메뉴 행 탭/화면·연출 → 화면·연출,
        //    그 화면의 헤더는 켜진 탭을 보이는 줄 끝에 둔다(전체·상태이상·아이템·몬스터·화면·연출 + [탭 더 보기] = 소환수 · 장비 · 사운드).
        Click("처음 화면"); yield return Frames();
        Click("게임 콘텐츠"); yield return Frames();
        RequireTabs(window,new[]{"게임 콘텐츠","탭/상태이상","탭/아이템","탭/몬스터","탭/소환수","탭/장비"},"화면·연출 · 사운드");
        Click("탭 더 보기"); yield return Frames();
        Require(window.CheckTabMenu && Active("탭/화면·연출")!=null && window.CheckHeaderTabs.Length==6,"the overflow menu lists the hidden tab without adding header tabs");
        yield return WorkshopItemCheck.Press(Key.Escape);
        Require(!window.CheckTabMenu && window.CheckPage=="Content" && Active("탭/화면·연출")==null,"Esc closes the overflow menu and stays on the hub ("+window.CheckPage+")");
        yield return WorkshopStatusCheck.Tab("탭/화면·연출");
        Require(window.CheckPage=="Presentation" && !window.CheckTabMenu,"the menu row opens the presentation screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        RequireTabs(window,new[]{"게임 콘텐츠","탭/상태이상","탭/아이템","탭/몬스터","탭/화면·연출"},"소환수 · 장비 · 사운드");
        var lit=Active("탭/화면·연출");
        string tip=lit.GetComponent<WorkshopTip>()?.caption?.Invoke();
        Require(lit.GetComponentInChildren<TMP_Text>().color==WorkshopUI.Ink && window.CheckText("위치")==null && tip==window.CheckLocation && tip.StartsWith("게임 콘텐츠 › 화면·연출 › ",StringComparison.Ordinal),
            "the lit tab tag reads the location ("+tip+" / "+window.CheckLocation+")");
        WorkshopStatusCheck.VerifyText("presentation");
        capture?.Invoke("1");
        Debug.Log("[Workshop presentation] PASS header overflow menu, Esc and the lit tab");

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
        Child<Button>(first.key+"/intensity","+").onClick.Invoke();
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
        Child<Button>("vectorIndicatorStroke","값").onClick.Invoke(); yield return Frames();
        var cell=PaletteCell(stroke);
        Color32 picked=cell.GetComponent<Image>().color;
        cell.onClick.Invoke(); yield return Frames();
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
        Child<Button>("vectorIndicatorStroke","원본").onClick.Invoke(); yield return Frames();
        Require(!cameraDraft.values.ContainsKey("vectorIndicatorStroke") && ((Color32)camera.vectorIndicatorStroke).Equals(stroke),"[원본으로] removes the color key");
        Debug.Log("[Workshop presentation] PASS color row, palette, alpha and revert");

        // 6. 실수 벡터(UI 스타일 큰 창 열림 시작 위치 y)와 정수 벡터(글자 모션 프리셋 견본 칸 x): + → 살아 있는 값이 오른다 → Ctrl+Z
        Click("연출 보기/UI 스타일"); yield return Frames();
        yield return Select(skinDoc,"windowOpen");
        float offset=skin.windowOpen.startOffset.y;
        Child<Button>("windowOpen/startOffset/y","+").onClick.Invoke(); yield return Frames();
        Require(skin.windowOpen.startOffset.y>offset,"+ raises windowOpen.startOffset.y ("+offset+" → "+skin.windowOpen.startOffset.y+")");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(Mathf.Approximately(skin.windowOpen.startOffset.y,offset) && !Draft(skin).Dirty,"Ctrl+Z restores the float vector axis");
        Click("연출 보기/글자"); yield return Frames();
        var swatched=motion.presets.First(p=>p.swatches is {Length:>0});
        string presetKey="presets/@"+Uri.EscapeDataString(swatched.id);
        yield return Select(motionDoc,presetKey);
        int swatch=swatched.swatches[0].x;
        Child<Button>(presetKey+"/swatches/0/x","+").onClick.Invoke(); yield return Frames();
        Require(motion.Find(swatched.id).swatches[0].x==swatch+1,"+ steps the int vector element by one ("+swatch+" → "+motion.Find(swatched.id).swatches[0].x+")");
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.Z);
        Require(motion.Find(swatched.id).swatches[0].x==swatch && !Draft(motion).Dirty,"Ctrl+Z restores the int vector element");
        capture?.Invoke("6");
        Debug.Log("[Workshop presentation] PASS float and int vector rows");

        // 10. 글자 모션 견본: 프리셋 묶음 → [▶] → 견본 라벨의 TMPTextEffectPlayer가 그 프리셋을 재생한다.
        Click("글자/재생"); yield return Frames();
        Require(PlayingPreset(Named("글자 견본").GetComponent<TMPTextEffectPlayer>())==swatched.id,"▶ plays "+swatched.id+" on the sample label");
        capture?.Invoke("10");
        Debug.Log("[Workshop presentation] PASS text motion sample");

        // 7. 저장: 화면 보기 연속 명중 줌 최대 + → [프로젝트에 저장] → parameters.json 키 하나, 상태 줄 '바로' → [원본으로] → 저장 → 키 없음
        Click("연출 보기/화면"); yield return Frames();
        yield return Select(cameraDoc,"#연속 명중 줌");
        string file=Path.Combine(ProjectContentStore.Root,cameraDoc,"parameters.json");
        Require(!File.Exists(file),"the camera document starts without values");
        Child<Button>("comboZoomMaxPixels","+").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        var saved=File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : new JObject();
        Require(saved.Count==1 && (string)saved["comboZoomMaxPixels"]==(camera.comboZoomMaxPixels).ToString() && window.CheckStatusLine.Contains("바로"),
            "saving writes one key and says when it applies ("+saved.ToString(Newtonsoft.Json.Formatting.None)+" · "+window.CheckStatusLine+")");
        Child<Button>("comboZoomMaxPixels","원본").onClick.Invoke(); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!File.Exists(file) || !JObject.Parse(File.ReadAllText(file)).ContainsKey("comboZoomMaxPixels"),"saving the original removes the key");
        capture?.Invoke("7");
        Debug.Log("[Workshop presentation] PASS save, when line and save back to the original");

        // 8. 그룹: 피해 숫자·상태이상 글자 색·히트박스 색 = PRESENTATION/COMBAT, UI 판·버튼 = UI/STYLE
        foreach(var (path,group) in new[]{("Assets/Resources/UI/CombatText.asset","PRESENTATION/COMBAT"),("Assets/Resources/StatusEffectPalette.asset","PRESENTATION/COMBAT"),
            ("Assets/Resources/HitBoxColorConfig.asset","PRESENTATION/COMBAT"),("Assets/Resources/UI/Chrome.asset","UI/STYLE")})
            Require(settings.Any(e=>e.group==group && AssetDatabase.GetAssetPath(e.source)==path),path+" binds to "+group);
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
        Require(sample.GetComponent<UISkinPart>()?.role==UISkinRole.WindowFrame && Texts().Any(t=>t.text.StartsWith("쓰는 곳: ",StringComparison.Ordinal)),"the window frame group shows its sample and uses");
        Color32 frame=skin.windowFrame.color;
        Child<Button>("windowFrame/color","값").onClick.Invoke(); yield return Frames();
        var other=PaletteCell(frame);
        Color32 chosen=other.GetComponent<Image>().color;
        other.onClick.Invoke(); yield return Frames();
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
        Child<Button>("comboZoomMaxPixels","+").onClick.Invoke(); yield return Frames();
        Require(camera.comboZoomMaxPixels==zoom+1 && DraftStore.Recent.FirstOrDefault()==(cameraDoc,"comboZoomMaxPixels"),"the unsaved camera edit leads the recent fields");
        Click("시험 F6");
        if(!WorkshopTrial.Active) Click("시험 F6");   // 경고가 있으면 첫 F6은 경고만 알린다
        yield return WorkshopStatusCheck.Battle();
        Require(camera.comboZoomMaxPixels==zoom+1,"the trial previews the unsaved camera draft");
        Click("튜닝 F7"); yield return Frames();
        Require(GameObject.Find("Tuning F7")!=null && Label("튜닝/최근/0/이름").text.StartsWith("카메라·화면 › ",StringComparison.Ordinal),
            "[튜닝 F7] opens on the recent tab with the camera field first: "+Label("튜닝/최근/0/이름").text);
        Child<Button>("튜닝/최근/0","+").onClick.Invoke(); yield return Frames();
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
        bool playerExisted=Directory.Exists(playerFolder);
        var playerFiles=playerExisted ? Directory.GetFiles(playerFolder).ToDictionary(f=>f,f=>File.ReadAllText(f)) : new Dictionary<string,string>();   // 16의 Ctrl+S 뒤 되돌린다
        Child<Button>("튜닝/플레이어/dashSpeed","+").onClick.Invoke(); yield return Frames();
        Require((float)dashField.GetValue(dodge)>dash && PlayerData()==playerData,"F7 player + changes the live dash speed and leaves BALANCE/PLAYER alone ("+dash+" → "+dashField.GetValue(dodge)+")");
        capture?.Invoke("15");
        Debug.Log("[Workshop presentation] PASS F7 player knob on the live player");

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
        Require(Mathf.Abs(start[0].x-1)<1e-3f && Mathf.Abs(start[3].x-.53f)<1e-3f && Mathf.Abs(start[3].y-1.35f)<1e-3f && Mathf.Abs(start[2].w-camera.sunHighlight*camera.sunIntensity)<1e-3f,
            "without a preview the renderers use the scene defaults: "+Shown(start));
        var original=LightingPreview.From(camera);
        var look=LightingPreview.From(camera); look.azimuth+=40; look.sun=new Color(1,.8f,.6f); look.intensity=1.3f;
        LightingPreview.Active=look; yield return Frames();
        var previewed=Globals();
        Click("튜닝/던전 조명 저장"); yield return Frames();
        Require(LightingPreview.Active==look && !File.Exists(file) && Label("튜닝/결과").text.Contains("저장하지 않은 변경"),
            "an unsaved camera draft blocks saving the scene lighting: "+Label("튜닝/결과").text);
        Click("튜닝 탭/최근"); yield return Frames();
        Child<Button>("튜닝/최근/0","−").onClick.Invoke(); Child<Button>("튜닝/최근/0","−").onClick.Invoke(); yield return Frames();
        Require(!Draft(camera).Dirty && camera.comboZoomMaxPixels==zoom,"two − steps clean the camera draft ("+camera.comboZoomMaxPixels+")");
        Click("튜닝 탭/조명"); yield return Frames();
        Click("튜닝/던전 조명 저장"); yield return Frames(3);
        var written=File.Exists(file) ? JObject.Parse(File.ReadAllText(file)) : new JObject();
        Require(written.Properties().Select(p=>p.Name).OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(new[]{"groundShadowAngle","sunColor","sunIntensity"}) && LightingPreview.Active==null &&
            Label("튜닝/결과").text.StartsWith("던전 조명을 저장했습니다",StringComparison.Ordinal),
            "saving writes the changed lighting keys and drops the preview ("+written.ToString(Newtonsoft.Json.Formatting.None)+" · "+Label("튜닝/결과").text+")");
        var after=Globals();
        Require(Same(after,previewed),"the saved scene default renders like the preview: "+Shown(previewed)+" / "+Shown(after));
        capture?.Invoke("16");
        LightingPreview.Active=original;
        Click("튜닝/던전 조명 저장"); yield return Frames(3);
        Require(!File.Exists(file) && LightingPreview.Active==null && Same(Globals(),start),"saving the original look removes the keys and restores the start: "+Shown(Globals()));
        // F7 Ctrl+S: 미저장 최근 초안이 없으니 15의 플레이어 값만 BALANCE/PLAYER에 저장한다 → 파일을 처음 상태로 되돌린다
        yield return WorkshopItemCheck.Press(Key.LeftCtrl,Key.S);
        string dashFile=Path.Combine(playerFolder,"dash.json");
        var dashSaved=File.Exists(dashFile) ? JObject.Parse(File.ReadAllText(dashFile)) : new JObject();
        Require(Label("튜닝/결과").text=="저장됨 · 플레이어" && dashSaved["dashSpeed"]!=null && Math.Abs((double)dashSaved["dashSpeed"]-(float)dashField.GetValue(dodge))<1e-3,
            "F7 Ctrl+S saves the tuned player value ("+Label("튜닝/결과").text+" · "+dashSaved.ToString(Newtonsoft.Json.Formatting.None)+")");
        foreach(string path in Directory.GetFiles(playerFolder)) if(!playerFiles.ContainsKey(path)) File.Delete(path);
        foreach(var pair in playerFiles) File.WriteAllText(pair.Key,pair.Value);
        if(!playerExisted) Directory.Delete(playerFolder,true);
        Require(PlayerData()==playerData,"the player files are back to the start");
        Click("튜닝 탭/최근"); yield return Frames();
        Child<Button>("튜닝/최근/0","+").onClick.Invoke(); yield return Frames();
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
            Click("게임 콘텐츠"); yield return Frames();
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

    // 헤더 탭이 이 순서이고 겹치지 않으며, [탭 더 보기]가 마지막 탭 뒤 ? 앞(x−4) 안에 있고 이름표가 숨은 탭 캡션이다.
    internal static void RequireTabs(RoomWorkshopWindow window,string[] names,string hidden)   // 사운드 검사 1도 쓴다
    {
        var tabs=window.CheckHeaderTabs;
        Require(tabs.Select(t=>t.name).SequenceEqual(names),"header tabs are "+string.Join(", ",tabs.Select(t=>t.name)));
        var more=Active("탭 더 보기");
        Require(more!=null,"the header has the overflow button");
        float limit=((RectTransform)window.CheckButton("단축키").transform).anchoredPosition.x-4, end=0;
        foreach(var b in tabs.Append(more))
        {
            var r=(RectTransform)b.transform;
            Require(r.anchoredPosition.x>=end,b.name+" does not overlap the button before it");
            end=r.anchoredPosition.x+r.sizeDelta.x;
        }
        string tip=more.GetComponent<WorkshopTip>()?.caption?.Invoke();
        Require(end<=limit && tip==hidden,"the overflow button ends at x"+end+" before x"+limit+" and names the hidden tabs ("+tip+")");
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
    // TMPTextEffectPlayer가 재생 중인 첫 프리셋 id(비공개 spans를 읽는다).
    private static string PlayingPreset(TMPTextEffectPlayer player)
    {
        var spans=(IList)typeof(TMPTextEffectPlayer).GetField("spans",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(player);
        if(spans==null || spans.Count==0) return null;
        var preset=spans[0].GetType().GetField("preset",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(spans[0]) as TextMotionLibrary.Preset;
        return preset?.id;
    }
    // 그 묶음 행("연출/<문서>|<키>")이 보일 때까지 앞 쪽으로, 그다음 뒤 쪽으로 넘긴 뒤 누른다.
    private static IEnumerator Select(string document,string key)
    {
        string id="연출/"+document+"|"+key;
        bool Shown()=>Active(id)!=null;
        for(int n=0;n<20 && !Shown() && Active("연출 이전 쪽")?.interactable==true;n++){ Click("연출 이전 쪽"); yield return Frames(); }
        for(int n=0;n<20 && !Shown() && Active("연출 다음 쪽")?.interactable==true;n++){ Click("연출 다음 쪽"); yield return Frames(); }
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
    private static DraftStore.Draft Draft(ScriptableObject data)=>DraftStore.All.Single(d=>d.entry.source==data);
    private static Button Active(string name)=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b=>b.gameObject.activeInHierarchy && b.name==name);
    private static TMP_Text[] Texts()=>Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Where(t=>t.gameObject.activeInHierarchy).ToArray();
    private static TMP_Text Label(string name)
    {
        var found=Texts().Where(t=>t.name==name).ToArray();
        Require(found.Length==1,found.Length+" active labels named '"+name+"'");
        return found[0];
    }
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
        if(!condition) throw new InvalidOperationException("[Workshop presentation] "+message);
    }
}
#endif
