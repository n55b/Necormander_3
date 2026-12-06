#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Entry = ProjectParameterBindings.Entry;

// 장비 화면의 수명 주기(P5 D9·D10): [새 장비](생성 창 [복사|빈 장비] + 빈 장비의 첫 패시브)·삭제·복원·파일까지 지우기.
// 새 장비는 CATALOG/VARIANTS/<id>(autoJoin:false → 성장 목록에만 가입), 세이브 키 content_<id>다. 장비는 강화로만 얻으므로 강화 트리(다른 장비의 강화 선택지·시작 장비)에
// 연결하기 전에는 '얻을 수 없음'이다. 상점 진열·가격은 없다. 복사는 바탕의 강화 선택지를 물려받는다(부모가 둘이어도 강화 상점은 착용 장비의 선택지만 본다).
// 삭제는 removed.json이다. 성장 목록에서 빠지고 세이브 해석은 GrowthRegistrySO.retired가 맡는다. 다른 장비의 강화 선택지·시작 장비가 가리키면 막는다.
public sealed partial class RoomWorkshopWindow
{
    private bool creatingEquipment, newEquipBlank; private int newEquipPassive; private string newEquipTitle=""; private Entry newEquipSource;   // 생성 창. newEquipPassive 0 = 없음, n = AddablePassiveKinds[n-1]
    private string pendingEquipPurge;                                  // 파일까지 지우기: 첫 클릭에 문서를 기억하고 두 번째에 지운다
    private (string head,(string caption,string document,string path)[] rows)? equipBlockers;   // 삭제를 막은 곳(설명 칸 자리, DrawBlockers)

    // 바탕 = 고른 장비(빈 장비도 template으로 쓴다). 복사는 저장된 값을 물려받으므로 미저장이면 막는다.
    private void BeginNewEquipment()
    {
        var d=equipDraft;
        if(d==null) return;
        if(d.Dirty) throw new InvalidOperationException("변경값을 저장한 뒤 새 장비를 만드세요");
        newEquipSource=d.entry; newEquipBlank=true; newEquipPassive=1; newEquipTitle="새 장비";
        creatingEquipment=true; equipBlockers=null; pendingEquipPurge=null;
        Draw(page);
    }
    // 생성 창(상세 열 자리, 아이템 생성 창과 같은 틀): 이름 · 시작 [복사|빈 장비] · (빈 장비) 첫 패시브 · 결과 문장 · [만들기][취소].
    private void DrawEquipmentCreate()
    {
        var box=WorkshopUI.Frame(content,"Equipment create",DetailX,BodyY,DetailW,DetailH).rectTransform;
        string basis=ContentTitle(newEquipSource);
        WorkshopUI.Label(box,"새 장비 · "+basis+" 바탕",8,6,DetailW-16,16,12).overflowMode=TMPro.TextOverflowModes.Truncate;
        WorkshopUI.Label(box,"이름",8,30,70,20,10);
        Input(box,"새 장비 이름",newEquipTitle,82,30,DetailW-90,20).onValueChanged.AddListener(v=>newEquipTitle=v);
        WorkshopUI.Label(box,"시작",8,56,70,20,10);
        WorkshopUI.Choice(box,"시작",82,56,160,20,new[]{"복사","빈 장비"},()=>newEquipBlank ? 1 : 0,i=>{ newEquipBlank=i==1; Draw(page); });
        if(newEquipBlank)
        {
            WorkshopUI.Label(box,"첫 패시브",8,82,70,20,10);
            WorkshopUI.Picker(box,content,"첫 패시브",82,82,116,new[]{"없음"}.Concat(AddablePassiveKinds.Select(k=>k.name)).ToArray(),()=>newEquipPassive,i=>newEquipPassive=i);
        }
        int y=Note(box,110,newEquipBlank ? "빈 장비: 기본값과 첫 패시브 하나로 시작합니다(아이콘·손·강화 선택지 없음)." :
            "복사: "+basis+"의 값·패시브·손·강화 선택지를 물려받습니다(저장된 값).");
        y=Note(box,y+2,"강화 트리에 연결되지 않아 아직 얻을 수 없습니다(⚠). 다른 장비의 '강화 선택지'에 넣거나 [시작 장비로]를 누르세요. 상점에는 나오지 않습니다.");
        Note(box,y+2,"세이브 키는 content_<새 ID>라 이름을 바꿔도 세이브가 깨지지 않습니다.");
        WorkshopUI.Button(box,"만들기",8,DetailH-30,80,22,()=>Safe(CreateEquipment),true,"장비 만들기");
        WorkshopUI.Button(box,"취소",92,DetailH-30,60,22,()=>{ creatingEquipment=false; Draw(page); },false,"새 장비 취소");
    }
    // 만들기 = 폴더 생성(Create) → 빈 장비면 그 새 초안에 첫 패시브 원소를 더해 바로 저장(쓰기 두 번째).
    // 두 번째가 실패하면 패시브 없는 장비를 남기지 않게 방금 만든 폴더만 지운다(전용 복제 실패와 같다).
    private void CreateEquipment()
    {
        var source=newEquipSource;
        if(DraftStore.Find(source.Document)?.Dirty==true) throw new InvalidOperationException("변경값을 저장한 뒤 새 장비를 만드세요");
        string id=ProjectContentVariants.Create(source,newEquipTitle,newEquipBlank);
        creatingEquipment=false; equipFilter="전체"; equipSearch="";
        OpenEquipment(ProjectContentVariants.Folder+"/"+id);
        if(newEquipBlank && newEquipPassive>0)
        {
            var d=equipDraft; var kind=AddablePassiveKinds[newEquipPassive-1].type;
            try
            {
                DraftStore.Edit(d,(f,_)=>ProjectStructure.AddElement(f,d.entry.source,"passives",kind));
                DraftStore.Save(d);
            }
            catch
            {
                DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
                ProjectContentVariants.Purge(d.entry,fresh:true);   // Git 검사 없이 방금 만든 폴더만
                equipDraft=null; OpenEquipment(null);
                throw;
            }
            equipRows=null; Draw(page);
        }
        Say("새 장비 "+newEquipTitle.Trim()+" · 세이브 키 content_"+id+" · 강화 트리에 연결하면 얻을 수 있습니다");
    }
    // 아이템 DeleteItem과 같은 흐름: 다른 장비의 강화 선택지·성장 레지스트리의 시작 장비가 가리키면 설명 칸 자리에 보이고, 없으면 removed.json(Ctrl+Z로 되돌림).
    // 삭제 표시한 장비의 선택지도 참조로 센다(그 장비를 든 세이브가 강화할 때 지운 카드가 나오지 않게).
    private void DeleteEquipment(DraftStore.Draft d)
    {
        var rows=ProjectStructure.References(d.entry.source,EnsureCatalog()).Select(r=>(r.owner+" · "+r.label,r.document,r.path)).ToArray();
        if(rows.Length>0)
        {
            equipBlockers=("삭제할 수 없습니다 · 이 장비를 쓰는 곳",rows);
            Draw(page); Say("삭제할 수 없습니다 · 다른 장비의 강화 선택지·시작 장비에서 먼저 빼세요."); return;
        }
        equipBlockers=null;
        DraftStore.Edit(d,(f,_)=>f[ProjectStructure.RemovedFile]=ProjectContentStore.Json(new JObject{["removed"]=true}));
        Draw(page);
        Say("삭제 표시 · 저장하면 강화 트리·장비 목록에서 빠집니다. 이 장비를 든 세이브는 그대로 불러옵니다(Ctrl+Z로 되돌림).");
    }
    // 두 번 누르기. 지운 뒤 초안과 최근 작업 줄을 버리고(SO가 사라졌다) 카탈로그를 다시 만든다(아이템 PurgeItem과 같다).
    private void PurgeEquipment(DraftStore.Draft d)
    {
        string title=d.Title ?? d.entry.Title;
        if(pendingEquipPurge!=d.entry.Document){ pendingEquipPurge=d.entry.Document; Draw(page); Say("한 번 더 누르면 "+title+" 폴더를 지웁니다. 되돌릴 수 없습니다."); return; }
        ProjectContentVariants.Purge(d.entry);
        DraftStore.Forget(d.entry.Document); ForgetRecent(Area.Content,d.entry.Document);
        equipDraft=null; pendingEquipPurge=null; equipFilter="전체";
        OpenEquipment(null);
        Say("파일까지 지웠습니다 · "+title);
    }
}
#endif
