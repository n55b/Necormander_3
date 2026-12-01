#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 소환수 화면의 스킬 탭과 스킬 보기(보기 [소환수 | 스킬]의 둘째). 스킬 문서는 BALANCE/SKILLS/<guid>, 새 콘텐츠는 CATALOG/VARIANTS/<id>다.
// 스킬 탭에서는 소환수 초안이 live라 스킬 초안을 live로 만들지 않는다. 값은 d.Value로 읽고, 저장하면 살아 있는 스킬에 들어간다.
// 스킬 보기는 고른 스킬 초안이 live다. 두 곳 모두 Ctrl+S·Ctrl+Z·[변경 취소]가 스킬 초안을 고친다(MinionDraft).
// 스킬은 세이브되지 않는다. 여러 소환수가 같은 스킬을 쓰면 고칠 때 모두 바뀐다(공유 표시).
public sealed partial class RoomWorkshopWindow
{
    private static readonly string[] SkillBasics={"skillName","description","icon","cooldownTime"};   // 스킬 상세 맨 위 '기본' 묶음

    private Entry[] SkillRows()
    {
        string q=minionSearch.Trim();
        bool Match(Entry e)=>q.Length==0 || new[]{ContentTitle(e),e.Title,e.source.name}.Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        bool Pass(Entry e)=>minionFilter=="삭제됨" ? Removed(e) : !Removed(e) && minionFilter switch
        {
            "안 씀"=>SkillUsers(e.source).Length==0, "공유"=>SkillUsers(e.source).Length>1, _=>true,
        };
        return Skills().Where(e=>Match(e) && Pass(e)).OrderBy(ContentTitle,StringComparer.Ordinal).ThenBy(e=>e.id,StringComparer.Ordinal).ToArray();
    }
    // 목록 요약 한 가지: 안 씀 > 공유n(쓰는 소환수 수) > 새(새 콘텐츠) > n곳.
    private string SkillSummary(Entry e)
    {
        int users=SkillUsers(e.source).Length;
        return users==0 ? "안 씀" : users>1 ? "공유"+users : IsItemVariant(e) ? "새" : users+"곳";
    }
    private void SelectSkill(Entry e)
    {
        skillDraft=DraftStore.Open(e); DraftStore.Live(skillDraft);
        OpenedMinionRow(e);
    }
    // 이 스킬을 쓰는 소환수(원본+새 콘텐츠, 살아 있는 SO). 스킬을 가리키는 칸은 소환수의 minionSkill뿐이다.
    private Entry[] SkillUsers(ScriptableObject skill)=>Minions().Where(e=>Main(e).minionSkill==skill).ToArray();
    private Entry SkillEntryOf(MainMinionDataSO m)=>m!=null && m.minionSkill!=null ? EnsureCatalog().FirstOrDefault(e=>e.source==m.minionSkill) : null;
    // 고른 소환수의 지금 스킬(소환수 초안은 live라 미저장 선택도 반영). 비었거나 카탈로그 밖이면 null.
    private Entry SkillEntry()=>SkillEntryOf(minionDraft?.entry.source as MainMinionDataSO);
    // 그 스킬의 초안. 스킬이 바뀔 때만 DraftStore.Open(깨끗하면 디스크를 다시 읽음)을 부른다. 소환수 보기에서만 부른다.
    private DraftStore.Draft OpenSkill()
    {
        var e=SkillEntry();
        return skillDraft=e==null ? null : skillDraft!=null && skillDraft.entry.source==e.source ? skillDraft : DraftStore.Open(e);
    }

    // 스킬 탭: 고른 소환수의 스킬을 스킬 보기와 같은 몸체로 그린다.
    private int DrawMinionSkill(RectTransform detail)=>skillDraft==null ? Note(detail,2,"우클릭 스킬이 없습니다 · 기본 탭의 우클릭 스킬 줄에서 고르세요")+4 :
        DrawSkillBody(detail,skillDraft,true);
    // 스킬 상세(스킬 탭·스킬 보기 공통): 스킬 이름(새 콘텐츠는 이름 칸) · 종류와 쓰는 소환수 · 기본 묶음 · Header 묶음별 칸 · 코드 경로.
    // 판정 프리팹·박스 크기·소리는 Fields에 없다(Unity 인스펙터). 다음 y를 돌려준다.
    private int DrawSkillBody(RectTransform detail,DraftStore.Draft d,bool forMinion)
    {
        var e=d.entry; int y=2;
        Section(detail,ref y,ContentTitle(e));
        if(IsItemVariant(e)) y=TitleRow(detail,y,d,null,"이름 · 제작실 목록에 보이는 이름입니다. 게임에 보이는 이름은 skillName 칸이고, 스킬은 세이브되지 않습니다.");
        var users=SkillUsers(e.source);
        string kind=Regex.Replace(e.source.GetType().Name,"^Minion|SkillSO$","");   // MinionActionSkillSO → Action
        y=Note(detail,y,"종류 "+kind+" · "+(users.Length>1 ? "이 스킬을 "+users.Length+"곳이 함께 씁니다: "+string.Join(", ",MonsterLabels(users))+" · 고치면 모두 바뀝니다." :
            users.Length==0 ? "쓰는 소환수가 없습니다 · 소환수 기본 탭의 우클릭 스킬 줄에서 고르세요." : forMinion ? "이 소환수만 씁니다." : MonsterLabels(users)[0]+"만 씁니다."));
        Section(detail,ref y,"기본");
        foreach(string path in SkillBasics.Where(d.byPath.ContainsKey)) y=FieldRow(detail,y,d,path,lines:path=="description" ? 2 : 1);
        string group=null; bool first=true;
        foreach(var f in d.fields.Where(f=>!f.readOnly && Array.IndexOf(SkillBasics,f.path)<0).ToArray())
        {
            if(first || f.group!=group){ Section(detail,ref y,f.group ?? "스킬"); group=f.group; first=false; }
            y=FieldRow(detail,y,d,f.path);
        }
        return Note(detail,y+4,"문서 "+e.Document+" · "+Basis(d)+"\n게임 이름은 skillName 칸 · 판정 프리팹·박스 크기(hitBoxSize)·소리는 Unity 인스펙터")+4;
    }
    // 스킬 보기의 미리보기 열(158×148): "쓰는 소환수" y2 · 소환수마다 버튼(id "쓰는 소환수/<문서>", 누르면 그 소환수의 스킬 탭) 최대 6개.
    private void DrawSkillAside(DraftStore.Draft d)
    {
        var aside=Aside();
        WorkshopUI.Label(aside,"쓰는 소환수",4,2,150,16,10);
        var users=SkillUsers(d.entry.source); var labels=MonsterLabels(users);
        if(users.Length==0)
        {
            var none=WorkshopUI.Label(aside,"없음 · 소환수 기본 탭의 우클릭 스킬 줄에서 고릅니다",4,22,150,40,8);
            none.textWrappingMode=TextWrappingModes.Normal; none.overflowMode=TextOverflowModes.Truncate; none.alignment=TextAlignmentOptions.TopLeft;
        }
        for(int k=0;k<Math.Min(6,users.Length);k++)
        {
            var user=users[k];
            WorkshopTip.Clipped(WorkshopUI.Button(aside,labels[k],4,22+k*18,150,16,()=>Safe(()=>{ minionTab=Array.IndexOf(MinionTabs,"스킬"); OpenMinions(user.Document); }),
                false,"쓰는 소환수/"+user.Document));
        }
        if(users.Length>6) WorkshopUI.Label(aside,"외 "+(users.Length-6)+"곳",4,130,150,14,8);
    }
}
#endif
