#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 몬스터 화면의 수명 주기(D6·D11): 새로 만들기·복제·삭제·복원·파일까지 지우기. 세 보기(적·군집·패턴)가 같은 함수를 쓰고 대상은 보기에서 고른 항목이다.
// 새 콘텐츠는 CATALOG/VARIANTS/<id>(autoJoin:false, 만들 때의 등급·가입만 더함), 삭제는 removed.json이다. 적·군집·패턴은 세이브되지 않아 삭제 표시는 목록에서만 뺀다.
// 적은 복제로만 만든다(몸·패턴은 바탕). 방은 프리팹이라 새 몬스터는 방에 직접 놓을 수 없고 군집·엘리트 후보·층 보스로만 나온다.
public sealed partial class RoomWorkshopWindow
{
    private (string head,(string caption,string document,string path)[] rows)? monsterBlockers;   // 삭제를 막은 곳(설명 칸 자리, DrawBlockers)
    private bool creatingMonster, newMonsterBlank, newMonsterElite, newMonsterJoin; private string newMonsterTitle=""; private Entry newMonsterSource;   // 생성 창
    private string pendingMonsterPurge;                            // 파일까지 지우기: 첫 클릭에 문서를 기억하고 두 번째에 지운다

    // 삭제 표시한 문서의 상세 맨 위: 무엇에서 빠졌는지와 (새 콘텐츠면) 파일까지 지우기. 삭제 표시가 아니면 y 그대로. 소환수 화면(소환수 기본 탭·스킬 보기)도 쓴다.
    private int RemovedBlock(RectTransform detail,int y,DraftStore.Draft d)
    {
        if(!ProjectStructure.IsRemoved(d.files)) return y;
        var source=d.entry.source; bool variant=IsItemVariant(d.entry);   // 새 콘텐츠는 방 프리팹·분열 프리팹에 놓일 수 없다
        string what=source is EnemyClusterSO ? "군집 후보(일반 방 웨이브의 무작위 목록)에서 빠졌습니다."+(variant ? "" : " 방 편집 전투 설정에서는 계속 고를 수 있습니다.") :
            source is AIPatternSO ? "적의 AI 패턴 선택지에서 빠졌습니다(게임 동작은 그대로입니다)." :
            source is MinionSkillSO ? "소환수의 우클릭 스킬 선택지에서 빠졌습니다(게임 동작은 그대로입니다)." :
            source is MainMinionDataSO minion ? MinionRemovedText(minion) :
            source is EquipmentSO ? "강화 트리·장비 목록에서 빠졌습니다. 이 장비를 든 세이브는 그대로 불러오고 그 장비의 강화 선택지로 계속 강화합니다." :
            source is EntitySoundProfile ? "소환수 선택지와 이 목록에서 빠졌습니다." :
            "몬스터 등록부(엘리트 후보 포함)에서 빠졌습니다."+(variant ? "" : " 방 프리팹에 직접 놓은 이 적과 분열로 나오는 이 적은 계속 나옵니다.");
        y=Note(detail,y,"삭제됨 · "+what+" 되돌리려면 아래 [복원]을 누르세요.");
        if(!variant) return y+4;
        if(source is MinionSkillSO) return PurgeRow(detail,y,d,pendingMinionPurge==d.entry.Document,"스킬 영구 삭제",()=>PurgeSkill(d),"지우면 되돌릴 수 없습니다.")+4;
        if(source is MainMinionDataSO) return PurgeRow(detail,y,d,pendingMinionPurge==d.entry.Document,"소환수 영구 삭제",()=>PurgeMinion(d),"지우면 되돌릴 수 없습니다.")+4;
        if(source is EquipmentSO) return PurgeRow(detail,y,d,pendingEquipPurge==d.entry.Document,"장비 영구 삭제",()=>PurgeEquipment(d),"지우면 되돌릴 수 없습니다.")+4;
        if(source is EntitySoundProfile) return PurgeRow(detail,y,d,pendingProfilePurge==d.entry.Document,"프로필 영구 삭제",()=>PurgeProfile(d),"지우면 되돌릴 수 없습니다.")+4;
        string id=(source is EnemyClusterSO ? "군집" : source is AIPatternSO ? "패턴" : "몬스터")+" 영구 삭제";
        return PurgeRow(detail,y,d,pendingMonsterPurge==d.entry.Document,id,()=>PurgeMonster(d),"지우면 되돌릴 수 없습니다.")+4;
    }
    // 바탕 = 고른 항목. 적은 복제로만(새 적도 바탕의 프리팹·패턴), 군집은 [복제|빈 군집], 패턴은 복제만. 바탕의 값을 복사하므로 미저장이면 막는다.
    private void BeginNewMonster(bool duplicate)
    {
        var d=MonsterViewDraft;
        if(d==null) return;
        if(d.entry.source is EnemyMinionDataSO{isPhaseVariant:true}) throw new InvalidOperationException("2페이즈 데이터는 복제하지 않습니다 · 바탕이 될 적을 고르세요");
        if(d.Dirty && (duplicate || monsterView!=1)) throw new InvalidOperationException("변경값을 저장한 뒤 복제하세요");
        newMonsterSource=d.entry; newMonsterBlank=monsterView==1 && !duplicate; newMonsterJoin=false;
        newMonsterElite=(d.entry.source as EnemyMinionDataSO)?.tier==EnemyTier.Elite;
        newMonsterTitle=duplicate ? ContentTitle(d.entry)+" (사본)" : monsterView==1 ? "새 군집" : "새 몬스터";
        if(monsterTable){ monsterTable=false; monsterRows=null; }
        creatingMonster=true; monsterBlockers=null; pendingMonsterPurge=null;
        Draw(page);
    }
    // 생성 창(상세 열 자리): 이름 · (적) 등급과 만들 때 엘리트 후보 · (군집) 시작과 만들 때 등장 · 결과 문장 · [만들기][취소].
    private void DrawMonsterCreate()
    {
        string view=MonsterViews[monsterView];
        var box=WorkshopUI.Frame(content,monsterView==1 ? "Cluster create" : monsterView==2 ? "Pattern create" : "Monster create",DetailX,BodyY,DetailW,DetailH).rectTransform;
        // 바탕 이름이 길면(패턴·64자 이름) 끝을 자른다
        WorkshopUI.Label(box,(monsterView==0 ? "새 몬스터" : "새 "+view)+" · 바탕 "+ContentTitle(newMonsterSource),8,6,DetailW-16,16,12).overflowMode=TMPro.TextOverflowModes.Truncate;
        WorkshopUI.Label(box,"이름",8,30,70,20,10);
        Input(box,"새 "+view+" 이름",newMonsterTitle,82,30,DetailW-90,20).onValueChanged.AddListener(v=>newMonsterTitle=v);
        int y=56;
        var lines=new List<string>();
        if(newMonsterSource.source is EnemyMinionDataSO m)
        {
            WorkshopUI.Label(box,"등급",8,y,70,20,10);
            if(m.tier==EnemyTier.Boss) WorkshopUI.Label(box,"보스 · 바탕과 같음",82,y,160,20,8);
            else WorkshopUI.Choice(box,"새 등급",82,y,160,20,new[]{"일반","엘리트"},()=>newMonsterElite ? 1 : 0,i=>{ newMonsterElite=i==1; Draw(page); });
            y+=26;
            if(newMonsterElite)
            {
                WorkshopUI.Label(box,"엘리트 후보",8,y,70,20,10);
                WorkshopUI.Toggle(box,"만들 때 엘리트 후보",82,y,90,()=>newMonsterJoin,on=>{ newMonsterJoin=on; Draw(page); });
                y+=26;
            }
            lines.Add("새 몬스터는 방에 직접 놓을 수 없습니다(방은 프리팹이라 적 프리팹만 놓입니다). 군집·엘리트 후보·층 보스로만 나옵니다.");
            lines.Add(m.tier==EnemyTier.Boss ? "만든 뒤 등장 탭에서 층 보스로 지정하세요." :
                !newMonsterElite ? "만든 뒤 등장 탭의 [군집에 넣기]로 일반 방 웨이브에 넣으세요." :
                newMonsterJoin ? "켜짐: 엘리트 후보로 만들어 엘리트 방에 나옵니다." : "꺼짐: 엘리트 방에 나오지 않는 초안으로 만듭니다. 나중에 등장 탭에서 후보로 두세요.");
            lines.Add("몸(프리팹)과 AI 패턴은 바탕을 물려받습니다. 세이브와 무관합니다(적은 저장되지 않습니다).");
        }
        else if(monsterView==1)
        {
            WorkshopUI.Label(box,"시작",8,y,70,20,10);
            WorkshopUI.Choice(box,"시작",82,y,160,20,new[]{"복제","빈 군집"},()=>newMonsterBlank ? 1 : 0,i=>{ newMonsterBlank=i==1; Draw(page); });
            WorkshopUI.Label(box,"만들 때 등장",8,y+26,70,20,10);
            WorkshopUI.Toggle(box,"만들 때 등장",82,y+26,90,()=>newMonsterJoin,on=>{ newMonsterJoin=on; Draw(page); });
            y+=52;
            lines.Add(newMonsterBlank ? "빈 군집: 적 없이 시작합니다. 만든 뒤 [+ 적 추가]로 채우세요." : "복제: "+ContentTitle(newMonsterSource)+"의 구성과 마릿수를 물려받습니다(저장된 값).");
            lines.Add(newMonsterJoin ? "켜짐: 군집 후보가 되어 일반 방 웨이브에 바로 나옵니다." : "꺼짐: 군집 후보가 아닌 초안으로 만듭니다. 나중에 군집 후보를 켜세요.");
            lines.Add("새 군집은 방 편집 전투 설정의 고정 웨이브로 고를 수 없습니다(방은 프리팹이라 원본 군집만 놓입니다).");
        }
        else
        {
            lines.Add("복제: "+ContentTitle(newMonsterSource)+"의 값을 물려받습니다(저장된 값). AI 동작(코드)은 바탕과 같고, 새 AI 종류는 Unity에서 만듭니다.");
            lines.Add("새 패턴은 아무 적도 쓰지 않습니다. 만든 뒤 적의 능력치 탭 AI 패턴 줄에서 고르세요.");
        }
        foreach(string line in lines) y=Note(box,y+2,line);
        WorkshopUI.Button(box,"만들기",8,DetailH-30,80,22,()=>Safe(CreateMonster),true,"만들기");
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ creatingMonster=false; Draw(page); },false,"새 "+view+" 취소");
    }
    private void CreateMonster()
    {
        var source=newMonsterSource;
        if(!newMonsterBlank && DraftStore.Find(source.Document)?.Dirty==true) throw new InvalidOperationException("변경값을 저장한 뒤 복제하세요");
        JObject values=null; (ScriptableObject,string)[] join=null; string result;
        if(source.source is EnemyMinionDataSO m)
        {
            if(m.tier!=EnemyTier.Boss && (m.tier==EnemyTier.Elite)!=newMonsterElite) values=new JObject{["tier"]=newMonsterElite ? nameof(EnemyTier.Elite) : nameof(EnemyTier.Normal)};
            if(newMonsterElite && newMonsterJoin) join=new[]{((ScriptableObject)(MonsterRegistry ?? throw new InvalidOperationException("몬스터 등록부를 찾을 수 없습니다.")),"eliteMinionData")};
            result=m.tier==EnemyTier.Boss ? "등장 탭에서 층 보스로 지정하세요" : !newMonsterElite ? "등장 탭의 [군집에 넣기]로 웨이브에 넣으세요" : newMonsterJoin ? "엘리트 후보입니다" : "엘리트 후보 꺼짐(초안)";
        }
        else if(source.source is EnemyClusterSO)
        {
            if(newMonsterJoin) join=new[]{((ScriptableObject)(ClusterRegistry ?? throw new InvalidOperationException("군집 등록부를 찾을 수 없습니다.")),"enemyClusters")};
            result=newMonsterJoin ? "군집 후보입니다" : "군집 후보 꺼짐(초안)";
        }
        else result="아무 적도 쓰지 않습니다 · 적의 능력치 탭 AI 패턴 줄에서 고르세요";
        string id=ProjectContentVariants.Create(source,newMonsterTitle,newMonsterBlank,join:join,values:values);
        monsterFilter="전체"; monsterSearch="";
        OpenMonsters(ProjectContentVariants.Folder+"/"+id);
        Say("DATA에 만들었습니다 · "+newMonsterTitle.Trim()+" · "+result);
    }
    // 아이템 DeleteItem과 같은 흐름: 막는 곳이 있으면 설명 칸 자리에 보이고, 없으면 removed.json(저장하면 모든 목록에서 빠짐, Ctrl+Z로 되돌림).
    // 막는 곳: DATA로 묶인 참조(군집 행·층 보스·패턴의 2페이즈 칸·적의 AI 패턴), 2페이즈 데이터(늘), 군집의 층 조절표 지정 목록·방 고정 웨이브(버튼 없이, Unity가 정함).
    private void DeleteMonster(DraftStore.Draft d)
    {
        var source=d.entry.source;
        if(monsterView==0 && OnPatternTab) monsterTab=0;   // AI 탭의 Ctrl+Z는 패턴 문서라 적 문서를 보이는 탭으로
        if(source is EnemyMinionDataSO{isPhaseVariant:true} phase)
        {   // 프리팹·패턴이 직접 쓰므로 늘 막는다. 쓰는 곳은 등장 탭과 같은 목록(글)이다.
            monsterBlockers=("삭제할 수 없습니다 · 2페이즈 데이터",MonsterUses(phase).phaseOf.Select(p=>(p,(string)null,(string)null)).ToArray());
            Draw(page); Say("2페이즈 데이터는 삭제하지 않습니다(프리팹·패턴이 직접 씁니다)."); return;
        }
        var rows=ProjectStructure.References(source,EnsureCatalog()).Select(r=>(r.owner+" · "+r.label,r.document,r.path)).ToList();
        if(source is EnemyClusterSO c)
        {
            rows.AddRange(ClusterFloors(c).Select(n=>("Unity MapGenerationData 층 조절표 "+n+"층",(string)null,(string)null)));
            if(FixedWaves(c) is {Length:>0} rooms) rows.Add(("방 "+rooms.Length+"곳: "+string.Join(", ",rooms)+" · 방 편집 > 전투 설정에서 바꾸세요",null,null));
        }
        string what=source is EnemyClusterSO ? "군집" : source is AIPatternSO ? "패턴" : "적";
        if(rows.Count>0)
        {
            monsterBlockers=("삭제할 수 없습니다 · 이 "+what+"을 쓰는 곳",rows.ToArray());
            Draw(page); Say("삭제할 수 없습니다 · 이 "+what+"을 쓰는 곳을 먼저 바꾸세요."); return;
        }
        monsterBlockers=null;
        DraftStore.Edit(d,(f,_)=>f[ProjectStructure.RemovedFile]=ProjectContentStore.Json(new JObject{["removed"]=true}));
        Draw(page);
        if(source is EnemyMinionDataSO m)
            ShowHelp("방 프리팹에 직접 놓은 이 적("+MonsterUses(m).rooms.Length+"곳)·분열로 나오는 이 적은 계속 나옵니다(프리팹 연결은 검사만 하고 막지 않습니다).","removed.json");
        Say("삭제 표시 · 저장하면 모든 목록에서 빠집니다(Ctrl+Z로 되돌림).");
    }
    // 두 번 누르기. 지운 뒤 초안과 최근 작업 줄을 버리고(SO가 사라졌다) 카탈로그를 다시 만든다(아이템 PurgeItem과 같다).
    private void PurgeMonster(DraftStore.Draft d)
    {
        string title=d.Title ?? d.entry.Title;
        if(pendingMonsterPurge!=d.entry.Document){ pendingMonsterPurge=d.entry.Document; Draw(page); Say("한 번 더 누르면 "+title+" 폴더를 지웁니다. 되돌릴 수 없습니다."); return; }
        ProjectContentVariants.Purge(d.entry);
        DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
        if(d==clusterDraft) clusterDraft=null; else if(d==patternDraft) patternDraft=null; else monsterDraft=null;
        pendingMonsterPurge=null; monsterFilter="전체";
        OpenMonsters(null);
        Say("파일까지 지웠습니다 · "+title);
    }
}
#endif
