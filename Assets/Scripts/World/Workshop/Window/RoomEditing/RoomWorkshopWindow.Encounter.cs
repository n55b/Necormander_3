#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class RoomWorkshopWindow
{
    private bool encounterOpen;
    private int waveIndex;

    private void DrawEncounter()
    {
        WorkshopUI.Frame(content,"Encounter",StripX,54,MapAreaWidth,WorkshopPreview.Height);
        WorkshopUI.Label(content,FoeRoomType!=null ? "전투 설정" : "전투 웨이브",18,64,225,24,15);
        Btn("닫기",414,65,60,21,()=>{encounterOpen=false;Draw(page);});
        bool walking=WorkshopTrial.WalkMode;
        Btn(walking ? "시험: 적 없이 걷기 켬" : "시험: 적 없이 걷기",252,65,156,21,()=>{
            WorkshopTrial.WalkMode=!WorkshopTrial.WalkMode; Draw(page);
            Say(WorkshopTrial.WalkMode ? "걷기 모드 켬  ·  시험할 때 적이 나오지 않습니다 (방에는 저장되지 않음)" : "걷기 모드 끔  ·  시험할 때 전투가 시작됩니다");
        },walking).name="걷기 모드";
        // Boss and elite rooms have no waves; they pick who to fight in a test instead.
        if(FoeRoomType is RoomType.Boss or RoomType.Elite) { DrawTrialFoes(FoeRoomType.Value); return; }
        WorkshopUI.Label(content,"고정 배치한 적이 있으면 먼저 등장합니다.",18,91,450,18);
        if(Doc.waves.Count==0)
            WorkshopUI.Label(content,"기존 방의 전투 규칙 사용",18,120,449,25,12);
        else
        {
            waveIndex=Mathf.Clamp(waveIndex,0,Doc.waves.Count-1);
            for(int i=0;i<Doc.waves.Count;i++)
            {
                int index=i;
                Btn((i+1).ToString(),18+i*39,116,35,22,()=>{waveIndex=index;Draw(page);},waveIndex==i);
            }
            var entry=catalog.FindCluster(Doc.waves[waveIndex]);
            // 군집 이름은 몬스터 화면 군집 보기로 가는 버튼이다(연결 이동, 문서 id = 카탈로그 군집 id인 에셋 GUID). ← 뒤로가 이 지도로 돌아온다.
            var caption=Btn(string.IsNullOrWhiteSpace(entry.asset.clusterName) ? entry.asset.name : entry.asset.clusterName,20,146,298,22,
                ()=>OpenMonsters("BALANCE/ENEMY/"+entry.id),false,"군집 열기").GetComponentInChildren<TMPro.TMP_Text>();
            PixelText.Configure(caption,12); caption.alignment=TMPro.TextAlignmentOptions.MidlineLeft;
            string members=string.Join("  ·  ",entry.asset.enemies.Where(e=>e.enemyData!=null && e.count>0)
                .Select(e=>e.enemyData.minionName+" ×"+e.count));
            WorkshopUI.Label(content,members,20,170,450,20);
            Say("군집은 순서대로 등장합니다. 마릿수에는 층과 증강 효과가 적용됩니다.");
            Btn("이전 군집",322,147,69,20,()=>CycleCluster(-1));
            Btn("다음 군집",395,147,76,20,()=>CycleCluster(1));
        }
        Btn("웨이브 추가",18,202,99,23,()=>{
            if(Doc.waves.Count==WorkshopRoom.MaxWaves || catalog.clusters.Length==0) return;
            before=Doc.Serialize();
            Doc.waves.Add(catalog.clusters[0].id); waveIndex=Doc.waves.Count-1;
            FinishEncounterEdit();
        }).interactable=Doc.waves.Count<WorkshopRoom.MaxWaves && catalog.clusters.Length>0;
        if(Doc.waves.Count>0)
        {
            Btn("앞으로",125,202,65,23,()=>MoveWave(-1)).interactable=waveIndex>0;
            Btn("뒤로",195,202,65,23,()=>MoveWave(1)).interactable=waveIndex+1<Doc.waves.Count;
            Btn("웨이브 삭제",269,202,98,23,()=>{
                before=Doc.Serialize(); Doc.waves.RemoveAt(waveIndex); FinishEncounterEdit();
            });
        }
    }
    private void CycleCluster(int direction)
    {
        int index=System.Array.FindIndex(catalog.clusters,c=>c.id==Doc.waves[waveIndex]);
        before=Doc.Serialize();
        Doc.waves[waveIndex]=catalog.clusters[(index+direction+catalog.clusters.Length)%catalog.clusters.Length].id;
        FinishEncounterEdit();
    }
    private void MoveWave(int direction)
    {
        int to=waveIndex+direction;
        before=Doc.Serialize();
        (Doc.waves[to],Doc.waves[waveIndex])=(Doc.waves[waveIndex],Doc.waves[to]);
        waveIndex=to; FinishEncounterEdit();
    }
    private void FinishEncounterEdit() { EndStroke(); Draw(page); }

    // ---------- Test opponent for boss and elite rooms ----------

    // Chosen opponent per room (room id → asset name, "" = random elite). Test only: never written into the room,
    // 플레이가 끝날 때까지 남는다(F6 시험 왕복에도 남고, 다음 플레이 시작에 ResetSession이 비운다).
    private static readonly Dictionary<string,string> trialFoeChoice = new();

    // Rooms with a fight get [전투 설정]: normal combat rooms set their waves, elite and boss rooms pick the test
    // opponent. Elite and boss prefabs carry their own room event, not NormalRoomEvent (self check: 전투 설정).
    private bool HasEncounter => catalog.FindRoom(Doc.template).room.TryGetComponent<NormalRoomEvent>(out _) || FoeRoomType!=null;

    private RoomType? FoeRoomType
    {
        get
        {
            var type=catalog.FindRoom(Doc.template)?.type;
            return type is RoomType.Boss or RoomType.Elite ? type : null;
        }
    }

    // The same lists the game draws from: bosses in the minion registry (phase 2 forms are left out, they appear
    // mid-fight) and the floor boss table; elites the game may roll. New bosses and elites show up here by themselves.
    private List<EnemyMinionDataSO> TrialFoes(RoomType type)
    {
        var list=new List<EnemyMinionDataSO>();
        if(type==RoomType.Elite)
        {
            list.AddRange(catalog.Elites.Where(e=>e!=null));
            return list.Distinct().ToList();
        }
#if UNITY_EDITOR
        foreach(string guid in UnityEditor.AssetDatabase.FindAssets("t:MinionRegistrySO"))
        {
            var registry=UnityEditor.AssetDatabase.LoadAssetAtPath<MinionRegistrySO>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if(registry?.bossMinionData!=null) list.AddRange(registry.bossMinionData.Where(b=>b!=null && !b.isPhaseVariant));
        }
#endif
        if(catalog.generation?.floorBosses!=null)
            for(int floor=1;floor<=99;floor++)
            {
                var boss=catalog.generation.GetBossForFloor(floor);
                if(boss!=null && !boss.isPhaseVariant) list.Add(boss);
            }
        return list.Distinct().ToList();
    }

    private static string FoeName(EnemyMinionDataSO foe) => foe==null ? "무작위" : string.IsNullOrWhiteSpace(foe.minionName) ? foe.name : foe.minionName;

    // The opponent the next test of this room meets. A boss room without a choice meets the first boss in the list.
    private EnemyMinionDataSO TrialFoe()
    {
        var type=FoeRoomType;
        if(type==null) return null;
        var foes=TrialFoes(type.Value);
        if(trialFoeChoice.TryGetValue(Doc.id,out string chosen))
        {
            var match=foes.FirstOrDefault(f=>f.name==chosen);
            if(match!=null || chosen=="" && type==RoomType.Elite) return match;
        }
        return type==RoomType.Boss ? foes.FirstOrDefault() : null;
    }

    private void DrawTrialFoes(RoomType type)
    {
        bool boss=type==RoomType.Boss;
        WorkshopUI.Label(content,(boss ? "보스방" : "엘리트 방")+"  ·  시험할 때 나올 상대를 고릅니다. 방에는 저장되지 않습니다.",18,91,456,18);
        WorkshopUI.Label(content,"시험 상대",18,114,200,22,12);
        var foes=TrialFoes(type);
        var options=new List<EnemyMinionDataSO>();
        if(!boss) options.Add(null);
        options.AddRange(foes);
        var current=TrialFoe();
        for(int i=0;i<options.Count && i<12;i++)
        {
            var foe=options[i];
            Btn(FoeName(foe),18+i%3*152,138+i/3*25,148,21,()=>{ trialFoeChoice[Doc.id]=foe!=null ? foe.name : ""; Draw(page); Say("시험 상대 · "+FoeName(foe)); },foe==current).name="시험 상대 "+FoeName(foe);
        }
        if(foes.Count==0)
            WorkshopUI.Label(content,boss ? "등록된 보스가 없습니다 · Minion Registry의 보스 목록을 확인하세요." : "나올 수 있는 엘리트가 없습니다.",18,140,456,18).color=new Color32(255,140,140,255);
        string note;
        if(boss)
        {
            int floor=0;
            for(int f=1;f<=99 && current!=null;f++) if(catalog.generation?.GetBossForFloor(f)==current) { floor=f; break; }
            note=current==null ? "" : floor>0 ? "실제 게임에서는 "+floor+"층에 나오는 보스입니다." : "층 배정이 없는 보스입니다 · 시험에서만 나옵니다.";
        }
        else note="1층은 엘리트 전투가 없어서, 시험은 엘리트 전투가 있는 층 기준으로 합니다.";
        WorkshopUI.Label(content,note,18,236,456,18).color=WorkshopUI.Mint;
        if(WorkshopTrial.WalkMode) WorkshopUI.Label(content,"걷기 모드가 켜져 있어 지금은 상대가 나오지 않습니다.",18,256,456,18).color=new Color32(252,203,103,255);
    }
}
#endif
