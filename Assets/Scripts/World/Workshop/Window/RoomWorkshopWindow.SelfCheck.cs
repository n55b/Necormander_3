#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

// Editor-only self check for the room workshop ("자동 점검").
// Started from Tools/제작실/자동 점검. It builds its own throwaway room, works only inside a temporary
// folder (drafts and stamps), restores every option it touches, and shows a pass/fail list at the end.
// The user's rooms, drafts and stamps are never read for writing: the folders are swapped before the first step.
// -Suite Workshop (WorkshopSelfCheckMenu.RunBatch) runs it in the isolated verification copy: after the rooms it also runs the
// status, item, monster, minion, equipment, presentation and sound screen checks, which save to that copy's DATA, and exits 0 or 1.
// In batch mode every result line is appended to Logs/Verification/workshop-self-check.txt as it happens, so a hang or crash keeps the lines so far.
public sealed partial class RoomWorkshopWindow
{
    internal WorkshopPreview CheckPreview => preview;
    internal WorkshopRoom CheckDoc => Doc;
    internal WorkshopCatalog CheckCatalog => catalog;
    internal WorkshopCatalog.Piece[] CheckProps => props;
    internal float CheckCell => CellLocal;
    internal float CheckGapCells => ScatterGapCells;
    internal int CheckStampCount => stamp.Count;
    internal Vector2Int CheckPivot => StampPivot;

    internal void CheckOpen(WorkshopRoom room) => Begin(room, true);
    internal void CheckRebuild() => Rebuild(true);   // 점검은 문서를 직접 고친 뒤(칸 지우기·타일 직접 놓기 포함) 부르므로 늘 처음부터 다시 만든다
    internal void CheckBeginStroke() => before = Doc.Serialize();
    internal void CheckEndStroke() => EndStroke();
    internal void CheckUndo() => History(false);
    internal string CheckWarnings() => RoomWarnings();
    internal void CheckTool(string name) { SetTool((Tool)Enum.Parse(typeof(Tool), name)); Draw(page); }
    internal void CheckLayer(int value) => SetLayer(value);
    internal void CheckTurn(int mode) => TransformStamp(mode);
    internal void CheckPlay() { playWarned = true; Play(); }
    // 시험 관문 점검: 복구 파일이 없는 Title 페이지 하나(번역 새 키 입력 중)를 DATA에 쓰지 않고 미저장으로 만든다.
    internal void CheckDirtyTitle(bool on) => creatingTranslation = on;
    internal bool CheckTitleDirty => pages.Any(p => p.Title != null && p.Dirty());

    internal void CheckScatter(bool on, IEnumerable<int> chosen, int density, int spacing)
    {
        scatter = on; scatterSet.Clear();
        foreach (int i in chosen) scatterSet.Add(i);
        scatterDensity = ScatterStep(density.ToString()); scatterSpacing = ScatterStep(spacing.ToString()); Draw(page);
    }

    internal void CheckRub(Vector3 world, bool first) { scatterReady = 0; ScatterPointer(world, first); }

    internal void CheckSample(Vector2Int from, Vector2Int to)
    {
        stamp.Clear(); sampling = true; sampleStart = from;
        FinishArea(true, preview.Map(layer).GetCellCenterWorld((Vector3Int)to));
    }

    internal List<(Vector2Int offset, Matrix4x4 matrix, TileBase tile)> CheckStampCells =>
        stamp.Select(s => (s.Offset, s.Tile.transform, s.Tile.tile)).ToList();

    internal void CheckGhost(Vector3Int cell)
    {
        ghostKey = null;
        var map = preview.Map(layer);
        UpdateCursorPreview(map, map.GetCellCenterWorld(cell), true);
    }

    // 조립·칠하기 점검(X13): 타일 재료 고르기, 사각형·지우기(PaintCells)와 채우기를 편집 한 번씩으로, 점검 전 문서로 되돌리기.
    internal void CheckUseTile(string id) => UseQuick(new QuickMaterial('t', id));
    internal void CheckPaintArea(Vector2Int lo, Vector2Int hi, bool erase)
    {
        var cells = new List<Vector2Int>();
        for (int y = lo.y; y <= hi.y; y++) for (int x = lo.x; x <= hi.x; x++) cells.Add(new Vector2Int(x, y));
        before = Doc.Serialize();
        PaintCells(preview.Map(layer), cells, erase);
        EndStroke();
    }
    internal void CheckFill(Vector2Int cell) { before = Doc.Serialize(); Fill(preview.Map(layer), cell); EndStroke(); }
    internal void CheckRestore(string snapshot)
    {
        WorkshopTrial.Draft = JsonUtility.FromJson<WorkshopRoom>(snapshot);
        WorkshopTrial.Undo.Clear(); WorkshopTrial.Redo.Clear();
        WriteRecovery(Doc.id, snapshot);
        Rebuild();
    }

    internal void CheckStampAt(Vector3Int cell)
    {
        before = Doc.Serialize();
        StampPointer(preview.Map(layer), (Vector2Int)cell, true);
        EndStroke();
    }

    internal string CheckSaveStamp(string title)
    {
        var doc = new WorkshopStamp { title = title, layer = layer };
        foreach (var s in stamp)
            doc.cells.Add(new WorkshopStamp.Sample { offset = s.Offset, tile = s.Id, matrix = s.Tile.transform, color = s.Tile.color });
        Directory.CreateDirectory(WorkshopStamp.Folder);
        doc.Save(catalog);
        return Directory.GetFiles(WorkshopStamp.Folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc)
            .First(f => File.ReadAllText(f).Contains(title));
    }

    internal void CheckOpenLibrary() { tool = Tool.Stamp; drawer = true; palettePage = 0; Draw(page); }
    internal bool CheckDeletePending => pendingStampDelete != null;

    internal void CheckFinish()
    {
        stamp.Clear(); scatter = false; scatterSet.Clear(); drawer = false; pendingStampDelete = null;
        CloseMap();
        WorkshopTrial.Draft = null;
        WorkshopTrial.Undo.Clear(); WorkshopTrial.Redo.Clear();
        ForgetHistory();   // 점검이 지나간 화면(임시 방 등)이 뒤로가기 기록에 남지 않게
    }

    internal void CheckShowList() => Draw(Page.Desk);
    // 실패한 콘텐츠 검사 단계 뒤(WorkshopSelfCheck.Recover): 떠 있는 확인 모달·고르기 창, Title 페이지(플레이어 수치 등), 콘텐츠 초안과 그 복구 파일을 비운다.
    // 남겨 두면 다음 단계의 F6이 시험 관문 모달에 막히거나 Esc가 모달을 닫는다.
    internal void CheckResetContent()
    {
        WorkshopUI.CloseOverlay();
        pendingConfirm = null; trialGate = false; armedRevert = null;
        ResetPages(); DraftStore.Discard();
    }

    internal RawImage CheckViewport => viewport != null ? viewport.GetComponent<RawImage>() : null;
    internal TMPro.TMP_InputField CheckNameField => nameField;
    internal RectTransform CheckPanels => mapPanels;
    internal void CheckRedraw() => Draw(page);
    internal string CheckStatusLine => feedback != null ? feedback.text : null;
    internal string CheckNotice => notice;   // Draw가 그리기 실패를 '화면 일부를 그리지 못했습니다 · …'로 남기는 곳
    internal void CheckSay(string message) => Say(message);
    internal void CheckShowContent() { CheckFinish(); Navigate(Page.Content); }   // 게임 콘텐츠 허브: 문서를 열지 않으므로 DATA·초안이 그대로다
    internal void CheckRecover() { if (RecoverDrafts() is string n) Say(n); }

    internal string[] CheckStrip => QuickStrip().Select(s => (s.favorite ? "*" : "") + s.material.Key).ToArray();
    internal void CheckRemember(char kind, string id, int layerIndex) => RememberQuick(new QuickMaterial(kind, id, layerIndex));
    internal string CheckCurrentMaterial => CurrentMaterial?.Key;
    internal string CheckToolName => tool.ToString();
    internal void CheckPinCurrent() { if (CurrentMaterial.HasValue) ToggleFavorite(CurrentMaterial.Value); Draw(page); }
    internal RectTransform CheckMapRect => viewport;
    internal int CheckMapX => MapLeft;
    internal int CheckMapWidth => MapWidth;
    internal void CheckToggleStrip() => ToggleStrip();
    internal void CheckToggleList() => ToggleMaterialList();
    internal bool CheckDrawer => drawer;
    internal int CheckListKind => paletteKind;
    internal void CheckPickListEntry(int kind, int n) { paletteKind = kind; UseQuick(PaletteEntries(kind)[n].material); }
    internal void CheckOpenComparison() => OpenComparison();
    internal void CheckCloseComparison() => CloseComparison();
    internal bool CheckOnComparison => page == Page.Compare && comparison != null;
    internal bool CheckComparisonKeys => pages[(int)Page.Compare].Keys != null;
    internal void CheckCompareZoom(bool left, int delta) => CompareZoom(left ? comparison : preview, new Vector2(.3f, .6f), delta);
    internal void CheckComparePan(bool left) => ComparePanBy(left ? comparison : preview, new Vector2(.5f, .5f), new Vector2(.3f, .4f));
    internal (Vector2 center, int zoom, Vector2 otherCenter, int otherZoom) CheckCompareViews =>
        (preview.Center, preview.Zoom, comparison.Center, comparison.Zoom);
    // 연결 미리보기: 출구가 있는 첫 방향으로 연다(지도 [연결 미리보기]는 고른 방향에 출구가 있을 때만 눌린다).
    internal bool CheckOpenPassage()
    {
        int door = Array.FindIndex(directions, d => preview.HasDoor(d));
        if (door < 0) return false;
        dir = door; OpenPassage(); return true;
    }
    internal void CheckClosePassage() => ClosePassage();
    internal bool CheckOnPassage => page == Page.Passage && comparison != null;
    internal bool CheckPassageKeys => pages[(int)Page.Passage].Keys != null;
    internal (RectTransform before, RectTransform after) CheckPassagePanes => (passageBefore, passageAfter);
    internal TMPro.TMP_InputField CheckInput(string name) => workspace.GetComponentsInChildren<TMPro.TMP_InputField>(false).FirstOrDefault(f => f.name == name);
    internal string CheckText(string name) => workspace.GetComponentsInChildren<TMPro.TMP_Text>(false).FirstOrDefault(t => t.name == name)?.text;
    // "Waves" for a normal fight, "Elite"/"Boss" for the test opponent picker, "" when the panel is closed.
    internal string CheckEncounter => !encounterOpen ? "" : FoeRoomType?.ToString() ?? "Waves";
    internal void CheckCloseEncounter() { encounterOpen = false; Draw(page); }
    internal bool CheckCameraOpen => cameraOpen;
    // One map drag in the camera panel, from press to release, as UpdateMap runs it.
    internal void CheckCameraDrag(Vector2 from, Vector2 to)
    {
        before = Doc.Serialize();
        CameraPointer(preview.World(from), true);
        CameraPointer(preview.World(to), false);
        EndStroke(); FinishCameraDrag();
    }
    internal List<EnemyMinionDataSO> CheckTrialFoes(RoomType type) => TrialFoes(type);
    internal void CheckSelect(string pieceId) { selection.Clear(); selection.Add(pieceId); RefreshSelection(); Draw(page); }
    // 무결성 점검: 클립보드에 배치물 하나만 두고 Ctrl+V와 같은 길로 붙인다 / 고른 배치물을 방향키 한 칸만큼 민다.
    internal void CheckPaste(string id, Vector3 local) { clipboard.Clear(); clipboard.Add((id, local)); PasteClipboard(); }
    internal void CheckNudge(Vector2 direction) => Nudge(direction, false);
    internal ScriptableObject CheckMonsterSource => MonsterViewDraft?.entry.source;   // 몬스터 화면 지금 보기에서 고른 항목(적·군집·패턴)
    internal Button CheckButton(string name) => workspace.GetComponentsInChildren<Button>(false).FirstOrDefault(b => b.name == name);
    // 영역 헤더 줄(y 0~30)의 게임 콘텐츠 탭 버튼(허브 id "게임 콘텐츠"·"탭/…"). 게임 콘텐츠는 [화면 고르기] 목록이라 늘 비어야 한다(화면 검사가 확인한다).
    // 목록의 행(Frame 자식)은 이름이 같아도 헤더 탭이 아니다(content 직계만 센다).
    internal Button[] CheckHeaderTabs => workspace.GetComponentsInChildren<Button>(false)
        .Where(b => (b.name == "게임 콘텐츠" || b.name.StartsWith("탭/", StringComparison.Ordinal)) && b.transform.parent == content && ((RectTransform)b.transform).anchoredPosition.y > -30)
        .OrderBy(b => ((RectTransform)b.transform).anchoredPosition.x).ToArray();
    internal bool CheckTabMenu => tabMenuOpen;
    // [화면 고르기] 목록의 행 id(위에서부터). 목록이 닫혀 있으면 빈 배열.
    internal string[] CheckScreenMenu => workspace.GetComponentsInChildren<Button>(false).Where(b => b.transform.parent.name == "Tab menu")
        .OrderByDescending(b => ((RectTransform)b.transform).anchoredPosition.y).Select(b => b.name).ToArray();
    // 묶음 화면(화면·연출, 사운드 화면이면 사운드)의 지금 보기 목록(검색 반영)과 고른 묶음("<문서>|<키>"). 화면·연출·사운드 검사가 읽는다.
    private GroupScreen CheckScreen => page == Page.Sound ? sound : page == Page.Restaurant ? restaurant : presentation;
    internal (string document, string key, string title, string[] paths)[] CheckGroups =>
        CheckScreen.rows?.Select(g => (g.entry.Document, g.key, g.title, g.paths.ToArray())).ToArray() ?? Array.Empty<(string, string, string, string[])>();
    internal string CheckGroup => CheckScreen.group?.Id;
    internal string CheckView => CheckScreen.views[CheckScreen.view].name;
    internal int CheckSoundClips => SoundClips().Length;   // 사운드 전체 음원 보기의 행 수(검색 반영)
    internal string CheckSoundClip => soundClip;
    internal bool CheckHelpOpen => helpOpen;
    internal string CheckPage => page.ToString();
    // 번역 화면: 표 고르기로 돌아간다(← 뒤로와 같은 정리) / 지금 연 표 "<컬렉션 이름>/<키 수>", 표 고르기 중이면 null.
    internal void CheckTranslationPicker() { translation = null; creatingTranslation = false; translationTable = null; Draw(page); }
    internal string CheckTranslationTable => translationTable != null ? translationTable.TableCollectionName + "/" + translationTable.Count : null;
    // 헤더 위치 표시의 논리 경로. 그려진 라벨은 탭 여섯이면 숨고(DrawLocation) 켜진 탭 이름표가 같은 글을 보인다. 아이템·몬스터·소환수·장비 검사가 읽는다.
    internal string CheckLocation => string.Join(" › ", Location());
    // 장비 화면에서 고른 장비의 경고 제목(경고 줄은 첫 경고만 보인다). 장비 검사 7이 읽는다.
    internal string[] CheckEquipmentWarnings => page == Page.Equipment && equipDraft != null ? EquipmentWarnings(equipDraft.entry).Select(w => w.title).ToArray() : Array.Empty<string>();
    // The help card's page buttons ("도움말 <쪽>", not [닫기]) left to right.
    internal string[] CheckHelpPages => workspace.GetComponentsInChildren<Button>(false)
        .Where(b => b.name.StartsWith("도움말 ", StringComparison.Ordinal) && b.name != "도움말 닫기")
        .OrderBy(b => ((RectTransform)b.transform).anchoredPosition.x).Select(b => b.name.Substring("도움말 ".Length)).ToArray();
    // The material list's kind tabs ("재료 종류 <kind>") left to right, so index = paletteKind.
    internal string[] CheckKindTabs => workspace.GetComponentsInChildren<Button>(false)
        .Where(b => b.name.StartsWith("재료 종류 ", StringComparison.Ordinal))
        .OrderBy(b => ((RectTransform)b.transform).anchoredPosition.x).Select(b => b.name).ToArray();
    internal bool CheckShows(string text) => workspace.GetComponentsInChildren<TMPro.TMP_Text>(false).Any(t => t.text == text);
    internal int CheckEmptySlots => workspace.GetComponentsInChildren<RectTransform>(true).Count(r => r.name.StartsWith("빈 재료 칸"));
    internal void CheckClickSlot(int number)
    {
        var slot = workspace.GetComponentsInChildren<Button>(true).First(b => b.name == "재료 칸 " + number);
        slot.onClick.Invoke();
    }
}

internal sealed class WorkshopSelfCheck : MonoBehaviour
{
    internal const string PendingKey = "WorkshopSelfCheck.Pending";
    private const string Title = "자동 점검 방";

    private readonly List<(bool ok, string name, string detail)> results = new();
    private string root, roomId, tileId;
    private bool juice, walk, background, cleaned;
    // String PlayerPrefs a step changes as a side effect, such as the "last opened" time of a real room or content document,
    // with the value before the check (null = no key). Cleanup puts them all back.
    private readonly Dictionary<string, string> prefsBefore = new();
    private void KeepPref(string key)
    {
        if (!prefsBefore.ContainsKey(key)) prefsBefore[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
    }
    private TileBase floorTile;
    private string userSnapshot, favorites, recent, recentWork;
    private int stripOpen = 1;

    // Names, sizes and times of the user's drafts and stamps, compared before and after the check.
    private static string UserData()
    {
        WorkshopDrafts.Flush();   // 미룬 방 임시 저장을 먼저 쓴다: 전후 비교에 늦은 쓰기가 끼지 않게
        string List(string folder) => !Directory.Exists(folder) ? "-" : string.Join(";", Directory.GetFiles(folder)
            .OrderBy(f => f).Select(f => Path.GetFileName(f) + "@" + File.GetLastWriteTimeUtc(f).Ticks + "/" + new FileInfo(f).Length));
        return List(WorkshopDrafts.Folder) + "|" + List(DraftStore.UserFolder) + "|" + List(WorkshopStamp.Folder) + "|" + WorkshopPreview.Juice + WorkshopTrial.WalkMode +
            "|" + PlayerPrefs.GetString(RoomWorkshopWindow.FavoritesKey, "") + "|" + PlayerPrefs.GetString(RoomWorkshopWindow.RecentKey, "") +
            "|" + PlayerPrefs.GetInt(RoomWorkshopWindow.StripOpenKey, 1) + "|" + PlayerPrefs.GetString(RoomWorkshopWindow.RecentWorkKey, "");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (!UnityEditor.SessionState.GetBool(PendingKey, false)) return;
        UnityEditor.SessionState.SetBool(PendingKey, false);
        var go = new GameObject("Workshop self check");
        DontDestroyOnLoad(go);
        go.AddComponent<WorkshopSelfCheck>();
    }

    private static RoomWorkshopWindow Window => FindObjectOfType<RoomWorkshopWindow>();

    // -Suite Workshop reads the exit code; the list sits next to the other verification logs (relative to the project root).
    private const string ResultFile = "Logs/Verification/workshop-self-check.txt";
    private void Pass(string name, string detail) => Add(true, name, detail);
    private void Fail(string name, string detail) => Add(false, name, detail);
    // 배치에서는 줄마다 바로 파일에 덧붙인다: 점검이 멈추거나 편집기가 죽어도(스위트 시간 초과) 거기까지의 결과가 남는다(D1-017).
    private void Add(bool ok, string name, string detail)
    {
        results.Add((ok, name, detail));
        if (Application.isBatchMode) File.AppendAllText(ResultFile, Line(ok, name, detail) + "\n");
    }
    private static string Line(bool ok, string name, string detail) => (ok ? "통과 · " : "실패 · ") + name + (detail.Length > 0 ? " — " + detail : "");
    // 측정 줄(Phase 4 X27W-0): 통과·실패와 무관하고 요약 개수에도 들지 않는다. Debug.Log는 결과 파일에 남지 않으므로 배치에서는 '정보 · ' 줄로 덧붙인다.
    // 화면 검사(WorkshopMinionCheck 등)도 이 줄을 쓴다. 단독 배치 실행에서도 쓰이게 폴더를 만든다.
    internal static void Info(string line)
    {
        Debug.Log("[자동 점검] " + line);
        if (!Application.isBatchMode) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ResultFile));
        File.AppendAllText(ResultFile, "정보 · " + line + "\n");
    }
    // 다시 그리기 비용(X27W-0): 지금 화면을 20번 다시 그려 1회 ms(중앙값·p95·최장)와 1회당 칸 트리 재구성(ProjectParameters.Traversals)·
    // 이름표 캔버스 탐색(WorkshopTooltip.Lookups)·git 실행(ProjectGit.Runs) 수를 정보 줄로 남긴다. DATA에 쓰지 않는다.
    // 한 번 그릴 때마다 한 프레임을 넘긴다: Draw는 옛 화면을 SetActive(false)·지연 Destroy만 하므로 한 프레임에 몰아 그리면 캔버스에
    // 꺼진 사본이 쌓이고, WorkshopTip.OnDisable → WorkshopTooltip.Hide의 GetComponentInChildren(true)가 그 사본까지 훑어 k번째 그리기가
    // k배로 부푼다. 그래서 시작과 매번 뒤에 yield해 실제 클릭처럼 지금 화면 하나만 있는 상태에서 잰다(끝의 yield는 다음 단계의 열기 시간도 깨끗이 둔다).
    // 개수는 CheckRedraw 호출 구간만 더한다(프레임 사이 다른 갱신이 섞이지 않게). 지연 Destroy 비용은 들지 않는다.
    // git 0 판정은 배치에서만 Run으로 남긴다: 배치 복사본 DATA에는 삭제 표시(removed.json)가 없고 화면 열기는 콘텐츠 단계보다 먼저라
    // 삭제된 새 콘텐츠의 상세(PurgeRow, 첫 그리기에만 git 2번 — 이후는 purgeBlockers 캐시)를 여는 화면이 없다. 메뉴 실행은 사용자 창 상태가 그 상세를 열고 있을 수 있어 줄만 남긴다.
    private IEnumerator DrawCheck(string name, string extra = "")
    {
        const int N = 20;
        var ms = new double[N];
        int traversals = 0, lookups = 0, git = 0;
        string failure = null;
        yield return null;   // 직전 클릭·다시 그리기가 남긴 꺼진 화면을 먼저 지운다
        for (int i = 0; i < N && failure == null; i++)
        {
            var window = Window;
            if (window == null) { failure = "제작실 화면을 찾지 못했습니다."; break; }
            int t = ProjectParameters.Traversals, l = WorkshopTooltip.Lookups, g = ProjectGit.Runs;
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                window.CheckRedraw();
                ms[i] = clock.Elapsed.TotalMilliseconds;
            }
            catch (Exception ex) { failure = ex.GetType().Name + ": " + ex.Message; }
            traversals += ProjectParameters.Traversals - t; lookups += WorkshopTooltip.Lookups - l; git += ProjectGit.Runs - g;
            yield return null;
        }
        float gitPer = git / (float)N;
        if (failure == null)
        {
            Array.Sort(ms);
            // p95는 20개 중 19번째(nearest-rank).
            Info($"그리기 · {name} median={(ms[N / 2 - 1] + ms[N / 2]) / 2:0.00}ms p95={ms[18]:0.00} max={ms[N - 1]:0.00} " +
                 $"traversals/redraw={traversals / (float)N:0.##} lookups/redraw={lookups / (float)N:0.##} git/redraw={gitPer:0.##}{extra}");
        }
        if (Application.isBatchMode) Run("그리기 · " + name + " · git 0", () => failure ?? (git == 0 ? null : "다시 그리기 한 번에 git " + gitPer + "번"));
        else if (failure != null) Info("그리기 · " + name + " 측정 실패 · " + failure);
    }
    private static int FileCount(string folder) { WorkshopDrafts.Flush(); return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.json").Length : 0; }
    private void Run(string name, Func<string> body)
    {
        try
        {
            string failure = body();
            if (failure == null) Pass(name, ""); else Fail(name, failure);
        }
        catch (Exception ex) { Fail(name, ex.GetType().Name + ": " + ex.Message); }
    }

    private static IEnumerator Until(Func<bool> condition, float seconds)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            bool done;
            try { done = condition(); } catch { done = false; }
            if (done) yield break;
            yield return null;
        }
    }

    private static IEnumerator Pause(float seconds)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end) yield return null;
    }

    private void Awake()
    {   // Boot의 AddComponent 안 = 창 Start보다 먼저: 창 시작의 초안 복구가 사용자 폴더를 읽지 않게
        root = Path.Combine(Application.temporaryCachePath, "WorkshopSelfCheck", Guid.NewGuid().ToString("N"));
        DraftStore.TestFolder = Path.Combine(root, "Content");
    }

    private IEnumerator Start()
    {
        if (Application.isBatchMode) { Directory.CreateDirectory(Path.GetDirectoryName(ResultFile)); File.Delete(ResultFile); }
        background = Application.runInBackground;
        Application.runInBackground = true;
        juice = WorkshopPreview.Juice; walk = WorkshopTrial.WalkMode;
        favorites = PlayerPrefs.GetString(RoomWorkshopWindow.FavoritesKey, "");
        recent = PlayerPrefs.GetString(RoomWorkshopWindow.RecentKey, "");
        recentWork = PlayerPrefs.GetString(RoomWorkshopWindow.RecentWorkKey, "");   // 첫 화면 '최근 작업'. 임시 방이 남지 않게 끝에 되돌린다
        stripOpen = PlayerPrefs.GetInt(RoomWorkshopWindow.StripOpenKey, 1);
        // Taken before the strip is forced open for the check, so it matches after Cleanup puts the user's value back.
        userSnapshot = UserData();
        PlayerPrefs.SetInt(RoomWorkshopWindow.StripOpenKey, 1);
        WorkshopDrafts.TestFolder = Path.Combine(root, "Drafts");
        WorkshopWorkspace.UseTestHome(Path.Combine(root, "Home"));
        Debug.Log("[자동 점검] 시작 · 임시 폴더 " + root);

        yield return Until(() => Window != null && Window.CheckCatalog != null, 30);
        yield return Pause(.5f);
        if (Window == null) { Fail("준비", "레벨 제작실 화면을 찾지 못했습니다."); Finish(); yield break; }

        bool ready = false;
        Run("준비 · 점검용 방 만들기", () => { string e = BuildRoom(); ready = e == null; return e; });
        if (!ready) { Finish(); yield break; }
        yield return null; yield return null;

        Run("출구 통로 · 빈 칸 표시와 경고", CheckPassages);
        Run("계산식 · 아주 긴 부호는 거부하고 멈추지 않음", () =>
            WorkshopMath.TryEvaluate(new string('-', 200000) + "1", out _) ? "20만 자 부호 식을 받아들였습니다." :
            !WorkshopMath.TryEvaluate("--(1+2)*2", out double nested) || nested != 6 ? "--(1+2)*2 가 6이 아닙니다." : null);
        // 방 묶음도 Stage로 돈다: 묶음 안의 예외 하나가 Finish까지 막아 결과 없이 스위트 시간 초과로 끝나지 않게, 실패 한 줄을 남기고 다음 묶음으로 간다(D1-018).
        // DATA에 쓰지 않으므로 되돌리기(recover)는 하지 않는다. 시험 묶음은 씬을 세 번 오가 시간을 더 준다.
        yield return Stage("방 · 다시 그리기", RedrawChecks(), 120, recover: false);
        yield return Stage("방 · 레이어 표시", CoverageChecks(), 120, recover: false);
        yield return Stage("방 · 재료 줄", StripChecks(), 120, recover: false);
        yield return Stage("방 · 글자", TextChecks(), 120, recover: false);
        yield return Stage("방 · 효과", EffectChecks(), 120, recover: false);
        yield return Stage("방 · 흩뿌리기", ScatterChecks(), 120, recover: false);
        yield return Stage("방 · 도장", StampChecks(), 120, recover: false);
        yield return Stage("방 · 무결성", IntegrityChecks(), 120, recover: false);
        yield return Stage("방 · 조립과 칠하기", AssemblyChecks(), 120, recover: false);
        yield return Stage("방 · 재료 목록", LibraryChecks(), 120, recover: false);
        yield return Stage("방 · 전투 설정", EncounterChecks(), 120, recover: false);
        yield return Stage("방 · 카메라", CameraChecks(), 120, recover: false);
        yield return Stage("방 · 연결", LinkChecks(), 120, recover: false);
        yield return Stage("방 · 비교", ComparisonChecks(), 120, recover: false);
        yield return Stage("방 · 출구 통로", PassageChecks(), 120, recover: false);
        yield return Stage("방 · 시험 관문", TrialGateChecks(), 300, recover: false);
        yield return Stage("방 · 시험", TrialChecks(), 300, recover: false);
        yield return Stage("방 · 상태 줄 안내", HintChecks(), 120, recover: false);
        yield return Stage("방 · 단축키 표", HelpChecks(), 120, recover: false);
        yield return Stage("방 · 화면 열기", ScreenChecks(), 300, recover: false);
        // 원본 카탈로그 굽기(편집기 어셈블리의 WorkshopCatalogWatcher·WorkshopBuild). 굽기가 카탈로그의 템플릿을 새로 만들므로 방 묶음 뒤에 둔다.
        yield return Stage("방 · 카탈로그 굽기", CatalogChecks(), 300, recover: false);
        if (Application.isBatchMode) yield return ContentChecks();
        Finish();
    }

    // ---------- room ----------

    private string BuildRoom()
    {
        var window = Window; var catalog = window.CheckCatalog;
        floorTile = Resources.Load<WorkshopTerrainTile>("Sprites/Tile/FieldPath");
        tileId = catalog.Id(floorTile);
        if (tileId == null) return "흙길(FieldPath) 타일을 재료 목록에서 찾지 못했습니다.";
        var doc = WorkshopPrefabs.Empty(catalog.DefaultRoom, Title, 0);
        roomId = doc.id;
        var cells = doc.exits.Select(e => new Vector2Int(Mathf.FloorToInt(e.local.x / .5f), Mathf.FloorToInt(e.local.y / .5f))).ToList();
        if (cells.Count < 2) return "빈 방의 출구가 " + cells.Count + "개뿐입니다.";
        int minX = cells.Min(c => c.x), maxX = cells.Max(c => c.x), minY = cells.Min(c => c.y), maxY = cells.Max(c => c.y);
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
            doc.Paint(0, new Vector2Int(x, y), tileId);
        window.CheckOpen(doc);
        if (window.CheckDoc?.id != roomId) return "점검용 방을 열지 못했습니다.";
        return null;
    }

    private string CheckPassages()
    {
        var window = Window; var preview = window.CheckPreview;
        var east = preview.ExitPassages().FirstOrDefault(e => e.direction == Vector2Int.right);
        if (east.cells == null) return "동쪽 출구가 없습니다.";
        if (preview.ExitPassages().Any(e => e.missing.Length > 0)) return "바닥을 다 칠했는데 빈 통로 칸이 있습니다.";
        // Take one passage cell away: it must show up as a gap and in the warning.
        var gap = east.cells[east.cells.Length / 2];
        window.CheckBeginStroke();
        window.CheckDoc.Paint(0, (Vector2Int)gap, null);
        window.CheckEndStroke(); window.CheckRebuild();
        preview = window.CheckPreview;
        var after = preview.ExitPassages().First(e => e.direction == Vector2Int.right);
        if (after.missing.Length != 1 || after.missing[0] != gap) return "빈 칸 1개를 지웠는데 표시된 빈 칸이 " + after.missing.Length + "개입니다.";
        string warning = window.CheckWarnings() ?? "";
        if (!warning.Contains("동쪽 출구 통로 바닥 1칸")) return "경고 문구에 빈 칸이 없습니다: " + warning;
        window.CheckBeginStroke();
        window.CheckDoc.Paint(0, (Vector2Int)gap, tileId);
        window.CheckEndStroke(); window.CheckRebuild();
        if (window.CheckPreview.ExitPassages().Any(e => e.missing.Length > 0)) return "다시 칠했는데 빈 칸 표시가 남았습니다.";
        if ((window.CheckWarnings() ?? "").Contains("출구 통로")) return "다시 칠했는데 경고가 남았습니다.";
        return null;
    }

    // ---------- redrawing ----------

    private IEnumerator RedrawChecks()
    {
        var window = Window;
        RawImage picture = null; TMPro.TMP_InputField name = null;
        Run("화면 갱신 · 버튼을 눌러도 지도와 이름 칸은 그대로", () =>
        {
            picture = window.CheckViewport; name = window.CheckNameField;
            var panels = window.CheckPanels;
            if (picture == null || name == null || panels == null) return "지도, 이름 칸 또는 패널을 찾지 못했습니다.";
            window.CheckRedraw();
            if (window.CheckViewport != picture) return "지도 그림이 다시 만들어졌습니다.";
            if (window.CheckNameField != name) return "이름 칸이 다시 만들어졌습니다.";
            if (window.CheckPanels == panels || panels != null && panels.gameObject.activeSelf) return "패널이 다시 그려지지 않았습니다.";
            return picture.texture == window.CheckPreview.Frame ? null : "지도 그림이 현재 방을 가리키지 않습니다.";
        });
        string original = window.CheckDoc.title;
        if (name != null) { name.Select(); name.ActivateInputField(); }
        yield return null; yield return null;
        Run("화면 갱신 · 입력 중 다시 그려도 커서와 글자 유지", () =>
        {
            if (name == null || !name.isFocused) return "이름 칸에 입력 상태로 들어가지 못했습니다.";
            name.SetTextWithoutNotify(original + " 입력중");
            name.caretPosition = name.selectionAnchorPosition = name.selectionFocusPosition = 2;
            window.CheckRedraw();
            if (!name.isFocused) return "다시 그린 뒤 입력 상태가 풀렸습니다.";
            if (name.text != original + " 입력중") return "입력하던 글자가 바뀌었습니다: " + name.text;
            return name.caretPosition == 2 ? null : "커서가 " + name.caretPosition + "번째로 옮겨졌습니다.";
        });
        if (name != null) { name.SetTextWithoutNotify(original); name.DeactivateInputField(); }
        yield return null;
        Run("화면 갱신 · 다른 방을 열면 지도도 새로 그림", () =>
        {
            var before = window.CheckViewport;
            window.CheckRebuild();
            var after = window.CheckViewport;
            if (after == null || after == before) return "방을 다시 열었는데 지도 그림이 그대로입니다.";
            if (window.CheckDoc.title != original) return "방 이름이 바뀌었습니다: " + window.CheckDoc.title;
            return after.texture == window.CheckPreview.Frame ? null : "새 지도 그림이 현재 방을 가리키지 않습니다.";
        });
        yield return null;
    }

    // ---------- layer coverage ----------

    private IEnumerator CoverageChecks()
    {
        var window = Window;
        int Filled(Tilemap map)
        {
            int n = 0;
            foreach (var c in map.cellBounds.allPositionsWithin) if (map.HasTile(c)) n++;
            return n;
        }
        window.CheckLayer(0);
        yield return null; yield return null;
        Run("레이어 표시 · 바닥은 주황 테두리만, 초록 칸 없음", () =>
        {
            var preview = window.CheckPreview;
            if (preview.CoverageLayer != 0 || !preview.CoverageVisible) return "바닥 레이어 표시가 켜지지 않았습니다.";
            if (preview.CoverageEdgeCount == 0) return "바닥 테두리가 없습니다.";
            if (preview.CoverageCellsVisible) return "바닥인데 초록 칸이 보입니다.";
            int floor = Filled(preview.Map(0));
            return preview.CoverageCount == floor ? null : "표시 " + preview.CoverageCount + "칸, 실제 바닥 " + floor + "칸입니다.";
        });

        // Shadow: an outline appears once something is placed on it, and goes away again.
        var map2 = window.CheckPreview.Map(2);
        window.CheckLayer(2);
        yield return null; yield return null;
        int shadows = map2 != null ? Filled(map2) : 0;
        var shade = ScriptableObject.CreateInstance<Tile>();
        shade.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * .5f, 4);
        var shadeCell = map2 != null ? map2.WorldToCell(window.CheckPreview.Ground.GetCellCenterWorld(new Vector3Int(-3, 3, 0))) : Vector3Int.zero;
        bool shaded = map2 != null && !map2.HasTile(shadeCell);
        if (shaded) map2.SetTile(shadeCell, shade);
        yield return null; yield return null;
        Run("레이어 표시 · 그림자를 놓으면 주황 테두리가 생김", () =>
        {
            var preview = window.CheckPreview;
            if (map2 == null) return "그림자 레이어가 없습니다.";
            if (!shaded) return "점검용 그림자를 놓을 칸이 없습니다.";
            if (preview.CoverageLayer != 2 || preview.CoverageCount != shadows + 1) return "그림자 표시가 " + preview.CoverageCount + "칸입니다 (기대 " + (shadows + 1) + ").";
            if (preview.CoverageEdgeCount == 0) return "그림자 테두리가 없습니다.";
            return preview.CoverageCellsVisible ? "그림자인데 초록 칸이 보입니다." : null;
        });
        if (shaded) map2.SetTile(shadeCell, null);
        UnityEngine.Object.Destroy(shade.sprite); UnityEngine.Object.Destroy(shade);

        window.CheckLayer(3);
        yield return null; yield return null;
        int baseline = 0;
        Run("레이어 표시 · 통행 불가를 고르면 채운 칸 수만큼 표시", () =>
        {
            var preview = window.CheckPreview;
            if (preview.CoverageLayer != 3 || !preview.CoverageVisible) return "통행 불가 레이어 표시가 켜지지 않았습니다.";
            baseline = Filled(preview.Map(3));
            return preview.CoverageCount == baseline ? null : "표시 " + preview.CoverageCount + "칸, 실제 " + baseline + "칸입니다.";
        });

        var map3 = window.CheckPreview.Map(3);
        if (map3 == null) { Fail("레이어 표시 · 통행 불가 레이어", "통행 불가 레이어가 없습니다."); yield break; }
        var spot = map3.WorldToCell(window.CheckPreview.Ground.GetCellCenterWorld(new Vector3Int(3, -3, 0)));
        var extra = new[] { spot, spot + Vector3Int.right, spot + Vector3Int.right * 2 };
        var block = ScriptableObject.CreateInstance<Tile>();
        block.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * .5f, 4);
        foreach (var c in extra) if (!map3.HasTile(c)) map3.SetTile(c, block);
        int added = extra.Count(c => map3.GetTile(c) == block);
        yield return null; yield return null; yield return null;
        Run("레이어 표시 · 칸을 칠하면 바로 늘어나고 테두리가 생김", () =>
        {
            var preview = window.CheckPreview;
            if (added == 0) return "점검용 칸을 칠하지 못했습니다.";
            if (preview.CoverageCount != baseline + added) return "칠한 뒤 " + preview.CoverageCount + "칸 (기대 " + (baseline + added) + ").";
            if (!preview.CoverageCellsVisible) return "통행 불가인데 초록 칸이 보이지 않습니다.";
            return preview.CoverageEdgeCount > 0 ? null : "테두리 선이 없습니다.";
        });
        foreach (var c in extra) if (map3.GetTile(c) == block) map3.SetTile(c, null);
        yield return null; yield return null; yield return null;
        Run("레이어 표시 · 지우면 원래 칸 수로 돌아옴", () =>
            window.CheckPreview.CoverageCount == baseline ? null : "지운 뒤 " + window.CheckPreview.CoverageCount + "칸 (기대 " + baseline + ").");
        UnityEngine.Object.Destroy(block.sprite); UnityEngine.Object.Destroy(block);

        window.CheckLayer(1);
        yield return null; yield return null;
        Run("레이어 표시 · 벽은 주황 테두리만, 초록 칸 없음", () =>
        {
            var preview = window.CheckPreview;
            int walls = Filled(preview.Map(1));
            if (preview.CoverageLayer != 1 || preview.CoverageCount != walls)
                return "벽 레이어 표시가 맞지 않습니다 (표시 " + preview.CoverageCount + ", 실제 " + walls + ").";
            return preview.CoverageCellsVisible ? "벽인데 초록 칸이 보입니다." : null;
        });
        window.CheckLayer(0);
        yield return null;
    }

    // ---------- material strip ----------

    private IEnumerator StripChecks()
    {
        var window = Window;
        PlayerPrefs.SetString(RoomWorkshopWindow.FavoritesKey, "");
        PlayerPrefs.SetString(RoomWorkshopWindow.RecentKey, "");
        window.CheckTool("Select");
        yield return null;
        Run("재료 줄 · 지도 왼쪽에 빈 칸 6개, 지도는 그 오른쪽", () =>
        {
            if (window.CheckEmptySlots != RoomWorkshopWindow.QuickSlots) return "빈 칸이 " + window.CheckEmptySlots + "개입니다.";
            var map = window.CheckMapRect;
            if (map == null) return "지도를 찾지 못했습니다.";
            return Mathf.RoundToInt(map.anchoredPosition.x) == window.CheckMapX && Mathf.RoundToInt(map.rect.width) == window.CheckMapWidth ? null :
                "지도 위치 " + map.anchoredPosition.x + ", 너비 " + map.rect.width + "입니다.";
        });

        var prop = window.CheckProps[0].id;
        var enemy = window.CheckCatalog.pieces.First(p => p.enemy).id;
        window.CheckRemember('t', tileId, -1);
        window.CheckRemember('p', prop, -1);
        window.CheckRemember('e', enemy, -1);
        window.CheckRedraw();
        yield return null;
        Run("재료 줄 · 최근에 쓴 재료가 최근 순서로 나옴", () =>
        {
            var keys = window.CheckStrip;
            string expected = "e|" + enemy + ",p|" + prop + ",t|" + tileId;
            return string.Join(",", keys) == expected ? null : "순서가 " + string.Join(",", keys) + " 입니다.";
        });
        Run("재료 줄 · 칸을 누르면 그 도구와 재료로 바뀜", () =>
        {
            window.CheckClickSlot(2);
            if (window.CheckToolName != "Prop" || window.CheckCurrentMaterial != "p|" + prop) return "소품 칸을 눌렀는데 " + window.CheckToolName + " / " + window.CheckCurrentMaterial;
            window.CheckClickSlot(3);
            if (window.CheckToolName != "Auto" || !(window.CheckCurrentMaterial ?? "").StartsWith("t|" + tileId)) return "흙길 칸을 눌렀는데 " + window.CheckToolName + " / " + window.CheckCurrentMaterial;
            return null;
        });
        Run("재료 줄 · 별표로 고정하면 맨 위에 남고 다음 실행에도 기억", () =>
        {
            window.CheckPinCurrent();
            window.CheckRemember('p', window.CheckProps[1].id, -1);
            var keys = window.CheckStrip;
            if (keys.Length == 0 || keys[0] != "*t|" + tileId) return "맨 위가 " + (keys.Length > 0 ? keys[0] : "없음") + " 입니다.";
            return PlayerPrefs.GetString(RoomWorkshopWindow.FavoritesKey, "").Contains(tileId) ? null : "★ 고정이 저장되지 않았습니다.";
        });
        Run("재료 줄 · 별표를 다시 누르면 고정이 풀림", () =>
        {
            window.CheckPinCurrent();
            return window.CheckStrip.Any(k => k.StartsWith("*")) ? "고정이 풀리지 않았습니다." : null;
        });
        window.CheckTool("Select");
        yield return null;
        Run("재료 줄 · 선택 도구에서도 목록과 별표가 열림", () =>
        {
            var pin = window.CheckButton("즐겨찾기"); var list = window.CheckButton("재료 목록");
            if (pin == null || list == null || !pin.interactable || !list.interactable) return "선택 도구에서 목록이나 별표 버튼이 꺼져 있습니다.";
            pin.onClick.Invoke();
            if (!window.CheckDrawer) return "별표를 눌렀는데 목록이 열리지 않았습니다.";
            if (window.CheckButton("재료 종류 소품") == null) return "목록에 종류 탭이 없습니다.";
            window.CheckToggleList();
            if (window.CheckDrawer) return "목록 버튼으로 닫히지 않았습니다.";
            window.CheckButton("재료 목록").onClick.Invoke();
            return window.CheckDrawer ? null : "목록 버튼으로 열리지 않았습니다.";
        });
        Run("재료 줄 · 목록에서 고르면 그 도구로 바뀜", () =>
        {
            window.CheckPickListEntry(3, 0);
            if (window.CheckToolName != "Prop" || window.CheckCurrentMaterial != "p|" + window.CheckProps[0].id) return "소품을 골랐는데 " + window.CheckToolName + " / " + window.CheckCurrentMaterial;
            if (window.CheckDrawer) return "고른 뒤에도 목록이 열려 있습니다.";
            window.CheckPickListEntry(0, 0);
            return window.CheckToolName == "Auto" ? null : "자동 지형을 골랐는데 " + window.CheckToolName;
        });
        yield return null;
        Run("재료 줄 · 접으면 지도가 넓어지고 펼치면 돌아옴", () =>
        {
            int open = window.CheckMapWidth;
            window.CheckToggleStrip();
            var map = window.CheckMapRect;
            if (window.CheckButton("재료 줄 펴기") == null) return "접은 뒤 펼치기 탭이 없습니다.";
            if (map == null || Mathf.RoundToInt(map.rect.width) <= open || window.CheckPreview.ViewWidth != Mathf.RoundToInt(map.rect.width))
                return "접었는데 지도 너비가 " + (map != null ? map.rect.width : 0) + " (그림 " + window.CheckPreview.ViewWidth + ") 입니다.";
            if (PlayerPrefs.GetInt(RoomWorkshopWindow.StripOpenKey, 1) != 0) return "접은 상태가 저장되지 않았습니다.";
            window.CheckButton("재료 줄 펴기").onClick.Invoke();
            map = window.CheckMapRect;
            return Mathf.RoundToInt(map.rect.width) == open && window.CheckPreview.ViewWidth == open && window.CheckButton("재료 줄 접기") != null ? null :
                "다시 펼쳤는데 지도 너비가 " + map.rect.width + " 입니다.";
        });
        PlayerPrefs.SetString(RoomWorkshopWindow.FavoritesKey, favorites);
        PlayerPrefs.SetString(RoomWorkshopWindow.RecentKey, recent);
        window.CheckTool("Select");
        yield return null;
    }

    // ---------- text ----------

    // The draw-failure notice, then glyphs missing from the pixel atlases and labels cut short with an ellipsis on the whole
    // workshop canvas (WorkshopStatusCheck.VerifyText). ForceUpdateCanvases lays out text drawn this frame so overflow is known.
    private static string Drawn(string where)
    {
        string notice = Window?.CheckNotice ?? "";
        if (notice.StartsWith("화면 일부를 그리지 못했습니다", StringComparison.Ordinal)) return notice;
        Canvas.ForceUpdateCanvases();
        try { WorkshopStatusCheck.VerifyText(where); return null; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    // The map with the material strip, the save panel (opened with [저장] and closed with [취소], nothing is saved),
    // then every kind of the material list. The kind the list showed before is chosen again.
    private IEnumerator TextChecks()
    {
        var window = Window;
        window.CheckRedraw();
        yield return null;
        Run("글자 · 지도 화면", () => Drawn("지도"));
        window.CheckButton("저장")?.onClick.Invoke();
        yield return null;
        Run("글자 · 저장 창", () => window.CheckButton("저장 창 닫기") == null ? "[저장]으로 저장 창이 열리지 않았습니다." : Drawn("저장 창"));
        window.CheckButton("저장 창 닫기")?.onClick.Invoke();
        yield return null;
        if (!window.CheckDrawer) window.CheckToggleList();
        yield return null;
        var kinds = window.CheckDrawer ? window.CheckKindTabs : Array.Empty<string>();
        if (kinds.Length == 0) Fail("글자 · 재료 목록", "재료 목록이나 종류 탭이 열리지 않았습니다.");
        int shown = window.CheckListKind;
        foreach (var kind in kinds)
        {
            window.CheckButton(kind)?.onClick.Invoke();
            yield return null;
            Run("글자 · 재료 목록 " + kind.Substring("재료 종류 ".Length), () => Drawn(kind));
        }
        if (shown < kinds.Length) window.CheckButton(kinds[shown])?.onClick.Invoke();
        if (window.CheckDrawer) window.CheckToggleList();
        yield return null;
    }

    // ---------- editing feedback ----------

    private IEnumerator EffectChecks()
    {
        var window = Window;
        Run("편집 효과 · 꺼져 있으면 효과 없음", () =>
        {
            WorkshopPreview.Juice = false;
            window.CheckPreview.Ground.SetTile(new Vector3Int(200, 200, 0), floorTile);
            int n = window.CheckPreview.ActiveEffects;
            return n == 0 ? null : "꺼져 있는데 효과 " + n + "개가 생겼습니다.";
        });
        int started = 0;
        Run("편집 효과 · 켜면 효과가 나옴", () =>
        {
            WorkshopPreview.Juice = true;
            var cells = Enumerable.Range(0, 20).Select(i => new Vector3Int(210 + i % 5, 210 + i / 5, 0)).ToArray();
            window.CheckPreview.Ground.SetTiles(cells, cells.Select(_ => (TileBase)floorTile).ToArray());
            started = window.CheckPreview.ActiveEffects;
            return started > 0 ? null : "켰는데 효과가 생기지 않았습니다.";
        });
        yield return Pause(.5f);
        Run("편집 효과 · 0.5초 안에 모두 끝남", () =>
            window.CheckPreview.ActiveEffects == 0 ? null : "효과 " + window.CheckPreview.ActiveEffects + "개가 남아 있습니다.");

        string pieceId = null; Vector3 scale = default; Transform node = null;
        Run("편집 효과 · 배치물 튀어 오름 준비", () =>
        {
            pieceId = Guid.NewGuid().ToString("N");
            window.CheckBeginStroke();
            window.CheckDoc.pieces.Add(new WorkshopRoom.Piece { id = pieceId, catalog = window.CheckProps[0].id, local = Vector3.zero });
            window.CheckEndStroke(); window.CheckRebuild();
            node = window.CheckPreview.Pieces.First(p => p.Key == pieceId).Value;
            scale = node.localScale;
            return null;
        });
        // The hop lasts .16 s of frame time and the rebuild's render can take longer than that (batch editor),
        // so the hop starts on the next frame and is watched frame by frame.
        yield return null;
        if (node != null) window.CheckPreview.Bounce(pieceId);
        yield return Until(() => node == null || node.localScale != scale, .3f);
        bool moved = node != null && node.localScale != scale;
        yield return Pause(.35f);
        Run("편집 효과 · 튀어 오른 뒤 원래 크기로 복귀", () =>
            node == null ? "배치물이 없습니다." : !moved ? "튀어 오르지 않았습니다." :
            node.localScale == scale ? null : "크기가 " + node.localScale + "로 남았습니다 (원래 " + scale + ").");
        WorkshopPreview.Juice = false;
        window.CheckRebuild();
        yield return null;
    }

    // ---------- scatter ----------

    private IEnumerator ScatterChecks()
    {
        var window = Window;
        window.CheckTool("Prop");
        Vector3 Cell(int x, int y) => window.CheckPreview.Ground.GetCellCenterWorld(new Vector3Int(x, y, 0));

        Run("흩뿌리기 · 소품 0종이면 아무것도 놓지 않음", () =>
        {
            window.CheckScatter(true, Array.Empty<int>(), 3, 1);
            int before = window.CheckDoc.pieces.Count;
            window.CheckBeginStroke();
            for (int x = -6; x <= 6; x++) window.CheckRub(Cell(x, 0), x == -6);
            window.CheckEndStroke();
            int placed = window.CheckDoc.pieces.Count - before;
            return placed == 0 ? null : placed + "개가 놓였습니다.";
        });
        yield return null;

        int count = 0;
        Run("흩뿌리기 · 바닥 위, 통로 밖, 간격 유지, 고른 소품만", () =>
        {
            var props = window.CheckProps;
            window.CheckScatter(true, new[] { 0, 1 }, 3, 1);
            count = window.CheckDoc.pieces.Count;
            window.CheckBeginStroke();
            bool first = true;
            for (int y = -3; y <= 3; y += 1)
            for (int x = -12; x <= 12; x++) { window.CheckRub(Cell(x, y), first); first = false; }
            window.CheckEndStroke();
            var preview = window.CheckPreview;
            var added = window.CheckDoc.pieces.Skip(count).ToList();
            if (added.Count == 0) return "아무것도 놓이지 않았습니다.";
            var passages = new HashSet<Vector3Int>(preview.ExitPassages().SelectMany(e => e.cells));
            var allowed = new HashSet<string> { props[0].id, props[1].id };
            float gap = window.CheckGapCells * window.CheckCell * .999f;
            var others = window.CheckDoc.pieces.Where(p => !p.removed).Select(p => p.local).ToList();
            foreach (var p in added)
            {
                var world = preview.World(p.local);
                if (!preview.Walkable(world)) return "바닥 밖에 놓였습니다: " + p.local;
                if (passages.Contains(preview.Ground.WorldToCell(world))) return "출구 통로 안에 놓였습니다: " + p.local;
                if (!allowed.Contains(p.catalog)) return "고르지 않은 소품이 놓였습니다.";
                if (others.Any(o => o != p.local && ((Vector2)(o - p.local)).magnitude < gap)) return "간격보다 가깝게 놓였습니다: " + p.local;
            }
            return null;
        });
        yield return null;
        Run("흩뿌리기 · 한 번 문지른 것은 실행 취소 한 번에 사라짐", () =>
        {
            window.CheckUndo();
            return window.CheckDoc.pieces.Count == count ? null : "실행 취소 뒤 " + (window.CheckDoc.pieces.Count - count) + "개가 남았습니다.";
        });
        window.CheckScatter(false, Array.Empty<int>(), 2, 2);
        yield return null;
    }

    // ---------- stamp ----------

    private string StampLands(Vector3Int cursor)
    {
        var window = Window;
        window.CheckGhost(cursor);
        var ghost = GameObject.Find("Brush preview")?.GetComponent<Tilemap>();
        if (ghost == null) return "커서 미리보기가 없습니다.";
        ghost.CompressBounds();
        var cells = new List<Vector3Int>();
        foreach (var p in ghost.cellBounds.allPositionsWithin) if (ghost.HasTile(p)) cells.Add(p);
        if (cells.Count != window.CheckStampCount) return "미리보기 칸 " + cells.Count + " / 도장 칸 " + window.CheckStampCount;
        float dx = (cells.Min(c => c.x) + cells.Max(c => c.x)) / 2f - cursor.x;
        float dy = (cells.Min(c => c.y) + cells.Max(c => c.y)) / 2f - cursor.y;
        if (dx < 0 || dx > .5f || dy < 0 || dy > .5f) return $"도장 가운데가 마우스에서 ({dx}, {dy})칸 떨어져 있습니다.";
        var ground = window.CheckPreview.Ground;
        foreach (var c in cells) if (ground.HasTile(c)) return "점검 자리에 이미 타일이 있습니다.";
        window.CheckStampAt(cursor);
        ground = window.CheckPreview.Ground;
        int placed = cells.Count(c => ground.HasTile(c));
        if (placed != cells.Count) return "찍힌 칸 " + placed + " / 미리보기 칸 " + cells.Count;
        if (cells.Any(c => ground.GetTransformMatrix(c) != Matrix4x4.identity && !(ground.GetTile(c) is Tile)))
            return "자동 타일이 돌아간 모양으로 찍혔습니다.";
        return null;
    }

    private IEnumerator StampChecks()
    {
        var window = Window;
        window.CheckLayer(0);
        window.CheckTool("Stamp");
        Run("도장 · 홀수 크기, 가운데가 마우스 위치", () =>
        {
            window.CheckSample(new Vector2Int(-3, -1), new Vector2Int(1, 1));
            return window.CheckStampCount == 15 ? StampLands(new Vector3Int(80, 0, 0)) : "5×3 범위에서 " + window.CheckStampCount + "칸을 떴습니다.";
        });
        yield return null;
        Run("도장 · 짝수 크기, 가운데가 마우스 위치", () =>
        {
            window.CheckSample(new Vector2Int(-3, -2), new Vector2Int(0, 1));
            return window.CheckStampCount == 16 ? StampLands(new Vector3Int(100, 0, 0)) : "4×4 범위에서 " + window.CheckStampCount + "칸을 떴습니다.";
        });
        yield return null;
        Run("도장 · 회전 4번·뒤집기 2번이면 원래대로", () =>
        {
            string Key() => string.Join(";", window.CheckStampCells.OrderBy(c => c.offset.x).ThenBy(c => c.offset.y)
                .Select(c => c.offset + "|" + c.matrix.ToString("F3")));
            var start = Key();
            for (int i = 0; i < 4; i++) window.CheckTurn(0);
            if (Key() != start) return "회전 4번 뒤 모양이 다릅니다.";
            window.CheckTurn(1); window.CheckTurn(1);
            if (Key() != start) return "좌우 뒤집기 2번 뒤 모양이 다릅니다.";
            window.CheckTurn(2); window.CheckTurn(2);
            return Key() == start ? null : "상하 뒤집기 2번 뒤 모양이 다릅니다.";
        });
        Run("도장 · 회전한 자동 타일은 그림을 돌리지 않음", () =>
        {
            window.CheckTurn(0);
            if (window.CheckStampCells.Any(c => !(c.tile is Tile) && c.matrix != Matrix4x4.identity)) return "자동 타일에 회전값이 남았습니다.";
            return StampLands(new Vector3Int(120, 0, 0));
        });
        yield return null;
        Run("도장 · 가장자리에 빈 줄이 있어도 가운데 유지", () =>
        {
            // A box that hangs over the room edge: the empty columns must not shift the centre.
            int edge = Window.CheckDoc.cells.Where(c => c.layer == 0 && !string.IsNullOrEmpty(c.tile)).Max(c => c.at.x);
            window.CheckSample(new Vector2Int(edge - 2, -1), new Vector2Int(edge + 4, 1));
            return window.CheckStampCount == 9 ? StampLands(new Vector3Int(140, 0, 0)) : "가장자리 범위에서 " + window.CheckStampCount + "칸을 떴습니다 (9칸 예상).";
        });
        yield return null;
    }

    // ---------- room integrity (X13 T10·T11) ----------

    // 원본이 바뀐 초안의 배치물 대조, 삭제 관문, 튜토리얼 순서의 지워진 방, 붙여넣기·방향키·도장·저장 태그의 배치 규칙, 이름 정렬.
    // 시험 초안은 WorkshopDrafts.TestFolder에만 쓰고 이 단계 안에서 지운다('연결' 단계가 초안 폴더를 전후로 비교한다).
    // 점검 방에 한 편집은 실행 취소로 되돌린다. 도장 단계가 도장 도구로 끝나므로 선택 도구로 바꾸고 시작한다.
    private IEnumerator IntegrityChecks()
    {
        var window = Window; var catalog = window.CheckCatalog;
        window.CheckTool("Select");
        var tutorial = catalog.rooms.FirstOrDefault(t => t.tutorialOrder > 0);

        Run("방 초안 · 원본이 바뀌면 배치물 이름을 대조", () =>
        {
            if (!WorkshopDrafts.Folder.StartsWith(root)) return "초안 폴더가 임시 폴더가 아닙니다: " + WorkshopDrafts.Folder;
            var template = catalog.DefaultRoom;
            var origin = template.room.transform;
            var node = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(n => WorkshopGeometry.IsEditablePiece(origin, n));
            if (node == null) return "일반 방 원본에 편집할 수 있는 배치물이 없습니다.";
            string key = WorkshopCatalog.PathOf(origin, node), id = Guid.NewGuid().ToString("N");
            // 다른 판에서 저장된 초안: 원본 배치물 하나를 옮겨 두었고 그때 그 자리의 이름이 name이었다.
            WorkshopDrafts.Entry Listed(string name)
            {
                var doc = new WorkshopRoom { id = id, title = "점검 초안", template = template.id, baseRevision = "stale" };
                doc.pieces.Add(new WorkshopRoom.Piece { id = key, source = key, sourceName = name, local = origin.InverseTransformPoint(node.position) });
                WorkshopDrafts.Write(id, doc.Serialize());
                return WorkshopDrafts.List(catalog).FirstOrDefault(e => e.doc.id == id);
            }
            try
            {
                var wrong = Listed(node.name + "#");
                if (wrong == null) return "목록에 시험 초안이 없습니다.";
                if (wrong.error == null) return "배치물 이름이 다른데 초안이 열립니다.";
                var right = Listed(node.name);
                if (right == null || right.error != null) return "이름이 같은데 열 수 없습니다: " + right?.error;
                return right.doc.baseRevision == template.revision ? null : "원본 판으로 맞춰지지 않았습니다.";
            }
            finally { WorkshopDrafts.Delete(id); }
        });

        Run("방 삭제 · 튜토리얼·등록·초안이 쓰는 방은 막힘", () =>
        {
            if (tutorial == null) return "튜토리얼 순서에 든 방이 카탈로그에 없습니다.";
            var drafts = WorkshopDrafts.List(catalog);
            if (WorkshopPrefabs.DeleteBlocker(catalog, tutorial, drafts) == null) return "튜토리얼 방 삭제가 막히지 않습니다.";
            if (!WorkshopPrefabs.IsRegistered(catalog, tutorial)) return "튜토리얼 방이 미등록으로 보입니다.";
            string blocked = WorkshopPrefabs.DeleteBlocker(catalog, catalog.DefaultRoom, drafts);
            if (blocked == null) return "일반 방 원본(방 풀) 삭제가 막히지 않습니다.";
            // 점검 방은 일반 방 원본을 바탕으로 한 빈 방 초안이라 그 원본을 쓰는 초안으로 나와야 한다.
            return blocked.Contains(Title) ? null : "막힌 이유에 점검 방이 없습니다: " + blocked;
        });

        Run("튜토리얼 순서 · 지워진 방 id는 빠짐", () =>
        {
            if (tutorial == null) return "튜토리얼 순서에 든 방이 카탈로그에 없습니다.";
            var order = new WorkshopFloor { tutorialOrder = { Guid.NewGuid().ToString("N"), tutorial.id } }.TutorialOrder(catalog);
            return order.Count == 1 && order[0] == tutorial.id ? null : "순서가 [" + string.Join(", ", order) + "]입니다.";
        });

        Run("붙여넣기 · 바닥 밖 적은 붙이지 않음", () =>
        {
            var shop = WorkshopPrefabs.BaseFor(catalog, RoomTag.Shop);
            if (shop == null) return "상점 기준 방이 없습니다.";
            if (WorkshopPrefabs.AllowsEnemies(shop)) return "상점 방에 고정 적을 놓을 수 있습니다.";
            var enemy = catalog.pieces.FirstOrDefault(p => p.enemy);
            if (enemy == null) return "적 배치물이 카탈로그에 없습니다.";
            int Placed() => window.CheckDoc.pieces.Count(p => p.catalog == enemy.id && !p.removed);
            int before = Placed();
            // 칠한 바닥(출구 사이 몇 칸)에서 한참 떨어진 곳. ±512 안이라 바닥 규칙만 걸린다.
            window.CheckPaste(enemy.id, new Vector3(300, 300, 0));
            int added = Placed() - before;
            string status = window.CheckStatusLine ?? "";
            if (added > 0) window.CheckUndo();
            return added > 0 ? "바닥 밖에 적 " + added + "개가 붙었습니다." : status.Contains("바닥") ? null : "상태 줄에 이유가 없습니다: " + status;
        });
        yield return null;

        Run("방향키 · ±512 밖으로 옮기지 않음", () =>
        {
            string pieceId = Guid.NewGuid().ToString("N");
            window.CheckBeginStroke();
            window.CheckDoc.pieces.Add(new WorkshopRoom.Piece { id = pieceId, catalog = window.CheckProps[0].id, local = new Vector3(511.9f, 0, 0) });
            window.CheckEndStroke(); window.CheckRebuild();
            window.CheckSelect(pieceId);
            window.CheckNudge(Vector2.right);
            float x = window.CheckDoc.pieces.First(p => p.id == pieceId).local.x;
            // 미는 것이 막혔으면 놓기 하나, 밀렸으면 둘을 되돌린다.
            for (int i = 0; i < 2 && window.CheckDoc.pieces.Any(p => p.id == pieceId); i++) window.CheckUndo();
            if (window.CheckDoc.pieces.Any(p => p.id == pieceId)) return "실행 취소 뒤 시험 소품이 남았습니다.";
            return x <= 512 ? null : "x " + x + "까지 밀렸습니다.";
        });
        yield return null;

        Run("도장 · 카탈로그에 없는 타일은 뜨지 않음", () =>
        {
            window.CheckLayer(0);
            var ground = window.CheckPreview.Ground;
            var stray = ScriptableObject.CreateInstance<Tile>();
            try
            {
                // 흙길 한 칸 + 카탈로그에 없는 타일 한 칸. 앞 도장 점검(x 80~150)과 겹치지 않는 자리다.
                ground.SetTile(new Vector3Int(300, 0, 0), floorTile);
                ground.SetTile(new Vector3Int(301, 0, 0), stray);
                window.CheckSample(new Vector2Int(300, 0), new Vector2Int(301, 0));
                return window.CheckStampCount == 1 ? null : "카탈로그에 없는 타일까지 " + window.CheckStampCount + "칸을 떴습니다 (1칸 예상).";
            }
            finally { window.CheckRebuild(); Destroy(stray); }
        });
        yield return null;

        window.CheckButton("저장")?.onClick.Invoke();
        yield return null;
        Run("저장 창 · 방 이벤트와 맞지 않는 태그는 못 고름", () =>
        {
            var shop = WorkshopPrefabs.BaseFor(catalog, RoomTag.Shop);
            if (shop != null && WorkshopPrefabs.EventFits(shop, RoomTag.Normal)) return "상점 원본을 일반 태그로 저장할 수 있습니다.";
            var boss = window.CheckButton("저장 태그 보스");
            if (boss == null) return "저장 창에 [보스] 태그 버튼(저장 태그 보스)이 없습니다.";
            if (boss.interactable) return "일반 방을 보스 태그로 고를 수 있습니다.";
            return new[] { "일반", "증강" }.All(l => window.CheckButton("저장 태그 " + l)?.interactable == true) ? null : "일반·증강 태그를 고를 수 없습니다.";
        });
        window.CheckButton("저장 창 닫기")?.onClick.Invoke();
        yield return null;

        Run("이름 정렬 · 전각 숫자도 예외 없음", () => { NaturalOrder.Instance.Compare("방１", "방2"); return null; });
    }

    // ---------- assembly, undo depth and batched painting (X13-1·4·5) ----------

    // 조립한 방의 모양: 켜진 오브젝트마다 "형제 이름 경로@방 기준 위치". 숨김과 삭제는 같게 본다(시험은 숨기고 저장은 지운다).
    // 고정 적 묶음은 전투 시작 전까지 꺼져 있으니 켜진 것으로 센다. Instantiate가 붙이는 (Clone)은 뗀다(저장은 프리팹 연결로 만든다).
    private static List<string> Shape(Transform root)
    {
        static string Clean(string name) => name.EndsWith("(Clone)", StringComparison.Ordinal) ? name.Substring(0, name.Length - 7).TrimEnd() : name;
        var list = new List<string>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t == root) continue;
            bool shown = true; string path = "";
            for (var n = t; n != root; n = n.parent)
            {
                if (!n.gameObject.activeSelf && n.name != WorkshopGeometry.WorkshopEncounter) shown = false;
                path = Clean(n.name) + "/" + path;
            }
            if (shown) list.Add(path + "@" + root.InverseTransformPoint(t.position).ToString("F3"));
        }
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private IEnumerator AssemblyChecks()
    {
        var window = Window; var catalog = window.CheckCatalog;
        string toolBefore = window.CheckToolName;

        Run("방 · 조립 일치 (F6 시험 = 프리팹 저장)", () =>
        {
            List<Transform> Editable(WorkshopCatalog.Template t) => t.room.GetComponentsInChildren<Transform>(true)
                .Where(n => WorkshopGeometry.IsEditablePiece(t.room.transform, n)).ToList();
            var template = catalog.rooms.Where(t => t.tutorialOrder == 0 && WorkshopPrefabs.AllowsEnemies(t) && !string.IsNullOrEmpty(WorkshopPrefabs.PathOf(t)))
                .OrderByDescending(t => t == catalog.DefaultRoom).FirstOrDefault(t => Editable(t).Count >= 2);
            if (template == null) return "일반 전투가 있고 배치물이 둘 이상인 방 원본이 없습니다.";
            var prop = catalog.pieces.FirstOrDefault(p => !p.enemy && !p.trap && p.prefab != null);
            var trap = catalog.pieces.FirstOrDefault(p => p.trap && p.prefab != null);
            var enemy = catalog.pieces.FirstOrDefault(p => p.enemy && p.prefab != null);
            if (prop == null || trap == null || enemy == null) return "소품·함정·적 배치물이 카탈로그에 모두 있지 않습니다.";
            // 옮긴 원본 하나, 지운 원본 하나, 새 소품·함정·고정 적, 네 방향 출구(없던 방향은 새 문), 같은 방향 여분 출구 숨기기.
            var origin = template.room.transform;
            var nodes = Editable(template);
            var doc = WorkshopRoom.Create(template);
            doc.singleDoors = true;
            string moved = WorkshopCatalog.PathOf(origin, nodes[0]), gone = WorkshopCatalog.PathOf(origin, nodes[1]);
            doc.pieces.Add(new WorkshopRoom.Piece { id = moved, source = moved, local = origin.InverseTransformPoint(nodes[0].position) + new Vector3(1, .5f, 0) });
            doc.pieces.Add(new WorkshopRoom.Piece { id = gone, source = gone, local = origin.InverseTransformPoint(nodes[1].position), removed = true });
            doc.pieces.Add(new WorkshopRoom.Piece { id = "prop", catalog = prop.id, local = new Vector3(2, 1, 0) });
            doc.pieces.Add(new WorkshopRoom.Piece { id = "trap", catalog = trap.id, local = new Vector3(3, 1, 0) });
            doc.pieces.Add(new WorkshopRoom.Piece { id = "enemy", catalog = enemy.id, local = new Vector3(4, 1, 0) });
            foreach (var d in new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down })
                doc.SetDoor(d, new Vector3(d.x * 7, d.y * 7, 0));
            // 시험 쪽: 꺼진 부모 아래에 복제해 방 스크립트의 Awake 없이 조립만 본다.
            var holder = new GameObject("조립 점검");
            holder.SetActive(false);
            try
            {
                var trial = Instantiate(template.room.gameObject, holder.transform);
                WorkshopTrial.Assemble(doc, trial.transform);
                var saved = UnityEditor.PrefabUtility.LoadPrefabContents(WorkshopPrefabs.PathOf(template));
                try
                {
                    WorkshopPrefabs.AssembleSaved(doc, saved, catalog, WorkshopPrefabs.TagOf(template));
                    var a = Shape(trial.transform); var b = Shape(saved.transform);
                    var onlyTrial = a.Except(b).FirstOrDefault(); var onlySaved = b.Except(a).FirstOrDefault();
                    if (onlyTrial != null || onlySaved != null || a.Count != b.Count)
                        return "시험과 저장의 방이 다릅니다 · 시험에만 " + (onlyTrial ?? "-") + " · 저장에만 " + (onlySaved ?? "-") + " · " + a.Count + "/" + b.Count + "개";
                    bool trialRandom = trial.GetComponent<NormalRoomEvent>().UsesRandomEnemies, savedRandom = saved.GetComponent<NormalRoomEvent>().UsesRandomEnemies;
                    if (trialRandom || savedRandom) return "고정 적 묶음이 전투에 연결되지 않았습니다 · 시험 " + !trialRandom + " / 저장 " + !savedRandom;
                    return a.Any(e => e.StartsWith(WorkshopGeometry.WorkshopEncounter + "/", StringComparison.Ordinal)) ? null : "고정 적이 '" + WorkshopGeometry.WorkshopEncounter + "'에 없습니다.";
                }
                finally { UnityEditor.PrefabUtility.UnloadPrefabContents(saved); }
            }
            finally { DestroyImmediate(holder); }
        });
        yield return null;

        string start = window.CheckDoc.Serialize();
        Run("실행 취소 · 200번까지, 압축 기록", () =>
        {
            string afterFirst = null, beforeLast = null;
            for (int i = 0; i <= WorkshopTrial.UndoLimit; i++)
            {
                window.CheckBeginStroke();
                if (i == WorkshopTrial.UndoLimit) beforeLast = window.CheckDoc.Serialize();
                window.CheckDoc.Paint(0, new Vector2Int(600 + i, 600), tileId);
                window.CheckEndStroke();
                if (i == 0) afterFirst = window.CheckDoc.Serialize();
            }
            if (WorkshopTrial.Undo.Count != WorkshopTrial.UndoLimit) return "201번 칠한 뒤 실행 취소 기록이 " + WorkshopTrial.Undo.Count + "개입니다.";
            // Stack은 위(최근)부터 열거한다: 맨 아래가 200번 되돌린 상태 = 첫 칠 뒤.
            if (WorkshopTrial.Undo.Last() != afterFirst) return "200번 되돌린 상태가 첫 칠 뒤가 아닙니다.";
            if (WorkshopTrial.Undo.Peek().IndexOf('\n') >= 0) return "실행 취소 기록이 들여쓴 JSON입니다.";
            var doc = window.CheckDoc;
            if (JsonUtility.FromJson<WorkshopRoom>(JsonUtility.ToJson(doc, true)).Serialize() != doc.Serialize()) return "들여쓴 옛 파일을 읽으면 문서가 달라집니다.";
            window.CheckUndo();
            return window.CheckDoc.Serialize() == beforeLast ? null : "실행 취소 한 번이 마지막 칠 전으로 돌아가지 않았습니다.";
        });
        window.CheckRestore(start);
        yield return null;

        // 바뀐 칸과 8이웃의 그림이 RefreshAllTiles 뒤에도 같으면 한 번에 새로 고친 이웃 범위가 빠짐없다.
        string Seamless(Vector2Int lo, Vector2Int hi, string step)
        {
            var map = window.CheckPreview.Ground;
            var cells = new List<Vector3Int>();
            for (int y = lo.y - 1; y <= hi.y + 1; y++) for (int x = lo.x - 1; x <= hi.x + 1; x++) cells.Add(new Vector3Int(x, y, 0));
            var drawn = cells.Select(c => map.GetSprite(c)).ToArray();
            map.RefreshAllTiles();
            for (int i = 0; i < cells.Count; i++)
                if (map.GetSprite(cells[i]) != drawn[i]) return step + " 뒤 " + cells[i] + " 칸의 자동 타일 모양이 이웃과 맞지 않습니다.";
            return null;
        }
        Run("일괄 칠하기 · 사각형·지우기·채우기 뒤 자동 타일 이웃이 맞음", () =>
        {
            window.CheckLayer(0);
            window.CheckUseTile(tileId);
            var ground = window.CheckPreview.Ground;
            Vector2Int lo = new(200, 20), hi = new(211, 31), holeLo = new(204, 24), holeHi = new(207, 27);
            window.CheckPaintArea(lo, hi, false);
            if (ground.GetTile(new Vector3Int(205, 25, 0)) != floorTile) return "사각형이 칠해지지 않았습니다.";
            string problem = Seamless(lo, hi, "사각형");
            if (problem != null) return problem;
            window.CheckPaintArea(holeLo, holeHi, true);
            if (ground.HasTile(new Vector3Int(205, 25, 0))) return "지우개 사각형이 지우지 않았습니다.";
            problem = Seamless(holeLo, holeHi, "지우기");
            if (problem != null) return problem;
            window.CheckFill(new Vector2Int(205, 25));
            int filled = 0;
            for (int y = holeLo.y; y <= holeHi.y; y++) for (int x = holeLo.x; x <= holeHi.x; x++) if (ground.GetTile(new Vector3Int(x, y, 0)) == floorTile) filled++;
            if (filled != 16) return "채우기가 빈 4×4 칸 중 " + filled + "칸을 칠했습니다.";
            problem = Seamless(holeLo, holeHi, "채우기");
            if (problem != null) return problem;
            // 정보용: 2만 칸 사각형 한 번의 시간(실패 조건 아님).
            var watch = System.Diagnostics.Stopwatch.StartNew();
            window.CheckPaintArea(new Vector2Int(400, 100), new Vector2Int(599, 199), false);
            Info("2만 칸 사각형 칠하기 " + watch.ElapsedMilliseconds + "ms");
            // 정보용(X27W-8): 그 2만 칸 방에서 소품 하나를 Ctrl+V와 같은 길(PasteClipboard → EndStroke·Rebuild)로 칠한 바닥 가운데에 놓는 시간.
            // 놓은 배치물은 아래 CheckRestore(start)가 문서째 되돌린다.
            int piecesBefore = window.CheckDoc.pieces.Count;
            watch.Restart();
            window.CheckPaste(window.CheckProps[0].id, new Vector3(500, 150, 0) * window.CheckCell);
            Info("2만 칸 방에서 배치물 하나 놓기 " + watch.ElapsedMilliseconds + "ms (놓은 수 " + (window.CheckDoc.pieces.Count - piecesBefore) + ")");
            return null;
        });
        window.CheckRestore(start);
        window.CheckTool(toolBefore);
        yield return null;
    }

    // ---------- stamp library ----------

    private Button FindButton(Func<Button, bool> match) => FindObjectsOfType<Button>().FirstOrDefault(match);
    private static string Caption(Button b) => b.GetComponentInChildren<TMPro.TMP_Text>()?.text ?? "";

    private Button DeleteButtonFor(string title)
    {
        var entry = FindButton(b => Caption(b).StartsWith(title + " ·"));
        if (entry == null) return null;
        var at = ((RectTransform)entry.transform).anchoredPosition + new Vector2(199, 0);
        return FindObjectsOfType<Button>().Where(b => b.name == "도장 삭제")
            .OrderBy(b => (((RectTransform)b.transform).anchoredPosition - at).sqrMagnitude).FirstOrDefault();
    }

    private IEnumerator LibraryChecks()
    {
        var window = Window;
        string first = null, second = null;
        bool safe = WorkshopStamp.Folder.StartsWith(root);
        if (!safe) { Fail("도장 보관함", "도장 폴더가 임시 폴더가 아니어서 건너뜁니다: " + WorkshopStamp.Folder); yield break; }
        Run("도장 보관함 · 저장", () =>
        {
            window.CheckSample(new Vector2Int(-3, -1), new Vector2Int(1, 1));
            first = window.CheckSaveStamp("점검 도장 A");
            return File.Exists(first) ? null : "파일이 생기지 않았습니다.";
        });
        yield return Pause(1.1f);
        Run("도장 보관함 · 두 번째 저장", () =>
        {
            second = window.CheckSaveStamp("점검 도장 B");
            return File.Exists(second) ? null : "파일이 생기지 않았습니다.";
        });
        yield return Pause(1.1f);
        // 측정(X27W-7): 도장 서랍을 연 지도 다시 그리기 비용과 도장·임시 방 파일 수(파일당 비용을 늘려 잡는 근거). DrawCheck가 프레임을 넘겨 옛 패널을 지운 뒤 아래 Run이 다시 연다.
        window.CheckOpenLibrary();
        yield return DrawCheck("도장 서랍", " stamps=" + FileCount(WorkshopStamp.Folder) + " drafts=" + FileCount(WorkshopDrafts.Folder));
        Run("도장 보관함 · 미리보기 그림 표시", () =>
        {
            window.CheckOpenLibrary();
            var entry = FindButton(b => Caption(b).StartsWith("점검 도장 A ·"));
            if (entry == null) return "목록에 도장이 없습니다.";
            var thumb = entry.GetComponentsInChildren<RawImage>(true).FirstOrDefault(r => r.name == "Stamp thumbnail");
            return thumb != null && thumb.texture != null ? null : "미리보기 그림이 없습니다.";
        });
        Run("도장 보관함 · 쓴 도장이 맨 앞으로", () =>
        {
            var before = File.GetLastWriteTimeUtc(first);
            FindButton(b => Caption(b).StartsWith("점검 도장 A ·")).onClick.Invoke();
            return File.GetLastWriteTimeUtc(first) > File.GetLastWriteTimeUtc(second) && File.GetLastWriteTimeUtc(first) > before
                ? null : "고른 도장의 순서가 앞으로 오지 않았습니다.";
        });
        yield return null;
        Run("도장 보관함 · 삭제 확인에서 취소하면 남음", () =>
        {
            window.CheckOpenLibrary();
            var x = DeleteButtonFor("점검 도장 B");
            if (x == null) return "삭제 버튼이 없습니다.";
            x.onClick.Invoke();
            if (!window.CheckDeletePending) return "확인 창이 뜨지 않았습니다.";
            var title = FindObjectsOfType<TMPro.TMP_Text>().Any(t => t.text.StartsWith("이름  ·  점검 도장 B"));
            FindButton(b => Caption(b) == "취소").onClick.Invoke();
            return !title ? "확인 창에 도장 이름이 없습니다." : File.Exists(second) ? null : "취소했는데 파일이 지워졌습니다.";
        });
        yield return null;
        Run("도장 보관함 · 삭제 확인하면 지워짐", () =>
        {
            var x = DeleteButtonFor("점검 도장 B");
            if (x == null) return "삭제 버튼이 없습니다.";
            x.onClick.Invoke();
            var confirm = FindButton(b => b.name == "도장 삭제 확인");
            if (confirm == null) return "확인 버튼이 없습니다.";
            confirm.onClick.Invoke();
            if (File.Exists(second)) return "파일이 남아 있습니다.";
            return File.Exists(first) ? null : "다른 도장까지 지워졌습니다.";
        });
        yield return null;
    }

    // ---------- test play ----------

    private static RoomInstance TestRoom()
    {
        var generator = FindObjectOfType<MapGenerator>();
        return generator == null ? null : generator.AllRooms.FirstOrDefault(r => r != null && r.gridPosition == Vector2Int.zero);
    }
    // ---------- comparison ----------

    // [비교] opens both rooms whole, the wheel and drags move both sides together, and [편집으로] returns to the
    // scale and spot the author was editing at.
    private IEnumerator ComparisonChecks()
    {
        var window = Window; var preview = window.CheckPreview;
        preview.ZoomStep(new Vector2(.5f, .5f), 1); preview.ZoomStep(new Vector2(.5f, .5f), 1);
        var editCenter = preview.Center; int editZoom = preview.Zoom;
        bool Same() { var v = window.CheckCompareViews; return v.zoom == v.otherZoom && (v.center - v.otherCenter).sqrMagnitude < 1e-6f; }
        Run("비교 · 처음엔 두 방 모두 전체 보기", () =>
        {
            window.CheckOpenComparison();
            if (!window.CheckOnComparison) return "비교 화면이 열리지 않았습니다.";
            if (!window.CheckComparisonKeys) return "비교 화면에 휠·끌기 입력이 연결되지 않았습니다 (Pages.cs).";
            var v = window.CheckCompareViews;
            if (v.zoom != 0 || v.otherZoom != 0) return "확대된 채로 열렸습니다 (배율 " + v.zoom + " / " + v.otherZoom + "단계).";
            return Same() ? null : "두 화면이 다른 곳을 보고 있습니다.";
        });
        yield return null;
        Run("비교 · 휠 확대·축소는 두 화면이 함께", () =>
        {
            if (!window.CheckOnComparison) return "비교 화면이 아닙니다.";
            window.CheckCompareZoom(true, 1); window.CheckCompareZoom(true, 1);
            if (window.CheckCompareViews.zoom == 0) return "왼쪽에서 휠을 올렸는데 확대되지 않았습니다.";
            if (!Same()) return "왼쪽 확대를 오른쪽이 따라가지 않았습니다.";
            window.CheckCompareZoom(false, -1);
            return Same() ? null : "오른쪽 축소를 왼쪽이 따라가지 않았습니다.";
        });
        Run("비교 · 끌기 이동도 두 화면이 함께", () =>
        {
            if (!window.CheckOnComparison) return "비교 화면이 아닙니다.";
            var before = window.CheckCompareViews.center;
            window.CheckComparePan(false);
            if ((window.CheckCompareViews.center - before).sqrMagnitude < 1e-6f) return "끌었는데 화면이 움직이지 않았습니다.";
            return Same() ? null : "오른쪽을 끌었는데 왼쪽이 따라가지 않았습니다.";
        });
        yield return null;
        Run("비교 · 편집으로 돌아오면 보던 배율과 위치 그대로", () =>
        {
            if (window.CheckOnComparison) window.CheckCloseComparison();
            if (window.CheckOnComparison) return "비교 화면이 닫히지 않았습니다.";
            var p = window.CheckPreview;
            if (p.Zoom != editZoom) return "배율이 " + editZoom + "단계에서 " + p.Zoom + "단계로 바뀌었습니다.";
            return (p.Center - editCenter).sqrMagnitude < 1e-6f ? null : "보던 위치가 바뀌었습니다.";
        });
        window.CheckPreview.Overview();
        yield return null;
    }

    // ---------- passage preview ----------

    // [연결 미리보기] uses the comparison's wheel and drag (Comparison.cs PairKeys): a virtual mouse over each picture
    // zooms and pans both pictures together, and [편집으로] puts back the scale and spot the author was editing at.
    private IEnumerator PassageChecks()
    {
        var window = Window; var map = window.CheckPreview;
        var editCenter = map.Center; int editZoom = map.Zoom;
        bool Same() { var v = window.CheckCompareViews; return v.zoom == v.otherZoom && (v.center - v.otherCenter).sqrMagnitude < 1e-6f; }
        Run("연결 미리보기 · 휠·끌기 입력 연결", () =>
        {
            if (!window.CheckOpenPassage()) return "출구가 있는 방향이 없어 연결 미리보기를 열지 못했습니다.";
            if (!window.CheckOnPassage) return "연결 미리보기가 열리지 않았습니다.";
            if (!window.CheckPassageKeys) return "연결 미리보기에 휠·끌기 입력이 연결되지 않았습니다 (Pages.cs).";
            return Same() ? null : "두 화면이 다른 곳을 보고 있습니다.";
        });
        if (!window.CheckOnPassage) yield break;
        yield return null;
        var (before, after) = window.CheckPassagePanes;
        int startZoom = window.CheckCompareViews.zoom;
        yield return Pause(.1f);   // 휠은 한 칸마다 0.08초를 쉰다(zoomReady)
        yield return Wheel(Pointer(after, .5f, .5f), 1);
        Run("연결 미리보기 · 휠 확대·축소는 두 화면이 함께", () =>
        {
            if (!window.CheckOnPassage) return "연결 미리보기가 아닙니다.";
            if (window.CheckCompareViews.otherZoom == startZoom) return "연결 후 칸에서 휠을 올렸는데 배율이 그대로입니다 (" + startZoom + "단계).";
            return Same() ? null : "연결 후 확대를 연결 전이 따라가지 않았습니다.";
        });
        int zoomed = window.CheckCompareViews.zoom;
        yield return Pause(.1f);
        yield return Wheel(Pointer(before, .5f, .5f), -1);
        Run("연결 미리보기 · 연결 전 칸의 휠도 두 화면이 함께", () =>
        {
            if (window.CheckCompareViews.zoom == zoomed) return "연결 전 칸에서 휠을 내렸는데 배율이 그대로입니다 (" + zoomed + "단계).";
            return Same() ? null : "연결 전 축소를 연결 후가 따라가지 않았습니다.";
        });
        var center = window.CheckCompareViews.otherCenter;
        var right = UnityEngine.InputSystem.LowLevel.MouseButton.Right;
        yield return WorkshopItemCheck.Send<UnityEngine.InputSystem.Mouse, UnityEngine.InputSystem.LowLevel.MouseState>(
            new UnityEngine.InputSystem.LowLevel.MouseState { position = Pointer(after, .5f, .5f) }.WithButton(right),
            new UnityEngine.InputSystem.LowLevel.MouseState { position = Pointer(after, .3f, .4f) }.WithButton(right),
            new UnityEngine.InputSystem.LowLevel.MouseState { position = Pointer(after, .3f, .4f) });
        Run("연결 미리보기 · 끌기 이동도 두 화면이 함께", () =>
        {
            if ((window.CheckCompareViews.otherCenter - center).sqrMagnitude < 1e-6f) return "연결 후 칸을 우클릭으로 끌었는데 화면이 움직이지 않았습니다.";
            return Same() ? null : "연결 후를 끌었는데 연결 전이 따라가지 않았습니다.";
        });
        Run("연결 미리보기 · 편집으로 돌아오면 보던 배율과 위치 그대로", () =>
        {
            if (window.CheckOnPassage) window.CheckClosePassage();
            if (window.CheckOnPassage) return "연결 미리보기가 닫히지 않았습니다.";
            var p = window.CheckPreview;
            if (p.Zoom != editZoom) return "배율이 " + editZoom + "단계에서 " + p.Zoom + "단계로 바뀌었습니다.";
            return (p.Center - editCenter).sqrMagnitude < 1e-6f ? null : "보던 위치가 바뀌었습니다.";
        });
        yield return null;
    }
    private static IEnumerator Wheel(Vector2 at, int notch) =>
        WorkshopItemCheck.Send<UnityEngine.InputSystem.Mouse, UnityEngine.InputSystem.LowLevel.MouseState>(
            new UnityEngine.InputSystem.LowLevel.MouseState { position = at, scroll = new Vector2(0, 120 * notch) },
            new UnityEngine.InputSystem.LowLevel.MouseState { position = at });
    // The virtual mouse position (display pixels) of (u, v) inside a canvas rect: the inverse of PixelViewport.PointerForCanvas,
    // which only shifts by the game frame's place on the display.
    private static Vector2 Pointer(RectTransform rect, float u, float v)
    {
        var canvas = rect.GetComponentInParent<Canvas>();
        var r = rect.rect;
        var world = rect.TransformPoint(new Vector3(Mathf.Lerp(r.xMin, r.xMax, u), Mathf.Lerp(r.yMin, r.yMax, v)));
        return RectTransformUtility.WorldToScreenPoint(PixelViewport.CanvasCamera(canvas), world) - PixelViewport.PointerForCanvas(canvas, Vector2.zero);
    }

    // ---------- fight settings ----------

    // Normal, elite and boss rooms all show [전투 설정]: waves for a normal room, the test opponent for elite and boss.
    // The rooms are opened from their prefabs and never saved.
    private IEnumerator EncounterChecks()
    {
        var window = Window; var catalog = window.CheckCatalog; var checkRoom = window.CheckDoc;
        foreach (var type in new[] { RoomType.Normal, RoomType.Elite, RoomType.Boss })
        {
            string label = type == RoomType.Normal ? "일반 방" : type == RoomType.Elite ? "엘리트 방" : "보스방";
            string name = "전투 설정 · " + label + "에 버튼이 있고 " + (type == RoomType.Normal ? "웨이브가" : "시험 상대가") + " 열림";
            var template = type == RoomType.Normal ? catalog.DefaultRoom : catalog.rooms.FirstOrDefault(r => r.type == type);
            if (template == null) { Fail(name, "점검할 " + label + " 원본이 없습니다."); continue; }
            KeepPref("Workshop.Opened." + template.id);
            window.CheckOpen(WorkshopRoom.FromTemplate(template));
            yield return null;
            Run(name, () =>
            {
                var button = window.CheckButton("전투 설정");
                if (button == null) return label + " " + template.id + "에 [전투 설정] 버튼이 없습니다.";
                button.onClick.Invoke();
                string shown = window.CheckEncounter, expected = type == RoomType.Normal ? "Waves" : type.ToString();
                window.CheckCloseEncounter();
                return shown == expected ? null : "패널이 " + (shown.Length == 0 ? "열리지 않았습니다." : "다른 내용(" + shown + ")으로 열렸습니다.");
            });
            yield return null;
        }
        // The elite room's test opponents are the floor elites the game rolls, read live from the minion registry (WorkshopCatalog.Elites).
        // Without DATA it is the list the catalog used to bake. Only reads; no DATA or structure state is written.
        Run("전투 설정 · 엘리트 시험 상대 = 엘리트 후보", () =>
        {
            var elites = catalog.Elites;
            if (elites.Length == 0) return "엘리트 후보가 없습니다(몬스터 등록부를 찾지 못함).";
            var foes = window.CheckTrialFoes(RoomType.Elite);
            return foes.ToHashSet().SetEquals(elites) ? null : "시험 상대 " + string.Join(", ", foes.Select(f => f.name)) + " · 후보 " + string.Join(", ", elites.Select(e => e.name));
        });
        window.CheckOpen(checkRoom);
        yield return null;
    }

    // ---------- camera bounds (방별 카메라 범위) ----------

    // [카메라 범위] swaps the toolbox for the camera panel and shows the range on the map. 박스 지정 starts from the default
    // range widened to whole tiles; map drags move and resize it on whole tiles, one undo step per drag. The box reaches
    // the game room through WorkshopGeometry.ApplyCamera. Only the throwaway check room is edited.
    private IEnumerator CameraChecks()
    {
        var window = Window;
        float cell = window.CheckCell;
        Run("카메라 범위 · 버튼이 도구 상자를 카메라 칸으로 바꿈", () =>
        {
            var button = window.CheckButton("카메라 범위");
            if (button == null) return "[카메라 범위] 버튼이 없습니다.";
            button.onClick.Invoke();
            if (!window.CheckCameraOpen) return "카메라 칸이 열리지 않았습니다.";
            if (window.CheckButton("카메라 기본값") == null || window.CheckButton("카메라 박스") == null) return "기본값·박스 지정 버튼이 없습니다.";
            if (window.CheckButton("자동 타일") != null) return "도구 상자가 그대로 남아 있습니다.";
            var preview = window.CheckPreview;
            if (!preview.CameraShown || !preview.CameraDefault.HasValue) return "지도에 기본 범위가 보이지 않습니다.";
            return preview.CameraBox.HasValue ? "박스를 지정하지 않았는데 박스가 보입니다." : null;
        });
        yield return null;
        Run("카메라 범위 · 박스 지정은 기본 범위를 칸에 맞춰 덮음", () =>
        {
            window.CheckButton("카메라 박스").onClick.Invoke();
            var doc = window.CheckDoc;
            if (!doc.cameraEdited || !doc.cameraUseBox) return "문서에 박스 지정이 기록되지 않았습니다.";
            var range = window.CheckPreview.CameraDefault;
            if (!range.HasValue) return "기본 범위가 없습니다.";
            var d = range.Value; var box = doc.cameraBox;
            if (!(box.xMin <= d.xMin + .001f && box.yMin <= d.yMin + .001f && box.xMax >= d.xMax - .001f && box.yMax >= d.yMax - .001f))
                return "박스 " + box + "가 기본 범위 " + d + "를 덮지 않습니다.";
            if (window.CheckPreview.CameraBox != box) return "지도의 박스가 문서와 다릅니다.";
            return window.CheckInput("카메라 너비") != null ? null : "숫자 칸이 없습니다.";
        });
        yield return null;
        Run("카메라 범위 · 안쪽 끌기는 칸 단위로 옮김", () =>
        {
            var box = window.CheckDoc.cameraBox;
            window.CheckCameraDrag(box.center, box.center + new Vector2(cell * 2.2f, -cell * .9f));
            var moved = window.CheckDoc.cameraBox;
            var want = new Rect(box.position + new Vector2(cell * 2, -cell), box.size);
            return SameRect(moved, want) ? null : "옮긴 박스 " + moved + " · 기대 " + want;
        });
        Run("카메라 범위 · 가장자리 끌기는 크기만 바꾸고 실행 취소 한 번에 돌아감", () =>
        {
            var box = window.CheckDoc.cameraBox;
            window.CheckCameraDrag(new Vector2(box.xMax, box.center.y), new Vector2(box.xMax + cell * 3.1f, box.center.y));
            var grown = window.CheckDoc.cameraBox;
            var want = new Rect(box.position, box.size + new Vector2(cell * 3, 0));
            if (!SameRect(grown, want)) return "넓힌 박스 " + grown + " · 기대 " + want;
            window.CheckUndo();
            var back = window.CheckDoc.cameraBox;
            return SameRect(back, box) ? null : "실행 취소 뒤 " + back + " · 기대 " + box;
        });
        yield return null;
        Run("카메라 범위 · 숫자 칸(칸 단위) 적용", () =>
        {
            var w = window.CheckInput("카메라 너비"); var h = window.CheckInput("카메라 높이");
            if (w == null || h == null) return "숫자 칸이 없습니다.";
            w.text = "30"; h.text = "20";
            window.CheckButton("카메라 박스 적용").onClick.Invoke();
            var box = window.CheckDoc.cameraBox;
            return Mathf.Abs(box.width - 30 * cell) < .001f && Mathf.Abs(box.height - 20 * cell) < .001f ? null : "적용한 박스 " + box;
        });
        yield return null;
        Run("카메라 범위 · 게임 방에 박스가 들어가고 폭 0 박스는 거부", () =>
        {
            var doc = window.CheckDoc;
            var go = new GameObject("Camera check room");
            try
            {
                var room = go.AddComponent<RoomInstance>();
                WorkshopGeometry.ApplyCamera(doc, room);
                if (!room.useCameraBox || room.cameraBox != doc.cameraBox) return "방에 들어간 값 " + room.useCameraBox + " " + room.cameraBox;
                var bad = JsonUtility.FromJson<WorkshopRoom>(doc.Serialize());
                bad.cameraBox = new Rect(bad.cameraBox.position, new Vector2(0, bad.cameraBox.height));
                try { bad.Validate(window.CheckCatalog); return "폭 0인 박스를 받아들였습니다."; }
                catch (InvalidDataException) { return null; }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        });
        Run("카메라 범위 · 기본값으로 돌리고 닫으면 도구 상자가 돌아옴", () =>
        {
            window.CheckButton("카메라 기본값").onClick.Invoke();
            if (window.CheckDoc.cameraUseBox) return "기본값으로 돌아가지 않았습니다.";
            if (window.CheckPreview.CameraBox.HasValue) return "기본값인데 박스가 보입니다.";
            window.CheckButton("카메라 범위 닫기").onClick.Invoke();
            if (window.CheckCameraOpen || window.CheckPreview.CameraShown) return "닫았는데 범위가 남았습니다.";
            return window.CheckButton("자동 타일") != null ? null : "도구 상자가 돌아오지 않았습니다.";
        });
        yield return null;
    }
    private static bool SameRect(Rect a, Rect b) => (a.min - b.min).sqrMagnitude < 1e-6f && (a.max - b.max).sqrMagnitude < 1e-6f;

    // ---------- links to the monster screen (menu and batch, no DATA writes) ----------

    // 방 편집의 두 연결 버튼(배치물 수치 창 [몬스터 화면], 전투 설정의 군집 이름)과 ← 뒤로로 같은 방 지도에 돌아오기.
    // 몬스터 화면은 문서를 열기만 한다. 연 문서·방의 '마지막으로 연 시각'은 Cleanup이 되돌린다. 원본 방은 저장하지 않고 더한 웨이브는 실행 취소로 되돌린다.
    // 클릭 뒤 한 프레임을 기다려야 LateUpdate가 지도를 뒤로가기 기록에 넣는다.
    private IEnumerator LinkChecks()
    {
        var window = Window; var catalog = window.CheckCatalog; var checkRoom = window.CheckDoc;
        foreach (var e in ProjectParameterBindings.All().Concat(ProjectContentVariants.Entries)) KeepPref("Workshop.Opened." + e.Document);
        static string Try(Func<string> body) { try { return body(); } catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; } }
        string Opened(string button, ScriptableObject expected)
        {
            var open = window.CheckButton(button);
            if (open == null) return "[" + button + "] 버튼이 없습니다.";
            open.onClick.Invoke();
            if (window.CheckPage != "Monsters") return window.CheckPage + " 화면입니다 · " + window.CheckNotice;
            return window.CheckMonsterSource == expected ? null : "다른 항목이 열렸습니다: " + (window.CheckMonsterSource != null ? window.CheckMonsterSource.name : "없음") + " (기대 " + expected.name + ")";
        }
        string BackToMap(string id)
        {
            var back = window.CheckButton("뒤로");
            if (back == null || !back.interactable) return "[← 뒤로]를 누를 수 없습니다.";
            back.onClick.Invoke();
            return window.CheckPage != "Map" ? "뒤로가 " + window.CheckPage + " 화면으로 갔습니다." : window.CheckDoc?.id == id ? null : "다른 방 지도로 돌아왔습니다.";
        }

        // 점검 방에 적 하나를 놓고 고른다 → [선택한 배치물 수치] → [몬스터 화면] → 그 프리팹의 적 → ← 뒤로 → 같은 방
        var piece = catalog.pieces.FirstOrDefault(p => p.enemy && p.prefab != null && p.prefab.GetComponentInChildren<BaseEntity>(true)?.MinionData != null);
        string pieceId = Guid.NewGuid().ToString("N");
        string failure = Try(() =>
        {
            if (piece == null) return "적 프리팹 배치물이 카탈로그에 없습니다.";
            window.CheckTool("Select");
            window.CheckBeginStroke();
            window.CheckDoc.pieces.Add(new WorkshopRoom.Piece { id = pieceId, catalog = piece.id, local = Vector3.zero });
            window.CheckEndStroke(); window.CheckRebuild();
            window.CheckSelect(pieceId);
            return null;
        });
        yield return null;
        failure ??= Try(() =>
        {
            var numbers = window.CheckButton("선택한 배치물 수치");
            if (numbers == null) return "[선택한 배치물 수치] 버튼이 없습니다.";
            numbers.onClick.Invoke();
            return Opened("몬스터 화면에서 열기", piece.prefab.GetComponentInChildren<BaseEntity>(true).MinionData);
        });
        yield return null;
        Run("연결 · 배치한 적에서 몬스터 화면", () => failure ?? BackToMap(roomId));
        checkRoom.pieces.RemoveAll(p => p.id == pieceId);
        window.CheckOpen(checkRoom);
        yield return null;

        // 일반 방 원본 → [전투 설정] → [웨이브 추가] → 군집 이름 [군집 열기] → 군집 보기·그 군집 → ← 뒤로 → 같은 방.
        // 실행 취소로 원본과 같아지면 방의 임시 저장이 지워진다. 임시 저장 폴더(점검 중에는 임시 폴더)에 새 파일이 남지 않아야 한다.
        var template = catalog.DefaultRoom;
        string[] Drafts() { WorkshopDrafts.Flush(); return Directory.Exists(WorkshopDrafts.Folder) ? Directory.GetFiles(WorkshopDrafts.Folder).Select(Path.GetFileName).ToArray() : Array.Empty<string>(); }
        var draftsBefore = Drafts();
        int waves = 0;
        failure = Try(() =>
        {
            if (template == null) return "일반 방 원본이 없습니다.";
            KeepPref("Workshop.Opened." + template.id);
            window.CheckOpen(WorkshopRoom.FromTemplate(template));
            return null;
        });
        yield return null;
        failure ??= Try(() =>
        {
            var encounter = window.CheckButton("전투 설정");
            if (encounter == null) return "[전투 설정] 버튼이 없습니다.";
            encounter.onClick.Invoke();
            var add = window.CheckButton("웨이브 추가");
            if (add == null || !add.interactable) return "[웨이브 추가]를 누를 수 없습니다.";
            waves = window.CheckDoc.waves.Count;
            add.onClick.Invoke();
            return Opened("군집 열기", catalog.FindCluster(window.CheckDoc.waves[^1])?.asset);
        });
        yield return null;
        failure ??= Try(() => BackToMap(template.id));
        failure ??= Try(() => { window.CheckUndo(); return window.CheckDoc.waves.Count == waves ? null : "실행 취소 뒤 웨이브가 " + window.CheckDoc.waves.Count + "개입니다 (" + waves + "개 기대)."; });
        window.CheckOpen(checkRoom);
        yield return null;
        Run("연결 · 전투 설정 군집에서 군집 보기", () => failure ?? (Drafts().Except(draftsBefore).ToArray() is { Length: > 0 } added ? "임시 저장 파일이 새로 남았습니다: " + string.Join(", ", added) : null));
    }

    private static int Enemies() =>
        FindObjectsOfType<CharacterHealth>().Count(h => !h.transform.root.CompareTag("Player") && !h.IsDead);
    private static bool InTrial() =>
        SceneManager.GetActiveScene().name != WorkshopTrial.SceneName && !UnityNote.SceneLoader.IsLoading &&
        TestRoom() != null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null;

    private IEnumerator Reload(Action start)
    {
        var marker = new GameObject("Self check scene marker");
        start();
        yield return Until(() => marker == null, 30);
        yield return Until(InTrial, 40);
        yield return Pause(1.5f);
    }

    // 시험 관문: 복구 파일이 없는 Title 페이지(번역 새 키 입력 중)가 미저장이면 F6이 씬을 바꾸지 않고 묻는다. [취소]는 시험하지 않고 편집을 남기고,
    // [버리고 시험]은 그 페이지만 비운 뒤 시험한다. 시험이 시작되면(관문이 없던 옛 동작 포함) 편집기로 돌아와 TrialChecks를 잇는다.
    private IEnumerator TrialGateChecks()
    {
        WorkshopTrial.WalkMode = true;
        Window.CheckDirtyTitle(true);
        Window.CheckPlay();
        bool asked = !WorkshopTrial.Active;
        Run("시험 관문 · Title 미저장 + F6이 묻고 [취소]는 시험하지 않음", () =>
        {
            if (!asked) return "묻지 않고 시험을 시작했습니다(저장하지 않은 UI·보상 번역 편집이 창과 함께 사라집니다).";
            if (Window.CheckButton("확인/버리고 시험") == null || ProjectContentStore.Authoring && Window.CheckButton("확인/저장 후 시험") == null)
                return "관문에 [저장 후 시험]·[버리고 시험]이 없습니다.";
            Window.CheckButton("확인/취소")?.onClick.Invoke();
            if (WorkshopTrial.Active) return "[취소]했는데 시험이 시작됐습니다.";
            return Window.CheckTitleDirty ? null : "[취소]했는데 편집이 사라졌습니다.";
        });
        if (asked)
        {
            Window.CheckPlay();
            Window.CheckButton("확인/버리고 시험")?.onClick.Invoke();
            Run("시험 관문 · [버리고 시험]은 그 편집만 버리고 시험", () =>
                !WorkshopTrial.Active ? "[버리고 시험]을 눌렀는데 시험이 시작되지 않았습니다 · " + Window.CheckNotice :
                Window.CheckTitleDirty ? "시험을 시작했는데 편집이 남았습니다." : null);
        }
        var window = Window;
        if (window != null) window.CheckDirtyTitle(false);   // 시험 씬으로 바뀌는 중이면 창이 이미 없을 수 있다
        if (!WorkshopTrial.Active) yield break;
        yield return Until(InTrial, 40);
        var marker = new GameObject("Self check scene marker");
        WorkshopTrial.Open();
        yield return Until(() => marker == null, 30);
        yield return Until(() => Window != null && Window.CheckPreview != null, 30);
        yield return Pause(.5f);
    }

    private IEnumerator TrialChecks()
    {
        WorkshopTrial.WalkMode = true;
        yield return Reload(() => Window.CheckPlay());
        Run("시험 · 걷기 모드에서 적이 나오지 않음", () =>
        {
            if (!InTrial()) return "시험 화면이 열리지 않았습니다.";
            var room = TestRoom();
            if (!room.isCleared) return "방이 전투 상태입니다.";
            int n = Enemies();
            return n == 0 ? null : "적 " + n + "명이 있습니다.";
        });
        Run("시험 · 출구 통로에 예전 잔디가 없음", () =>
        {
            var grounds = FindObjectsOfType<Tilemap>().Where(m => m.name == "Ground" && m.GetComponentInParent<RoomInstance>() == null);
            int grass = 0;
            foreach (var map in grounds)
                foreach (var p in map.cellBounds.allPositionsWithin)
                    if (map.GetTile(p)?.name == "Tilemap_16px_1") grass++;
            return grass == 0 ? null : "잔디 " + grass + "칸이 깔렸습니다.";
        });
        float max = 0;
        Run("시험 · 다시 시작 준비 (피해 주기)", () =>
        {
            var hp = GameManager.Instance.PLAYERCONTROLLER.Stat.Health;
            max = hp.MaxHP;
            hp.TakeDamage(new DamageInfo(max * .3f, DamageType.Fixed, hp.gameObject));
            return hp.CurHP < max ? null : "피해가 들어가지 않았습니다.";
        });
        yield return Reload(() => WorkshopTrial.Restart());
        Run("시험 · 다시 시작하면 처음 상태", () =>
        {
            if (!InTrial()) return "다시 시작한 화면이 열리지 않았습니다.";
            var hp = GameManager.Instance.PLAYERCONTROLLER.Stat.Health;
            if (hp.CurHP < hp.MaxHP) return "체력이 " + hp.CurHP + "/" + hp.MaxHP + "입니다.";
            return TestRoom().isCleared && Enemies() == 0 ? null : "걷기 모드가 유지되지 않았습니다.";
        });
        // 다시 시작 = 끝난 시험 + 새 시험. 시험 세이브는 고정 폴더 하나를 시작할 때 비우므로 시험마다 GUID 폴더가 쌓이지 않는다(D1-089).
        Run("시험 · 시험 세이브는 고정 폴더 하나(다시 시작해도 쌓이지 않음)", () =>
        {
            string folder = Path.Combine(Application.temporaryCachePath, "WorkshopTrial");
            if (WorkshopTrial.SaveFolder != folder) return "시험 세이브 폴더가 " + WorkshopTrial.SaveFolder + "입니다.";
            int left = Directory.Exists(folder) ? Directory.GetDirectories(folder).Length : 0;
            return left == 0 ? null : "시험 세이브 폴더 안에 하위 폴더 " + left + "개가 남았습니다.";
        });
        WorkshopTrial.WalkMode = false;
        yield return Reload(() => WorkshopTrial.Restart());
        yield return Until(() => Enemies() > 0, 10);
        Run("시험 · 걷기 모드를 끄면 전투 시작", () =>
            !InTrial() ? "시험 화면이 열리지 않았습니다." : Enemies() > 0 ? null : "적이 나오지 않았습니다.");
        var marker = new GameObject("Self check scene marker");
        WorkshopTrial.Open();
        yield return Until(() => marker == null, 30);
        yield return Until(() => Window != null && Window.CheckPreview != null, 30);
        yield return Pause(.5f);
        Run("시험 · 편집기로 돌아오면 같은 방", () =>
            Window?.CheckDoc?.id == roomId ? null : "편집기에 다른 방이 열렸습니다.");
    }

    // ---------- status line hints ----------

    // Hovering a button puts its line in the status bar; leaving puts back the line that was there (the notice, the map's tool line,
    // or the page's own line). Runs after the trial, on the map, then on the game content hub. Pointer events are sent directly.
    private IEnumerator HintChecks()
    {
        Run("상태 줄 · 지도 버튼에서 떠나면 원래 안내로", () => HoverBack("격자"));
        // The map card is checked here while the room is still open; HelpChecks does the card off the map.
        Run("글자 · 지도 도움말 카드 모든 쪽", () => HelpText("지도 도움말"));
        Run("도움말 · 지도 카드는 편집 쪽부터 세 쪽", () => HelpPages("편집 단축키", "편집 단축키", "제작실 공통", "시험 중 디버그"));
        Window?.CheckShowContent();
        yield return null;
        Run("상태 줄 · 콘텐츠 헤더 버튼에서 떠나면 원래 안내로", () => HoverBack("처음 화면"));
        Run("상태 줄 · 방금 띄운 알림은 다시 그린 버튼 호버가 덮지 않는다", () => FreshNotice("처음 화면"));
    }

    // Content saves Draw and then Say; the rebuilt button under a resting pointer gets an enter on the next frame.
    // A notice said within two frames stays (same frame here). The notice is cleared again so it does not follow to the room list.
    private static string FreshNotice(string name)
    {
        var window = Window;
        var button = window != null ? window.CheckButton(name) : null;
        if (button == null) return "[" + name + "] 버튼을 찾지 못했습니다.";
        const string said = "자동 점검 알림";
        var pointer = new PointerEventData(EventSystem.current);
        window.CheckSay(said);
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        string shown = window.CheckStatusLine;
        window.CheckSay("");
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        return shown == said ? null : "방금 띄운 알림이 '" + shown + "'(으)로 덮였습니다.";
    }

    private static string HoverBack(string name)
    {
        var window = Window;
        var button = window != null ? window.CheckButton(name) : null;
        if (button == null) return "[" + name + "] 버튼을 찾지 못했습니다.";
        string usual = window.CheckStatusLine;
        var pointer = new PointerEventData(EventSystem.current);
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
        string shown = window.CheckStatusLine;
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
        string back = window.CheckStatusLine;
        if (shown == usual) return "가리켜도 상태 줄이 그대로입니다: " + usual;
        return back == usual ? null : "떠난 뒤 '" + back + "' · 원래 '" + usual + "'";
    }

    // ---------- help card ----------

    // Opens the card with its header button (id "단축키": [단축키 ?] on the map, [?] elsewhere), reads its page buttons,
    // optionally picks a page, and closes it with [닫기].
    private static string HelpPages(string pick, params string[] expected)
    {
        var window = Window;
        var open = window != null ? window.CheckButton("단축키") : null;
        if (open == null) return "머리줄 단축키 버튼을 찾지 못했습니다.";
        open.onClick.Invoke();
        if (!window.CheckHelpOpen) return "머리줄 단축키 버튼으로 카드가 열리지 않았습니다.";
        string[] shown = window.CheckHelpPages;
        if (pick != null) window.CheckButton("도움말 " + pick)?.onClick.Invoke();
        window.CheckButton("도움말 닫기")?.onClick.Invoke();
        if (window.CheckHelpOpen) return "[닫기]로 카드가 닫히지 않았습니다.";
        return shown.SequenceEqual(expected) ? null : "쪽이 " + string.Join(", ", shown) + "입니다.";
    }

    // Every page of the card the header button opens (Drawn). It ends on the last page; the HelpPages run after it picks the page again.
    private static string HelpText(string where)
    {
        var window = Window;
        var open = window != null ? window.CheckButton("단축키") : null;
        if (open == null) return "머리줄 단축키 버튼을 찾지 못했습니다.";
        open.onClick.Invoke();
        if (!window.CheckHelpOpen) return "머리줄 단축키 버튼으로 카드가 열리지 않았습니다.";   // no pages would pass with nothing checked
        try
        {
            var problems = window.CheckHelpPages.Select(p => { window.CheckButton("도움말 " + p).onClick.Invoke(); return Drawn(where + " " + p); })
                .Where(p => p != null).ToArray();
            return problems.Length == 0 ? null : string.Join(" / ", problems);
        }
        finally { window.CheckButton("도움말 닫기")?.onClick.Invoke(); }
    }

    // Off the map (the game content hub HintChecks left open): the header [?] and the ? key open the card without the map's page,
    // starting on the workshop-wide page even though the map check last chose the map's page; Esc closes only the card.
    // The [?] check picks the workshop-wide page, since an earlier choice off the map is remembered (commonHelpPage).
    // Keys go through a virtual keyboard (WorkshopItemCheck.Press).
    private IEnumerator HelpChecks()
    {
        var window = Window;
        if (window == null) { Fail("도움말 · 준비", "제작실 화면을 찾지 못했습니다."); yield break; }
        Run("글자 · 지도 밖 도움말 카드 모든 쪽", () => HelpText("도움말"));
        Run("도움말 · 지도 밖 머리줄 [?]는 공통·디버그 두 쪽", () => HelpPages("제작실 공통", "제작실 공통", "시험 중 디버그"));
        yield return WorkshopItemCheck.Press(UnityEngine.InputSystem.Key.Slash);
        Run("도움말 · 지도 밖 ? 키는 제작실 공통 쪽부터", () =>
        {
            if (!window.CheckHelpOpen) return "? 키로 카드가 열리지 않았습니다.";
            string missing = new[] { "Ctrl+Shift+S", "마우스 뒤로", "값 클릭" }.FirstOrDefault(t => !window.CheckShows(t));
            return missing == null ? null : "열린 쪽에 '" + missing + "' 줄이 없습니다.";
        });
        yield return WorkshopItemCheck.Press(UnityEngine.InputSystem.Key.Escape);
        Run("도움말 · Esc는 카드만 닫고 화면은 그대로", () =>
            window.CheckHelpOpen ? "Esc로 카드가 닫히지 않았습니다." : window.CheckPage == "Content" ? null : "Esc가 " + window.CheckPage + " 화면으로 옮겼습니다.");
        yield return WorkshopItemCheck.Press(UnityEngine.InputSystem.Key.Slash);
        bool reopened = window.CheckHelpOpen;
        yield return WorkshopItemCheck.Press(UnityEngine.InputSystem.Key.Slash);
        Run("도움말 · ? 키를 다시 누르면 닫힘", () => !reopened ? "? 키로 카드가 다시 열리지 않았습니다." : window.CheckHelpOpen ? "? 키로 카드가 닫히지 않았습니다." : null);
    }

    // ---------- screens (menu and batch, no DATA writes) ----------

    // Opens each screen with the author's buttons, starting on the game content hub HelpChecks left open, and checks the page,
    // the draw-failure notice and the text (Drawn). Opening only reads DATA; the "last opened" times and the recent list it
    // touches are put back by Cleanup. A new content screen adds a row here (plan, common done condition 6).
    private IEnumerator ScreenChecks()
    {
        foreach (var e in ProjectParameterBindings.All().Concat(ProjectContentVariants.Entries)) KeepPref("Workshop.Opened." + e.Document);
        var steps = new (string name, string page, string[] clicks, string search)[]
        {
            ("처음 화면", "Home", new[] { "처음 화면" }, "콘텐츠 찾기"),
            ("게임 콘텐츠 허브", "Content", new[] { "게임 콘텐츠" }, null),
            ("상태이상", "Status", new[] { "상태이상" }, null),
            ("아이템", "Items", new[] { RoomWorkshopWindow.ScreenPick, "탭/아이템" }, "아이템 검색"),
            ("몬스터", "Monsters", new[] { RoomWorkshopWindow.ScreenPick, "탭/몬스터" }, "몬스터 검색"),
            // 군집·패턴 보기, 그리고 적 보기로 되돌린다(보기는 탭을 다시 열어도 남으므로 다음 화면·몬스터 검사가 적 보기에서 시작하게).
            ("몬스터 · 군집", "Monsters", new[] { "몬스터 보기/군집" }, null),
            ("몬스터 · 패턴", "Monsters", new[] { "몬스터 보기/패턴" }, null),
            ("몬스터 · 적 보기로", "Monsters", new[] { "몬스터 보기/적" }, null),
            // 소환수 화면과 스킬 보기, 그리고 소환수 보기로 되돌린다(몬스터와 같은 이유).
            ("소환수", "Minions", new[] { RoomWorkshopWindow.ScreenPick, "탭/소환수" }, "소환수 검색"),
            ("소환수 · 스킬", "Minions", new[] { "소환수 보기/스킬" }, "소환수 검색"),
            ("소환수 · 소환수 보기로", "Minions", new[] { "소환수 보기/소환수" }, null),
            ("장비", "Equipment", new[] { RoomWorkshopWindow.ScreenPick, "탭/장비" }, "장비 검색"),
            ("화면·연출", "Presentation", new[] { RoomWorkshopWindow.ScreenPick, "탭/화면·연출" }, "연출 검색"),
            ("사운드", "Sound", new[] { RoomWorkshopWindow.ScreenPick, "탭/사운드" }, "소리 검색"),
            ("식당", "Restaurant", new[] { RoomWorkshopWindow.ScreenPick, "탭/식당" }, "식당 검색"),
            ("플레이어", "Balance", new[] { RoomWorkshopWindow.ScreenPick, "탭/플레이어" }, null),
            ("모든 수치", "Parameters", new[] { RoomWorkshopWindow.ScreenPick, "게임 콘텐츠", "콘텐츠 수치" }, "데이터 검색"),
            ("대사", "Dialogue", new[] { RoomWorkshopWindow.ScreenPick, "게임 콘텐츠", "대사 편집" }, null),
            ("번역", "Translations", new[] { "UI·보상 번역" }, "번역 검색"),
            ("아트", "Art", new[] { "처음 화면", "아트" }, "아트 검색"),
            // 게임 설정은 열면 floorSettings를 임시 개인 폴더(UseTestHome)에서 읽어 점검 뒤에도 들고 있으므로 넣지 않는다.
            ("플레이어 수치", "Balance", new[] { "처음 화면", "게임 콘텐츠", "플레이어 수치" }, null),
        };
        // 열기 시간(X27W-6)을 남기는 화면: 화면을 여는 마지막 버튼 클릭(동기 Draw)과 그 프레임이 끝나 점검이 다시 도는 시점까지.
        var timedOpen = new HashSet<string> { "아이템", "몬스터", "소환수", "장비" };
        foreach (var step in steps)
        {
            string missing = null;
            var open = System.Diagnostics.Stopwatch.StartNew();
            foreach (var id in step.clicks)
            {
                var button = Window != null ? Window.CheckButton(id) : null;
                if (button == null) { missing = id; break; }
                // [화면 고르기]·허브 같은 앞 클릭은 직전 화면을 다시 그리므로 열기 시간은 화면을 여는 마지막 클릭부터 잰다.
                if (id == step.clicks[step.clicks.Length - 1]) open.Restart();
                button.onClick.Invoke();
            }
            long clickMs = open.ElapsedMilliseconds;
            yield return null;
            // ponytail: yield return null은 다음 프레임 Update 뒤에 돌아오므로 프레임 끝 값에 다음 프레임 앞부분이 조금 더 든다. WaitForEndOfFrame은 배치에서 믿기 어려워 쓰지 않았다.
            if (missing == null && timedOpen.Contains(step.name)) Info("열기 · " + step.name + " 클릭 " + clickMs + "ms · 프레임 끝까지 " + open.ElapsedMilliseconds + "ms");
            bool opened = missing == null && Window != null && Window.CheckPage == step.page;
            Run("화면 · " + step.name, () => missing != null ? "[" + missing + "] 버튼을 찾지 못했습니다." :
                Window.CheckPage != step.page ? Window.CheckPage + " 화면입니다 · " + Window.CheckNotice : Drawn(step.name));
            if (opened) yield return DrawCheck(step.name);   // 끝에 한 프레임을 넘기므로 다음 단계의 열기 시간에 꺼진 사본 정리가 섞이지 않는다
            if (step.page == "Content") Run("헤더 · 화면 고르기", HeaderTabs);
            // 번역은 표(언어)를 고른 뒤에 검색칸이 있다. 검색어가 있는 동안은 목록이 비어 번역 본문의 글자는 보지 않는다.
            if (step.search != null) yield return SearchCheck(step.name, step.search, step.page == "Translations" ? "UI Text Table · ko" : null);
            if (step.page == "Translations") { yield return KeywordTableCheck(); yield return TranslationGlyphCheck(); }
        }
        // 방 목록(X27W-7): 그릴 때마다 임시 방 파일을 모두 다시 읽으므로 파일 수와 함께 남긴다. 다음 단계(카탈로그 굽기)는 화면을 쓰지 않는다.
        Window?.CheckShowList();
        yield return null;
        if (Window != null && Window.CheckPage == "Desk") yield return DrawCheck("방 목록", " drafts=" + FileCount(WorkshopDrafts.Folder) + " stamps=" + FileCount(WorkshopStamp.Folder));
    }

    // D1-047: 번역·대사 본문은 제작판에서 아틀라스를 다시 굽지 못해 없는 글자가 게임에 빈칸으로 나온다. 미리보기(WorkshopUI.TextPreview)가
    // 경고 줄 "글꼴 경고"를 띄워야 한다. 새 번역 본문에 정적 아틀라스에 없는 '뷁'(U+BDC1)을 넣고 본다. 저장하지 않으므로 DATA에 쓰지 않는다.
    private IEnumerator TranslationGlyphCheck()
    {
        const char Absent = (char)0xBDC1;
        Window?.CheckTranslationPicker();
        yield return null;
        Window?.CheckButton("UI Text Table · ko")?.onClick.Invoke();
        yield return null;
        Window?.CheckButton("새 번역")?.onClick.Invoke();
        yield return null;
        var body = Window != null ? Window.CheckInput("새 번역 본문") : null;
        if (body != null) body.text = "QA" + Absent;
        yield return null;
        Run("번역 · 글꼴 경고", () =>
        {
            if (body == null) return "[새 번역 본문] 입력칸을 찾지 못했습니다.";
            string warning = Window.CheckText("글꼴 경고");
            return warning == null ? "미리보기에 '글꼴 경고' 줄이 없습니다."
                : warning.IndexOf(Absent) < 0 ? "'글꼴 경고'에 U+BDC1이 없습니다: " + warning : null;
        });
        Window?.CheckTranslationPicker();
        yield return null;
    }

    // 키워드 사전(KeywordDictionary의 LocalizedString)도 DATA 번역이 런타임에 덮으므로 번역 화면이 그 표를 열 수 있어야 한다(X25-11).
    // 표 고르기 세 번째 줄의 [KeywordTextTable · ko]로 열고 키가 있는지 본다(세 줄 배치의 글자·넘침은 위 '화면 · 번역'이 본다).
    // 행 글자는 보지 않는다: 긴 설명은 행 버튼에서 말줄임이 정상이다. 끝나면 표 고르기로 되돌린다.
    private IEnumerator KeywordTableCheck()
    {
        const string Open = "KeywordTextTable · ko";
        Window?.CheckTranslationPicker();
        yield return null;
        // 누르면 화면을 다시 그려 이 버튼은 파괴된다(Unity null). 있었는지는 누르기 전에 기억한다.
        var button = Window != null ? Window.CheckButton(Open) : null;
        bool found = button != null;
        if (found) button.onClick.Invoke();
        yield return null;
        Run("번역 · 키워드 표", () =>
        {
            if (!found) return "표 고르기에 [" + Open + "]가 없습니다.";
            string table = Window.CheckTranslationTable;
            if (table == null || !table.StartsWith("KeywordTextTable/", StringComparison.Ordinal)) return "키워드 표가 열리지 않았습니다 · " + (table ?? "표 고르기");
            return table.EndsWith("/0", StringComparison.Ordinal) ? "키워드 표에 키가 없습니다." : null;
        });
        Window?.CheckTranslationPicker();
        yield return null;
    }

    // 게임 콘텐츠 헤더(허브 화면): 탭 줄 없이 [화면 고르기](캡션 '전체 ▼')가 [?](id 단축키) x−4 안에서 끝나고 위치 표시(이름 "위치")가 보이며,
    // 누르면 목록 행이 허브 · 플레이어 · 상태이상 · 아이템 · 몬스터 · 소환수 · 장비 · 화면·연출 · 사운드 순서다(다시 눌러 닫는다).
    private static string HeaderTabs()
    {
        var window = Window;
        var help = window != null ? window.CheckButton("단축키") : null;
        var pick = window != null ? window.CheckButton(RoomWorkshopWindow.ScreenPick) : null;
        if (help == null || pick == null) return "머리줄 [?] 또는 [화면 고르기]를 찾지 못했습니다.";
        if (window.CheckHeaderTabs.Length > 0) return "탭 줄이 남아 있습니다: " + string.Join(", ", window.CheckHeaderTabs.Select(t => t.name));
        string caption = pick.GetComponentInChildren<TMPro.TMP_Text>().text;
        if (caption != "전체 ▼") return "[화면 고르기] 캡션이 '" + caption + "'입니다.";
        var r = (RectTransform)pick.transform;
        float limit = ((RectTransform)help.transform).anchoredPosition.x - 4;
        if (r.anchoredPosition.x + r.sizeDelta.x > limit) return "[화면 고르기] 오른쪽 끝이 [?] 앞 x" + limit + "을 넘습니다.";
        if (window.CheckText("위치") == null) return "위치 표시가 숨었습니다.";
        pick.onClick.Invoke();
        var rows = window.CheckScreenMenu;
        window.CheckButton(RoomWorkshopWindow.ScreenPick)?.onClick.Invoke();
        if (!rows.SequenceEqual(WorkshopStatusCheck.ScreenMenu)) return "목록 행이 " + string.Join(", ", rows) + "입니다.";
        return window.CheckTabMenu ? "다시 눌러도 목록이 닫히지 않았습니다." : null;
    }

    // 공용 검색칸(SearchBox): 맞는 것이 없는 검색어로 칸을 떠나면 칸 안에 '0개'와 ×가 보이고(글리프·넘침도 본다), ×를 누르면 빈 칸으로 돌아간다.
    // 검색어는 화면 상태에만 있고 DATA·초안에 쓰지 않는다.
    private IEnumerator SearchCheck(string screen, string box, string open)
    {
        const string Query = "zq9#";
        if (open != null) { Window?.CheckButton(open)?.onClick.Invoke(); yield return null; }
        // 적용하면 화면을 다시 그려 이 칸은 없어진다(Run에서는 새 칸을 찾는다).
        var field = Window != null ? Window.CheckInput(box) : null;
        bool found = field != null;
        if (found) { field.text = Query; field.onEndEdit.Invoke(field.text); }
        yield return null;
        Run("검색칸 · " + screen, () =>
        {
            if (!found) return "[" + box + "] 검색칸을 찾지 못했습니다" + (open != null ? " ([" + open + "]을 누른 뒤)." : ".");
            string count = Window.CheckText("검색 건수");
            string failure = Window.CheckInput(box)?.text != Query ? "검색어가 칸에 남지 않았습니다."
                : count != "0개" ? "건수가 '" + count + "'입니다 (0개여야 함)." : Drawn("검색칸 · " + screen);
            var clear = Window.CheckButton("검색어 지우기");
            if (clear == null) return failure ?? "검색어가 있는데 [×]가 없습니다.";
            clear.onClick.Invoke();   // 실패해도 지워 둔다(남은 검색어가 다음 화면 버튼을 가리지 않게)
            if (failure != null) return failure;
            if (Window.CheckInput(box)?.text != "") return "[×]를 눌렀는데 검색어가 남았습니다.";
            return Window.CheckButton("검색어 지우기") == null && Window.CheckText("검색 건수") == null ? null : "검색어를 지웠는데 ×·건수가 남았습니다.";
        });
    }

    // ---------- catalog bake ----------

    // 런타임 어셈블리는 편집기 어셈블리를 참조할 수 없어 감시기(WorkshopCatalogWatcher)는 이름으로 부른다.
    private static System.Reflection.MemberInfo WatcherMember(string name) =>
        Type.GetType("WorkshopCatalogWatcher, Assembly-CSharp-Editor", true)
            .GetMember(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .FirstOrDefault() ?? throw new MissingMemberException("WorkshopCatalogWatcher", name);
    private static object Watcher(string name, params object[] args) => WatcherMember(name) switch
    {
        System.Reflection.MethodInfo m => m.Invoke(null, args),
        System.Reflection.FieldInfo f => f.GetValue(null),
        System.Reflection.PropertyInfo p => p.GetValue(null),
        _ => throw new MissingMemberException("WorkshopCatalogWatcher", name),
    };
    // 감시기의 가져오기 후처리를 그 경로로 부른다(실제 재가져오기는 플레이 중 쓰는 에셋을 다시 읽을 수 있어 하지 않는다).
    private static void Imported(params string[] paths) =>
        Watcher("OnPostprocessAllAssets", paths, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

    // 1) 방 저장 한 번 = 굽기 한 번(X06-6): 저장의 프리팹 가져오기가 지연 굽기를 걸고 저장이 바로 굽는다. 지연 굽기는 건너뛰어야 한다.
    // 2) 바뀐 것이 없으면 플레이 전 점검(IsStale)이 그림·손·음원 전체 스캔(BakeAssets)을 하지 않고, 손 AOC가 바뀌면 스캔한다(X06-7).
    // 3) 소품 프리팹을 지우면 지연 굽기가 카탈로그에서 빼서 빈 배치물이 남지 않는다(X06-5). 프리팹을 만들고 지우므로 격리 복사본(배치)에서만.
    private IEnumerator CatalogChecks()
    {
        var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<WorkshopCatalog>(WorkshopCatalog.AssetPath);
        var room = catalog != null && catalog.rooms != null ? catalog.rooms.FirstOrDefault(r => r != null && r.room != null) : null;
        int bakes = 0;
        void Count(string message, string stack, LogType type)
        {
            if (message.StartsWith("[Workshop] ", StringComparison.Ordinal) && message.Contains(" templates, ")) bakes++;
        }
        Application.logMessageReceived += Count;
        try
        {
            if (room != null)
            {
                Imported(UnityEditor.AssetDatabase.GetAssetPath(room.room));   // SaveAsPrefabAsset의 가져오기와 같은 경로
                WorkshopPrefabs.RebuildCatalog?.Invoke();                         // WorkshopPrefabs.Save 끝의 바로 굽기
            }
            for (int i = 0; i < 3; i++) yield return null;
            yield return Pause(1f);
        }
        finally { Application.logMessageReceived -= Count; }
        Run("카탈로그 · 방 저장 한 번에 굽기 한 번", () => room == null ? "카탈로그에 방이 없습니다." : bakes == 1 ? null : "굽기가 " + bakes + "번 돌았습니다.");

        Run("카탈로그 · 바뀐 것이 없으면 플레이 전 점검이 전체 스캔을 건너뜀", () =>
        {
            int before = (int)Watcher("assetScans");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool stale = (bool)Watcher("IsStale");
            Debug.Log("[자동 점검] IsStale " + clock.ElapsedMilliseconds + "ms · 스캔 " + ((int)Watcher("assetScans") - before) + "번");
            if (stale) return "방금 구웠는데 IsStale이 true입니다.";
            return (int)Watcher("assetScans") == before ? null : "바뀐 것이 없는데 BakeAssets를 다시 돌렸습니다.";
        });
        Run("카탈로그 · 손 AOC가 바뀌면 플레이 전 점검이 다시 스캔", () =>
        {
            string aoc = UnityEditor.AssetDatabase.FindAssets("t:AnimatorOverrideController", new[] { "Assets" })
                .Select(UnityEditor.AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (aoc == null) return "AnimatorOverrideController가 없습니다.";
            Imported(aoc);
            int before = (int)Watcher("assetScans");
            Watcher("IsStale");
            return (int)Watcher("assetScans") == before + 1 ? null : aoc + "를 가져왔는데 BakeAssets를 돌리지 않았습니다.";
        });

        if (!Application.isBatchMode) yield break;
        const string Piece = "Assets/Prefabs/Map/Objects/Workshop Self Check Piece.prefab";
        var temp = new GameObject("Workshop Self Check Piece");
        bool made = UnityEditor.PrefabUtility.SaveAsPrefabAsset(temp, Piece) != null;
        DestroyImmediate(temp);
        yield return null;
        if (made) WorkshopPrefabs.RebuildCatalog?.Invoke();
        bool listed = made && catalog.pieces.Any(p => p != null && p.prefab != null && p.prefab.name == "Workshop Self Check Piece");
        if (made) UnityEditor.AssetDatabase.DeleteAsset(Piece);
        for (int i = 0; i < 3; i++) yield return null;
        yield return Pause(1f);
        Run("카탈로그 · 지운 소품 프리팹이 카탈로그에서 빠짐", () =>
            !made ? "임시 소품 프리팹을 만들지 못했습니다." : !listed ? "굽기가 임시 소품을 카탈로그에 넣지 않았습니다." :
            catalog.pieces.Any(p => p == null || p.prefab == null) ? "지운 프리팹이 빈 배치물로 남았습니다." : null);
    }

    // ---------- content screens (batch only) ----------

    // WorkshopStatusCheck, WorkshopItemCheck, WorkshopMonsterCheck, WorkshopMinionCheck, WorkshopEquipmentCheck, WorkshopPresentationCheck, WorkshopSoundCheck and WorkshopRestaurantCheck save to DATA, so only the isolated batch copy runs them (-Suite Workshop).
    // All eight start from [처음 화면], which the room list header has. Each starts in the workshop (Home) on the DATA the stage before restored (Stage).
    private IEnumerator ContentChecks()
    {
        // 방 묶음(recover:false)이 시험장이나 다른 씬에서 실패·시간 초과로 끝났어도 콘텐츠 단계 여덟 개가 모두 실패하지 않게 먼저 제작실로 돌아온다.
        yield return Home();
        if (Window == null) { Fail("콘텐츠 · 준비", "시험 뒤 제작실 화면으로 돌아오지 못했습니다."); yield break; }
        Window.CheckFinish();
        Window.CheckShowList();
        yield return null;
        var stages = new (string name, Func<IEnumerator> body, float seconds)[]
        {
            ("콘텐츠 · 상태이상 화면", () => WorkshopStatusCheck.Run(Capture("status")), 300),
            ("콘텐츠 · 아이템 화면", () => WorkshopItemCheck.Run(Capture("items")), 300),
            ("콘텐츠 · 몬스터 화면", () => WorkshopMonsterCheck.Run(Capture("monsters")), 600),
            ("콘텐츠 · 플레이어·소환수 화면", () => WorkshopMinionCheck.Run(Capture("minions")), 600),
            ("콘텐츠 · 장비 화면", () => WorkshopEquipmentCheck.Run(Capture("equipment")), 600),
            ("콘텐츠 · 화면·연출 화면", () => WorkshopPresentationCheck.Run(Capture("presentation")), 600),
            ("콘텐츠 · 사운드 화면", () => WorkshopSoundCheck.Run(Capture("sound")), 600),
            ("콘텐츠 · 식당 화면", () => WorkshopRestaurantCheck.Run(Capture("restaurant")), 600),
        };
        foreach (var stage in stages)
        {
            yield return Home();   // 앞 단계가 시험장에서 끝났으면 여기서 한 번 돌아온다(검사마다 복사하던 [편집으로] 대기를 모았다)
            yield return Stage(stage.name, stage.body(), stage.seconds);
        }
    }
    // 시험 중이거나 다른 씬이면 제작실로 돌아와 창이 뜰 때까지 기다린다. 이미 제작실이면 바로 끝난다.
    private IEnumerator Home()
    {
        if (!WorkshopTrial.Active && SceneManager.GetActiveScene().name == WorkshopTrial.SceneName && !UnityNote.SceneLoader.IsLoading && Window != null) yield break;
        yield return Until(() => !UnityNote.SceneLoader.IsLoading, 60);
        if (WorkshopTrial.Active || SceneManager.GetActiveScene().name != WorkshopTrial.SceneName) WorkshopTrial.Open();
        yield return Until(() => SceneManager.GetActiveScene().name == WorkshopTrial.SceneName && !UnityNote.SceneLoader.IsLoading && Window != null, 60);
        yield return null; yield return null;
    }
    // 콘텐츠 검사의 캡처 Logs/Verification/<prefix>-<n>.png(시험 도구막대가 HUD와 겹치는지 눈으로 본다, P3 명세 위험 17).
    // 월드·HUD·제작실 캔버스가 함께 그려지는 논리 프레임(PixelArtUpscaleRig.Output.Frame)을 읽는다.
    private static Action<string> Capture(string prefix) => step => Capture(prefix, step);
    private static void Capture(string prefix, string step)
    {
        var frame = PixelArtUpscaleRig.Output?.Frame;
        if (frame == null) return;
        var previous = RenderTexture.active;
        RenderTexture.active = frame;
        var image = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;
        Directory.CreateDirectory("Logs/Verification");
        File.WriteAllBytes("Logs/Verification/" + prefix + "-" + step + ".png", image.EncodeToPNG());
        Destroy(image);
    }

    // The content checks throw at the first broken step. Their nested waits run here, not as Unity sub-coroutines,
    // so a throw at any depth ends only this stage; Dispose then runs the pending finally blocks (virtual input devices).
    // recover: 콘텐츠 단계(DATA에 쓴다)는 통과해도 끝에서 DATA를 시작 전 바이트로 되돌려 모든 단계가 같은 DATA에서 시작하고(X08-04),
    // 실패하면 Recover가 시험·모달·초안까지 정리한다. 방 묶음(false)은 DATA에 쓰지 않아 실패 한 줄만 남기고 넘어간다.
    private IEnumerator Stage(string name, IEnumerator body, float seconds = 300, bool recover = true)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(body);
        float end = Time.realtimeSinceStartup + seconds;
        string failure = null;
        var data = recover ? DataFiles() : default;
        while (stack.Count > 0)
        {
            object current;
            try
            {
                if (Time.realtimeSinceStartup > end) throw new TimeoutException(seconds + "초 안에 끝나지 않았습니다.");
                if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                current = stack.Peek().Current;
            }
            catch (Exception ex) { failure = ex.GetType().Name + ": " + ex.Message; Debug.LogException(ex); break; }
            if (current is IEnumerator nested) stack.Push(nested); else yield return current;
        }
        foreach (var open in stack) (open as IDisposable)?.Dispose();
        if (failure == null) Pass(name, ""); else Fail(name, failure);
        if (!recover) yield break;
        if (failure != null) { yield return Recover(data); yield break; }
        // 통과한 단계가 남긴 DATA(저장해 본 값·새 콘텐츠)도 되돌린다. 단계가 직접 하던 정리 줄 대신이다. 되돌린 파일은 로그에 남겨 누수가 보이게 한다.
        var restored = RestoreData(data);
        if (restored.Length == 0) yield break;
        Debug.Log("[자동 점검] " + name + " 뒤 DATA를 시작 전으로 되돌렸습니다: " + string.Join(", ", restored));
        Window?.CheckResetContent();   // 화면 필드(balance·equipDraft 등)가 되돌리기 전 값을 쥐고 다음 단계로 가지 않게 Recover와 같이 페이지를 비운다
        DraftStore.Clear();   // 통과한 단계는 미저장이 없다. 남은 깨끗한 초안의 저장값(published)이 되돌린 DATA와 어긋나지 않게 비운다
        ProjectParameterBindings.ReloadCheckout();   // 원본 SO는 되돌린 DATA로 다시 적용하고 변형 SO는 새로 만든다(다음 단계는 SO를 다시 읽는다)
        Window?.CheckShowList();
        yield return null; yield return null;
    }
    // A content check that throws skips its own cleanup and can stop anywhere: in a trial, under the trial gate modal, with unsaved
    // Title pages and drafts, or between the files of one save (a journal left in Library/ProjectContent). Each stage must start from the
    // same state as the first one, so a failed stage is undone here: back to the workshop, window and drafts cleared, DATA as before the stage
    // (new content in CATALOG/VARIANTS included, which -Suite ProjectContent would otherwise refuse to bake) and no pending journal.
    private IEnumerator Recover((Dictionary<string, byte[]> files, HashSet<string> folders) before)
    {
        yield return Home();
        var window = Window;
        if (window == null) { Fail("콘텐츠 · 복구", "실패한 단계 뒤 제작실 화면으로 돌아오지 못했습니다."); yield break; }
        window.CheckResetContent();
        var restored = RestoreData(before);
        string journals = Path.Combine(ProjectDataConnection.Checkout, "Library", "ProjectContent");
        var pending = Directory.Exists(journals) ? Directory.GetFiles(journals, "pending.json", SearchOption.AllDirectories) : Array.Empty<string>();
        foreach (string journal in pending) File.Delete(journal);
        ProjectParameterBindings.ReloadCheckout();
        window.CheckFinish();
        window.CheckShowList();
        yield return null; yield return null;
        if (restored.Length + pending.Length > 0)
            Debug.LogWarning("[자동 점검] 실패한 단계 전으로 DATA를 되돌렸습니다: " + string.Join(", ", restored.Concat(pending.Select(p => Path.GetRelativePath(journals, p)))));
    }
    // DATA의 파일(DATA 기준 상대 경로 → 내용)과 폴더. 단계마다 시작 전에 찍는다.
    private static (Dictionary<string, byte[]> files, HashSet<string> folders) DataFiles()
    {
        string root = ProjectContentStore.Root;
        if (!Directory.Exists(root)) return (new Dictionary<string, byte[]>(), new HashSet<string>());
        return (Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f), File.ReadAllBytes),
            Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Select(d => Path.GetRelativePath(root, d)).ToHashSet());
    }
    // 바뀐 파일은 쓰고, 새 파일과 단계가 만든 폴더는 지운다. 되돌린 파일 목록을 돌려준다.
    private static string[] RestoreData((Dictionary<string, byte[]> files, HashSet<string> folders) before)
    {
        string root = ProjectContentStore.Root;
        var now = DataFiles();
        var changed = now.files.Keys.Union(before.files.Keys)
            .Where(k => !before.files.TryGetValue(k, out var was) || !now.files.TryGetValue(k, out var is_) || !was.SequenceEqual(is_)).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        foreach (string file in changed)
        {
            string path = Path.Combine(root, file);
            if (before.files.TryGetValue(file, out var bytes)) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, bytes); }
            else File.Delete(path);
        }
        foreach (string folder in now.folders.Except(before.folders).OrderByDescending(f => f.Length))
        {
            string path = Path.Combine(root, folder);
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
        }
        return changed;
    }

    // ---------- finish ----------

    private void Finish()
    {
        Cleanup();
        Run("안전 · 사용자 방·임시 저장·콘텐츠 초안·도장·설정 그대로", () => UserData() == userSnapshot ? null : "점검 전후로 사용자 데이터가 달라졌습니다.");
        int passed = results.Count(r => r.ok);
        string summary = $"[자동 점검] 통과 {passed} / 전체 {results.Count}";
        foreach (var r in results)
        {
            string line = Line(r.ok, r.name, r.detail);
            if (r.ok) Debug.Log("[자동 점검] " + line); else Debug.LogWarning("[자동 점검] " + line);
        }
        if (passed == results.Count) Debug.Log(summary); else Debug.LogWarning(summary);
        if (Application.isBatchMode)
        {
            File.AppendAllText(ResultFile, summary + "\n");   // 줄들은 Add가 이미 썼다. 요약은 끝에 붙는다
            UnityEditor.EditorApplication.Exit(passed == results.Count ? 0 : 1);
            return;
        }
        DraftStore.Clear(); Window?.CheckRecover();   // 점검 동안 읽지 않은 사용자 초안을 이 플레이에도 되살린다(같은 문서를 고쳐 그 파일을 덮지 않게)
        ShowReport(passed);
    }

    private void Cleanup()
    {
        if (cleaned) return;
        cleaned = true;
        try { Window?.CheckFinish(); } catch (Exception ex) { Debug.LogWarning("[자동 점검] 편집기 정리 중 오류: " + ex.Message); }
        WorkshopPreview.Juice = juice; WorkshopTrial.WalkMode = walk;
        if (favorites != null) { PlayerPrefs.SetString(RoomWorkshopWindow.FavoritesKey, favorites); PlayerPrefs.SetString(RoomWorkshopWindow.RecentKey, recent); }
        PlayerPrefs.SetInt(RoomWorkshopWindow.StripOpenKey, stripOpen);
        if (recentWork != null) PlayerPrefs.SetString(RoomWorkshopWindow.RecentWorkKey, recentWork);
        Application.runInBackground = background;
        if (roomId != null) PlayerPrefs.DeleteKey("Workshop.Opened." + roomId);
        foreach (var kept in prefsBefore)
            if (kept.Value == null) PlayerPrefs.DeleteKey(kept.Key);
            else PlayerPrefs.SetString(kept.Key, kept.Value);
        DraftStore.Flush(); DraftStore.TestFolder = null;
        WorkshopDrafts.Flush(); WorkshopDrafts.TestFolder = null;
        WorkshopWorkspace.UseDefaultHome();
        try { if (Directory.Exists(root)) Directory.Delete(root, true); }
        catch (Exception ex) { Debug.LogWarning("[자동 점검] 임시 폴더를 지우지 못했습니다: " + ex.Message); }
        // The list is drawn only now, so it shows the user's own rooms again.
        try { Window?.CheckShowList(); } catch (Exception ex) { Debug.LogWarning("[자동 점검] 목록 표시 중 오류: " + ex.Message); }
    }

    private void OnDestroy() => Cleanup();

    private void ShowReport(int passed)
    {
        var canvas = WorkshopUI.Canvas("Workshop self check report", 26000);
        canvas.transform.SetParent(transform, false);
        var t = canvas.transform;
        WorkshopUI.Box(t, "Report blocker", 0, 0, 640, 360, new Color(0, 0, 0, .6f));
        WorkshopUI.Frame(t, "Report", 40, 18, 560, 324);
        bool all = passed == results.Count;
        var head = WorkshopUI.Label(t, $"자동 점검 결과 · 통과 {passed} / 전체 {results.Count}", 54, 24, 420, 22, 14);
        head.color = all ? WorkshopUI.Mint : WorkshopUI.Error;
        // One line per area in two columns, then every failure with its reason, so the window alone tells the whole story.
        var groups = results.GroupBy(r => r.name.Split(new[] { " · " }, StringSplitOptions.None)[0]).ToList();
        int rows = (groups.Count + 1) / 2;
        for (int n = 0; n < groups.Count; n++)
        {
            int ok = groups[n].Count(r => r.ok), total = groups[n].Count();
            var line = WorkshopUI.Label(t, (ok == total ? "통과  " : "실패  ") + groups[n].Key + "  " + ok + " / " + total,
                n < rows ? 60 : 320, 52 + n % rows * 17, 256, 15, 11);
            if (ok != total) line.color = WorkshopUI.Error;
        }
        int y = 52 + rows * 17;
        var failed = results.Where(r => !r.ok).ToList();
        y += 6;
        WorkshopUI.Label(t, failed.Count == 0 ? "모든 항목을 통과했습니다." : "실패한 항목", 60, y, 520, 14, 10).color =
            failed.Count == 0 ? WorkshopUI.Mint : WorkshopUI.Error;
        y += 16;
        foreach (var r in failed)
        {
            if (y > 296) { WorkshopUI.Label(t, "… 실패 " + (failed.Count - failed.IndexOf(r)) + "개 더", 60, y, 520, 13, 9); break; }
            WorkshopUI.Label(t, r.name + " — " + r.detail, 60, y, 528, 13, 9).color = WorkshopUI.Error;
            y += 13;
        }
        WorkshopUI.Button(t, "닫기", 500, 316, 86, 20, () => Destroy(gameObject));
    }
}
#endif
