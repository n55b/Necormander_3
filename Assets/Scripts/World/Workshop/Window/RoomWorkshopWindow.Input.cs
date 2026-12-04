#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Keyboard shortcuts and mouse input on the map.
public sealed partial class RoomWorkshopWindow
{
    // 지도 페이지의 키·포인터 입력(등록표의 Keys 칸). 모두 저장·영역 목록·확인 모달은 창의 Update가 먼저 처리한다.
    private void UpdateMap()
    {
        if(preview==null || viewport==null || page!=Page.Map || UnityNote.SceneLoader.IsLoading) return;
        Safe(preview.UpdateExitPassages);
        Safe(()=>preview.UpdateCoverage(layer));
        if(shownCoverage!=(preview.CoverageLayer,preview.CoverageCount)) UpdateDetail();
        preview.TickFeedback();
        var kb=Keyboard.current;
        bool modal=savePanel || leavePrompt || helpOpen || pendingStampDelete!=null;
        if(kb!=null && kb.ctrlKey.isPressed && kb.sKey.wasPressedThisFrame && !modal) {Safe(Save);return;}
        var focused=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        // Tab moves between the X and Y boxes of the object position panel.
        if(applyPiece!=null && pieceFields.x!=null && kb!=null && kb.tabKey.wasPressedThisFrame)
        {
            var next=focused==pieceFields.x.gameObject ? pieceFields.y : pieceFields.x;
            next.Select(); next.ActivateInputField(); return;
        }
        if(focused!=null && focused.TryGetComponent<TMP_InputField>(out var editing) && editing.isFocused) return;
        if(kb!=null && kb.escapeKey.wasPressedThisFrame)
        {
            if(modal) {savePanel=false; leavePrompt=false; helpOpen=false; pendingStampDelete=null; Draw(page); return;}
            if(cameraOpen && before==null) {CloseCamera(); return;}
            if(drawer || encounterOpen || applyPiece!=null) {drawer=false; encounterOpen=false; Draw(page); return;}
            if(before==null) {Safe(RequestLeave); return;}
        }
        if(kb!=null && kb.slashKey.wasPressedThisFrame && helpOpen) {helpOpen=false; Draw(page); return;}
        // Shortcuts come from the key table (Keymap.cs). Keys marked "panels" (the material list keys) are checked
        // before the open-panel return below, so the same key also closes the list.
        if(!modal && RunShortcuts(kb,true)) return;
        if(modal || drawer || encounterOpen || applyPiece!=null) {preview.Hover(null,Vector3.zero,false,Color.clear); preview.HideGhost(); ghostKey=null; return;}
        if(RunShortcuts(kb,false)) return;
        var mouse=Mouse.current; if(mouse==null) return;
        var screen=PixelViewport.PointerForCanvas(canvas,mouse.position.ReadValue());
        RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,screen,PixelViewport.CanvasCamera(canvas),out var pt);
        var uv=Rect.PointToNormalized(viewport.rect,pt);
        bool over=viewport.rect.Contains(pt);

        // A captured box or object drag can end on the edge, even after the pointer leaves the canvas.
        bool captured=selectingArea || sampling || moving || cameraGrip!=CameraGrip.None;
        // Rectangles and Shift lines keep the stroke alive outside the map so they can end on its edge.
        captured|=shapeStart.HasValue && (tool==Tool.Rect || lineStroke);
        bool space=kb!=null && kb.spaceKey.isPressed;
        bool panning=mouse.middleButton.isPressed || mouse.rightButton.isPressed || (space && mouse.leftButton.isPressed && before==null);
        bool panStarted=mouse.middleButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || (space && mouse.leftButton.wasPressedThisFrame);
        if(before!=null && mouse.leftButton.wasReleasedThisFrame)
        {
            if(captured && !shapeStart.HasValue) Safe(()=>ApplyPointer(preview.Point(uv),false));
            Safe(()=>FinishShape(preview.Point(uv)));
            Safe(()=>FinishArea(over || captured,preview.Point(uv)));
            Safe(EndStroke);
            Safe(FinishCameraDrag);
        }
        else if(!over && !captured) Safe(EndStroke);
        if(over)
        {
            if(panning && !panStarted)
                preview.Pan(Rect.PointToNormalized(viewport.rect,lastPointer),uv);
            float scroll=mouse.scroll.ReadValue().y;
            // One step per notch; high-resolution wheels and touchpads send many small events.
            if(scroll!=0 && Time.unscaledTime>=zoomReady)
            {
                StepZoom(uv,scroll>0 ? 1 : -1);
                zoomReady=Time.unscaledTime+.08f;
            }
        }
        Vector3 world=preview.Point(uv);
        preview.FeedbackOrigin=world;
        var tilemap=preview.Map(layer);
        UpdateCursorPreview(tilemap,world,over && !cameraOpen);
        if(over && tilemap!=null)
        {
            var cell=tilemap.WorldToCell(world);
            if(!cursorCell.HasValue || cursorCell.Value!=cell)
            {
                cursorLabel.text="X "+cell.x+"  Y "+cell.y; cursorCell=cell;
            }
        }
        else if(cursorCell.HasValue){cursorCell=null;cursorLabel.text="";}
        if((over || captured) && !panning)
        {
            if(mouse.leftButton.wasPressedThisFrame) {before=Doc.Serialize();lastCell=null;}
            if(before!=null && mouse.leftButton.isPressed)
                Safe(()=>ApplyPointer(world,mouse.leftButton.wasPressedThisFrame));
        }
        lastPointer=pt;
    }
    private void ApplyPointer(Vector3 world,bool first)
    {
        var map=preview.Map(layer);

        // 카메라 범위 편집 중에는 지도 끌기가 박스를 고친다(Camera.cs).
        if(cameraOpen) { CameraPointer(world,first); return; }
        Vector3 local=SnapLocal(preview.Local(world));
        if(tool==Tool.Select) { SelectPointer(world,local,first); return; }
        if(tool==Tool.Prop && scatter) { ScatterPointer(world,first); return; }
        if(map==null) {Say("이 원본에는 해당 레이어가 없습니다.");return;}
        var cell=(Vector2Int)map.WorldToCell(world);
        // Alt+click in a painting tool picks the clicked tile's material; the rest of that press paints nothing.
        if(first) altPick=Keyboard.current?.altKey.isPressed==true && tool is Tool.Paint or Tool.Auto or Tool.Rect or Tool.Fill;
        if(altPick) { if(first) PickTile(map,cell,true); return; }
        if(tool is Tool.Paint or Tool.Erase or Tool.Auto) { PaintStroke(map,cell,first); return; }
        if(tool==Tool.Rect) { RectPointer(map,cell,first); return; }
        if(tool==Tool.Fill) { if(first) Fill(map,cell); return; }
        if(tool==Tool.Stamp) { StampPointer(map,cell,first); return; }
        if(!first) return;
        if(tool==Tool.Sample) PickTile(map,cell,false);
        else if(tool==Tool.Door) {Doc.SetDoor(directions[dir],local);preview.MarkDoor(directions[dir],local);}
        else if(tool==Tool.Start)
        {
            if(!preview.Walkable(world))
            {Say("시작점은 걸을 수 있는 바닥에 놓으세요.");return;}
            start=local; preview.MarkStart(start); Say("시험 시작점 지정  ·  F6 플레이");
        }
        else
        {
            var entry=tool==Tool.Enemy ? enemies[enemyIndex] : props[propIndex];
            if(entry.enemy && catalog.FindRoom(Doc.template).room.GetComponent<NormalRoomEvent>()==null)
            {Say("고정 적은 일반 전투가 있는 방에 배치할 수 있습니다.");return;}
            if(entry.enemy && !preview.Walkable(world))
            {Say("적을 배치할 바닥이 필요합니다.");return;}
            string selected=Guid.NewGuid().ToString("N");
            selection.Clear();selection.Add(selected);
            Doc.pieces.Add(new WorkshopRoom.Piece {id=selected,catalog=entry.id,local=local});
            RememberQuick(new QuickMaterial(entry.enemy ? 'e' : 'p',entry.id));
            EndStroke(); Rebuild();
        }
    }
    private bool altPick;
    // The eyedropper. keepTool (Alt+click): rectangle and fill keep their tool; the brushes switch
    // between 칠하기 and 자동 타일 to match the tile, as the eyedropper tool does.
    private void PickTile(UnityEngine.Tilemaps.Tilemap map,Vector2Int cell,bool keepTool)
    {
        var tile=map.GetTile((Vector3Int)cell);
        if(tile==null) {if(keepTool) Say("스포이드 · 이 칸에는 타일이 없습니다.");return;}
        bool terrain=tile is WorkshopTerrainTile;
        if(keepTool && tool is Tool.Rect or Tool.Fill)
        {
            if(terrain) {Say("자동 타일은 사각형·채우기로 칠할 수 없습니다 · B 칠하기에서 Alt+클릭");return;}
        }
        else {tool=terrain ? Tool.Auto : Tool.Paint; lastBrush=tool; SyncPalette();}
        SelectMaterial(Mathf.Max(0,Array.FindIndex(palette,t=>t.tile==tile)));
        Draw(page);
        if(keepTool) Say("스포이드 · "+palette[materialIndex].Title);
    }
}
#endif
