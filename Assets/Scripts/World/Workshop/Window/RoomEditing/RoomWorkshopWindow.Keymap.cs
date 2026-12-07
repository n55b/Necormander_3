#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// One table for every room-editor shortcut. Input, the help card and the key hints on buttons all read it,
// so a key changes in one place. Only the map page runs it; other workshop pages keep their own keys, which the
// help card (also opened off the map) lists as help lines.
// Rows without a key (Key.None) are help lines only: mouse gestures and keys handled elsewhere (Ctrl+S, Esc).
public sealed partial class RoomWorkshopWindow
{
    private sealed class Shortcut
    {
        public Key key;
        public bool shift, ctrl;    // both exact: Shift+B and B are different shortcuts
        public bool anyShift;       // runs with or without Shift; the action reads it (arrows, stamp turn, '?')
        public string group, label; // help card group and line
        public string keys;         // text shown for the key; null builds it from key and modifiers
        public bool help = true;    // false: an alias or a variant already described by another line
        public bool panels;         // also runs while the material list, combat panel or position panel is open
        public bool stroke;         // also runs while the mouse button is still held
        public Func<bool> when;     // extra condition, e.g. the stamp tool with a captured stamp
        public Action run;          // null: a help line only
        public Tool? tool;          // the toolbox button this key selects (key badge and hover line)
        public string id;           // other buttons that show this key on hover (see KeysOf)
        public string Keys => keys ?? (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + KeyName(key);
    }

    // The help card pages: the map's own keys in three columns, the workshop-wide keys of every other screen (handled by
    // RoomWorkshopWindow.Update and the page keys, not by this table), and the game's debug keys (handled outside the
    // workshop) that are useful while test playing, in one wide column. Page 0 shows only on the map, where it comes first;
    // other screens open the card on the workshop-wide page. Each page: button name, groups per column, notes under the columns.
    private static readonly (string name, string[][] columns, string[] notes)[] CardPages =
    {
        ("편집 단축키", new[]
        {
            new[] { "도구", "배치", "도장" },
            new[] { "레이어·브러시", "보기", "마우스" },
            new[] { "편집", "시험", "기타" },
        }, null),
        ("제작실 공통", new[]
        {
            new[] { "저장", "되돌리기·시험" },
            new[] { "이동" },
            new[] { "목록·숫자" },
        }, new[]
        {
            "첫 화면·콘텐츠·게임 설정의 키입니다. 입력칸에 쓰는 동안에는 Ctrl+S·Ctrl+Shift+S만 동작합니다.",
            "지도 편집에서는 Ctrl+F가 재료 검색, F6이 시작점에서 시험입니다. 지도 키는 편집 단축키 쪽에 있습니다.",
        }),
        ("시험 중 디버그", new[] { new[] { "시험 중 디버그" } }, new[]
        {
            // The debug page says where these keys work and where the same keys mean something else.
            "게임에 들어 있는 개발용 키입니다. 대부분 시험 플레이 중에 동작하고, 이 표에서 바꿀 수 없습니다.",
            "지도 편집에서는 1 ~ 4가 레이어, F가 전체 보기입니다.",
        }),
    };
    // CardPages index of the page last chosen, on the map and off it apart, so a page chosen off the map never opens the map's card.
    private static int helpPage, commonHelpPage = 1;

    private Shortcut[] keymap;
    private Shortcut[] Keymap => keymap ??= BuildKeymap();
    private static Tool lastBrush = Tool.Paint; // B returns to the painting tool used last (칠하기 or 자동 타일)
    private Tool OtherBrush => lastBrush == Tool.Paint ? Tool.Auto : Tool.Paint;

    private Shortcut[] BuildKeymap()
    {
        bool StampReady() => tool == Tool.Stamp && stamp.Count > 0;
        bool Moving() => tool == Tool.Select && selection.Count > 0;
        bool Shift() => Keyboard.current?.shiftKey.isPressed == true;
        Shortcut S(string group, Key key, string label, Action run) => new() { group = group, key = key, label = label, run = run };
        Shortcut T(string group, Key key, string label, Tool choice) => new() { group = group, key = key, label = label, run = () => SetTool(choice), tool = choice };
        Shortcut Note(string group, string keys, string label) => new() { group = group, key = Key.None, keys = keys, label = label };
        return new[]
        {
            // Tools.
            T("도구", Key.V, "선택", Tool.Select),
            S("도구", Key.B, "칠하기·자동 타일", () => SetTool(lastBrush)),
            new Shortcut { group = "도구", key = Key.B, shift = true, label = "칠하기 ↔ 자동 타일", run = () => SetTool(OtherBrush) },
            T("도구", Key.U, "사각형", Tool.Rect),
            T("도구", Key.G, "채우기", Tool.Fill),
            T("도구", Key.E, "지우개", Tool.Erase),
            T("도구", Key.I, "스포이드", Tool.Sample),
            T("도구", Key.S, "복사 도장", Tool.Stamp),

            // Placement. P keeps the last mode (one by one or scatter); Shift+P switches to scatter.
            T("배치", Key.P, "소품", Tool.Prop),
            new Shortcut { group = "배치", key = Key.P, shift = true, label = "소품 흩뿌리기", run = ScatterKey, id = "scatter" },
            T("배치", Key.N, "적", Tool.Enemy),
            T("배치", Key.D, "출구", Tool.Door),
            T("배치", Key.T, "시작점", Tool.Start),

            // Stamp transforms, only with a captured stamp.
            new Shortcut { group = "도장", key = Key.Z, keys = "Z · Shift+Z", label = "회전 · 반대로 회전", anyShift = true, run = () => TransformStamp(Shift() ? 3 : 0), when = StampReady },
            new Shortcut { group = "도장", key = Key.X, label = "좌우 뒤집기", run = () => TransformStamp(1), when = StampReady },
            new Shortcut { group = "도장", key = Key.Y, label = "상하 뒤집기", run = () => TransformStamp(2), when = StampReady },

            // Layers and brush.
            new Shortcut { group = "레이어·브러시", key = Key.Digit1, keys = "1 ~ 4", label = "바닥·벽·그림자·통행 불가", run = () => SetLayer(0), id = "layer" },
            new Shortcut { group = "레이어·브러시", key = Key.Digit2, label = "벽 레이어", run = () => SetLayer(1), help = false },
            new Shortcut { group = "레이어·브러시", key = Key.Digit3, label = "그림자 레이어", run = () => SetLayer(2), help = false },
            new Shortcut { group = "레이어·브러시", key = Key.Digit4, label = "통행 불가 레이어", run = () => SetLayer(3), help = false },
            new Shortcut { group = "레이어·브러시", key = Key.LeftBracket, keys = "[ ]", label = "브러시 크기 (1~5칸)", run = () => { brushSize = Mathf.Max(1, brushSize - 1); Draw(page); }, id = "brush" },
            new Shortcut { group = "레이어·브러시", key = Key.RightBracket, label = "브러시 크게", run = () => { brushSize = Mathf.Min(MaxBrush, brushSize + 1); Draw(page); }, help = false },
            Note("레이어·브러시", "Shift+끌기", "직선으로 칠하기·지우기"),
            Note("레이어·브러시", "Alt+클릭", "잠시 스포이드"),

            // View.
            new Shortcut { group = "보기", key = Key.F, keys = "F · Ctrl+0", label = "전체 보기", run = Overview, id = "overview" },
            new Shortcut { group = "보기", key = Key.Digit0, ctrl = true, label = "전체 보기", run = Overview, help = false },
            new Shortcut { group = "보기", key = Key.Digit1, ctrl = true, label = "원위치", run = () => { preview.Home(); Draw(page); }, id = "home" },
            new Shortcut { group = "보기", key = Key.G, ctrl = true, label = "격자", run = () => { showGrid = !showGrid; preview.ShowGrid(showGrid); Draw(page); }, stroke = true, id = "grid" },
            new Shortcut { group = "보기", key = Key.M, label = "자석 (끔·칸·반 칸)", run = CycleSnap, id = "snap" },
            Note("보기", "Alt", "누르는 동안 자석 끔"),
            // Panels: these also work while the material list is open, so the same key closes it.
            new Shortcut { group = "보기", key = Key.Tab, label = "재료 줄 접기·펼치기", run = ToggleStrip, panels = true, id = "strip" },
            new Shortcut { group = "보기", key = Key.Tab, shift = true, label = "재료 목록", run = ToggleMaterialList, panels = true, id = "list" },
            new Shortcut { group = "보기", key = Key.F, ctrl = true, label = "재료 검색", run = SearchMaterials, panels = true, id = "search" },

            // Mouse.
            Note("마우스", "휠", "확대·축소 (커서 기준)"),
            Note("마우스", "우클릭 끌기", "화면 이동 (가운데 끌기도)"),
            Note("마우스", "Space+끌기", "화면 이동"),

            // Edit: undo works even during a stroke.
            new Shortcut { group = "편집", key = Key.Z, ctrl = true, label = "실행 취소", run = () => History(false), stroke = true, id = "undo" },
            new Shortcut { group = "편집", key = Key.Y, ctrl = true, label = "다시 실행", run = () => History(true), stroke = true, id = "redo" },
            new Shortcut { group = "편집", key = Key.Z, ctrl = true, shift = true, label = "다시 실행", run = () => History(true), stroke = true, help = false },
            new Shortcut { group = "편집", key = Key.C, ctrl = true, label = "배치물 복사", run = CopySelection, stroke = true },
            new Shortcut { group = "편집", key = Key.V, ctrl = true, label = "배치물 붙여넣기", run = PasteClipboard, stroke = true },
            new Shortcut { group = "편집", key = Key.D, ctrl = true, label = "배치물 복제", run = () => { CopySelection(); PasteClipboard(); }, stroke = true },
            new Shortcut { group = "편집", key = Key.A, ctrl = true, label = "배치물 모두 선택", run = SelectAllPieces },
            new Shortcut { group = "편집", key = Key.Delete, keys = "Delete", label = "선택 삭제 (Backspace도)", run = Remove, when = () => tool == Tool.Select, id = "delete" },
            new Shortcut { group = "편집", key = Key.Backspace, label = "선택 삭제", run = Remove, when = () => tool == Tool.Select, help = false },
            // Arrow keys move the selection; Shift moves a quarter cell.
            new Shortcut { group = "편집", key = Key.LeftArrow, keys = "방향키", label = "한 칸 이동 (Shift 미세)", anyShift = true, run = () => Nudge(Vector2.left, Shift()), when = Moving },
            new Shortcut { group = "편집", key = Key.RightArrow, label = "오른쪽 이동", anyShift = true, run = () => Nudge(Vector2.right, Shift()), when = Moving, help = false },
            new Shortcut { group = "편집", key = Key.UpArrow, label = "위로 이동", anyShift = true, run = () => Nudge(Vector2.up, Shift()), when = Moving, help = false },
            new Shortcut { group = "편집", key = Key.DownArrow, label = "아래로 이동", anyShift = true, run = () => Nudge(Vector2.down, Shift()), when = Moving, help = false },
            Note("편집", "Shift+클릭", "선택에 더하기·빼기"),
            Note("편집", "Alt+클릭", "겹친 배치물 차례로"),

            // Test play.
            new Shortcut { group = "시험", key = Key.F6, label = "시작점에서 시험", run = Play, stroke = true, id = "play" },
            new Shortcut { group = "시험", key = Key.F6, shift = true, label = "입구부터 시험", run = () => { start = null; preview.MarkStart(null); Play(); }, id = "entrance" },

            // Other keys the help should list. Ctrl+S and Esc are handled in UpdateMap before the table.
            Note("기타", "Ctrl+S", "저장"),
            Note("기타", "Ctrl+Shift+S", "모두 저장"),   // 창 공통 키(RoomWorkshopWindow.Update)
            Note("기타", "Esc", "닫기 · 목록으로"),
            new Shortcut { group = "기타", key = Key.Slash, keys = "?", label = "이 도움말", anyShift = true, run = () => { helpOpen = !helpOpen; Draw(page); }, stroke = true, id = "help" },

            // Debug keys of the game itself (DPSMeter, LightingDebugPanel, DialogueUI, ShopPopupUI).
            // Help lines only: those scripts handle them, mostly while test playing, not this table.
            Note("시험 중 디버그", "F7", "튜닝 오버레이 · 최근 고친 칸·플레이어·조명 저장·미리보기"),
            Note("시험 중 디버그", "F8", "조명 디버그 창 · 시험 중에는 F7 › 조명에서 던전 조명 저장"),
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // DPSMeter·DialogueUI와 같은 가드: 제작판(LEVEL_WORKSHOP)에는 이 키를 처리하는 코드가 없어 카드에도 싣지 않는다.
            Note("시험 중 디버그", "F5", "DPS·스탯 패널 보이기 · 숨기기"),
            Note("시험 중 디버그", "F4", "DPS 기록 초기화"),
            Note("시험 중 디버그", "F9", "대사 디버그 · 지정한 대사 바로 재생"),
#endif
            Note("시험 중 디버그", "F", "상점 닫기 (상점이 열려 있을 때)"),

            // Keys of every other workshop screen ('제작실 공통' page): RoomWorkshopWindow.Update, the status and item
            // list keys and WorkshopUI.Stepper. Help lines only; this table runs on the map alone.
            Note("저장", "Ctrl+S", "지금 보는 항목 저장"),
            Note("저장", "Ctrl+Shift+S", "모두 저장"),
            Note("되돌리기·시험", "Ctrl+Z", "되돌리기"),
            Note("되돌리기·시험", "Ctrl+Y", "다시 실행"),
            Note("되돌리기·시험", "F6", "시험장에서 시험"),
            Note("이동", "Ctrl+F", "찾기 (처음 화면)"),
            Note("이동", "Esc", "팝업 닫기 · 뒤로"),
            Note("이동", "마우스 뒤로", "Esc와 같음"),
            Note("이동", "← 뒤로", "직전 화면과 항목으로"),
            Note("이동", "?", "이 도움말"),
            Note("목록·숫자", "↑ ↓", "목록의 앞뒤 항목"),
            Note("목록·숫자", "PgUp PgDn", "아이템 쪽 넘기기"),
            Note("목록·숫자", "Shift+클릭", "− + 10배씩"),
            Note("목록·숫자", "Ctrl+클릭", "− + 0.1배씩"),
            Note("목록·숫자", "값 클릭", "직접 입력 · 계산식"),
        };
    }

    // Runs the first matching shortcut. panelsOnly: the material list or a panel is open, so only keys marked panels run.
    private bool RunShortcuts(Keyboard kb, bool panelsOnly)
    {
        if (kb == null) return false;
        bool ctrl = kb.ctrlKey.isPressed, shift = kb.shiftKey.isPressed;
        foreach (var s in Keymap)
        {
            if (s.run == null || !kb[s.key].wasPressedThisFrame || s.ctrl != ctrl || (!s.anyShift && s.shift != shift)) continue;
            if (panelsOnly && !s.panels) continue;
            if (before != null && !s.stroke) continue;
            if (s.when != null && !s.when()) continue;
            Safe(s.run);
            return true;
        }
        return false;
    }

    private static string KeyName(Key key) => key switch
    {
        >= Key.Digit1 and <= Key.Digit9 => ((int)(key - Key.Digit1) + 1).ToString(),
        Key.Digit0 => "0",
        Key.LeftBracket => "[", Key.RightBracket => "]", Key.Slash => "?", Key.Tab => "Tab", Key.Backspace => "Backspace",
        Key.LeftArrow => "←", Key.RightArrow => "→", Key.UpArrow => "↑", Key.DownArrow => "↓",
        _ => key.ToString()
    };

    // ---------- Key badges and hover lines on buttons ----------

    // The key shown on a toolbox button. B picks the painting tool used last, so both painting buttons show B.
    private string ToolKey(Tool choice) =>
        choice is Tool.Paint or Tool.Auto ? KeyName(Key.B) : Keymap.FirstOrDefault(s => s.tool == choice)?.Keys;

    private string KeysOf(string id) => Keymap.FirstOrDefault(s => s.id == id)?.Keys;

    // The status-bar line while the pointer is on a toolbox button: name, key, what it does.
    private string ToolHint(Tool choice) => choice switch
    {
        Tool.Select => "선택  " + ToolKey(choice) + "  ·  눌러 옮기기 · 빈 곳 끌어 묶음 선택",
        Tool.Paint => "칠하기  " + ToolKey(choice) + "  ·  끌어서 칠하기 · Shift+B 자동 타일",
        Tool.Auto => "자동 타일  " + ToolKey(choice) + "  ·  경계가 이어짐 · Shift+B 칠하기",
        Tool.Rect => "사각형  " + ToolKey(choice) + "  ·  끌어서 네모 칸 칠하기",
        Tool.Fill => "채우기  " + ToolKey(choice) + "  ·  이어진 같은 칸 칠하기",
        Tool.Erase => "지우개  " + ToolKey(choice) + "  ·  끌어서 지우기 · Shift 직선",
        Tool.Sample => "스포이드  " + ToolKey(choice) + "  ·  누른 칸의 타일 집기",
        Tool.Prop => "소품  " + ToolKey(choice) + "  ·  " + KeysOf("scatter") + " 흩뿌리기",
        Tool.Enemy => "적  " + ToolKey(choice) + "  ·  걸을 수 있는 바닥에 놓기",
        Tool.Door => "출구  " + ToolKey(choice) + "  ·  방향 고르고 위치 누르기",
        Tool.Start => "시작점  " + ToolKey(choice) + "  ·  " + KeysOf("play") + " 시험이 여기서 시작",
        _ => "복사 도장  " + ToolKey(choice) + "  ·  끌어서 복사 · Z 회전",
    };

    // A small key letter in the right end of a toolbox button; the caption moves left to make room.
    private static void KeyBadge(Button button, string key)
    {
        if (button == null || string.IsNullOrEmpty(key)) return;
        var caption = button.GetComponentInChildren<TMP_Text>();
        var rect = (RectTransform)button.transform;
        int w = Mathf.RoundToInt(rect.rect.width), h = Mathf.RoundToInt(rect.rect.height);
        caption.rectTransform.sizeDelta = new Vector2(w - 14, caption.rectTransform.sizeDelta.y);
        var badge = WorkshopUI.Label(button.transform, key, w - 11, 0, 9, h, 8);
        badge.name = "Key";
        badge.alignment = TextAlignmentOptions.Center;
        var c = caption.color; badge.color = new Color(c.r, c.g, c.b, .55f);
    }

    // ---------- Actions only the keys use ----------

    private void Overview() { preview.Overview(); Draw(page); }

    // Shift+P: the prop tool in scatter mode; pressed again on the prop tool it toggles scatter.
    private void ScatterKey()
    {
        if (tool != Tool.Prop) { SetTool(Tool.Prop); if (!scatter) ToggleScatter(); }
        else ToggleScatter();
    }

    // Ctrl+F: opens the material list (if closed) and puts the caret in its search box.
    private void SearchMaterials()
    {
        if (!drawer) ToggleMaterialList();
        var search = content.GetComponentsInChildren<TMP_InputField>(true).FirstOrDefault(f => f.name == "재료 검색어");
        if (search == null) return;
        search.Select(); search.ActivateInputField();
    }

    // Ctrl+A: selects every placed object on show.
    private void SelectAllPieces()
    {
        if (tool != Tool.Select) SetTool(Tool.Select);
        selection.Clear();
        foreach (var piece in preview.Pieces)
            if (piece.Value.gameObject.activeInHierarchy) selection.Add(piece.Key);
        RefreshSelection();
        Say(selection.Count > 0 ? "배치물 " + selection.Count + "개 선택  ·  방향키 이동 · Delete 삭제" : "선택할 배치물이 없습니다.");
    }

    // ---------- Help card ----------

    // The card ends above the status line at the bottom of the page, so nothing is drawn over it.
    // The pixel fonts are static: a new character on it needs Tools > UI > Rebuild Pixel Font Atlases.
    private const int CardX = 10, CardY = 32, CardW = 620, CardH = 294, CardColumnW = 198, CardKeyW = 66, CardRow = 13;
    private static readonly Color CardKeyColor = new Color32(255, 214, 140, 255), CardNoteColor = new Color32(184, 176, 196, 255);

    private void DrawHelp()
    {
        Modal(CardX, CardY, CardW, CardH);
        // Opaque inside, so the page underneath does not show through the lines.
        WorkshopUI.Box(content, "Help backdrop", CardX + 3, CardY + 3, CardW - 6, CardH - 6, WorkshopUI.Panel);
        WorkshopUI.Label(content, "단축키", CardX + 12, CardY + 2, 70, 18, 15);
        // Off the map the map's own page (0) is left out: its keys work only there.
        bool map = page == Page.Map;
        var shown = Enumerable.Range(0, CardPages.Length).Where(p => p != 0 || map).ToArray();
        int current = map ? helpPage : commonHelpPage;
        for (int i = 0; i < shown.Length; i++)
        {
            int p = shown[i];
            Btn(CardPages[p].name, CardX + 78 + i * 100, CardY + 4, 96, 17, () => { if (map) helpPage = p; else commonHelpPage = p; Draw(page); }, current == p).name = "도움말 " + CardPages[p].name;
        }
        Btn("닫기", CardX + CardW - 82, CardY + 4, 70, 17, () => { helpOpen = false; Draw(page); }, true).name = "도움말 닫기";
        var (_, columns, notes) = CardPages[current];
        int columnW = columns.Length == 1 ? CardW - 20 : CardColumnW;
        for (int n = 0; n < (notes?.Length ?? 0); n++)
            WorkshopUI.Label(content, notes[n], CardX + 14, CardY + 150 + n * 16, CardW - 28, 15).color = CardNoteColor;
        for (int c = 0; c < columns.Length; c++)
        {
            int x = CardX + 10 + c * (CardColumnW + 4), y = CardY + 21;
            for (int g = 0; g < columns[c].Length; g++)
            {
                string group = columns[c][g];
                if (g > 0) y += 4;
                WorkshopUI.Label(content, group, x, y, CardColumnW, 15).color = WorkshopUI.Mint;
                y += CardRow + 1;
                foreach (var s in Keymap)
                {
                    if (s.group != group || !s.help) continue;
                    WorkshopUI.Label(content, s.Keys, x + 4, y, CardKeyW, 15).color = CardKeyColor;
                    WorkshopUI.Label(content, s.label, x + 4 + CardKeyW, y, columnW - 4 - CardKeyW, 15);
                    y += CardRow;
                }
            }
        }
    }
}
#endif
