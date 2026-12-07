#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 헤더 '미저장 n', 목록 팝업, 나가기 확인 모달, 시험 관문(Title 페이지만), Title 페이지 [변경 취소], 플레이 종료 처리.
// 세는 것: DraftStore 초안 + Title이 있는 등록표 페이지 중 Dirty()인 것. 방 임시 저장(Library/LevelWorkshop/Drafts)과 층 설정(무대 플레이가 저장)은 세지 않는다. DraftStore 초안은 복구 파일로도 남아 다음 창 시작에 되살아나고(RecoverDrafts), Title 페이지는 메모리뿐이다.
public sealed partial class RoomWorkshopWindow
{
    private Button unsavedButton;
    private bool unsavedOpen;
    private Action pendingConfirm;           // null이 아니면 모달이 떠 있다. Draw 끝에서 다시 그리므로 다른 Draw가 지워도 남는다
    private bool trialGate;                  // 떠 있는 모달이 시험 관문이다(Title 페이지만 묻는다)
    private string armedRevert;              // Title 페이지 [변경 취소]를 한 번 누른 페이지 제목
    internal static bool QuitApproved;       // 모달에서 진행을 골랐거나, 검사 플레이어가 끝낼 때(Finish가 켠다)

    private static string DraftTitle(DraftStore.Draft d)=>ContentTitle(d.entry);
    private IEnumerable<PageEntry> DirtyTitlePages()=>pages.Where(p=>p.Title!=null && p.Dirty());
    private IEnumerable<string> UnsavedTitles()=>DraftStore.Unsaved.Select(DraftTitle).Concat(DirtyTitlePages().Select(p=>p.Title));

    // Draw의 헤더에서 부른다. Authoring이고 지도가 아니면 항상 만들고 0이면 숨긴다(제자리 편집으로 0→n이 되면 RefreshUnsaved가 켠다).
    private void DrawUnsavedButton()
    {
        unsavedButton=null;
        if(!ProjectContentStore.Authoring || page==Page.Map) return;
        unsavedButton=Btn("미저장",BackX-62,5,59,20,()=>{unsavedOpen=!unsavedOpen;Draw(page);},unsavedOpen,"미저장");
        HintOn(unsavedButton,"저장하지 않은 문서 목록  ·  Ctrl+Shift+S 모두 저장");
        RefreshUnsaved();
    }
    private void RefreshUnsaved()
    {
        if(unsavedButton==null) return;
        int count=UnsavedTitles().Count();
        unsavedButton.gameObject.SetActive(count>0);
        unsavedButton.GetComponentInChildren<TMP_Text>().text="미저장 "+count;
    }
    private void DrawUnsavedList()
    {
        var rows=DraftStore.Unsaved.Select(d=>(title:DraftTitle(d),key:d.entry.Document,open:(Action)(()=>OpenDraft(d))))
            .Concat(Enumerable.Range(0,pages.Length).Where(i=>pages[i].Title!=null && pages[i].Dirty())
                .Select(i=>(title:pages[i].Title,key:pages[i].Title,open:(Action)(()=>Navigate((Page)i))))).ToArray();
        WorkshopUI.Blocker(content,Color.clear,()=>{unsavedOpen=false;Draw(page);});
        int shown=Mathf.Min(rows.Length,6), more=rows.Length-shown;
        int height=26+shown*22+(more>0 ? 16 : 0)+30;
        var box=WorkshopUI.Frame(content,"Unsaved list",400,30,232,height).rectTransform;
        WorkshopUI.Label(box,"저장하지 않은 변경",8,4,216,18);
        for(int i=0;i<shown;i++)
        {
            var row=rows[i];
            WorkshopUI.Button(box,row.title,8,26+i*22,216,20,()=>Safe(()=>{unsavedOpen=false;row.open();}),false,"미저장/"+row.key);
        }
        if(more>0) WorkshopUI.Label(box,"외 "+more+"개",8,26+shown*22,216,16,8);
        WorkshopUI.Button(box,"모두 저장 Ctrl+Shift+S",8,height-26,216,20,()=>Safe(()=>{unsavedOpen=false;SaveAllDocuments();}),true,"미저장/모두 저장");
    }
    private void OpenDraft(DraftStore.Draft d)=>OpenContent(d.entry.Document);
    // 창 시작(그리기 전)과 프로젝트 연결 뒤. DraftStore.Clear 뒤 한 번만 읽는다.
    private string RecoverDrafts()
    {
        var (restored,overlapped)=DraftStore.Recover(document=>Array.Find(EnsureCatalog(),e=>e.Document==document));
        return restored==0 ? null : "지난 실행의 미저장 초안 "+restored+"개를 되살렸습니다 · "+
            (overlapped>0 ? overlapped+"개는 그사이 바뀐 칸도 내 값으로 둡니다" : "머리줄 미저장에서 저장하거나 변경 취소하세요");
    }

    private void ConfirmUnsaved(Action proceed)
    {
        if(!UnsavedTitles().Any()){ proceed(); return; }
        pendingConfirm=proceed; trialGate=false; Draw(page);
    }
    // 시험(방 시험·콘텐츠 F6·엘리트/보스 시험·무대 플레이)은 씬을 바꿔 창을 파괴한다. 복구 파일이 없는 Title 페이지(플레이어 수치·대사·번역·아트)의 미저장만 묻는다.
    // 콘텐츠 초안은 시험이 미리 적용하고 돌아와도 남으므로 묻지 않는다(ConfirmUnsaved의 '저장 안 함'은 시험할 초안까지 버린다).
    private void ConfirmTrial(Action trial)
    {
        if(!DirtyTitlePages().Any()){ trial(); return; }
        pendingConfirm=trial; trialGate=true; Draw(page);
    }
    private void DrawConfirm()
    {
        var unsaved=(trialGate ? DirtyTitlePages().Select(p=>p.Title) : UnsavedTitles()).ToArray();
        WorkshopUI.Blocker(content,new Color(0,0,0,.5f));          // 뒤의 탭·메뉴를 막는다
        var box=WorkshopUI.Frame(content,"Unsaved confirm",170,110,300,120).rectTransform;
        WorkshopUI.Label(box,"저장하지 않은 변경 "+unsaved.Length+"개",12,8,276,20,12);
        WorkshopUI.Label(box,string.Join(" · ",unsaved.Take(3))+(unsaved.Length>3 ? " 외 "+(unsaved.Length-3)+"개" : ""),12,32,276,18,8);
        if(trialGate)
        {   // 저장·버리기는 그 페이지만(Save·Reset). 저장이 막혀 남으면 모달이 남는다
            WorkshopUI.Label(box,"시험을 시작하면 이 변경은 사라집니다",12,52,276,18,8);
            if(ProjectContentStore.Authoring)
                WorkshopUI.Button(box,"저장 후 시험",12,82,110,24,()=>Safe(()=>{
                    foreach(var p in DirtyTitlePages().ToArray()) p.Save();
                    if(DirtyTitlePages().Any()) Draw(page); else Proceed();
                }),true,"확인/저장 후 시험");
            WorkshopUI.Button(box,"버리고 시험",128,82,80,24,()=>Safe(()=>{ foreach(var p in DirtyTitlePages().ToArray()) p.Reset(); Proceed(); }),false,"확인/버리고 시험");
        }
        else
        {
            if(ProjectContentStore.Authoring)
                WorkshopUI.Button(box,"모두 저장 후 계속",12,82,110,24,()=>Safe(()=>{SaveAllDocuments(); if(!UnsavedTitles().Any()) Proceed();}),true,"확인/모두 저장");
            WorkshopUI.Button(box,"저장 안 함",128,82,80,24,()=>Safe(()=>{DraftStore.Discard(); Proceed();}),false,"확인/저장 안 함");
        }
        WorkshopUI.Button(box,"취소",214,82,74,24,()=>{pendingConfirm=null; Draw(page);},false,"확인/취소");
    }
    // Title 페이지의 [변경 취소]: 복구 파일·실행 취소가 없어 미저장이면 두 번 누른다(파일까지 지우기와 같다). 깨끗하면 바로 한다(목록으로 돌아가기 겸용).
    private void RevertTitle(Action revert)
    {
        var entry=pages[(int)page];
        if(entry.Dirty() && armedRevert!=entry.Title){ armedRevert=entry.Title; Say("한 번 더 누르면 저장하지 않은 "+entry.Title+" 변경을 버립니다. 되돌릴 수 없습니다."); return; }
        armedRevert=null; revert();
    }
    // 진행 동작(Leave·종료·연결·시험)은 씬을 바꾸거나 페이지를 스스로 비우므로 여기서 ResetPages를 부르지 않는다.
    private void Proceed(){ var go=pendingConfirm; pendingConfirm=null; go(); }
#if LEVEL_WORKSHOP && !UNITY_EDITOR
    private bool WantsToQuit()
    {
        if(QuitApproved || !UnsavedTitles().Any()) return true;
        ConfirmUnsaved(()=>{ QuitApproved=true; Application.Quit(); });
        return false;
    }
#endif
#if UNITY_EDITOR
    // 편집기는 플레이 종료를 막을 수 없다. 콘텐츠 초안은 복구 파일로 남고(Application.quitting → DraftStore.Flush), Title 페이지는 사라진다.
    private void WarnUnsavedOnExit(UnityEditor.PlayModeStateChange state)
    {
        if(state!=UnityEditor.PlayModeStateChange.ExitingPlayMode || pages==null) return;
        var kept=DraftStore.Unsaved.Select(DraftTitle).ToArray();
        var lost=pages.Where(p=>p.Title!=null && p.Dirty()).Select(p=>p.Title).ToArray();
        if(kept.Length>0) Debug.Log("[Workshop] 저장하지 않은 콘텐츠 초안은 다음 제작실 시작에 되살립니다: "+string.Join(", ",kept));
        if(lost.Length>0) Debug.LogWarning("[Workshop] 저장하지 않은 변경을 버리고 플레이를 끝냅니다: "+string.Join(", ",lost));
    }
#endif
}
#endif
