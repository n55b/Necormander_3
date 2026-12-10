#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

// 식당 화면(게임 콘텐츠 › 식당, 노션 「야전식당」): 야전식당 SO(Assets/SOData/Restaurant → DATA BALANCE/RESTAURANT)와
// 맵 생성 설정의 식당 칸(WORLD/GENERATION)을 묶음 화면(Groups.cs)으로 편집한다.
// 보기: 요리(문서 한 행, 버프는 아이템 효과 카드) · 특산 재료(문서 한 행) · 선호 음식(형태 한 행) · 식당 규칙 · 마을 성장(Header 묶음) · 방 배치(식당 칸만).
// 요리·재료 목록과 요리사 프리팹은 Unity에서 연결한다(식당 규칙의 카탈로그 칸, 제작실에는 보이지 않는다).
public sealed partial class RoomWorkshopWindow
{
    internal static readonly GroupView[] RestaurantViews=
    {
        new GroupView{name="요리",docs=new[]{typeof(FoodSO)},byDocument=true,
            note="요리 값은 다음 식당 메뉴부터 반영됩니다. 버프는 아이템 효과 카드와 같고, 지금 게임이 적용하는 종류(능력치 보정·방 입장 보호막)만 고를 수 있습니다."},
        new GroupView{name="특산 재료",docs=new[]{typeof(SpecialIngredientSO)},byDocument=true,
            note="재료는 다음 드랍·다음 메뉴부터 반영됩니다. 보류를 켠 재료는 떨어지지 않습니다."},
        new GroupView{name="선호 음식",docs=new[]{typeof(MinionFoodPreferenceSO)},
            note="선호 강화는 다음 식사부터 반영됩니다. 원본 소환수 데이터는 바뀌지 않고, 먹는 동안만 런 단위로 더해집니다."},
        new GroupView{name="식당 규칙",docs=new[]{typeof(RestaurantRulesSO)},
            note="메뉴 칸·가격은 다음 식당 방문부터, 식권 확률은 다음 방 클리어부터 반영됩니다."},
        new GroupView{name="마을 성장",docs=new[]{typeof(VillageKitchenSO)},
            note="비용과 정산 규칙은 다음에 마을 요리사를 열 때·다음 런 정산부터 반영됩니다."},
        new GroupView{name="방 배치",docs=new[]{typeof(MapGenerationDataSO)},include=f=>f.path=="restaurantCount" || f.path.EndsWith("/restaurantCount",StringComparison.Ordinal),
            key=f=>f.path=="restaurantCount" ? "#전역" : "#층별",
            note="식당 수는 다음 층 생성부터 반영됩니다. 층별 칸이 -1이면 전역값을 씁니다. 보스방은 막다른 끝방이라 식당은 늘 보스방보다 앞에 놓입니다."},
    };
    private readonly GroupScreen restaurant=new("식당",RestaurantViews);
    // 요리 버프로 고를 수 있는 효과 종류(RestaurantRun이 적용하는 것).
    // 보호막은 계기: 보호막(26/12/06, 옛 방 입장 시 보호막). 요리에서는 늘 방 입장 보호막이라 계기·재사용 대기 칸을 숨긴다.
    internal static bool FoodBuffType(Type t)=>t==typeof(ItemStatEffect) || t==typeof(ItemShieldProcEffect);
    // 요리 버프는 능력치를 늘 건다(RestaurantRun): 아이템 전용 조건·비례 칸(26/12/09)도 숨긴다.
    private static bool FoodHiddenField(string leaf)=>leaf is "trigger" or "cooldown" or "condition" or "threshold" or "scaling" or "stepTable"
        or "chance" or "chancePerCopy" or "everyNth" or "nthPerCopy" or "nthMin" or "streakCount" or "streakWindow" or "choiceGroup" or "activation";
    private static bool IsRestaurant(ProjectParameterBindings.Entry e)=>e.source is FoodSO or SpecialIngredientSO or MinionFoodPreferenceSO or RestaurantRulesSO or VillageKitchenSO;
    private static readonly Dictionary<Type,string> RestaurantTitles=new()
    {
        [typeof(MinionFoodPreferenceSO)]="선호 음식", [typeof(RestaurantRulesSO)]="식당 규칙", [typeof(VillageKitchenSO)]="마을 성장",
    };

    private void OpenRestaurant(string item,int? listPage=null,int view=-1)=>OpenGroups(restaurant,Page.Restaurant,item,listPage,view);

    private void DrawRestaurant()
    {
        var s=restaurant;
        WorkshopUI.Label(content,"식당",12,33,72,20,15);
        if(!ProjectContentStore.Authoring || s.group==null || s.draft?.entry.source==null)
        {
            WorkshopUI.Label(content,"프로젝트 연결 필요 · 저장은 체크아웃에 연결한 프로젝트 DATA에서만 됩니다.",12,62,612,22,12);
            return;
        }
        WorkshopUI.Choice(content,"식당 보기",56,33,370,18,s.views.Select(v=>v.name).ToArray(),()=>s.view,
            i=>Safe(()=>{ if(i!=s.view) OpenRestaurant(null,null,i); }));
        s.rows ??= GroupRows(s);
        SearchBox("식당 검색",s.search,430,33,132,18,v=>{ s.search=v; s.listPage=0; s.rows=null; Draw(page); },"요리·칸 이름",s.rows.Count);
        PinButton(s.draft.entry.Document,"식당/고정");
        DrawGroupList(s);
        DrawGroupDetail(s,RestaurantAside,body:s.draft.entry.source is FoodSO ? FoodBody : null);
    }

    // 요리 상세: 기본 · 회복·가격 · 버프(효과 카드) · 태그 · 특산 연결 · 대사.
    private int FoodBody(RectTransform detail,int y,Group g)
    {
        var d=restaurant.draft; var food=(FoodSO)d.entry.source;
        Section(detail,ref y,"기본");
        foreach(var path in new[]{"foodName","icon","kind","style","onHold","startsUnlocked"}) y=FieldRow(detail,y,d,path,redraw:path is "kind" or "style");
        y=FieldRow(detail,y,d,"description",lines:3);
        Section(detail,ref y,"회복·가격");
        y=FieldRow(detail,y,d,"healRatio");
        var rules=RestaurantData.Rules;
        y=FieldRow(detail,y,d,"price",note:rules!=null ? "지금 가격 "+rules.PriceOf(food)+" G" : null);
        Section(detail,ref y,"버프");
        var effects=food.buffEffects ?? new List<ItemEffect>();
        if(effects.Count==0) y=Note(detail,y,food.kind==FoodKind.Fixed ? "버프 없는 요리입니다. 먹어도 지금 버프를 지우지 않습니다." : "버프가 없습니다. 먹어도 지금 버프를 지우지 않습니다.");
        for(int n=0;n<effects.Count;n++) y=EffectCard(detail,y,d,food,"buffEffects",()=>food.buffEffects,n,FoodHiddenField,FoodBuffType);
        WorkshopUI.Button(detail,"+ 효과 추가",2,y,100,18,()=>Safe(()=>OpenEffectTypes(d,food,"buffEffects",FoodBuffType)),false,"효과 추가");
        y+=24;
        Section(detail,ref y,"태그");
        y=FieldRow(detail,y,d,"tag");
        y=FieldRow(detail,y,d,"tagBonus");
        Section(detail,ref y,"특산 연결");
        y=FieldRow(detail,y,d,"linkedRecipe",refFilter:e=>e.source is FoodSO f && f!=food && f.kind==FoodKind.Normal);
        y=FieldRow(detail,y,d,"ingredient");
        Section(detail,ref y,"대사");
        y=FieldRow(detail,y,d,"hintDialogue");
        y=FieldRow(detail,y,d,"unlockDialogue");
        return y;
    }

    // 미리보기 열: 요리는 게임 메뉴 카드와 같은 문구(RestaurantText), 재료는 매입가, 그 밖은 보기 안내.
    private void RestaurantAside(RectTransform aside,Group g)
    {
        WorkshopUI.Label(aside,"미리보기",4,2,150,16,10);
        string body=restaurant.views[restaurant.view].note;
        var rules=RestaurantData.Rules;
        if(g.entry.source is FoodSO food)
            body=food.DisplayName+(rules!=null ? " · "+rules.PriceOf(food)+" G" : "")+"\n"+RestaurantText.Describe(food);
        else if(g.entry.source is SpecialIngredientSO ingredient)
            body=ingredient.DisplayName+"\n"+RestaurantData.SellPrice(ingredient)+" G에 팝니다\n쓰는 특산 요리: "+
                string.Join(", ",RestaurantData.Foods().Where(f=>f.ingredient==ingredient).Select(f=>f.DisplayName+(f.onHold ? "(보류)" : "")));
        var label=WorkshopUI.Label(aside,body,4,22,150,122,8);
        label.name="미리보기 본문"; label.richText=false;
        label.textWrappingMode=TextWrappingModes.Normal; label.overflowMode=TextOverflowModes.Truncate; label.alignment=TextAlignmentOptions.TopLeft;
    }
}
#endif
