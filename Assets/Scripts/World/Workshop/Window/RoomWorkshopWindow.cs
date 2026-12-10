#if UNITY_EDITOR || LEVEL_WORKSHOP
// Workshop screens are compiled only in the editor and the Windows creator, never in the game build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed partial class RoomWorkshopWindow : MonoBehaviour
{
    public WorkshopCatalog catalog;
    // Desk·Map·Game·Compare·Passage are the level workshop. Content·Status·Items·Monsters·Minions·Home and the area header come from the in-game tool move.
    // 새 페이지는 끝에 더한다(인덱스 = 등록표·헤더 탭 순서).
    private enum Page { Desk, Map, Game, Balance, Parameters, Dialogue, Translations, Art, Compare, Passage, Content, Status, Home, Items, Monsters, Minions, Equipment, Presentation, Sound, Restaurant }
    private enum Tool { Select, Paint, Erase, Sample, Door, Enemy, Prop, Start, Stamp, Auto, Rect, Fill }
    private Page page;
    private Tool tool;
    private Canvas canvas;
    // workspace is the whole screen. content is where new widgets go: the workspace itself, or on the map page
    // the "Map panels" layer, which is the only part rebuilt while the same room stays open (see RedrawMapPanels).
    private RectTransform workspace, content, viewport, mapPanels;
    private WorkshopPreview drawnPreview;
    private (int layer,int cells) shownCoverage=(-1,0);
    private TMP_Text feedback, detail, cursorLabel;
    private Button undoButton, redoButton, removeButton;
    private WorkshopPreview preview;
    private WorkshopPreview comparison;
    private WorkshopRoom Doc => WorkshopTrial.Draft;
    private string before, notice="";
    private int layer, materialIndex, enemyIndex, propIndex, dir, listPage;
    private Vector2Int? lastCell;
    private Vector3? start;
    private bool moving;
    private Vector2 lastPointer;
    private Vector3Int? cursorCell;
    private Button zoomIn, zoomOut;
    private readonly string[] layerNames={"바닥","벽","그림자","통행 불가"};
    private readonly Vector2Int[] directions={Vector2Int.right,Vector2Int.up,Vector2Int.left,Vector2Int.down};
    private readonly string[] compass={"동","북","서","남"};
    private WorkshopCatalog.Piece[] enemies, props;
    private WorkshopCatalog.TileEntry[] palette;
    // Every unsaved room lives in its draft slot until it is saved as a prefab. 쓰기는 0.5초에 한 번으로 모은다(WorkshopDrafts.WriteSoon).
    private static void WriteRecovery(string id,string json) => WorkshopDrafts.WriteSoon(id,json);
    private static bool dirty;
    private static string[] rememberedSelection=Array.Empty<string>();
    private static Vector3? rememberedStart;
    private static (Tool,int,int,int,int) rememberedTools;
    private static string rememberedTile;
    // 삭제를 저장한 새 콘텐츠의 [파일까지 지우기] 막는 이유(문서 → 이유, null = 지울 수 있음). PurgeRow가 그릴 때마다 git을 2번 부르지 않게 기억한다.
    // 바깥(터미널·Git 도구)에서 커밋하면 달라지므로 창이 초점을 되찾을 때 비우고, 지운 문서는 PurgeContent가 뺀다.
    // 오래된 값은 버튼과 안내 줄에만 쓰인다: 실제 Purge가 PurgeBlocker를 다시 불러 확인하므로 잘못 지우는 일은 없다.
    private readonly Dictionary<string,string> purgeBlockers=new(StringComparer.Ordinal);

    private void Awake()=>RegisterPages();
    private void OnApplicationFocus(bool on){ if(on) purgeBlockers.Clear(); }
    private void Start()
    {
        WorkshopTrial.Library=catalog;
        WorkshopTuning.ForgetPlayer();   // 시험이 끝났다: 저장하지 않은 F7 플레이어 값은 다음 시험으로 넘기지 않는다
        enemies=catalog.pieces.Where(p=>p.enemy).ToArray();
        props=catalog.pieces.Where(p=>!p.enemy).ToArray();
        int archer=Array.FindIndex(enemies,e=>e.prefab.name.Contains("Range"));
        enemyIndex=Mathf.Max(0,archer);
        canvas=WorkshopUI.Canvas("Workshop canvas",25000);
        canvas.transform.SetParent(transform,false);
        // Root canvases get their logical transform from the frame camera.
        string recovered=RecoverDrafts();   // 화면을 그리기 전: 시험에서 돌아온 화면의 Open이 되살린 초안을 받는다
        // 시험에서 돌아온 순서: 층 복귀 → 콘텐츠 화면 → 방 편집 → 첫 화면(작업 종류 카드).
        if (WorkshopTrial.ReturnToFloor)
        {
            WorkshopTrial.ReturnToFloor=false; WorkshopSession.FromContent=false; Draw(Page.Game);
        }
        else if (WorkshopSession.FromContent)
        {
            WorkshopSession.FromContent=false; if(Doc!=null) RestoreMap(); RestoreContent();
        }
        else if (Doc!=null) { RestoreMap(); OpenMap(false,rememberedTile); }
        else Draw(Page.Home);
        if (recovered!=null) Say(recovered);
#if LEVEL_WORKSHOP && !UNITY_EDITOR
        Application.wantsToQuit+=WantsToQuit;
#endif
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged+=WarnUnsavedOnExit;
#endif
    }
    private void OnDisable()=>WorkshopDrafts.Flush();   // 미룬 방 임시 저장을 잃지 않게
    private void OnDestroy()
    {
        WorkshopDrafts.Flush();
#if LEVEL_WORKSHOP && !UNITY_EDITOR
        Application.wantsToQuit-=WantsToQuit;
#endif
#if UNITY_EDITOR
        UnityEditor.EditorApplication.playModeStateChanged-=WarnUnsavedOnExit;
#endif
        DisposeArt();
        comparison?.Dispose();
        preview?.Dispose();
        foreach(var texture in thumbnails.Values) Destroy(texture);
        ReleaseStampThumbnails();
        if(canvas!=null) Destroy(canvas.gameObject);
    }
    private void Draw(Page next)
    {
        var previousControl=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;   // 이미 파괴된 버튼일 수 있다: != null로만 확인한다
        bool inside=workspace!=null && previousControl!=null && previousControl.transform.IsChildOf(workspace);
        deskControl=next==Page.Desk && page==Page.Desk && inside ? previousControl.name : null;
        string kept=next==page && next!=Page.Map && inside ? FocusKey(previousControl.transform) : null;   // 같은 화면을 다시 그리면 선택을 되살린다
        var typing=previousControl!=null ? previousControl.GetComponent<TMP_InputField>() : null;
        if(typing!=null && !typing.isFocused) typing=null;
        armedRevert=null;   // [변경 취소] 첫 누름은 다시 그리지 않는다. 그 사이 편집(다시 그리기·입력칸 Input)이 있으면 다시 묻는다
        RevertPiecePreview();
        applyPiece=null; refreshers.Clear();
        bool sameRoom=next==Page.Map && page==Page.Map && workspace!=null && viewport!=null && preview!=null && preview==drawnPreview;
        if(next!=page) helpOpen=false;   // 단축키 카드는 연 화면의 것이다. 다른 화면으로 가면 닫는다(지도 ⇄ 비교 포함)
        page=next;
        // The same room stays open: keep the map picture and the name box, rebuild only the panels around them.
        if (sameRoom) { RedrawMapPanels(); RestoreTyping(typing); return; }
        if (workspace!=null) { workspace.gameObject.SetActive(false); Destroy(workspace.gameObject); }
        workspace=content=WorkshopUI.Box(canvas.transform,"Workspace",0,0,640,360,WorkshopUI.Ink).rectTransform;
        mapPanels=null; drawnPreview=null; viewport=null;
        WorkshopUI.Frame(content,"Header",0,0,640,30);
        // 방 편집은 자기 헤더(목록으로·방 편집)를 쓰고, 나머지 화면은 첫 화면·영역 헤더(Home.cs)를 쓴다.
        if (page==Page.Map)
        {
            Btn("← 목록",7,5,70,20,RequestLeave).name="목록으로 돌아가기";
            WorkshopUI.Label(content,"방 편집",84,4,80,22,15);
        }
        int tabsEnd=page==Page.Map ? 0 : DrawHeader();
        Btn("메뉴",586,5,46,20,Leave);
        if (page!=Page.Map)
        {
            var back=Btn("← 뒤로",BackX,5,50,20,Back,false,"뒤로");
            back.interactable=CanGoBack();
            HintOn(back,"뒤로  Esc · 마우스 뒤로 버튼  ·  직전 화면과 항목으로");
            // 지도의 [단축키 ?]와 같은 카드(Keymap.cs DrawHelp). 지도 밖에서는 '제작실 공통' 쪽부터 연다. 자리는 미저장 버튼 왼쪽이다.
            // 캡션은 '?'만 둔다: 탭 끝~이 버튼 사이의 위치 표시가 '… › 아이템 › <이름>'(Micro 96px)을 담아야 한다(아이템 검사 17).
            var help=Btn("?",BackX-89,5,24,20,()=>{helpOpen=!helpOpen;Draw(page);},helpOpen,"단축키");
            HintOn(help,"단축키 표  ?  ·  저장·되돌리기·뒤로 키와 시험 중 디버그 키");
        }
        DrawUnsavedButton();
        if (page==Page.Map)
        {
            try { DrawMapFrame(); }
            catch(Exception error) { Debug.LogException(error); notice="화면 일부를 그리지 못했습니다 · "+error.Message; }
            RedrawMapPanels();
            return;
        }
        // One broken entry must not leave the page half-built without its status line.
        try { pages[(int)page].Draw(); }
        catch(Exception error)
        {
            Debug.LogException(error);
            notice="화면 일부를 그리지 못했습니다 · "+error.Message;
        }
        DrawLocation(tabsEnd);                      // 화면이 헤더 줄에 둔 버튼을 피한다
        if(page!=Page.Desk) Refocus(kept);          // 방 목록은 DrawLibrary가 기존 규칙(검색→'검색' 치환, 기본 포커스)으로 고른다
        if(helpOpen) DrawHelp();                    // 단축키 카드: 페이지를 덮고, 헤더에서 여는 영역·미저장 목록은 그 위에 뜬다
        if(areaMenuOpen) DrawAreaMenu();            // 그리는 순서: 헤더 → 페이지 → 단축키 카드 → 영역·탭 넘침·미저장 목록 → 확인 모달 → 상태 줄
        if(tabMenuOpen) DrawTabMenu();
        if(unsavedOpen) DrawUnsavedList();
        if(pendingConfirm!=null) DrawConfirm();     // Draw가 몇 번 다시 돌아도 모달이 남는다
        DrawStatusLine();
        RestoreTyping(typing);
    }
    // The map page in two layers. The frame (map picture, name box, save and play) is built once per room;
    // the panels (toolbox, bottom bar, drawers, dialogs, status line) are rebuilt on every Draw(page).
    private void RedrawMapPanels()
    {
        if (mapPanels!=null) { mapPanels.gameObject.SetActive(false); Destroy(mapPanels.gameObject); }
        content=mapPanels=WorkshopUI.Rect(workspace,"Map panels",0,0,640,360);
        if (nameField!=null && !nameField.isFocused && nameField.text!=Doc.title) nameField.SetTextWithoutNotify(Doc.title);
        if (viewport!=null && viewport.TryGetComponent<RawImage>(out var image)) image.texture=preview.Frame;
        try
        {
            DrawMapPanels();
            if (savePanel) DrawSavePanel(); else if (leavePrompt) DrawLeavePrompt();
            if (pendingConfirm!=null) DrawConfirm();   // 지도에서 [메뉴]로 나갈 때 미저장 콘텐츠 확인
        }
        catch(Exception error)
        {
            Debug.LogException(error);
            notice="화면 일부를 그리지 못했습니다 · "+error.Message;
        }
        DrawStatusLine();
    }
    private void DrawStatusLine()
    {
        feedback=WorkshopUI.Label(content,StatusLine(),9,page==Page.Map ? 328 : 335,page==Page.Map ? 256 : 623,page==Page.Map ? 15 : 19);
        if (page==Page.Map)
            WorkshopUI.Label(content,"휠 확대 · 우클릭 끌기 이동 · M 자석 · ? 단축키",9,344,256,15);
    }
    // 상태 줄에 머무는 문구: 알림(notice)이 있으면 그것, 없으면 화면별 기본 안내. 호버 안내(HintOn)도 떠날 때 이 문구로 돌아간다.
    private string StatusLine() => page == Page.Passage ? "이동 범위는 착지점에서 상하좌우로 이어진 바닥 타일 기준입니다." :
        !string.IsNullOrEmpty(notice) ? notice :
        page == Page.Desk && PrefabMode ? "저장 위치  ·  "+WorkshopPrefabs.Root+"/<태그>/Variants" :
        page is Page.Desk or Page.Home ? (ProjectContentStore.Authoring ? "저장 위치  ·  프로젝트 DATA" : "프로젝트 DATA에 연결하면 콘텐츠를 편집할 수 있습니다.") : StatusHint();
    // 버튼을 가리키는 동안 상태 줄에 line을 띄운다(포인터만, 키보드 선택은 아님). 떠나거나 버튼이 사라지면 StatusLine()으로 돌아간다.
    // 지도에서는 StatusLine()이 알림 또는 MapHint()라 방 편집의 옛 동작과 같다.
    // 콘텐츠 화면의 저장은 Draw 뒤 Say한다. 다시 그린 버튼이 멈춘 포인터 아래 생기면 다음 프레임에 enter를 받으므로,
    // 2프레임 안에 띄운 알림은 덮지 않는다(떠났다 다시 오면 안내가 뜬다). 지도는 팀원 동작 그대로 둔다.
    private void HintOn(Component target,string line)
    {
        if (target==null || string.IsNullOrEmpty(line)) return;
        var hint=target.gameObject.AddComponent<WorkshopHover>();
        hint.enter=()=>{ if (feedback!=null && (page==Page.Map || string.IsNullOrEmpty(notice) || Time.frameCount-noticeFrame>2)) feedback.text=line; };
        hint.exit=()=>{ if (feedback!=null && feedback.text==line) feedback.text=StatusLine(); };
    }
    // 상태 줄 기본 안내. 지도는 도구 안내이고, 그 밖의 화면은 PageEntry에 연결된 키(Save·Draft·Trial)로 만든다.
    private string StatusHint()
    {
        if(page==Page.Map) return MapHint();
        var e=pages[(int)page];
        return string.Join(" · ",new[]{ e.Save!=null ? "Ctrl+S 저장" : null, e.Draft!=null ? "Ctrl+Z 되돌리기" : null, e.Trial!=null ? "F6 시험" : null }.Where(s=>s!=null));
    }
    // A redraw while someone is typing puts the caret back in the rebuilt box of the same name.
    private void RestoreTyping(TMP_InputField typed)
    {
        if (typed==null || workspace==null) return;
        string name=typed.name; int caret=typed.caretPosition;
        var again=workspace.GetComponentsInChildren<TMP_InputField>(true).FirstOrDefault(f=>f.name==name && f!=typed);
        if (again==null || !again.interactable || !again.gameObject.activeInHierarchy) return;
        again.Select(); again.ActivateInputField();
        StartCoroutine(PlaceCaret(again,caret));
    }
    private static System.Collections.IEnumerator PlaceCaret(TMP_InputField field,int caret)
    {
        yield return null;
        if (field==null || !field.isFocused) yield break;
        field.caretPosition=field.selectionAnchorPosition=field.selectionFocusPosition=Mathf.Clamp(caret,0,field.text.Length);
    }
    private const int BackX=532;   // [← 뒤로]: 메뉴 버튼 왼쪽. 미저장은 그 왼쪽이다. 방 편집은 자기 헤더(← 목록)를 쓰므로 그리지 않는다
    // id는 GameObject 이름이 된다. 검사가 이름으로 누르므로 캡션이 바뀌어도 이름은 고정한다.
    private Button Btn(string title,int x,int y,int w,int h,Action action,bool selectedTab=false,string id=null) =>
        WorkshopUI.Button(content,title,x,y,w,h,()=>Safe(action),selectedTab,id);
    // 검색칸(방 목록·재료 목록·콘텐츠 목록·처음 화면 찾기 공용). apply는 앞뒤 공백을 뗀 검색어를 받는다(×는 "").
    // hint: 빈 칸 안내(placeholder, 칸 안 5px·Small). clear: 검색어가 있으면 칸 오른쪽 끝 16px ×(id "검색어 지우기").
    // count≥0: 검색어가 있으면 × 왼쪽에 맞는 개수 "n개"(Micro, 이름 "검색 건수"). 방 편집 목록은 건수를 목록 아래에 따로 쓴다.
    // submitOnly: Enter(와 화면의 [검색])로만 적용한다(방 편집 목록). 아니면 칸을 떠날 때도 적용하고, 같은 검색어면 다시 그리지 않는다.
    private TMP_InputField SearchBox(string name,string query,int x,int y,int w,int h,Action<string> apply,string hint=null,int count=-1,bool clear=true,bool submitOnly=false)
    {
        var field=Input(name,query,x,y,w,h);
        if(hint!=null){ field.placeholder=WorkshopUI.Label(field.transform,hint,5,0,w-10,h); field.ForceLabelUpdate(); }
        if(submitOnly) field.onSubmit.AddListener(_=>Safe(()=>apply(field.text.Trim())));
        else field.onEndEdit.AddListener(v=>{ if(v.Trim()!=query) Safe(()=>apply(v.Trim())); });
        if(query.Length==0) return field;
        if(clear) Btn("×",x+w-18,y+(h-16)/2,16,16,()=>apply(""),false,"검색어 지우기");
        if(count>=0)
        {
            var shown=WorkshopUI.Label(field.transform,count+"개",(clear ? w-20 : w-4)-30,0,30,h,8);
            shown.name="검색 건수"; shown.alignment=TextAlignmentOptions.MidlineRight; shown.color=WorkshopUI.Mint;
        }
        return field;
    }
    // A button that steps through values: click goes forward, right-click goes back.
    private Button Stepper(string title,int x,int y,int w,int h,Action<int> step)
    {
        var button=Btn(title,x,y,w,h,()=>step(1));
        button.gameObject.AddComponent<WorkshopRightClick>().action=()=>Safe(()=>step(-1));
        return button;
    }
    private static int StepWrap(int value,int count) => (value%count+count)%count;
    private void Safe(Action action)
    {
        try { action(); }
        catch(Exception ex) { Say(ex.Message); Debug.LogWarning("[Workshop] "+ex.Message); }
    }
    private int noticeFrame=-9;   // Say한 프레임(HintOn이 방금 알림을 덮지 않게)
    private void Say(string message) { notice=message; noticeFrame=Time.frameCount; if(feedback!=null) feedback.text=message; }
    private void Navigate(Page next)
    {
        CloseMap(); listPage=0; drawer=false; encounterOpen=false; areaMenuOpen=false; tabMenuOpen=false; trialPairOpen=false; notice="";
        pendingDelete=null; savePanel=false; leavePrompt=false; Draw(next);
    }
    // 방은 저장 전에도 임시 저장 칸에 남는다. 확인하는 것은 콘텐츠(수치·대사·번역·아트) 미저장뿐이다.
    private void Leave()=>ConfirmUnsaved(()=>
    {
        CloseMap(); WorkshopTrial.Draft=null; WorkshopTrial.Undo.Clear(); WorkshopTrial.Redo.Clear(); ForgetHistory();
        UnityNote.SceneLoader.Load("StartScene");
    });
    // Rooms are edited as prefabs inside the Unity editor. The Windows creator keeps the content tools only.
    private void DrawLibrary(string deskControl)
    {
        if (PrefabMode) DrawRoomList(deskControl);
        else DrawDesk(deskControl);
    }
    private void SaveAllDocuments()
    {
        if(!ProjectContentStore.Authoring)return;
        CommitPendingInputs();
        if(page==Page.Map && Doc!=null) FinishMapEdits();
        // The room is already kept in its draft slot; saving it as a prefab needs a name and tag.
        if(floorSettings!=null)
        {
            if(routeDraft!=null) floorSettings.ApplyTutorialOrder(routeDraft,catalog);
            floorSettings.Save(); routeDraft=null;
        }
        // 입력만 하고 '적용'을 안 누른 값. 층을 저장한 뒤에 두어 잘못된 숫자 하나가 앞 단계를 막지 않게 한다.
        if(dataField!=null) AcceptParameter();
        var skipped=DraftStore.SaveAll();
        // 페이지 저장도 하나가 실패해도 다음 페이지를 저장한다. 실패한 페이지는 Dirty로 남아 '모두 저장 후 계속'이 나가기를 계속 막는다.
        foreach(var entry in pages)
            if(entry.Title!=null && entry.Dirty())
                try{ entry.Save(); }
                // 페이지 저장은 데이터 오류 말고도 '비교한 뒤 저장하세요'(SaveArt) 같은 InvalidOperationException을 던진다. Safe와 같이 모두 받는다.
                catch(Exception e){ skipped.Add(entry.Title+" · "+e.Message); Debug.LogWarning("[Workshop] "+entry.Title+" · "+e.Message); }
        Draw(page);
        Say(skipped.Count==0 ? "열린 제작 문서를 모두 저장했습니다." : "저장하지 못한 문서: "+string.Join(", ",skipped));
    }
    // 화면 전체의 키 입력. 지도 입력은 지도 페이지의 Keys(UpdateMap, Input.cs)가 맡는다.
    private void Update()
    {
        DraftStore.Tick(); WorkshopDrafts.Tick();
        // The coverage of the working layer belongs to the map page; the comparison and passage views hide it.
        if(preview!=null) preview.ShowCoverage(page==Page.Map);
        var keys=Keyboard.current;
        if(pendingConfirm!=null){ if(keys!=null && keys.escapeKey.wasPressedThisFrame){ pendingConfirm=null; Draw(page); } return; }   // 미저장 확인 모달
        if(areaMenuOpen){ if(keys!=null && keys.escapeKey.wasPressedThisFrame){ areaMenuOpen=false; Draw(page); } return; }        // 영역 전환 목록: 지도 입력도 멈춘다
        if(tabMenuOpen){ if(keys!=null && keys.escapeKey.wasPressedThisFrame){ tabMenuOpen=false; Draw(page); } return; }          // 화면 고르기 목록도 같다
        var entry=pages[(int)page];
        // Esc·마우스 뒤로(방 편집 밖): 맨 위 팝업 → 미저장 목록 → 인라인 편집이 없을 때 뒤로. 방 편집의 Esc·나가기는 지도 입력(UpdateMap)이 그대로 쓴다.
        bool escape=keys!=null && keys.escapeKey.wasPressedThisFrame;
        if(page!=Page.Map && (escape || Mouse.current?.backButton.wasPressedThisFrame==true))
        {
            if(WorkshopUI.CloseOverlay()) return;
            if(unsavedOpen){ unsavedOpen=false; Draw(page); return; }
            if(helpOpen){ helpOpen=false; Draw(page); return; }
            if(trialPairOpen){ trialPairOpen=false; Draw(page); return; }
            if(!EditingInline()){ Safe(Back); return; }
        }
        // 키보드가 없어도(검사가 가상 키보드를 뺀 뒤) 지도 포인터 입력은 돌아야 한다.
        if(keys==null){ entry.Keys?.Invoke(); return; }
        bool ctrl=keys.ctrlKey.isPressed, shift=keys.shiftKey.isPressed;
        if(ctrl && shift && keys.sKey.wasPressedThisFrame && ProjectContentStore.Authoring){Safe(SaveAllDocuments);return;}
        if(page!=Page.Map)
        {
            // ? 단축키 카드(입력 중이 아닐 때). 카드가 열린 동안 화면 키는 쉰다(지도 카드와 같다. 모두 저장은 위에서 이미 돈다).
            if(keys.slashKey.wasPressedThisFrame && !InputFocused()){ helpOpen=!helpOpen; Draw(page); return; }
            if(helpOpen) return;
            if(ctrl && !shift && keys.sKey.wasPressedThisFrame && entry.Save!=null){CommitPendingInputs();Safe(entry.Save);return;}
            if(!InputFocused())
            {
                var draft=entry.Draft?.Invoke();
                bool redo=keys.yKey.wasPressedThisFrame || shift && keys.zKey.wasPressedThisFrame;
                if(draft!=null && ctrl && (keys.zKey.wasPressedThisFrame || keys.yKey.wasPressedThisFrame))
                {
                    string[] none={"더 되돌릴 것이 없습니다.","다시 실행할 것이 없습니다."};   // 지도 History와 같은 문구
                    // notice는 화면을 옮길 때까지 남는다. 되돌리기가 다시 되면 '없습니다' 안내만 걷는다(지도는 OpenMap이 비운다).
                    if(redo ? DraftStore.Redo(draft) : DraftStore.Undo(draft)){ if(Array.IndexOf(none,notice)>=0) notice=""; Draw(page); }
                    else Say(none[redo ? 1 : 0]);
                    return;
                }
                if(ctrl && keys.fKey.wasPressedThisFrame){OpenFind();return;}
                if(keys.f6Key.wasPressedThisFrame && entry.Trial!=null){Safe(entry.Trial);return;}
            }
        }
        entry.Keys?.Invoke();
    }
    // 방 목록: Esc가 삭제 확인을 닫는다.
    private void DeskKeys()
    {
        var keys=Keyboard.current;
        if(pendingDelete!=null && keys!=null && keys.escapeKey.wasPressedThisFrame) {pendingDelete=null;Draw(page);}
    }
    // 선택 객체는 Draw가 방금 파괴한 버튼일 수 있다. is 패턴과 ?.는 Unity의 가짜 null을 거르지 못하므로 != null로 확인한다.
    private static TMP_InputField FocusedInput()
    {
        var go=UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        return go!=null && go.TryGetComponent<TMP_InputField>(out var field) && field.isFocused ? field : null;
    }
    // 시험 장면의 WorkshopReturn·WorkshopTuning도 같은 판정으로 플레이어 입력을 멈춘다.
    internal static bool InputFocused()=>FocusedInput()!=null;
    private static void CommitPendingInputs()=>FocusedInput()?.DeactivateInputField();   // onEndEdit로 인라인 입력을 확정한다
}
#endif
