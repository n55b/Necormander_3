using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>메뉴 카드·레시피북·제작실 미리보기가 함께 쓰는 요리 문구.</summary>
public static class RestaurantText
{
    public static string StyleLabel(FoodStyle s) => s switch { FoodStyle.Western => "서양", FoodStyle.Eastern => "동양", FoodStyle.Grill => "구이", _ => "" };
    public static string TagLabel(BuildTag t) => t switch
    {
        BuildTag.Crit => "치명", BuildTag.Defense => "방어", BuildTag.Evasion => "회피", BuildTag.Mobility => "기동",
        BuildTag.Status => "상태이상", BuildTag.Minion => "소환수", BuildTag.Explore => "탐험", _ => ""
    };

    /// <summary>버프 효과 한 줄씩. scale은 연구 ★ 배율(★1 = 1).</summary>
    public static IEnumerable<string> BuffLines(FoodSO food, float scale = 1f)
    {
        if (food == null || food.buffEffects == null) yield break;
        foreach (var e in food.buffEffects)
        {
            if (e == null) continue;
            if (e is ItemStatEffect s)
            {
                float amount = s.value * scale * (s.ScalesToPercent ? 100f : 1f);
                yield return $"{s.StatTitle} {amount:+0.##;-0.##;0}{(s.ShowsPercentSign ? "%" : "")}";
            }
            else if (e is ItemRoomEntryShieldEffect sh) yield return $"방 입장 보호막 {sh.amount * scale:0.##}";
            else
            {
                string line = e.Describe(1);
                if (!string.IsNullOrWhiteSpace(line)) yield return line;
            }
        }
    }

    /// <summary>메뉴 카드 본문: 설명 · 회복 · 버프(다음 식사 전까지) · 태그 · (발견한) 선호 소환수.</summary>
    public static string Describe(FoodSO food, int stars = 1, System.Func<MainMinionDataSO, bool> discovered = null)
    {
        if (food == null) return "";
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(food.description)) sb.Append(food.description).Append('\n');
        sb.Append($"회복 {food.healRatio * 100f:0}%").Append('\n');
        var kitchen = RestaurantData.Kitchen;
        float scale = kitchen != null ? kitchen.BuffScale(stars) : 1f;
        bool any = false;
        foreach (var line in BuffLines(food, scale)) { sb.Append(line).Append('\n'); any = true; }
        if (any) sb.Append("(다음 식사 전까지)").Append('\n');
        else sb.Append("버프 없음 · 지금 버프 유지").Append('\n');
        if (food.tagBonus > 0 && food.tag != BuildTag.None) sb.Append($"{TagLabel(food.tag)} 태그 +{food.tagBonus}").Append('\n');
        if (stars > 1) sb.Append(new string('★', stars)).Append('\n');
        var liked = new List<string>();
        foreach (var p in RestaurantData.PreferencesFor(food))
            liked.Add(discovered == null || discovered(p.minion) ? p.minion.minionName : "?");
        if (liked.Count > 0) sb.Append("좋아함: " + string.Join(", ", liked)).Append('\n');
        return sb.ToString().TrimEnd();
    }
}
