#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 몬스터 화면 적 보기의 등장 탭. 이 적이 게임에 나오는 곳을 보이고, 등급(일반 ↔ 엘리트)·엘리트 후보는 이 적 문서(tier·MEMBERS)를,
// [군집에 넣기]는 그 군집 문서를 바로 저장한다(RoomWorkshopWindow.Monsters.Clusters.cs의 AddToCluster). 목록 요약 '꺼짐'과 경고도 여기 판정을 쓴다.
public sealed partial class RoomWorkshopWindow
{
    // 군집·엘리트 후보·층 보스는 살아 있는 값(저장값 + 열린 초안)이고, 분열·2페이즈·방 직접 배치·방 고정 웨이브는 프리팹 배선이라 카탈로그마다 한 번 훑는다.
    private sealed class MonsterUse
    {
        internal Entry[] clusters; internal bool elite, dummy; internal int[] bossFloors; internal string[] spawnedBy, phaseOf, rooms;
        internal bool Off=>clusters.Length==0 && !elite && !dummy && bossFloors.Length==0 && spawnedBy.Length==0 && phaseOf.Length==0 && rooms.Length==0;   // 목록 요약 '꺼짐'
    }
    private MonsterUse MonsterUses(EnemyMinionDataSO e)
    {
        var wiring=MonsterWiring();
        string[] Of(Dictionary<ScriptableObject,List<string>> map)=>map.TryGetValue(e,out var found) ? found.ToArray() : Array.Empty<string>();
        return new MonsterUse{clusters=MonsterClusters(e),elite=catalog.Elites.Contains(e),
            bossFloors=catalog.generation?.floorBosses?.Where(b=>b!=null && b.boss==e).Select(b=>b.floor).ToArray() ?? Array.Empty<int>(),
            spawnedBy=Of(wiring.spawned),phaseOf=Of(wiring.phase),rooms=Of(wiring.rooms),dummy=catalog.Dummy?.prefab!=null && e.minionPrefab==catalog.Dummy.prefab};
    }
    // 이 적이 한 마리 이상 든 군집(삭제 표시 뺌).
    private Entry[] MonsterClusters(EnemyMinionDataSO e)=>Clusters().Where(c=>!Removed(c) && ((EnemyClusterSO)c.source).enemies?.Any(r=>r.enemyData==e && r.count>0)==true).ToArray();
    private string EnemyName(EnemyMinionDataSO m)=>m==null ? "(빈 칸)" : Enemies().FirstOrDefault(x=>x.source==m) is Entry e ? MonsterName(e) : m.name;
    // 프리팹 배선 색인(카탈로그 배열이 바뀔 때까지 캐시): 패턴의 프리팹 칸 → 분열로 나오는 적, 패턴·적 프리팹 컴포넌트의 적 데이터 칸 → 2페이즈 사용처
    // (BaseEntity.minionData는 그 프리팹의 1페이즈 데이터라 뺀다), 방 프리팹의 적 → 직접 배치, 방의 NormalRoomEvent 고정 웨이브 → 군집을 쓰는 방.
    private sealed class Wiring { internal Entry[] catalog; internal readonly Dictionary<ScriptableObject,List<string>> spawned=new(), phase=new(), rooms=new(), waves=new(); }
    private Wiring monsterWiring;
    private Wiring MonsterWiring()
    {
        var entries=EnsureCatalog();
        if(monsterWiring?.catalog==entries) return monsterWiring;
        var w=new Wiring{catalog=entries};
        static void Add(Dictionary<ScriptableObject,List<string>> map,ScriptableObject key,string where)
        {
            if(key==null) return;
            if(!map.TryGetValue(key,out var list)) map[key]=list=new List<string>();
            if(!list.Contains(where)) list.Add(where);
        }
        foreach(var p in entries.Where(x=>x.source is AIPatternSO))
            foreach(var (_,value) in Serialized(p.source))
                if(value is GameObject prefab && prefab!=null){ foreach(var b in prefab.GetComponentsInChildren<BaseEntity>(true)) Add(w.spawned,b.MinionData,ContentTitle(p)); }
                else if(value is EnemyMinionDataSO data) Add(w.phase,data,ContentTitle(p)+" · 2페이즈 데이터");
        foreach(var prefab in entries.Select(x=>(x.source as EnemyMinionDataSO)?.minionPrefab).Where(x=>x!=null).Distinct())
            foreach(var c in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                if(c!=null) foreach(var (field,value) in Serialized(c))
                    if(value is EnemyMinionDataSO data && field.DeclaringType!=typeof(BaseEntity)) Add(w.phase,data,prefab.name+" 프리팹 · "+c.GetType().Name);
        foreach(var room in catalog.rooms)
        {
            foreach(var b in room.room.GetComponentsInChildren<BaseEntity>(true)) Add(w.rooms,b.MinionData,room.title);
            foreach(var normal in room.room.GetComponentsInChildren<NormalRoomEvent>(true)) foreach(var c in normal.AuthoredWaves) Add(w.waves,c,room.title);
        }
        return monsterWiring=w;
    }
    // 직렬화되는 인스턴스 필드(공개 또는 [SerializeField])와 값. 게임 어셈블리에서 선언한 필드만(Unity 기반 클래스는 건너뛴다).
    private static IEnumerable<(FieldInfo field,object value)> Serialized(object owner)
    {
        for(var t=owner.GetType();t!=null && t.Assembly==typeof(BaseEntity).Assembly;t=t.BaseType)
            foreach(var f in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                if(!f.IsNotSerialized && (f.IsPublic || f.IsDefined(typeof(SerializeField)))) yield return (f,f.GetValue(owner));
    }

    // 등장 탭: 등급 · (엘리트) 엘리트 후보 · (일반·엘리트) 소속 군집과 [군집에 넣기] · 그 밖에 나오는 곳 · 코드 경로. 2페이즈 데이터는 쓰는 곳만 보인다.
    private int DrawMonsterUses(RectTransform detail,DraftStore.Draft d)
    {
        var e=d.entry; var m=(EnemyMinionDataSO)e.source; var uses=MonsterUses(m); var minions=MonsterRegistry;
        bool members=d.files.Keys.Any(k=>k.StartsWith("MEMBERS/",StringComparison.Ordinal));
        int y=RemovedBlock(detail,2,d);
        if(uses.Off && y==2) y=Note(detail,y,"⚠ 지금 게임 어디에도 나오지 않습니다 · 군집에 넣거나 엘리트 후보로 두세요");
        Section(detail,ref y,"등급");
        var f=d.byPath["tier"];
        var row=WorkshopUI.Box(detail,"tier",0,y,DetailW-6,24,Color.clear);
        WorkshopUI.Label(row.transform,f.label,0,0,118,22,10).color=d.Changed(f) || members ? WorkshopUI.Mint : WorkshopUI.Paper;
        if(m.tier==EnemyTier.Boss || m.isPhaseVariant || minions==null)
            WorkshopUI.Label(row.transform,m.isPhaseVariant ? "2페이즈 데이터 · 바꿀 수 없음" : m.tier==EnemyTier.Boss ? "보스 · 바꿀 수 없음" : TierName(m.tier)+" · 몬스터 등록부 없음",
                120,0,176,22,8).color=MonsterColor(m.tier);
        else WorkshopUI.Choice(row.transform,"tier",120,1,120,20,new[]{"일반","엘리트"},()=>m.tier==EnemyTier.Elite ? 1 : 0,i=>Safe(()=>ChangeTier(d,i==1)));
        const string tierHelp="등급 · 일반은 군집으로 일반 방 웨이브에, 엘리트는 엘리트 후보로 엘리트 방에 나옵니다. 바꾸면 몬스터 등록부의 엘리트·일반 목록 가입이 함께 바뀝니다(저장 한 번).";
        WorkshopUI.Hover(row,()=>ShowHelp(tierHelp,"tier · MEMBERS/"+(minions!=null ? minions.name : "?")));
        y+=24;
        if(m.isPhaseVariant)
        {
            Section(detail,ref y,"2페이즈로 쓰는 곳");
            y=Note(detail,y,uses.phaseOf.Length>0 ? string.Join("\n",uses.phaseOf) : "이 데이터를 2페이즈로 쓰는 곳을 찾지 못했습니다 · Unity에서 연결");
            return Note(detail,y+4,"문서 "+e.Document+" · 2페이즈 연결(패턴·프리팹의 phase2Data)은 Unity에서 고칩니다")+4;
        }
        if(m.tier==EnemyTier.Elite && minions!=null)
        {
            var candidate=WorkshopUI.Box(detail,"엘리트 후보",0,y,DetailW-6,24,Color.clear);
            WorkshopUI.Label(candidate.transform,"엘리트 후보",0,0,118,22,10).color=members ? WorkshopUI.Mint : WorkshopUI.Paper;
            // 끄면 일반 목록 가입도 끈다(엘리트 등급이 일반 목록에 있어도 후보가 된다, MapGenerator.EligibleFloorElites).
            WorkshopUI.Toggle(candidate.transform,"값",120,1,90,()=>catalog.Elites.Contains(m),on=>Safe(()=>{
                DraftStore.Edit(d,(files,_)=>{
                    ProjectStructure.SetMember(files,m,minions,"eliteMinionData",on);
                    if(!on) ProjectStructure.SetMember(files,m,minions,"enemyMinionData",false);
                });
                Draw(page);
            }));
            const string help="엘리트 후보 · 층을 만들 때 후보 중 하나가 그 층의 엘리트로 뽑혀 엘리트 방에 나옵니다(몬스터 등록부의 엘리트 목록).";
            WorkshopUI.Hover(candidate,()=>ShowHelp(help,"MEMBERS/"+minions.name+"/eliteMinionData"));
            y+=24;
            var elites=catalog.Elites; var others=elites.Where(x=>x!=m).Select(EnemyName).ToArray();
            y=Note(detail,y,uses.elite ? "후보 "+elites.Length+"종 중 하나가 층마다 뽑혀 엘리트 방에 나옵니다"+(others.Length>0 ? " (그 외: "+string.Join(", ",others)+")" : "") :
                "엘리트 후보가 아니라 엘리트 방에 나오지 않습니다");
        }
        if(m.tier!=EnemyTier.Boss)
        {
            Section(detail,ref y,"군집");
            foreach(var c in uses.clusters)
            {
                var rows=((EnemyClusterSO)c.source).enemies;
                int mine=rows.Where(r=>r.enemyData==m).Sum(r=>r.count), total=rows.Where(r=>r.enemyData!=null).Sum(r=>r.count);
                var button=WorkshopUI.Button(detail,MonsterName(c)+" ×"+mine+" · 웨이브 합계 "+total+"마리",2,y,DetailW-6,18,()=>Safe(()=>OpenMonsters(c.Document)),false,"소속 군집/"+c.Document);
                var caption=button.GetComponentInChildren<TMP_Text>(); PixelText.Configure(caption,8); caption.alignment=TextAlignmentOptions.MidlineLeft;
                WorkshopTip.Clipped(button);   // 긴 군집 이름은 이름표로
                y+=20;
            }
            if(uses.clusters.Length==0) y=Note(detail,y,"어떤 군집에도 없어 일반 방 웨이브에 나오지 않습니다");
            else if(m.tier==EnemyTier.Elite) y=Note(detail,y,"군집 "+uses.clusters.Length+"개에 들어 있어 일반 웨이브에도 엘리트 등급으로 나옵니다 · 군집 보기에서 빼세요");
            // 넣을 곳: 삭제 표시 아닌 군집 중 이 적이 없는 것. 고르면 그 군집 문서에 1마리로 바로 저장한다(마릿수·빼기는 군집 보기).
            // 삭제 표시한 적은 넣지 않는다(군집 보기 [+ 적 추가]와 같다. 넣은 뒤 파일까지 지우면 그 행이 없는 콘텐츠를 가리킨다).
            var choices=Clusters().Where(c=>!Removed(c) && Array.IndexOf(uses.clusters,c)<0).ToArray();
            if(choices.Length>0 && !ProjectStructure.IsRemoved(d.files))
            {
                WorkshopUI.Picker(detail,content,"군집에 넣기",2,y,120,MonsterLabels(choices),()=>-1,i=>Safe(()=>AddToCluster(e,choices[i])),caption:"군집에 넣기");
                y+=24;
            }
        }
        var other=new List<string>();
        if(uses.bossFloors.Length>0) other.Add("층 보스: "+string.Join(", ",uses.bossFloors.Select(n=>n+"층"))+" (맵 생성 설정)");
        if(uses.spawnedBy.Length>0) other.Add("분열로 소환: "+string.Join(", ",uses.spawnedBy)+" (AI 패턴의 프리팹)");
        if(uses.phaseOf.Length>0) other.Add("2페이즈로 씀: "+string.Join(", ",uses.phaseOf));
        if(uses.rooms.Length>0) other.Add("방 프리팹 "+uses.rooms.Length+"곳에 직접 배치: "+string.Join(", ",uses.rooms.Take(3))+(uses.rooms.Length>3 ? " 외" : ""));
        if(uses.dummy) other.Add("제작실 시험장의 허수아비");
        Section(detail,ref y,"그 밖에 나오는 곳");
        y=Note(detail,y,(other.Count>0 ? string.Join("\n",other) : "없음")+
            "\n새 몬스터는 방에 직접 놓을 수 없습니다(방은 Unity 프리팹이라 원본 적 프리팹만 놓입니다). 군집·엘리트 후보·층 보스로만 나옵니다.");
        return Note(detail,y+4,"문서 "+e.Document+" · 등급과 엘리트 후보는 이 문서(tier·MEMBERS), 군집 구성은 군집 문서")+4;
    }
    // 등급 일반 ↔ 엘리트: tier 값과 몬스터 등록부 가입(엘리트 목록·일반 목록)을 한 번의 Edit로 바꾼다(실행 취소 한 번, 저장 한 번).
    // 원래 상태와 같으면 그 키·파일을 두지 않는다(SetMember). 군집 소속은 군집 문서라 건드리지 않고 등장 탭·경고로 알린다.
    private void ChangeTier(DraftStore.Draft d,bool elite)
    {
        var m=(EnemyMinionDataSO)d.entry.source;
        if((m.tier==EnemyTier.Elite)==elite) return;
        var minions=MonsterRegistry ?? throw new InvalidOperationException("몬스터 등록부를 찾을 수 없습니다.");
        var f=d.byPath["tier"]; string tier=elite ? nameof(EnemyTier.Elite) : nameof(EnemyTier.Normal);
        DraftStore.Edit(d,(files,values)=>{
            if(tier==ProjectParameters.Original(m,f)) values.Remove(f.path); else values[f.path]=tier;
            ProjectStructure.SetMember(files,m,minions,"eliteMinionData",elite);
            ProjectStructure.SetMember(files,m,minions,"enemyMinionData",!elite);
        });
        Draw(page);
        Say(elite ? "엘리트로 바꿨습니다 · 엘리트 후보가 됩니다(저장하면 다음 층부터)" : "일반으로 바꿨습니다 · 군집에 들어 있어야 일반 방 웨이브에 나옵니다");
    }
}
#endif
