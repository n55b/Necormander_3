#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;

// Camera bounds of the room (CameraRoomBounds). The panel takes the toolbox's place while open, and dragging on the map
// edits the box: inside moves it, an edge or corner resizes it, outside draws a new one. Edges stick to whole tiles.
// A room either follows the default range from the camera settings or uses its own box, saved into the room prefab.
public sealed partial class RoomWorkshopWindow
{
    private enum CameraGrip { None, New, Move, Edges }
    private bool cameraOpen;
    private CameraGrip cameraGrip;
    private int gripEdges;          // 1 left, 2 right, 4 bottom, 8 top
    private Vector2 gripFrom;
    private Rect gripBox;

    private const string CameraHint = "카메라 범위  ·  박스 안 끌기 이동 · 가장자리 끌기 크기 · 바깥 끌기 새 박스";

    private RoomInstance CameraBasis => catalog.FindRoom(Doc.template)?.room;
    private (bool useBox, Rect box) CameraState => Doc.CameraFor(CameraBasis);
    private float CameraCell => Mathf.Max(.0001f, CellLocal);

    private void ToggleCamera()
    {
        if (cameraOpen) { CloseCamera(); return; }
        EndStroke();
        cameraOpen = true; drawer = false; encounterOpen = false; notice = "";
        Draw(page);
    }

    private void CloseCamera()
    {
        cameraOpen = false; cameraGrip = CameraGrip.None; notice = "";
        Draw(page);
    }

    // Shows the range on the map while the panel is open (called from DrawMapPanels on every redraw).
    private void SyncCameraOverlay()
    {
        if (preview == null || (!cameraOpen && !preview.CameraShown)) return;
        preview.CameraShown = cameraOpen;
        if (cameraOpen)
        {
            var (useBox, box) = CameraState;
            preview.CameraBox = useBox && WorkshopRoom.ValidCameraBox(box) ? box : (Rect?)null;
            preview.CameraDefault = preview.DefaultCameraRect();
        }
        preview.PositionOutlines();
    }

    private void DrawCameraPanel()
    {
        WorkshopUI.Frame(content, "Camera bounds", 491, 36, 143, 291);
        WorkshopUI.Label(content, "카메라 범위", 497, 36, 130, 16, 12).color = WorkshopUI.Mint;
        var (useBox, box) = CameraState;
        bool hasBox = useBox && WorkshopRoom.ValidCameraBox(box);
        var defaults = Btn("기본값", 497, 55, 62, 19, () => SetCameraBox(false), !useBox);
        defaults.name = "카메라 기본값";
        HintOn(defaults, "기본값  ·  카메라 설정의 기본 범위(기준선 + 기본 여백)를 따릅니다");
        var own = Btn("박스 지정", 563, 55, 62, 19, () => SetCameraBox(true), useBox);
        own.name = "카메라 박스";
        HintOn(own, "박스 지정  ·  이 방만의 범위를 지도에 그립니다");

        float c = CameraCell;
        var origin = GridOriginLocal;
        var settings = CameraSettingsSO.Instance;
        if (!hasBox)
            WorkshopUI.Label(content, DefaultSummary(settings), 497, 78, 129, 70);
        else
        {
            string Cells(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            WorkshopUI.Label(content, "왼쪽 X · 아래 Y (칸)", 497, 77, 129, 14);
            var x = Input("카메라 X", Cells((box.xMin - origin.x) / c), 497, 91, 62, 19);
            var y = Input("카메라 Y", Cells((box.yMin - origin.y) / c), 563, 91, 62, 19);
            WorkshopUI.Label(content, "너비 · 높이 (칸)", 497, 112, 129, 14);
            var w = Input("카메라 너비", Cells(box.width / c), 497, 126, 62, 19);
            var h = Input("카메라 높이", Cells(box.height / c), 563, 126, 62, 19);
            void Apply()
            {
                if (!ReadCells(x, out float fx) || !ReadCells(y, out float fy) || !ReadCells(w, out float fw) || !ReadCells(h, out float fh))
                    throw new InvalidDataException("칸 수 또는 계산식을 확인하세요.");
                CommitCameraBox(new Rect(origin.x + fx * c, origin.y + fy * c, fw * c, fh * c));
            }
            string Number(double v) => ((float)v).ToString("0.##", CultureInfo.InvariantCulture);
            foreach (var field in new[] { x, y, w, h })
            {
                var f = field;
                f.onSubmit.AddListener(_ => SubmitNumber(f, Number, Apply));
            }
            HintOn(Btn("적용", 497, 150, 62, 18, Apply, false, "카메라 박스 적용"), "숫자 칸 적용  ·  Enter도 됩니다 · 계산식 가능");
            HintOn(Btn("기본 범위로", 563, 150, 62, 18, () => CommitCameraBox(DefaultBox()), false, "카메라 박스 기본 범위로"),
                "박스를 지금 기본 범위에 맞춥니다 (칸 단위로 바깥쪽 반올림)");
        }
        HintOn(Btn("범위로 이동", 497, 172, 128, 18, () =>
        {
            var target = preview.CameraBox ?? preview.CameraDefault;
            if (!target.HasValue) { Say("이 방에는 범위를 잴 타일이 없습니다."); return; }
            preview.Focus(target.Value.center); Draw(page);
        }, false, "카메라 범위로 이동"), "지도를 범위 가운데로 옮깁니다");

        var screen = preview.CameraScreenLocal / c;
        var range = hasBox ? box : preview.CameraDefault ?? default;
        string fit = range.width <= 0 ? "" :
            range.width < screen.x - .01f && range.height < screen.y - .01f ? "\n화면보다 작아 가운데 고정" :
            range.width < screen.x - .01f ? "\n가로는 가운데 고정" : range.height < screen.y - .01f ? "\n세로는 가운데 고정" : "";
        WorkshopUI.Label(content, "흰 테두리 = 화면 한 장\n" + screen.x.ToString("0.##", CultureInfo.InvariantCulture) + "×" +
            screen.y.ToString("0.##", CultureInfo.InvariantCulture) + "칸" + fit, 497, 193, 129, 50);

        undoButton = Btn("실행 취소", 497, 247, 62, 20, () => History(false));
        redoButton = Btn("다시 실행", 563, 247, 62, 20, () => History(true));
        HintOn(undoButton, "실행 취소  " + KeysOf("undo"));
        HintOn(redoButton, "다시 실행  " + KeysOf("redo") + " · Ctrl+Shift+Z");
        HintOn(Btn("닫기", 497, 269, 128, 20, CloseCamera, false, "카메라 범위 닫기"), "카메라 범위 닫기  ·  Esc");
        detail = WorkshopUI.Label(content, "", 497, 292, 130, 32);
    }

    private static string DefaultSummary(CameraSettingsSO settings)
    {
        if (settings == null) return "카메라 설정을 찾을 수 없습니다.";
        if (!settings.roomBoundsEnabled) return "카메라 설정에서 방 범위가 꺼져 있습니다.";
        string basis = settings.roomBoundsBasis == CameraBoundsBasis.Ground ? "바닥 끝" : "벽 끝";
        return "기본값  ·  " + basis + "\n여백 좌 " + settings.roomBoundsMarginLeft + " · 우 " + settings.roomBoundsMarginRight +
            "\n하 " + settings.roomBoundsMarginBottom + " · 상 " + settings.roomBoundsMarginTop + " (칸)\n제작실 카메라 설정에서 바꿉니다";
    }

    private static bool ReadCells(TMP_InputField field, out float value)
    {
        value = 0;
        if (!WorkshopMath.TryEvaluate(field.text, out double computed) || double.IsNaN(computed) || System.Math.Abs(computed) > 4096) return false;
        value = (float)computed;
        return true;
    }

    private float SnapCell(float local, float origin) => origin + Mathf.Round((local - origin) / CameraCell) * CameraCell;

    // The default range widened to whole tiles; a room with no tiles yet gets one screen around the view centre.
    private Rect DefaultBox()
    {
        float c = CameraCell;
        var origin = GridOriginLocal;
        var screen = preview.CameraScreenLocal;
        var range = preview.DefaultCameraRect() ?? new Rect(preview.Center - screen * .5f, screen);
        float xMin = origin.x + Mathf.Floor((range.xMin - origin.x) / c + .001f) * c;
        float yMin = origin.y + Mathf.Floor((range.yMin - origin.y) / c + .001f) * c;
        float xMax = origin.x + Mathf.Ceil((range.xMax - origin.x) / c - .001f) * c;
        float yMax = origin.y + Mathf.Ceil((range.yMax - origin.y) / c - .001f) * c;
        return Rect.MinMaxRect(xMin, yMin, Mathf.Max(xMax, xMin + c), Mathf.Max(yMax, yMin + c));
    }

    private void SetCameraBox(bool useBox)
    {
        var (current, _) = CameraState;
        if (current == useBox) return;
        EndStroke();
        before = Doc.Serialize();
        Doc.cameraEdited = true;
        Doc.cameraUseBox = useBox;
        if (useBox && !WorkshopRoom.ValidCameraBox(Doc.cameraBox))
        {
            var basis = CameraBasis;
            Doc.cameraBox = basis != null && WorkshopRoom.ValidCameraBox(basis.cameraBox) ? basis.cameraBox : DefaultBox();
        }
        EndStroke();
        Draw(page);
        Say(useBox ? "박스 지정  ·  지도에서 박스를 끌어 옮기거나 가장자리를 끌어 크기를 바꿉니다" : "기본값  ·  카메라 설정의 기본 범위를 따릅니다");
    }

    private void CommitCameraBox(Rect next)
    {
        if (!WorkshopRoom.ValidCameraBox(next))
            throw new InvalidDataException("박스는 한 칸 이상, 방 기준 ±512 안이어야 합니다.");
        EndStroke();
        before = Doc.Serialize();
        Doc.cameraEdited = true; Doc.cameraUseBox = true; Doc.cameraBox = next;
        EndStroke();
        Draw(page);
    }

    // Map dragging while the panel is open. The press stores the document in before (UpdateMap); EndStroke on release
    // records one undo step for the whole drag.
    private void CameraPointer(Vector3 world, bool first)
    {
        var local = (Vector2)preview.Local(world);
        var origin = GridOriginLocal;
        float c = CameraCell;
        if (first)
        {
            var (useBox, box) = CameraState;
            bool has = useBox && WorkshopRoom.ValidCameraBox(box);
            gripFrom = local; gripBox = has ? box : default; gripEdges = 0;
            if (has)
            {
                float tolerance = preview.DragThreshold * 3f;
                bool alongY = local.y >= box.yMin - tolerance && local.y <= box.yMax + tolerance;
                bool alongX = local.x >= box.xMin - tolerance && local.x <= box.xMax + tolerance;
                if (alongY && Mathf.Abs(local.x - box.xMin) <= tolerance) gripEdges |= 1;
                else if (alongY && Mathf.Abs(local.x - box.xMax) <= tolerance) gripEdges |= 2;
                if (alongX && Mathf.Abs(local.y - box.yMin) <= tolerance) gripEdges |= 4;
                else if (alongX && Mathf.Abs(local.y - box.yMax) <= tolerance) gripEdges |= 8;
            }
            cameraGrip = gripEdges != 0 ? CameraGrip.Edges : has && box.Contains(local) ? CameraGrip.Move : CameraGrip.New;
            if (cameraGrip == CameraGrip.New) gripFrom = new Vector2(SnapCell(local.x, origin.x), SnapCell(local.y, origin.y));
            return;
        }
        if (cameraGrip == CameraGrip.None) return;
        Rect next;
        switch (cameraGrip)
        {
            case CameraGrip.New:
            {
                var point = new Vector2(SnapCell(local.x, origin.x), SnapCell(local.y, origin.y));
                // A click without a drag of at least one tile each way leaves the range alone.
                if (Mathf.Abs(point.x - gripFrom.x) < c * .5f || Mathf.Abs(point.y - gripFrom.y) < c * .5f) return;
                next = Rect.MinMaxRect(Mathf.Min(gripFrom.x, point.x), Mathf.Min(gripFrom.y, point.y),
                    Mathf.Max(gripFrom.x, point.x), Mathf.Max(gripFrom.y, point.y));
                break;
            }
            case CameraGrip.Move:
            {
                var delta = local - gripFrom;
                next = gripBox;
                next.position += new Vector2(Mathf.Round(delta.x / c) * c, Mathf.Round(delta.y / c) * c);
                break;
            }
            default:
            {
                float xMin = gripBox.xMin, xMax = gripBox.xMax, yMin = gripBox.yMin, yMax = gripBox.yMax;
                if ((gripEdges & 1) != 0) xMin = Mathf.Min(SnapCell(local.x, origin.x), xMax - c);
                if ((gripEdges & 2) != 0) xMax = Mathf.Max(SnapCell(local.x, origin.x), xMin + c);
                if ((gripEdges & 4) != 0) yMin = Mathf.Min(SnapCell(local.y, origin.y), yMax - c);
                if ((gripEdges & 8) != 0) yMax = Mathf.Max(SnapCell(local.y, origin.y), yMin + c);
                next = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
                break;
            }
        }
        if (!WorkshopRoom.ValidCameraBox(next)) return;
        Doc.cameraEdited = true; Doc.cameraUseBox = true; Doc.cameraBox = next;
        preview.CameraBox = next;
        preview.PositionOutlines();
    }

    // After the release (UpdateMap): the panel's numbers follow the dragged box.
    private void FinishCameraDrag()
    {
        if (cameraGrip == CameraGrip.None) return;
        cameraGrip = CameraGrip.None;
        Draw(page);
    }
}
#endif
