#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using Entry = ProjectParameterBindings.Entry;

// 몬스터 화면의 군집 보기(보기 [적 | 군집 | 패턴]). 고른 군집 문서(BALANCE/ENEMY/<GUID>, 새 콘텐츠는 CATALOG/VARIANTS/<id>)를 live로 편집한다.
// 구성(EnemyCount 원소) 추가·삭제는 LISTS, 군집 후보(일반 방 웨이브가 무작위로 고르는 목록)는 군집 등록부 MEMBERS, 삭제는 removed.json(군집 후보에서만 빠짐)이다.
// 층 조절표의 층별 지정 목록(clusterPool)과 방 프리팹의 고정 웨이브는 에셋을 직접 가리키므로 Unity(MapGenerationData·방 편집 전투 설정)가 정한다.
// 적 보기 등장 탭의 [군집에 넣기]도 이 파일이다(그 군집 문서를 바로 저장). 새 군집·복제·삭제는 세 보기 공통(RoomWorkshopWindow.Monsters.cs)이다.
public sealed partial class RoomWorkshopWindow
{
    private DraftStore.Draft clusterDraft;
    private static readonly string[] ClusterFilters={"전체","후보","꺼짐","⚠","삭제됨"};   // 버튼 이름 "몬스터 필터/<라벨>"(적 보기와 같은 묶음). 삭제됨 밖은 삭제 표시를 뺀다
    private IEnumerable<Entry> Clusters()=>EnsureCatalog().Where(e=>e.source is EnemyClusterSO);
    // 바인딩된 등록부(아이템의 ItemShop과 같다). 적 보기의 등급·엘리트 후보와 군집 후보가 쓴다.
    private static MinionRegistrySO MonsterRegistry=>ProjectParameterBindings.Registries().OfType<MinionRegistrySO>().FirstOrDefault();
    private static EnemyClusterRegistrySO ClusterRegistry=>ProjectParameterBindings.Registries().OfType<EnemyClusterRegistrySO>().FirstOrDefault();
    private static bool ClusterCandidate(EnemyClusterSO c)=>ClusterRegistry?.enemyClusters.Contains(c)==true;
    // 층 조절표의 지정 목록에 이 군집이 든 층(그 층은 등록부 대신 지정 목록에서만 뽑는다, NormalRoomEvent).
    private int[] ClusterFloors(EnemyClusterSO c)=>catalog.generation?.floorTuning?.Where(t=>t?.clusterPool?.Contains(c)==true).Select(t=>t.floor).ToArray() ?? Array.Empty<int>();
    private string[] FixedWaves(EnemyClusterSO c)=>MonsterWiring().waves.TryGetValue(c,out var rooms) ? rooms.ToArray() : Array.Empty<string>();
    // 일반 방 웨이브에 나오지 않는다(목록 요약 '꺼짐'): 후보가 아니고 층 지정 목록·방 고정 웨이브에도 없다.
    private bool ClusterOff(EnemyClusterSO c)=>!ClusterCandidate(c) && ClusterFloors(c).Length==0 && FixedWaves(c).Length==0;
    // 원소 값 경로. 키가 비면 순서 번호(ProjectParameters와 같다).
    private static string ElementPath(EnemyCount row,int n)=>string.IsNullOrEmpty(row.id) ? "enemies/"+n : "enemies/@"+Uri.EscapeDataString(row.id);

    // 확인 필요: 이름 글꼴, 빈 구성, 원소마다 빈 칸·2페이즈·일반 아닌 등급·0마리. field는 누르면 스크롤할 줄.
    private List<(string field,string title,string text)> ClusterWarnings(Entry e)
    {
        var c=(EnemyClusterSO)e.source; var list=new List<(string field,string title,string text)>();
        string missing=PixelText.MissingGlyphs(MonsterName(e));
        if(missing.Length>0) list.Add((IsItemVariant(e) ? "title" : "clusterName","글꼴에 없는 글자 "+missing.Substring(0,Math.Min(3,missing.Length)),
            "화면 글꼴에 없는 글자: "+missing+" · 아틀라스를 다시 만들어야 게임에 보입니다(Tools > UI > Rebuild Pixel Font Atlases, Windows 제작판은 다음 빌드)."));
        var rows=c.enemies ?? new List<EnemyCount>();
        if(rows.Count==0) list.Add(("","적이 없음","구성이 비어 웨이브로 뽑혀도 아무도 나오지 않습니다."));
        for(int n=0;n<rows.Count;n++)
        {
            var r=rows[n]; string at=ElementPath(r,n), no=(n+1)+"번 ";
            if(r.enemyData==null) list.Add((at+"/enemyData",no+"적이 비어 있음","빈 칸은 게임에서 건너뜁니다."));
            else if(r.enemyData.isPhaseVariant) list.Add((at+"/enemyData",no+"2페이즈 데이터","2페이즈 데이터는 전용 컨트롤러가 전투 중에 씁니다. 웨이브에 넣지 마세요."));
            else if(r.enemyData.tier!=EnemyTier.Normal) list.Add((at+"/enemyData",no+TierName(r.enemyData.tier)+" 등급",
                EnemyName(r.enemyData)+" · "+TierName(r.enemyData.tier)+" 등급입니다. 일반 웨이브에 섞는 게 의도인지 확인하세요."));
            if(r.count<=0) list.Add((at+"/count",no+"0마리","마릿수가 0이라 나오지 않습니다."));
        }
        return list;
    }
    // 목록 요약 한 가지: ⚠n > 꺼짐 > 웨이브당 마릿수.
    private string ClusterSummary(Entry e)
    {
        int warnings=ClusterWarnings(e).Count;
        if(warnings>0) return "⚠"+warnings;
        var c=(EnemyClusterSO)e.source;
        return ClusterOff(c) ? "꺼짐" : (c.enemies ?? new List<EnemyCount>()).Where(r=>r.enemyData!=null).Sum(r=>r.count)+"마리";
    }
    private Entry[] ClusterRows()
    {
        string q=monsterSearch.Trim();
        bool Match(Entry e)=>q.Length==0 || new[]{MonsterName(e),e.Title}.Any(t=>t!=null && t.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        bool Pass(Entry e)
        {
            var c=(EnemyClusterSO)e.source;
            return monsterFilter=="삭제됨" ? Removed(e) : !Removed(e) &&
                monsterFilter switch{ "후보"=>ClusterCandidate(c), "꺼짐"=>ClusterOff(c), "⚠"=>ClusterWarnings(e).Count>0, _=>true };
        }
        return Clusters().Where(e=>Match(e) && Pass(e)).OrderBy(MonsterName,StringComparer.Ordinal).ThenBy(e=>e.Title,StringComparer.Ordinal).ToArray();
    }
    private void SelectCluster(Entry e)
    {
        clusterDraft=DraftStore.Open(e); DraftStore.Live(clusterDraft);
        OpenedMonsterRow(e);
    }

    // 상세(하위 탭 없음): 기본(이름·군집 후보·층 지정 목록·방 고정 웨이브) · 구성(원소 카드, [+ 적 추가]) · 합계 · 코드 경로. 다음 y를 돌려준다.
    private int DrawClusterDetail(RectTransform detail,DraftStore.Draft d)
    {
        var e=d.entry; var c=(EnemyClusterSO)e.source; var registry=ClusterRegistry;
        int y=RemovedBlock(detail,2,d);
        Section(detail,ref y,"기본");
        y=IsItemVariant(e) ? TitleRow(detail,y,d,null,MonsterTitleHelp) : FieldRow(detail,y,d,"clusterName");
        if(registry!=null)
        {
            var row=WorkshopUI.Box(detail,"군집 후보",0,y,DetailW-6,24,Color.clear);
            WorkshopUI.Label(row.transform,"군집 후보",0,0,118,22,10).color=d.files.Keys.Any(k=>k.StartsWith("MEMBERS/",StringComparison.Ordinal)) ? WorkshopUI.Mint : WorkshopUI.Paper;
            WorkshopUI.Toggle(row.transform,"값",120,1,90,()=>ClusterCandidate(c),on=>Safe(()=>{
                DraftStore.Edit(d,(files,_)=>ProjectStructure.SetMember(files,c,registry,"enemyClusters",on)); Draw(page);
            }));
            const string help="군집 후보 · 일반 방 웨이브가 무작위로 고르는 군집 목록(군집 등록부)입니다. 층 조절표에 지정 목록이 있는 층은 그 목록만 씁니다.";
            WorkshopUI.Hover(row,()=>ShowHelp(help,"MEMBERS/"+registry.name+"/enemyClusters"));
            y+=24;
            y=Note(detail,y,ClusterCandidate(c) ? "층 풀이 없는 층의 일반 방 웨이브에서 무작위로 나옵니다" : "후보가 아니라 일반 방 웨이브에 나오지 않습니다");
        }
        var floors=ClusterFloors(c); var rooms=FixedWaves(c);
        if(floors.Length>0) y=Note(detail,y,"층 조절표 "+string.Join(", ",floors.Select(n=>n+"층"))+" 지정 목록 · Unity MapGenerationData");
        if(rooms.Length>0) y=Note(detail,y,"방 프리팹 "+rooms.Length+"곳의 고정 웨이브: "+string.Join(", ",rooms)+" · 방 편집 > 전투 설정");

        Section(detail,ref y,"구성");
        var list=c.enemies ?? new List<EnemyCount>();
        if(list.Count==0) y=Note(detail,y,"적이 없습니다. 웨이브로 뽑혀도 아무도 나오지 않습니다.");
        for(int n=0;n<list.Count;n++) y=ClusterCard(detail,y,d,c,n);
        // 후보 = 2페이즈 아닌 적(삭제 표시 뺌), 라벨 "<등급> · <이름>". 순서(▲▼)는 두지 않는다(웨이브는 무작위로 섞어 뽑는다).
        var enemies=Enemies().Where(x=>!((EnemyMinionDataSO)x.source).isPhaseVariant && !Removed(x))
            .OrderBy(x=>(int)((EnemyMinionDataSO)x.source).tier).ThenBy(MonsterName,StringComparer.Ordinal).ToArray();
        var names=MonsterLabels(enemies);
        WorkshopUI.Picker(detail,content,"적 추가",2,y,120,enemies.Select((x,i)=>TierName(((EnemyMinionDataSO)x.source).tier)+" · "+names[i]).ToArray(),()=>-1,
            i=>Safe(()=>{ DraftStore.Edit(d,(files,values)=>AddClusterRow(files,values,c,enemies[i].id)); Draw(page); }),caption:"+ 적 추가");
        y+=24;
        Section(detail,ref y,"합계");
        y=Note(detail,y,ClusterTotals(c));
        return Note(detail,y+4,"문서 "+e.Document+" · "+Basis(d))+4;
    }
    // 원소 카드: 머리 "n. <적 이름>"과 [×](원소 삭제) · 적 선택기(2페이즈 제외) · 마릿수 · 그 원소의 경고.
    // 틀을 먼저 두고 줄은 상세 열에 그린 뒤 틀 높이를 맞춘다(아이템 효과 카드와 같다). 적·마릿수를 바꾸면 합계·미리보기·경고가 바뀌므로 다시 그린다.
    private int ClusterCard(RectTransform detail,int y,DraftStore.Draft d,EnemyClusterSO c,int n)
    {
        var row=c.enemies[n]; string id=row.id, at=ElementPath(row,n); int top=y;
        var card=WorkshopUI.Frame(detail,"군집 원소/"+id,0,y,DetailW-6,20).rectTransform;
        WorkshopUI.Label(card,(n+1)+". "+EnemyName(row.enemyData),4,2,272,16,10);
        if(!string.IsNullOrEmpty(id))
            WorkshopUI.Button(card,"×",280,2,16,16,()=>Safe(()=>{ DraftStore.Edit(d,(files,values)=>ProjectStructure.RemoveElement(files,values,c,"enemies",id)); Draw(page); }),
                false,"군집 원소/"+id+"/삭제");
        y+=22;
        y=FieldRow(detail,y,d,at+"/enemyData",label:"적",redraw:true,refFilter:x=>x.source is EnemyMinionDataSO m && !m.isPhaseVariant);
        y=FieldRow(detail,y,d,at+"/count",label:"마릿수",redraw:true);
        foreach(var w in ClusterWarnings(d.entry).Where(w=>w.field.StartsWith(at+"/",StringComparison.Ordinal))) y=Note(detail,y,"⚠ "+w.text);
        card.sizeDelta=new Vector2(DetailW-6,y-top+2);
        return y+6;
    }
    // 합계(옛 편집기와 같은 계산): 웨이브당 총 마릿수와 층 마릿수 배율(floorTuning.enemyCountScale의 최소~최대, 1 포함)을 먹인 범위,
    // 모두 동시에 공격할 때의 체력·초당 피해 합. 게임은 웨이브마다 배율을 반올림하고 최소 1마리다(NormalRoomEvent.AppendWaveEnemies).
    private string ClusterTotals(EnemyClusterSO c)
    {
        var rows=(c.enemies ?? new List<EnemyCount>()).Where(r=>r.enemyData!=null && r.count>0).ToArray();
        int n=rows.Sum(r=>r.count);
        var scales=(catalog.generation?.floorTuning ?? new List<MapGenerationDataSO.FloorTuningEntry>()).Where(t=>t!=null).Select(t=>t.enemyCountScale).Append(1f).ToArray();
        int Scaled(float scale)=>n==0 ? 0 : Math.Max(1,Mathf.RoundToInt(n*scale));
        int low=Scaled(scales.Min()), high=Scaled(scales.Max());
        return "웨이브당 총 "+n+"마리"+(low!=n || high!=n ? " (층 마릿수 배율 적용 시 약 "+low+"~"+high+")" : "")+
            "\n웨이브 합계: 체력 "+Num(rows.Sum(r=>(double)r.enemyData.maxHP*r.count))+" · 초당 피해 "+Num(rows.Sum(r=>Dps(r.enemyData.attack,r.enemyData.attackSpeed)*r.count))+" (모두 동시에 공격할 때)";
    }
    // 미리보기 열(158×148): "구성" y2 · 적마다 "이름 ×n · 체력 · 피해" y22(104) · 경고 줄 y130.
    private void DrawClusterAside(DraftStore.Draft d)
    {
        var c=(EnemyClusterSO)d.entry.source;
        var aside=Aside();
        WorkshopUI.Label(aside,"구성",4,2,150,16,10);
        var body=WorkshopUI.Label(aside,"",4,22,150,104,8);
        body.name="구성 요약"; body.textWrappingMode=TextWrappingModes.Normal; body.overflowMode=TextOverflowModes.Truncate; body.alignment=TextAlignmentOptions.TopLeft;
        var rows=(c.enemies ?? new List<EnemyCount>()).Where(r=>r.enemyData!=null).ToArray();
        body.text=rows.Length==0 ? "적 없음" : string.Join("\n",rows.Select(r=>EnemyName(r.enemyData)+" ×"+r.count+" · 체력 "+Num(r.enemyData.maxHP)+" · 피해 "+Num(r.enemyData.attack)));
        WarnLine(aside,()=>ClusterWarnings(d.entry),()=>ClusterOff(c) ? "일반 웨이브에 나오지 않음" : null,w=>monsterFocus=w);
    }

    // 새 원소 하나 = 적 1마리. order는 목록 끝(ProjectStructure.AddElement). 원소 id를 돌려준다.
    private static string AddClusterRow(Dictionary<string,string> files,JObject values,EnemyClusterSO c,string enemy)
    {
        string row=ProjectStructure.AddElement(files,c,"enemies",typeof(EnemyCount));
        values["enemies/@"+row+"/enemyData"]=enemy; values["enemies/@"+row+"/count"]="1";
        return row;
    }
    // 등장 탭 [군집에 넣기]: 그 군집 문서에 이 적 1마리를 넣고 바로 저장한다(아이템의 [시작 아이템으로]와 같다).
    // 그 문서에 다른 미저장 변경이 있으면 함께 저장되지 않게 막는다. 저장이 실패하면 군집 초안을 넣기 전으로 되돌린다.
    private void AddToCluster(Entry enemy,Entry cluster)
    {
        var g=DraftStore.Open(cluster);
        if(g.Dirty) throw new InvalidOperationException(MonsterName(cluster)+"에 저장하지 않은 변경이 있습니다 · 군집 보기에서 저장하거나 변경 취소하세요");
        int undo=g.undo.Count;
        DraftStore.Edit(g,(files,values)=>AddClusterRow(files,values,(EnemyClusterSO)cluster.source,enemy.id));
        try{ DraftStore.Save(g); }
        catch{ DraftStore.Revert(g); while(g.undo.Count>undo) g.undo.Pop(); throw; }
        Draw(page);
        Say(MonsterName(cluster)+"에 1마리로 넣었습니다 · 마릿수는 군집 보기에서 · "+ProjectParameters.When(cluster.source));
    }
}
#endif
