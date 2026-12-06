#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Entry = ProjectParameterBindings.Entry;

// 소환수 화면의 수명 주기(D11·D12)와 시험 짝: [새 소환수](고른 소환수 바탕)·삭제·복원·파일까지 지우기, [시험 짝] 창(F6의 두 칸).
// 새 소환수는 CATALOG/VARIANTS/<id>(autoJoin:false → 성장 목록에만 가입), 세이브 키 content_<id>다. 몸·연출·스킬은 바탕을 쓰고 진화 형태는 비우고 시작한다
// (진화 전이 둘이면 InventoryManager.FamilyRoot가 첫 진화 전만 본다). '마을·보상에 나옴'을 끄면 진화로만 얻는 형태(isEvolvedForm)라 어디에도 나오지 않는다.
// 삭제는 removed.json이다. 성장 목록에서 빠지고 세이브 해석은 GrowthRegistrySO.retired가 맡는다. 다른 소환수의 진화 형태가 가리키면 막는다.
public sealed partial class RoomWorkshopWindow
{
    private bool creatingMinion, newMinionShown; private string newMinionTitle=""; private Entry newMinionSource;   // 생성 창

    // 바탕 = 고른 소환수. 저장된 값을 복사하므로 미저장이면 막는다.
    private void BeginNewMinion()
    {
        var d=minionDraft;
        if(d==null) return;
        if(d.Dirty) throw new InvalidOperationException("변경값을 저장한 뒤 새 소환수를 만드세요");
        newMinionSource=d.entry; newMinionShown=false; newMinionTitle="새 소환수";
        if(minionTable){ minionTable=false; minionRows=null; }
        creatingMinion=true; minionBlockers=null; pendingMinionPurge=null; standbyBulk=null;
        Draw(page);
    }
    // 생성 창(상세 열 자리, 몬스터 생성 창과 같은 틀): 이름 · (바탕이 기본형) 마을·보상 토글 · 결과 문장 · [만들기][취소].
    private void DrawMinionCreate()
    {
        var box=WorkshopUI.Frame(content,"Minion create",DetailX,BodyY,DetailW,DetailH).rectTransform;
        WorkshopUI.Label(box,"새 소환수 · 바탕 "+MonsterName(newMinionSource),8,6,DetailW-16,16,12).overflowMode=TMPro.TextOverflowModes.Truncate;
        WorkshopUI.Label(box,"이름",8,30,70,20,10);
        Input(box,"새 소환수 이름",newMinionTitle,82,30,DetailW-90,20).onValueChanged.AddListener(v=>newMinionTitle=v);
        int y=56;
        bool basic=!Main(newMinionSource).isEvolvedForm;
        if(basic)
        {
            WorkshopUI.Label(box,"마을·보상",8,y,70,20,10);
            WorkshopUI.Toggle(box,"마을·보상에 나옴",82,y,90,()=>newMinionShown,on=>{ newMinionShown=on; Draw(page); });
            y+=26;
        }
        y=Note(box,y+2,basic && newMinionShown ? "켜짐: 보상 카드에 나옵니다. 마을 소환수 선택은 기본형 앞 "+RewardSelectionUI.CardCount+"개만 보입니다." :
            "진화로만 얻는 형태로 만듭니다. 다른 소환수의 진화 형태에 넣거나 '진화로만 얻음'을 끄면 나옵니다.");
        Note(box,y+2,"몸·연출·스킬은 바탕을 씁니다(새 몸은 Unity). 진화 형태는 비우고 시작합니다. 세이브 키는 content_<id>라 이름을 바꿔도 세이브가 깨지지 않습니다.");
        WorkshopUI.Button(box,"만들기",8,DetailH-30,80,22,()=>Safe(CreateMinion),true,"소환수 만들기");
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ creatingMinion=false; Draw(page); },false,"새 소환수 취소");
    }
    private void CreateMinion()
    {
        var source=newMinionSource;
        if(DraftStore.Find(source.Document)?.Dirty==true) throw new InvalidOperationException("변경값을 저장한 뒤 새 소환수를 만드세요");
        // null 값은 넣지 않는다(JSON null이 저장되면 빌드 검증이 깨진다). 켜짐은 바탕 값을 물려받는다: 토글은 바탕이 기본형일 때만 보이고,
        // 바탕 문서의 isEvolvedForm 키(있으면 "False")는 Create가 복사한다.
        bool shown=newMinionShown && !Main(source).isEvolvedForm;
        var values=new JObject{["evolutions"]=""};
        if(!shown) values["isEvolvedForm"]="True";
        string id=ProjectContentVariants.Create(source,newMinionTitle,values:values);
        creatingMinion=false; minionFilter="전체"; minionSearch="";
        OpenMinions(ProjectContentVariants.Folder+"/"+id);
        Say("새 소환수 "+newMinionTitle.Trim()+" · 세이브 키 content_"+id+" · "+(shown ? "보상 카드에 나옵니다" : "진화로만 얻습니다(진화 전 없음)"));
    }
    // 아이템 DeleteItem과 같은 흐름: 다른 소환수의 진화 형태가 가리키면 설명 칸 자리에 보이고, 없으면 removed.json(Ctrl+Z로 되돌림).
    // 삭제 표시는 기본 탭 맨 위에 보이고(RemovedBlock), 스킬 탭의 Ctrl+Z는 스킬 문서라 기본 탭으로 옮긴다.
    private void DeleteMinion(DraftStore.Draft d)
    {
        minionTab=0;
        var rows=ProjectStructure.References(d.entry.source,EnsureCatalog()).Select(r=>(r.owner+" · "+r.label,r.document,r.path)).ToArray();
        if(rows.Length>0)
        {
            minionBlockers=("삭제할 수 없습니다 · 이 소환수를 진화 형태로 쓰는 곳",rows);
            Draw(page); Say("삭제할 수 없습니다 · 이 소환수를 진화 형태로 쓰는 소환수에서 먼저 빼세요."); return;
        }
        minionBlockers=null;
        DraftStore.Edit(d,(f,_)=>f[ProjectStructure.RemovedFile]=ProjectContentStore.Json(new JObject{["removed"]=true}));
        Draw(page);
        Say("삭제 표시 · 저장하면 마을·보상·진화 목록에서 빠집니다. 이 소환수를 든 세이브는 그대로 불러옵니다(Ctrl+Z로 되돌림).");
    }
    // RemovedBlock의 소환수 문장: 무엇에서 빠지는지, 진화 전이 이것뿐인 진화형 수, 남은 세이브의 계열 판정.
    private string MinionRemovedText(MainMinionDataSO m)
    {
        var forms=(m.evolutions ?? Array.Empty<MainMinionDataSO>()).Where(c=>c!=null && c!=m).Distinct().ToArray();
        int orphans=forms.Count(c=>!Minions().Any(p=>p.source!=m && !Removed(p) && Main(p).evolutions?.Contains(c)==true));
        return "마을·보상·진화 목록에서 빠졌습니다. 이 소환수를 든 세이브는 그대로 불러옵니다."+
            (orphans>0 ? " 진화형 "+orphans+"개를 얻을 수 없게 됩니다." : "")+(forms.Length>0 ? " 남은 세이브에서는 이 계열 판정이 풀립니다." : "")+" "+UnlinkedNote;
    }
    // 두 번 누르기. 지운 뒤 초안과 최근 작업 줄을 버리고(SO가 사라졌다) 카탈로그를 다시 만든다(스킬 PurgeSkill과 같다).
    private void PurgeMinion(DraftStore.Draft d)
    {
        string title=d.Title ?? d.entry.Title;
        if(pendingMinionPurge!=d.entry.Document){ pendingMinionPurge=d.entry.Document; Draw(page); Say("한 번 더 누르면 "+title+" 폴더를 지웁니다. 되돌릴 수 없습니다."); return; }
        ProjectContentVariants.Purge(d.entry);
        DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
        minionDraft=null; skillDraft=null; pendingMinionPurge=null; minionFilter="전체";
        OpenMinions(null);
        Say("파일까지 지웠습니다 · "+title);
    }
    // 자동 짝: 바인딩된 성장 목록(삭제 표시는 빠짐)의 기본형 중 같은 계열이 아닌 첫 소환수. 계열 판정은 런타임 InventoryManager.IsSameFamily 그대로다.
    private Entry MinionPartner(Entry e)
    {
        var partner=ItemGrowth?.minionDatas.OfType<MainMinionDataSO>().FirstOrDefault(c=>c!=null && !c.isEvolvedForm && !InventoryManager.IsSameFamily(c,Main(e)));
        return partner==null ? null : EnsureCatalog().FirstOrDefault(x=>x.source==partner);
    }

    // 시험 짝: F6이 장착하는 두 칸(WorkshopTrial.Pair). 칸 1 기본 = 고른 소환수, 칸 2 기본 = 자동 짝, 칸 2 "" = 비움.
    private bool trialPairOpen;
    private Entry TrialMinion(string id)=>string.IsNullOrEmpty(id) ? null : Minions().FirstOrDefault(e=>e.id==id && !Removed(e));
    private Entry TrialFirst()=>TrialMinion(WorkshopTrial.Pair[0]) ?? minionDraft?.entry;
    private Entry TrialSecond(Entry first)=>WorkshopTrial.Pair[1] switch { null=>first==null ? null : MinionPartner(first), ""=>null, var id=>TrialMinion(id) };
    private static bool SameFamily(Entry a,Entry b)=>a!=null && b!=null && InventoryManager.IsSameFamily(Main(a),Main(b));
    // [시험 짝] 창(행동 줄 위 224×70): 안내 y4 · 칸 1 y22 · 칸 2 y44. 선택기 id "시험 짝/1"·"시험 짝/2"(선택지 id = 선택기 id + "/" + 라벨).
    // 칸 1 선택지 0 = 고른 소환수, 칸 2 선택지 0 = 자동 짝·1 = 비움, 그 뒤는 소환수 이름 순. 다른 칸과 같은 계열은 고를 수 없다(런타임 장착 규칙).
    private void DrawTrialPair()
    {
        WorkshopUI.Blocker(content,UnityEngine.Color.clear,()=>{trialPairOpen=false;Draw(page);});
        var box=WorkshopUI.Frame(content,"Trial pair",276,ActionsY-74,224,70).rectTransform;
        WorkshopUI.Label(box,"시험 소환수 · 칸 1이 처음 활성입니다",6,4,212,14,8);
        var list=Minions().Where(e=>!Removed(e)).OrderBy(MonsterName,StringComparer.Ordinal).ThenBy(e=>e.id,StringComparer.Ordinal).ToArray();
        var first=TrialFirst(); var second=TrialSecond(first);
        string Name(Entry e)=>e==null ? "없음" : MonsterName(e);
        int Index(string id,int head)=>Array.FindIndex(list,e=>e.id==id) is int i && i>=0 ? i+head : 0;
        WorkshopUI.Label(box,"칸 1",6,22,28,20,8);
        WorkshopUI.Picker(box,content,"시험 짝/1",36,22,182,new[]{"고른 소환수 · "+Name(minionDraft?.entry)}.Concat(list.Select(MonsterName)).ToArray(),
            ()=>WorkshopTrial.Pair[0]==null ? 0 : Index(WorkshopTrial.Pair[0],1),
            i=>{ WorkshopTrial.Pair[0]=i==0 ? null : list[i-1].id; Draw(page); },
            i=>i>0 && !string.IsNullOrEmpty(WorkshopTrial.Pair[1]) && SameFamily(list[i-1],second) ? "칸 2와 같은 계열입니다" : null);
        WorkshopUI.Label(box,"칸 2",6,44,28,20,8);
        WorkshopUI.Picker(box,content,"시험 짝/2",36,44,182,new[]{"자동 짝 · "+Name(first==null ? null : MinionPartner(first)),"비움"}.Concat(list.Select(MonsterName)).ToArray(),
            ()=>WorkshopTrial.Pair[1]==null ? 0 : WorkshopTrial.Pair[1].Length==0 ? 1 : Index(WorkshopTrial.Pair[1],2),
            i=>{ WorkshopTrial.Pair[1]=i==0 ? null : i==1 ? "" : list[i-2].id; Draw(page); },
            i=>i>1 && SameFamily(list[i-2],first) ? "칸 1과 같은 계열입니다" : null);
    }
}
#endif
