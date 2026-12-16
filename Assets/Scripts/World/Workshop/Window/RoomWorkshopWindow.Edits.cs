#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Saving, undo and redo, test play and the strokes that change the room document.
public sealed partial class RoomWorkshopWindow
{
    private void Recover(string snapshot = null) => WriteRecovery(Doc.id,snapshot ?? Doc.Serialize());
    private void FinishMapEdits()
    {
        applyPiece?.Invoke();
        if(nameField!=null && nameField.isFocused) nameField.DeactivateInputField();
        EndStroke();
    }
    private void Play()
    {
        EndStroke();
        string warning=RoomWarnings();
        if(warning!=null && !playWarned) { playWarned=true; Say("확인 · "+warning+" · 한 번 더 누르면 그대로 시험합니다."); return; }
        playWarned=false;
        ConfirmTrial(()=>{
            RememberMap();
            WorkshopTrial.View=preview.Center; WorkshopTrial.Zoom=preview.Zoom;
            WorkshopTrial.TrialFoe=TrialFoe();
            WorkshopDrafts.Flush();   // 미룬 방 임시 저장을 시험 전에 쓴다
            WorkshopTrial.Play(start);
        });
    }
    private void History(bool redo)
    {
        EndStroke();
        var from=redo ? WorkshopTrial.Redo : WorkshopTrial.Undo;
        var to=redo ? WorkshopTrial.Undo : WorkshopTrial.Redo;
        if(from.Count==0) { Say(redo ? "다시 실행할 것이 없습니다." : "더 되돌릴 것이 없습니다."); return; }
        string restored=from.Peek();
        var room=JsonUtility.FromJson<WorkshopRoom>(restored);
        var current=Doc.Serialize();
        WriteRecovery(room.id,restored);
        from.Pop(); to.Push(current); WorkshopTrial.Draft=room;
        bool wasDirty=dirty; dirty=true;
        ForgetIfSaved(wasDirty);
        Rebuild();
        preview.FlashDifference(JsonUtility.FromJson<WorkshopRoom>(current),room);
    }
    private void RememberView()
    {
        // 연결 미리보기 중에는 미리보기 전 편집 보기(분할 보기 공통 editView, Comparison.cs)로 시험을 시작한다.
        WorkshopTrial.View=page==Page.Passage ? editView.center : preview.Center;
        WorkshopTrial.Zoom=page==Page.Passage ? editView.zoom : preview.Zoom;
    }
    // full: 늘 처음부터(점검 CheckRebuild). 아니면 지도 화면에서 같은 문서의 배치물만 바뀐 편집(놓기·붙여넣기·지우기)은 그림을 다시 만들지 않고
    // 그 배치물만 맞춘다(WorkshopPreview.SyncPieces). 그 뒤는 OpenMap(false)가 바꾸는 것만 한다: 전체 보기 배율, 선택 윤곽·상세 줄, 패널 다시 그리기.
    private void Rebuild(bool full=false)
    {
        // Removed objects pop away and new ones hop in (편집 효과); the snapshot is null while effects are off.
        var shown=preview?.SnapshotPieces();
        RememberView();
        if(!full && page==Page.Map && comparison==null && preview!=null && preview==drawnPreview && preview.SyncPieces(Doc,catalog))
        {
            preview.RefitOverview();
            RefreshSelection();
            ApplyViewSettings(false);
            Draw(Page.Map);
            preview.ReactToRebuild(shown);
            return;
        }
        OpenMap(false,palette.Length>0 ? palette[materialIndex].id : null);
        preview.ReactToRebuild(shown);
    }
    private void EndStroke()
    {
        fillRegion=null; ghostKey=null;
        if(before==null) return;
        string old=before; before=null; lastCell=null; bool dropped=moving; moving=false;
        sampling=false; selectingArea=false; preview?.HideArea();
        var updated=Doc.Serialize();
        if(old==updated) return;
        bool wasDirty=dirty;
        WorkshopTrial.PushUndo(old); WorkshopTrial.Redo.Clear(); dirty=true; playWarned=false;
        if(!ForgetIfSaved(wasDirty)) Recover(updated);
        UpdateDetail();
        if(dropped && preview!=null) foreach(string key in selection) preview.Land(key);
    }
    private void Remove()
    {
        if(selection.Count==0) return;
        before=Doc.Serialize();
        foreach(string key in selection) EditPiece(key).removed=true;
        selection.Clear(); EndStroke(); Rebuild();
    }
    private WorkshopRoom.Piece EditPiece(string key)
    {
        var p=Doc.pieces.Find(e=>e.id==key);
        if(p==null)
        {
            // 원본 배치물을 처음 고칠 때 그 자리의 이름을 남긴다: 원본 방이 바뀐 뒤 초안 목록이 같은 오브젝트인지 대조한다(WorkshopDrafts.List).
            p=new WorkshopRoom.Piece {id=key,source=key,sourceName=WorkshopCatalog.Resolve(catalog.FindRoom(Doc.template).room.transform,key)?.name};
            Doc.pieces.Add(p);
        }
        return p;
    }
}
#endif
