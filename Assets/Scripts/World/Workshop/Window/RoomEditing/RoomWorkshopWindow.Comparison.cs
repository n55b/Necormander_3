#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed partial class RoomWorkshopWindow
{
    // 분할 보기(비교·출입구 연결 미리보기)의 공통 열기. make는 획을 끝낸 뒤 만든다(연결 미리보기는 Doc을 그린다).
    // 편집 보기(editView)는 CloseSplit이 되돌린다.
    private void OpenSplit(System.Func<WorkshopPreview> make)
    {
        EndStroke();
        comparison?.Dispose();
        comparison=make();
        editView=(preview.Center,preview.Zoom);
        preview.ResizeFrame(310,176);
        comparison.ResizeFrame(310,176);
        preview.HighlightSelection(System.Array.Empty<string>());
        preview.Hover(null,Vector3.zero,false,Color.clear);
        preview.MarkStart(null);
    }
    // 분할 보기의 공통 닫기([편집으로]·뒤로가기(Session.cs Back)·연결 미리보기 닫기). 두 화면 중 하나만 바꾼 상태(표시·출입구 표시)도
    // 지도 기본으로 돌리므로 어느 쪽에서 닫아도 같다.
    private void CloseSplit()
    {
        comparison.Dispose();comparison=null;comparePan=null;compareLeft=compareRight=null;compareZoom=null;
        preview.ShowOverlay(false);
        preview.ShowDoorMarkers(true);
        preview.ResizeFrame(MapWidth,WorkshopPreview.Height);
        // Back to the scale and spot the author was editing at before the split view.
        // 전체 보기(zoom 0)는 Overview로 맞춤 배율을 다시 잡은 뒤 끌어 둔 자리까지 되돌린다.
        if(editView.zoom==0) preview.Overview();
        preview.Center=editView.center; preview.Zoom=editView.zoom; preview.SetView(); preview.PositionOutlines();
        RefreshSelection();preview.MarkStart(start);Draw(Page.Map);
    }
    private void OpenComparison()
    {
        var template=catalog.FindRoom(Doc.template);
        // The saved prefab itself, without the edits in progress. Both sides start from the whole room.
        OpenSplit(()=>new WorkshopPreview(template,WorkshopRoom.Create(template),catalog,true));
        CompareOverview();
        Draw(Page.Compare);
    }
    private void DrawComparison()
    {
        RectTransform Show(string label,WorkshopPreview map,int x)
        {
            WorkshopUI.Label(content,label,x,58,310,26,14);
            var rect=WorkshopUI.Rect(content,label+" render",x,88,310,176);
            var image=rect.gameObject.AddComponent<RawImage>();
            image.texture=map.Frame;image.raycastTarget=false;
            return rect;
        }
        compareLeft=Show("편집 기준 방",comparison,7);
        compareRight=Show("편집 중인 방",preview,323);
        WorkshopUI.Label(content,"휠 확대·축소  ·  우클릭(가운데 버튼) 끌기 이동  ·  두 화면이 함께 움직입니다",7,270,480,18).color=WorkshopUI.Mint;
        Btn("전체 보기",7,299,80,23,()=>{CompareOverview();ShowCompareZoom();}).name="비교 전체 보기";
        compareZoom=WorkshopUI.Label(content,"",95,301,140,20);
        ShowCompareZoom();
        Btn("편집으로",495,299,130,23,CloseComparison,true);
    }

    // ---------- looking around in the comparison ----------

    private RectTransform compareLeft, compareRight;
    private TMP_Text compareZoom;
    private (Vector2 center,int zoom) editView;
    private WorkshopPreview comparePan;   // the side a right or middle drag started on
    private Vector2 comparePointer;

    // Both sides always show the same spot at the same scale, so a difference sits at the same place left and right.
    private void CompareFollow(WorkshopPreview source)
    {
        (source==preview ? comparison : preview).MatchView(source);
        preview.PositionOutlines(); comparison.PositionOutlines();
    }
    private void CompareOverview() { preview.Overview(); CompareFollow(preview); }
    private void CompareZoom(WorkshopPreview side,Vector2 uv,int delta) { side.ZoomStep(uv,delta); CompareFollow(side); ShowCompareZoom(); }
    private void ComparePanBy(WorkshopPreview side,Vector2 fromUV,Vector2 toUV) { side.Pan(fromUV,toUV); CompareFollow(side); }
    private void ShowCompareZoom() { if(compareZoom!=null) compareZoom.text=preview.ZoomLabel; }

    // Page keys of the comparison and the passage preview (Pages.cs). Esc and mouse back already return to editing through Back.
    private void ComparisonKeys() => PairKeys((compareLeft,comparison),(compareRight,preview));
    private void PassageKeys() => PairKeys((passageBefore,preview),(passageAfter,comparison));
    // Wheel zoom and right/middle drag over two pictures of the same room (rect, the preview drawn in it).
    // Both always show the same spot at the same scale (CompareFollow), so the pair is the map and the comparison preview.
    private void PairKeys((RectTransform rect,WorkshopPreview map) a,(RectTransform rect,WorkshopPreview map) b)
    {
        if(a.map==null || b.map==null || a.rect==null || b.rect==null) return;
        var mouse=Mouse.current; if(mouse==null) return;
        var screen=PixelViewport.PointerForCanvas(canvas,mouse.position.ReadValue());
        Vector2 Local(RectTransform rect)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,screen,PixelViewport.CanvasCamera(canvas),out var p);
            return p;
        }
        // Not clamped: a drag keeps moving the view after the pointer leaves the picture.
        Vector2 UV(RectTransform rect,Vector2 p) => new((p.x-rect.rect.xMin)/rect.rect.width,(p.y-rect.rect.yMin)/rect.rect.height);
        Vector2 left=Local(a.rect), right=Local(b.rect);
        bool overLeft=a.rect.rect.Contains(left), overRight=b.rect.rect.Contains(right);
        bool held=mouse.rightButton.isPressed || mouse.middleButton.isPressed;
        bool pressed=mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
        // A drag that started on another page's pair (or a closed preview) is dropped.
        if(!held || comparePan!=a.map && comparePan!=b.map) comparePan=null;
        if(comparePan!=null && !pressed)
        {
            var rect=comparePan==a.map ? a.rect : b.rect;
            var point=comparePan==a.map ? left : right;
            ComparePanBy(comparePan,UV(rect,comparePointer),UV(rect,point));
            comparePointer=point;
        }
        else if(held && pressed && (overLeft || overRight))
        {
            comparePan=overLeft ? a.map : b.map;
            comparePointer=overLeft ? left : right;
        }
        float scroll=mouse.scroll.ReadValue().y;
        // One step per notch, as on the map; high-resolution wheels send many small events.
        if(scroll!=0 && (overLeft || overRight) && Time.unscaledTime>=zoomReady)
        {
            CompareZoom(overLeft ? a.map : b.map,overLeft ? UV(a.rect,left) : UV(b.rect,right),scroll>0 ? 1 : -1);
            zoomReady=Time.unscaledTime+.08f;
        }
    }
    private void CloseComparison()=>CloseSplit();
    private void SelectedObject()
    {
        if(selection.Count!=1){Say("지도에서 배치물 하나를 선택하세요.");return;}
        var target=preview.Pieces.Single(p=>selection.Contains(p.Key));
        var panel=WorkshopUI.Frame(content,"배치물 위치",52,84,399,162);
        var previous=content;content=panel.rectTransform;
        try
        {
            var position=preview.Local(target.Value.position);
            WorkshopUI.Label(content,target.Value.name,12,8,370,22,12);
            WorkshopUI.Label(content,"X",12,50,25,23);WorkshopUI.Label(content,"Y",199,50,25,23);
            var x=Input("배치 X",position.x.ToString("R",CultureInfo.InvariantCulture),38,50,142,25);
            var y=Input("배치 Y",position.y.ToString("R",CultureInfo.InvariantCulture),225,50,142,25);
            pieceFields=(x,y);
            var xResult=WorkshopUI.Label(content,"",38,76,150,14);
            var yResult=WorkshopUI.Label(content,"",225,76,150,14);
            var help=WorkshopUI.Label(content,"",12,91,370,15);
            var original=position;
            // Each box accepts a number or arithmetic; an unfinished formula keeps the last good value.
            bool Axis(TMP_InputField field,TMP_Text result,out float value)
            {
                value=0;
                bool ok=WorkshopMath.TryEvaluate(field.text,out double computed) && System.Math.Abs(computed)<=512;
                if(ok) value=(float)computed;
                bool formula=WorkshopMath.IsFormula(field.text);
                result.text=!ok ? (formula ? "식 입력 중" : "-512 ~ 512") : formula ? "= "+value.ToString("0.###",CultureInfo.InvariantCulture) : "";
                result.color=ok ? WorkshopUI.Mint : WorkshopUI.Caution;
                return ok;
            }
            bool Read(out Vector3 value)
            {
                value=original;
                bool formula=WorkshopMath.IsFormula(x.text) || WorkshopMath.IsFormula(y.text);
                help.text=(formula ? "Enter 계산 → 한 번 더 Enter 적용" : "Enter 적용 · 계산식 가능")+" · Tab X↔Y"+(snapMode>0 ? " · "+SnapLabel : "");
                help.color=formula ? WorkshopUI.Caution : WorkshopUI.Paper;
                bool okX=Axis(x,xResult,out float px), okY=Axis(y,yResult,out float py);
                if(!okX || !okY) return false;
                value=SnapLocal(new Vector3(px,py,original.z));
                if(snapMode>0)
                {
                    if(Mathf.Abs(value.x-px)>.0001f) xResult.text+=(xResult.text.Length>0 ? " " : "")+"→ "+value.x.ToString("0.###",CultureInfo.InvariantCulture);
                    if(Mathf.Abs(value.y-py)>.0001f) yResult.text+=(yResult.text.Length>0 ? " " : "")+"→ "+value.y.ToString("0.###",CultureInfo.InvariantCulture);
                }
                return true;
            }
            // Typing moves the object on the map at once; the document changes only when applied.
            void Live(string _)
            {
                if(!Read(out var next)) return;
                target.Value.position=preview.World(next);
                preview.PositionOutlines();
            }
            x.onValueChanged.AddListener(Live); y.onValueChanged.AddListener(Live);
            var shownIn=preview;
            revertPiece=()=>{
                // The map may already be closed or rebuilt; only the preview the panel belongs to is touched.
                if(preview!=shownIn || shownIn==null || target.Value==null) return;
                target.Value.position=shownIn.World(original); shownIn.PositionOutlines();
            };
            Btn("취소",12,108,90,24,()=>Draw(page));
            // 고른 배치물이 적이면 몬스터 화면의 그 적으로 간다(연결 이동). 방은 Doc에 남으므로 ← 뒤로가 이 지도로 돌아온다(Session.cs Restore).
            if(ProjectContentStore.Authoring && PieceEnemy(target.Key) is EnemyMinionDataSO foe && EnsureCatalog().FirstOrDefault(e=>e.source==foe) is { } enemy)
                Btn("몬스터 화면",106,108,137,24,()=>{ RevertPiecePreview(); OpenMonsters(enemy.Document); },false,"몬스터 화면에서 열기");
            applyPiece=()=>{
                if(!Read(out var next)) throw new System.IO.InvalidDataException("좌표 또는 계산식을 확인하세요 (-512 ~ 512).");
                revertPiece=null; pieceFields=default;
                before=Doc.Serialize();
                EditPiece(target.Key).local=next;target.Value.position=preview.World(next);
                preview.PositionOutlines(); EndStroke();Draw(page);
            };
            string Number(double v) => ((float)v).ToString("0.###",CultureInfo.InvariantCulture);
            x.onSubmit.AddListener(_=>SubmitNumber(x,Number,applyPiece)); y.onSubmit.AddListener(_=>SubmitNumber(y,Number,applyPiece));
            Read(out _);
            x.Select(); x.ActivateInputField();
            Btn("배치 적용",247,108,120,24,applyPiece);
        }
        finally{content=previous;}
    }
    // 배치물의 적 데이터(BaseEntity.MinionData, 프리팹 변형이 덮어쓴 값). 새로 놓은 것은 카탈로그 프리팹, 방 원본에 있던 것은 원본 프리팹의 그 오브젝트(키 = 원본 경로).
    private EnemyMinionDataSO PieceEnemy(string key)
    {
        var placed=Doc.pieces.Find(p=>p.id==key);
        var body=!string.IsNullOrEmpty(placed?.catalog) ? catalog.FindPiece(placed.catalog)?.prefab?.transform
            : WorkshopCatalog.Resolve(catalog.FindRoom(Doc.template).room.transform,key);
        return body!=null ? body.GetComponentInChildren<BaseEntity>(true)?.MinionData : null;
    }
    private System.Action applyPiece, revertPiece;
    private (TMPro.TMP_InputField x, TMPro.TMP_InputField y) pieceFields;
}
#endif
