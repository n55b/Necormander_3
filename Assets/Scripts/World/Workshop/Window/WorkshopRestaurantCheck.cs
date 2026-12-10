#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static WorkshopStatusCheck;

// 제작실 식당 화면 검사(야전식당 1단계). WorkshopSoundCheck 다음에 같은 조건으로 부른다:
// 실제 DATA(BALANCE/RESTAURANT)에 쓰므로 격리 복사본의 배치 실행(-Suite Workshop)에서만 부른다. internal 멤버를 쓰므로 런타임 어셈블리에 둔다.
// 1 헤더·보기 여섯(글리프·넘침·빠진 칸 없음), 2 요리 행 = 카탈로그 요리, 상세 칸 = 요리 SO 칸 전부, 효과 카드,
// 3 효과 추가 창은 요리가 적용하는 두 종류만, 4 방 배치 = 전역·층별 묶음, 5 저장 → DATA 키 하나 → 원본으로 저장 → 키 없음.
// 끝나면 미저장이 없다. 캡처 restaurant-<n>.
public static class WorkshopRestaurantCheck
{
    public static IEnumerator Run(Action<string> capture=null)
    {
        var window=Object.FindFirstObjectByType<RoomWorkshopWindow>();
        var rules=RestaurantData.Rules;
        Require(rules!=null && rules.fixedFood!=null,"restaurant rules and the fixed food are linked");

        // 1. 허브 → [화면 고르기] → 탭/식당, 보기 여섯
        if(Active("처음 화면")!=null){ Click("처음 화면"); yield return Frames(); }   // 방 목록에서 부르면(배치) 처음 화면을 거친다
        yield return WorkshopStatusCheck.Tab("게임 콘텐츠");
        Require(Active("식당")?.interactable==true,"the hub has the restaurant tile");
        yield return WorkshopStatusCheck.Tab("탭/식당");
        Require(window.CheckPage=="Restaurant","the menu row opens the restaurant screen ("+window.CheckPage+" · "+window.CheckNotice+")");
        WorkshopPresentationCheck.RequireScreenPick(window,"식당");
        Require(window.CheckLocation.StartsWith("게임 콘텐츠 › 식당 › ",StringComparison.Ordinal),"the location reads the restaurant screen ("+window.CheckLocation+")");
        foreach(var view in RoomWorkshopWindow.RestaurantViews)
        {
            Click("식당 보기/"+view.name); yield return Frames();
            Require(window.CheckView==view.name && window.CheckPage=="Restaurant",view.name+" view opens ("+window.CheckNotice+")");
            Require(window.CheckGroups.Length>0,view.name+" view has rows");
            Require(!Texts().Any(t=>t.text.StartsWith("필드 없음",StringComparison.Ordinal)),view.name+" detail has no missing field rows");
            WorkshopStatusCheck.VerifyText("restaurant "+view.name);
            capture?.Invoke("1-"+view.name);
        }
        Debug.Log("[Workshop restaurant] PASS header and six views");

        // 2. 요리: 행 = 카탈로그 요리(문서 한 행), 상세 칸 = 그 요리의 편집 칸 전부(이름이 바뀌거나 빠진 칸을 잡는다), 효과 카드
        Click("식당 보기/요리"); yield return Frames();
        var foods=RestaurantData.Foods().ToArray();
        var rows=window.CheckGroups.Select(g=>g.document).ToArray();
        Require(foods.All(f=>rows.Contains(Doc(f))),"every catalog food has a row ("+rows.Length+" rows, "+foods.Length+" foods)");
        var grill=foods.First(f=>f.buffEffects!=null && f.buffEffects.Count>=2);
        yield return Select(Doc(grill)+"|");
        Require(window.CheckGroup==Doc(grill)+"|","the food row opens its document");
        var editable=ProjectParameters.EditablePaths(grill);
        // 요리 버프는 아이템 전용 칸(조건·비례·발동 조건·켜지는 때, 26/12/09)을 숨긴다(RoomWorkshopWindow.FoodHiddenField).
        string[] foodHidden={"condition","threshold","scaling","stepTable","activation","chance","chancePerCopy","everyNth","nthPerCopy","nthMin","streakCount","streakWindow","choiceGroup"};
        var missing=editable.Where(path=>TryNamed(path)==null && !foodHidden.Contains(path.Substring(path.LastIndexOf('/')+1))).ToArray();
        Require(missing.Length==0,"the food detail draws every editable field; missing: "+string.Join(",",missing));
        Require(grill.buffEffects.All(e=>Card("효과/"+e.id)!=null),"one effect card per buff");
        capture?.Invoke("2");
        Debug.Log("[Workshop restaurant] PASS food rows, field coverage and effect cards");

        // 3. 효과 추가: 요리 버프로 쓸 수 있는 두 종류만 보인다. 고르지 않고 닫는다(초안 변경 없음).
        Click("효과 추가"); yield return Frames();
        var kinds=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b=>b.gameObject.activeInHierarchy && b.name.StartsWith("효과 종류/",StringComparison.Ordinal)).Select(b=>b.name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        // 계기 효과(요리는 보호막)는 행동 이름("계기: "를 뗀 것)으로 한 칸 나온다(26/12/07).
        var foodActions=RoomWorkshopWindow.ActionTypes(RoomWorkshopWindow.FoodBuffType);
        var expected=ItemAuthoring.EffectTypes.Where(t=>RoomWorkshopWindow.FoodBuffType(t.type))
            .Select(t=>"효과 종류/"+(foodActions.FirstOrDefault(x=>x.type==t.type).name ?? t.name)).Distinct().OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        Require(expected.Length==2 && kinds.SequenceEqual(expected),"the food effect menu offers only the applied kinds: "+string.Join(",",kinds));
        WorkshopUI.CloseOverlay(); yield return Frames();
        Require(!Draft(grill).Dirty,"closing the effect menu leaves the food draft clean");
        Debug.Log("[Workshop restaurant] PASS effect kinds");

        // 4. 방 배치: 맵 생성 설정의 식당 칸만, 전역·층별 묶음
        Click("식당 보기/방 배치"); yield return Frames();
        var keys=window.CheckGroups.Select(g=>g.key).ToArray();
        Require(keys.Contains("#전역") && window.CheckGroups.SelectMany(g=>g.paths).All(path=>path.EndsWith("restaurantCount",StringComparison.Ordinal)),
            "the room view shows only restaurant counts ("+string.Join(",",keys)+")");
        capture?.Invoke("4");
        Debug.Log("[Workshop restaurant] PASS room placement view");

        // 5. 저장: 고정 요리 회복 + → 저장 → 바뀐 키는 healRatio 하나 → [원본으로] → 저장 → 키 없음.
        // DATA가 비어 있다고 가정하지 않고 시작 스냅숏과 비교한다(-DataOverlay 기획 값에서도 돈다).
        Click("식당 보기/요리"); yield return Frames();
        var rice=rules.fixedFood;
        yield return Select(Doc(rice)+"|");
        string file=Path.Combine(ProjectContentStore.Root,Doc(rice),"parameters.json");
        var start=Json(file);
        bool authored=start.ContainsKey("healRatio");
        float before=rice.healRatio;
        Press(Child<Button>("healRatio","+")); yield return Frames();
        Require(rice.healRatio>before,"the live draft applies to the food ("+before+" → "+rice.healRatio+")");
        Click("프로젝트에 저장"); yield return Frames();
        Require(Changed(start,file).SequenceEqual(new[]{"healRatio"}),"saving changes one key ("+Json(file).ToString(Newtonsoft.Json.Formatting.None)+")");
        Press(Child<Button>("healRatio","원본")); yield return Frames();
        Click("프로젝트에 저장"); yield return Frames();
        Require(!Json(file).ContainsKey("healRatio") && Changed(start,file).All(k=>k=="healRatio"),"saving the original removes the key and leaves the others");
        Require(authored || Mathf.Approximately(rice.healRatio,before),"the food is back to its original heal");
        capture?.Invoke("5");
        Debug.Log("[Workshop restaurant] PASS save and save back");

        Require(!DraftStore.Unsaved.Any(),"the restaurant check leaves nothing unsaved: "+string.Join(", ",DraftStore.Unsaved.Select(d=>d.entry.Document)));
    }

    // 그 행("식당/<문서>|<키>")이 보일 때까지 쪽을 넘긴 뒤 누른다.
    private static IEnumerator Select(string id)
    {
        id="식당/"+id;
        yield return Page("식당 이전 쪽","식당 다음 쪽",()=>Active(id)!=null);
        Click(id); yield return Frames();
    }
    private static RectTransform Card(string name)=>Object.FindObjectsByType<Image>(FindObjectsSortMode.None)
        .FirstOrDefault(i=>i.gameObject.activeInHierarchy && i.name==name && i.GetComponent<Button>()==null)?.rectTransform;
    private static string Doc(Object data)=>ProjectParameterBindings.Group(AssetDatabase.GetAssetPath(data))+"/"+AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data));
    private static Button Active(string name)=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b=>b.gameObject.activeInHierarchy && b.name==name);
    private static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException("[Workshop restaurant] "+message);
    }
}
#endif
