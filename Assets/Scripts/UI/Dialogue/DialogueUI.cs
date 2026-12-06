using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 화면 하단 대사창 + 상단 초상화 3칸(왼쪽/가운데/오른쪽)을 굴리는 대화 UI.
///
/// <b>부르는 법</b> — 이거 하나면 된다.
/// <code>
/// DialogueUI.Instance.Play("bm_intro");                 // 그냥 재생
/// DialogueUI.Instance.Play("bm_intro", () => 보스스폰()); // 끝나면 콜백
/// yield return new WaitUntil(() =&gt; !DialogueUI.Instance.IsPlaying); // 코루틴에서 대기
/// </code>
/// 인스펙터에서 배선하려면 <see cref="DialogueTrigger"/> 를 UnityEvent 슬롯에 끌어다 놓는다.
///
/// <b>UIPopUpManager</b> — System 레이어로 등록한다. 전투 중에도 뜨고(보스 등장 대사),
/// 상점/보상창 위에 겹쳐도 아래 창을 지우지 않는다. 대화 중에는 맵/주머니/장착 정보가 안 열린다.
/// 시간은 멈추지 않는다(팝업 시스템에서 시간 정지를 뺐다). 입력 차단은 여기서 직접 건다.
/// ESC 옵션이 열려 있는 동안에는 대사 넘기기와 타이핑이 멈춘다.
///
/// <b>unscaled 규약</b> — 타이핑·트윈은 전부 unscaled 로 돈다. 히트스톱이나 옵션 일시정지로 timeScale 이
/// 흔들려도 대사 속도가 변하지 않게 하려는 것이니, 새로 뭘 추가할 때도 unscaled 를 쓴다.
/// </summary>
public class DialogueUI : Singleton<DialogueUI>
{
    [Header("데이터")]
    [Tooltip("대사 CSV 를 물고 있는 테이블 에셋.")]
    [SerializeField] private DialogueTableSO table;

    [Tooltip("캐릭터 키 → 이름/초상화 명부.")]
    [SerializeField] private DialogueCastSO cast;

    [Header("패널")]
    [Tooltip("대화 중에만 켜지는 루트. 이 오브젝트 하나만 SetActive 로 토글한다.")]
    [SerializeField] private GameObject panel;

    [Tooltip("화자 이름칸 전체. 나레이션일 때 통째로 숨긴다.")]
    [SerializeField] private GameObject nameBox;

    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI bodyText;

    [Tooltip("선택. 붙어 있으면 대사의 <shake>/<wave>/<rainbow> 태그가 살아난다.\n" +
             "비워두면 태그 없는 평문으로만 나온다.")]
    [SerializeField] private TMPTextEffectPlayer bodyEffect;

    [Tooltip("선택. 타이핑이 끝나면 켜지는 '다음' 화살표.")]
    [SerializeField] private GameObject nextArrow;

    [Header("초상화 슬롯 (왼쪽 / 가운데 / 오른쪽)")]
    [Tooltip("화면에 보이는 순서 그대로 넣는다: 0=왼쪽, 1=가운데, 2=오른쪽.\n\n" +
             "채우는 순서는 이것과 다르다 — cast 에 적은 순서대로 왼쪽 → 오른쪽 → 가운데 로 들어간다. " +
             "둘이면 양 끝에 서고, 셋째가 그 사이 가운데에 낀다.")]
    [SerializeField] private PortraitSlot[] slots = new PortraitSlot[SLOT_COUNT];

    [Header("타이핑")]
    [Tooltip("초당 글자 수. 0 이하면 타이핑 없이 전체가 한 번에 뜬다.")]
    [SerializeField] private float charsPerSecond = 40f;

    [Tooltip("타이핑 중에 넘기기 키를 누르면 먼저 전체를 표시하고, 한 번 더 눌러야 다음 줄로 간다.")]
    [SerializeField] private bool clickSkipsTyping = true;

    [Header("화자 강조")]
    [Tooltip("말하는 캐릭터의 크기 배율.")]
    [SerializeField] private float speakerScale = 1f;

    [Tooltip("말하지 않는 캐릭터의 크기 배율.")]
    [SerializeField] private float idleScale = 0.88f;

    [Tooltip("말하는 캐릭터의 색. 보통 흰색(원본 그대로).")]
    [SerializeField] private Color speakerTint = Color.white;

    [Tooltip("말하지 않는 캐릭터의 색. 어둡게 해서 뒤로 물러난 느낌을 준다.")]
    [SerializeField] private Color idleTint = new Color(0.42f, 0.42f, 0.52f, 1f);

    [Tooltip("말하지 않는 캐릭터를 아래로 내리는 픽셀 수(960x540 기준). 0 이면 안 내린다.")]
    [SerializeField] private float idleDropPixels = 10f;

    [Tooltip("강조 전환 속도. 클수록 빠르게 붙는다.")]
    [SerializeField] private float highlightSpeed = 14f;

    [Header("입력")]
    [Tooltip("대화 중 플레이어 입력을 막는다.")]
    [SerializeField] private bool blockPlayerInput = true;

    [Header("사운드")]
    [Tooltip("타이핑 효과음. 비워두면 소리 없음.")]
    [SerializeField] private AudioClip typeSfx;

    [Tooltip("몇 글자마다 한 번 소리를 낼지. SFX 풀이 8채널뿐이라 매 글자마다 내면 전투 효과음이 씹힌다.")]
    [SerializeField] private int typeSfxEveryNChars = 3;

    [Range(0f, 1f)]
    [SerializeField] private float typeSfxVolume = 0.5f;
    [SerializeField, Range(0f, .2f), Tooltip("글자음의 음높이·속도를 조금씩 달리합니다.")]
    private float typeSfxPitchVariation = .06f;

    [Header("디버그")]
    [Tooltip("플레이 중에 이 키를 누르면 아래 id 의 대화를 띄운다.\n" +
             "아직 대화를 붙일 NPC/트리거가 없을 때 확인용. None 으로 두면 꺼진다.")]
    [SerializeField] private Key debugKey = Key.F9;

    [Tooltip("디버그 키로 재생할 대화 id.")]
    [SerializeField] private string debugDialogueId = "layout_test";

    /// <summary>초상화 슬롯 하나의 배선.</summary>
    [Serializable]
    public class PortraitSlot
    {
        [Tooltip("슬롯 루트. 크기/위치 연출이 여기 걸린다.")]
        public RectTransform root;

        [Tooltip("초상화 이미지.")]
        public Image image;

        [Tooltip("초상화가 없을 때 대신 뜨는 이름표(플레이스홀더). 아트 없이 검수하려고 둔다.")]
        public TextMeshProUGUI placeholderLabel;
    }

    public const int SLOT_COUNT = 3;

    /// <summary>
    /// 자리를 안 찍은 캐릭터가 빈 칸을 주워 가는 순서: 왼쪽 → 오른쪽 → 가운데.
    /// 칸 번호는 화면에 보이는 순서다 — 0=왼쪽, 1=가운데, 2=오른쪽.
    ///
    ///   1명 → 왼쪽
    ///   2명 → 왼쪽, 오른쪽        (양 끝)
    ///   3명 → 왼쪽, 오른쪽, 가운데 (셋째가 그 사이에 낀다)
    ///
    /// CSV 에서 <c>merchant@가운데</c> 처럼 직접 찍은 칸은 이 순서보다 먼저 예약된다.
    /// 칸의 실제 x 좌표는 프리팹이 들고 있다 — 바꾸려면 프리팹에서 Slot0_Left / Slot2_Right 앵커를 직접 고친다.
    /// </summary>
    private static readonly int[] AUTO_SLOT_ORDER = { 0, 2, 1 };

    /// <summary>CSV 에 적은 자리 이름 → 칸 번호. 못 알아들으면 -1(= 자동 배치).
    /// 검증 메뉴(DialogueSetupTools)도 오타를 잡으려고 이걸 쓴다.</summary>
    public static int SlotIndexOf(string name)
    {
        if (string.IsNullOrEmpty(name)) return -1;
        switch (name.Trim().ToLowerInvariant())
        {
            case "l": case "left":   case "왼": case "왼쪽":            return 0;
            case "c": case "center": case "가운데": case "중앙":        return 1;
            case "r": case "right":  case "오른": case "오른쪽":        return 2;
        }
        return -1;
    }

    public bool IsPlaying { get; private set; }

    private PixelText greetingTypography;
    private List<DialogueLine> _lines;
    private int _index;
    internal int Index => _index;
    private Action _onComplete;

    private Coroutine _typing;
    private bool _typingDone;
    private int _openedFrame = -1, _closedFrame = -1;
    private bool _panelLeftOn;   // 꺼지는 중에 끝난 대화의 패널. 꺼지는 중에는 SetActive를 못 해서 다음 Update로 미룬다
    public bool ConsumesAdvanceInput => IsPlaying || Time.frameCount == _closedFrame;

    // 무대에 서 있는 캐릭터들. cast 칸이 빈 줄은 이걸 그대로 물려받는다.
    private readonly List<string> _stage = new List<string>();

    // 슬롯별 현재/목표 연출값. 코루틴 여러 개 굴리는 대신 Update 에서 한꺼번에 민다.
    private float[] _scaleNow, _scaleTarget, _offsetNow, _offsetTarget;
    private Color[] _tintNow, _tintTarget;
    private Vector2[] _slotHomePos;

    protected override void OnAwake()
    {
        _scaleNow     = new float[SLOT_COUNT];
        _scaleTarget  = new float[SLOT_COUNT];
        _offsetNow    = new float[SLOT_COUNT];
        _offsetTarget = new float[SLOT_COUNT];
        _tintNow      = new Color[SLOT_COUNT];
        _tintTarget   = new Color[SLOT_COUNT];
        _slotHomePos  = new Vector2[SLOT_COUNT];

        for (int i = 0; i < SLOT_COUNT; i++)
        {
            _scaleNow[i] = _scaleTarget[i] = idleScale;
            _tintNow[i]  = _tintTarget[i]  = idleTint;
            if (slots != null && i < slots.Length && slots[i] != null && slots[i].root != null)
            {
                _slotHomePos[i] = slots[i].root.anchoredPosition;
            }
        }

        if (panel != null) panel.SetActive(false);
    }

    // ─── 진입점 ──────────────────────────────────────────────────────
    /// <summary>
    /// id 에 해당하는 대화를 재생한다. 이미 대화 중이면 무시한다(중첩 금지).
    /// </summary>
    /// <param name="id">CSV 의 id 칸 값.</param>
    /// <param name="onComplete">마지막 줄까지 넘긴 뒤 호출. 대화가 없어서 못 틀었을 때도 호출된다.
    /// 대화 UI가 꺼져 끝날 때(씬 내리기)는 부르지 않는다. 보스 등장처럼 대화 뒤에 이어야 할 일은 UI가 꺼지는 경로에 기대지 않는다.</param>
    public void Play(string id, Action onComplete = null)
    {
        if (IsPlaying)
        {
            Debug.LogWarning($"<color=orange>[DialogueUI]</color> 이미 대화 중이라 '{id}' 를 건너뛴다.");
            onComplete?.Invoke();
            return;
        }

        if (table == null)
        {
            Debug.LogError("<color=orange>[DialogueUI]</color> DialogueTable 이 비어 있다.");
            onComplete?.Invoke();
            return;
        }

        _lines = table.Get(id);
        if (_lines == null || _lines.Count == 0)
        {
            Debug.LogWarning($"<color=orange>[DialogueUI]</color> '{id}' 대화를 테이블에서 못 찾았다.");
            onComplete?.Invoke();
            return;
        }

        BeginLines(_lines, onComplete);
    }

    internal void PlayGreeting(string speaker, string displayName, string text, Action onComplete = null)
    {
        // Play와 같은 약속: 못 틀었을 때도 onComplete를 부른다.
        if (IsPlaying || string.IsNullOrWhiteSpace(text)) { onComplete?.Invoke(); return; }
        if (WorkshopTrial.Library!=null && bodyText!=null) bodyText.TryGetComponent(out greetingTypography);
        var lines = new List<DialogueLine>();
        foreach (var line in text.Split('\n'))
            if (!string.IsNullOrWhiteSpace(line))
                lines.Add(new DialogueLine { speaker = speaker, displayName = displayName, text = line.Trim() });
        BeginLines(lines, onComplete);
    }

    private void BeginLines(List<DialogueLine> lines, Action onComplete)
    {
        _lines = lines;
        _onComplete  = onComplete;
        _index       = 0;
        _openedFrame = Time.frameCount;
        IsPlaying    = true;
        _stage.Clear();

        if (UIPopUpManager.Instance != null) UIPopUpManager.Instance.Open(panel, UIPopUpManager.Layer.System, visualRoot: transform);
        else if (panel != null) panel.SetActive(true);
        if (blockPlayerInput) SetPlayerInputBlocked(true);
        UIEventBus.NotifyOpen("Dialogue");

        if (greetingTypography!=null) greetingTypography.UseFaceResolver(WorkshopTrial.Library.FontForInput);
        ShowLine(_lines[0]);
        SnapHighlight();   // 첫 줄은 트윈 없이 제자리에서 시작한다(이전 대화의 잔상 방지)
    }

    /// <summary>대화를 즉시 끊는다. 씬 전환이나 예외 상황용.</summary>
    public void StopDialogue()
    {
        if (!IsPlaying) return;
        Finish();
    }

    // ─── 진행 ────────────────────────────────────────────────────────
    private void Update()
    {
        if (_panelLeftOn)
        {
            _panelLeftOn = false;
            if (!IsPlaying && panel != null) panel.SetActive(false);
        }
        UpdateHighlight();

        if (!IsPlaying)
        {
            // 디버그 키. 대화를 걸어둔 NPC 나 트리거가 아직 없어도 여기서 바로 확인할 수 있다.
            #if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugKey != Key.None)
            {
                var debugKb = Keyboard.current;
                if (debugKb != null && debugKb[debugKey].wasPressedThisFrame) Play(debugDialogueId);
            }
#endif
            return;
        }

        if (Time.frameCount == _openedFrame) return;   // 대화를 연 그 입력으로 첫 줄이 넘어가지 않게
        if (IsOptionOpen) return;                        // ESC 옵션 중에는 옵션 메뉴 클릭으로 대사가 넘어가지 않게
        if (!AdvancePressed()) return;

        if (!_typingDone && clickSkipsTyping)
        {
            CompleteTyping();
            return;
        }

        _index++;
        if (_index >= _lines.Count) Finish();
        else ShowLine(_lines[_index]);
    }

    /// <summary>
    /// 넘기기 입력. PlayerController 를 거치지 않고 직접 읽는다 —
    /// E 는 이미 스킬에 물려 있고, SetInputBlocked(true) 를 걸면 F(상호작용)도 같이 죽기 때문이다.
    /// 제작실 입력 칸에 글을 치는 동안의 Space·Enter는 글자이므로 넘기지 않는다. 마우스 클릭은 그대로 받는다.
    /// </summary>
    private bool AdvancePressed()
    {
        var kb = Keyboard.current;
        if (kb != null && !PlayerController.IsTypingInField &&
            (kb.spaceKey.wasPressedThisFrame ||
             kb.enterKey.wasPressedThisFrame ||
             kb.numpadEnterKey.wasPressedThisFrame))
        {
            return true;
        }

        var mouse = Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame;
    }

    private void ShowLine(DialogueLine line)
    {
        // cast 가 비어 있으면 이전 무대를 그대로 쓴다.
        if (line.cast != null)
        {
            _stage.Clear();
            foreach (var c in line.cast)
            {
                if (!string.IsNullOrEmpty(c)) _stage.Add(c);
            }
        }

        DialogueCastSO.SplitKey(line.speaker, out string speakerKey, out string speakerExpr);
        ApplyStage(speakerKey, speakerExpr);
        ApplyName(line, speakerKey);
        StartTyping(line.text);
    }

    private void ApplyName(DialogueLine line, string speakerKey)
    {
        bool narration = string.IsNullOrEmpty(speakerKey);
        if (nameBox != null) nameBox.SetActive(!narration);
        if (nameText == null || narration) return;

        nameText.text = !string.IsNullOrEmpty(line.displayName)
            ? line.displayName
            : (cast != null ? cast.GetDisplayName(speakerKey) : speakerKey);

        if (cast != null) nameText.color = cast.GetNameColor(speakerKey);
    }

    // ─── 초상화 ──────────────────────────────────────────────────────
    private void ApplyStage(string speakerKey, string speakerExpr)
    {
        int count = Mathf.Min(_stage.Count, SLOT_COUNT);
        int[] assigned = new int[count];
        bool[] used = new bool[SLOT_COUNT];

        // 1) CSV 에서 자리를 직접 찍은(@왼쪽 …) 애들이 먼저 그 칸을 예약한다.
        for (int i = 0; i < count; i++)
        {
            assigned[i] = -1;
            DialogueCastSO.SplitKey(_stage[i], out string k, out _, out string slotName);
            if (string.IsNullOrEmpty(slotName)) continue;

            int want = SlotIndexOf(slotName);
            if (want < 0)
            {
                Debug.LogWarning($"[Dialogue] '{k}' 의 자리 '{slotName}' 을 모르겠다. " +
                                 "왼쪽/가운데/오른쪽 (left/center/right) 중 하나로 적어라. 자동 배치로 넘긴다.", this);
                continue;
            }
            if (used[want])
            {
                Debug.LogWarning($"[Dialogue] '{k}' 가 이미 찬 자리 '{slotName}' 을 찍었다. 남는 칸으로 밀어낸다.", this);
                continue;
            }
            used[want] = true;
            assigned[i] = want;
        }

        // 2) 안 찍은 애들은 왼쪽 → 오른쪽 → 가운데 순으로 남은 칸을 주워 간다.
        for (int i = 0; i < count; i++)
        {
            if (assigned[i] >= 0) continue;
            foreach (int s in AUTO_SLOT_ORDER)
            {
                if (used[s]) continue;
                used[s] = true;
                assigned[i] = s;
                break;
            }
        }

        // 3) 자리가 다 정해졌으니 칠한다.
        for (int i = 0; i < count; i++)
        {
            if (assigned[i] < 0) continue; // 칸이 모자란 경우 (count <= SLOT_COUNT 라 정상적으론 안 걸린다)

            DialogueCastSO.SplitKey(_stage[i], out string key, out string expr, out _);

            // 이 줄에서 화자가 다른 표정을 지정했으면 그걸 우선한다.
            // (cast 에는 bonemaster 로만 적어두고 speaker 에 bonemaster/angry 로 쓰는 흐름)
            if (key == speakerKey && !string.IsNullOrEmpty(speakerExpr)) expr = speakerExpr;

            bool isSpeaker = !string.IsNullOrEmpty(speakerKey) && key == speakerKey;
            FillSlot(assigned[i], key, expr, isSpeaker);
        }

        for (int i = 0; i < SLOT_COUNT; i++)
        {
            if (!used[i]) ClearSlot(i);
        }
    }

    private void FillSlot(int slotIndex, string key, string expression, bool isSpeaker)
    {
        var slot = GetSlot(slotIndex);
        if (slot == null) return;

        if (slot.root != null) slot.root.gameObject.SetActive(true);

        Sprite sprite = cast != null ? cast.GetPortrait(key, expression) : null;

        // 스프라이트가 없으면 슬롯을 숨기는 게 아니라 플레이스홀더로 채운다.
        // 숨기면 인원수에 따라 레이아웃이 매번 흔들려서 연출 검수가 안 된다.
        if (slot.image != null)
        {
            slot.image.sprite  = sprite;
            slot.image.enabled = true;
            slot.image.preserveAspect = true;
        }

        if (slot.placeholderLabel != null)
        {
            bool needPlaceholder = sprite == null;
            slot.placeholderLabel.gameObject.SetActive(needPlaceholder);
            if (needPlaceholder)
            {
                slot.placeholderLabel.text = cast != null ? cast.GetDisplayName(key) : key;
            }
        }

        _scaleTarget[slotIndex]  = isSpeaker ? speakerScale : idleScale;
        _tintTarget[slotIndex]   = isSpeaker ? speakerTint : idleTint;
        _offsetTarget[slotIndex] = isSpeaker ? 0f : -idleDropPixels;
    }

    private void ClearSlot(int slotIndex)
    {
        var slot = GetSlot(slotIndex);
        if (slot == null) return;

        if (slot.root != null) slot.root.gameObject.SetActive(false);
        if (slot.placeholderLabel != null) slot.placeholderLabel.gameObject.SetActive(false);

        _scaleTarget[slotIndex]  = idleScale;
        _tintTarget[slotIndex]   = idleTint;
        _offsetTarget[slotIndex] = -idleDropPixels;
    }

    private PortraitSlot GetSlot(int i)
    {
        if (slots == null || i < 0 || i >= slots.Length) return null;
        return slots[i];
    }

    /// <summary>
    /// 현재값을 목표값에 즉시 붙인다. 대화를 새로 열 때 이전 대화의 강조 상태가
    /// 한 프레임 비쳤다가 사라지는 걸 막는다.
    /// </summary>
    private void SnapHighlight()
    {
        for (int i = 0; i < SLOT_COUNT; i++)
        {
            _scaleNow[i]  = _scaleTarget[i];
            _offsetNow[i] = _offsetTarget[i];
            _tintNow[i]   = _tintTarget[i];
        }
        UpdateHighlight();
    }

    /// <summary>
    /// 크기·색·높이를 목표값으로 민다. timeScale 영향을 안 받게 unscaledDeltaTime 을 쓴다.
    /// 지수 감쇠라 프레임레이트가 흔들려도 도착 시간이 같다.
    /// </summary>
    private void UpdateHighlight()
    {
        if (_scaleNow == null) return;

        float k = 1f - Mathf.Exp(-highlightSpeed * Time.unscaledDeltaTime);

        for (int i = 0; i < SLOT_COUNT; i++)
        {
            var slot = GetSlot(i);
            if (slot == null || slot.root == null) continue;
            if (!slot.root.gameObject.activeSelf) continue;

            _scaleNow[i]  = Mathf.Lerp(_scaleNow[i], _scaleTarget[i], k);
            _offsetNow[i] = Mathf.Lerp(_offsetNow[i], _offsetTarget[i], k);
            _tintNow[i]   = Color.Lerp(_tintNow[i], _tintTarget[i], k);

            slot.root.localScale     = Vector3.one * _scaleNow[i];
            slot.root.anchoredPosition = _slotHomePos[i] + new Vector2(0f, _offsetNow[i]);
            if (slot.image != null) slot.image.color = _tintNow[i];
        }
    }

    // ─── 타이핑 ──────────────────────────────────────────────────────
    private void StartTyping(string raw)
    {
        if (_typing != null) StopCoroutine(_typing);

        SetBodyText(raw);
        // Dialogue owns line timing, punctuation holds, voice ticks and advance input.
        bodyEffect?.FinishReveal();
        if (nextArrow != null) nextArrow.SetActive(false);

        if (charsPerSecond <= 0f || bodyText == null || !UISkinSettings.MotionOn)
        {
            CompleteTyping();
            return;
        }

        _typingDone = false;
        _typing = StartCoroutine(TypeRoutine());
    }

    /// <summary>
    /// 태그를 살리려면 TMPTextEffectPlayer 를 거쳐야 한다.
    /// tmp.text 에 직접 넣으면 TMP 가 모르는 태그를 화면에 그대로 찍는다.
    /// </summary>
    private void SetBodyText(string raw)
    {
        if (bodyEffect != null) bodyEffect.SetText(raw);
        else if (bodyText != null) bodyText.text = raw;
    }

    /// <summary>
    /// maxVisibleCharacters 를 늘려서 글자를 드러낸다.
    /// Substring 으로 자르면 안 된다 — 리치 태그가 반토막 나서 화면에 그대로 찍힌다.
    /// </summary>
    private IEnumerator TypeRoutine()
    {
        bodyText.ForceMeshUpdate();
        int total = bodyText.textInfo.characterCount;
        bodyText.maxVisibleCharacters = 0;
        // StartCoroutine이 동기로 첫 반복을 돌 때 unscaledDeltaTime은 줄을 열기 전 프레임의 길이다.
        // 그 시간을 세면 직전 프레임이 끊긴 만큼 글자가 한꺼번에 드러나므로 다음 프레임부터 센다.
        yield return null;

        float shown = 0f;
        int lastSfxAt = 0;
        float punctuationUntil = 0;

        while (shown < total)
        {
            if (!UISkinSettings.MotionOn) break;
            if (IsOptionOpen) { yield return null; continue; }

            if (Time.unscaledTime < punctuationUntil) { yield return null; continue; }
            shown += charsPerSecond * Time.unscaledDeltaTime;
            int visible = Mathf.Min(total, Mathf.FloorToInt(shown));
            if (visible != bodyText.maxVisibleCharacters)
            {
                bodyText.maxVisibleCharacters = visible;
                if (visible > 0 && visible < total && ".,!?…，。！？".IndexOf(bodyText.textInfo.characterInfo[visible - 1].character) >= 0)
                    punctuationUntil = Time.unscaledTime + (TextMotionLibrary.Instance?.punctuationRest ?? 0);
            }

            int step = Mathf.Max(1, typeSfxEveryNChars);
            if (typeSfx != null && visible - lastSfxAt >= step)
            {
                lastSfxAt = visible;
                // 주인 없이 문을 지난다: 글자마다 나는 소리라 제작실 재생 기록(40줄)을 채우지 않는다.
                if (visible > 0 && !char.IsWhiteSpace(bodyText.textInfo.characterInfo[visible - 1].character)
                    && SoundManager.Instance != null)
                    SoundClipGroup.PlayClip(typeSfx, typeSfxVolume,
                        PolishFeedback.VisualRange(1f-typeSfxPitchVariation, 1f+typeSfxPitchVariation), 210);
            }

            yield return null;
        }

        CompleteTyping();
    }

    private void CompleteTyping()
    {
        if (_typing != null) { StopCoroutine(_typing); _typing = null; }

        if (bodyText != null)
        {
            bodyText.ForceMeshUpdate();
            bodyText.maxVisibleCharacters = int.MaxValue;
        }

        bodyEffect?.FinishReveal();
        _typingDone = true;
        if (nextArrow != null) nextArrow.SetActive(true);
    }

    // ─── 종료 ────────────────────────────────────────────────────────
    private void Finish()
    {
        if (_typing != null) { StopCoroutine(_typing); _typing = null; }

        _closedFrame = Time.frameCount;
        IsPlaying = false;
        _lines = null;
        if (greetingTypography!=null)
        {
            SetBodyText(string.Empty);
            greetingTypography.UseFaceResolver(null);
            greetingTypography=null;
        }
        _stage.Clear();

        if (!gameObject.activeInHierarchy)
        {
            // 꺼지는 중(OnDisable)에는 계층을 건드리면 'already being activated or deactivated' 오류가 난다. 목록에서만 빼고
            // 켜진 채 남은 패널은 다시 켜졌을 때 Update가 끈다.
            if (UIPopUpManager.Instance != null) UIPopUpManager.Instance.Forget(panel);
            _panelLeftOn = panel != null && panel.activeSelf;
        }
        else if (UIPopUpManager.Instance != null && UIPopUpManager.Instance.IsOpen(panel)) UIPopUpManager.Instance.Close(panel);
        else if (panel != null) panel.SetActive(false);
        if (blockPlayerInput) SetPlayerInputBlocked(false);
        UIEventBus.NotifyClose("Dialogue");

        // 콜백이 또 대화를 열 수 있으므로 비운 뒤에 부른다.
        var cb = _onComplete;
        _onComplete = null;
        cb?.Invoke();
    }

    private static bool IsOptionOpen => UIPopUpManager.Instance != null && UIPopUpManager.Instance.IsOptionOpen;

    private void SetPlayerInputBlocked(bool blocked)
    {
        var pc = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (pc != null) pc.SetInputBlocked(blocked, PlayerController.InputBlockOwner.Dialogue);
    }

#if UNITY_EDITOR
    /// <summary>
    /// 에디터 전용. 플레이 모드에 들어가지 않고 Game 뷰에서 레이아웃만 보려고
    /// 3칸을 전부 채우고 대사창에 견본 문장을 넣는다.
    /// 대사창 비율·글자 크기·확대 배율은 실제로 눈으로 봐야 감이 오는 값들이라,
    /// 던전을 로딩해서 확인하는 것보다 이게 빠르다.
    /// </summary>
    /// <returns>토글한 뒤의 상태(켜졌으면 true).</returns>
    public bool EditorPreviewToggle()
    {
        bool on = panel == null || !panel.activeSelf;
        if (panel != null) panel.SetActive(on);
        if (!on) return false;

        if (nameBox != null) nameBox.SetActive(true);
        if (nameText != null) nameText.text = "본 마스터";
        if (bodyText != null)
        {
            bodyText.text = "여기에 대사가 들어간다. 줄이 길어지면 이렇게 넘어가니까, " +
                            "대사창 높이와 좌우 여백을 이 문장 기준으로 맞추면 된다.";
            bodyText.maxVisibleCharacters = int.MaxValue;
        }
        if (nextArrow != null) nextArrow.SetActive(true);

        for (int i = 0; i < SLOT_COUNT; i++)
        {
            var slot = GetSlot(i);
            if (slot == null || slot.root == null) continue;

            bool speaking = i == 2;   // 가운데 칸을 화자로 놓고 강조 대비를 본다
            slot.root.gameObject.SetActive(true);
            slot.root.localScale = Vector3.one * (speaking ? speakerScale : idleScale);

            if (slot.image != null)
            {
                slot.image.enabled = true;
                slot.image.color = speaking ? speakerTint : idleTint;
            }
            if (slot.placeholderLabel != null)
            {
                slot.placeholderLabel.gameObject.SetActive(true);
                slot.placeholderLabel.text = speaking ? "화자" : $"슬롯 {i}";
            }
        }
        return true;
    }

    /// <summary>
    /// 에디터 전용. <see cref="EditorPreviewToggle"/>이 건드리는 오브젝트(켜기·글자·크기·색). 미리보기를 끌 때
    /// DialogueSetupTools가 이것들의 오버라이드만 되돌린다. 인스턴스 전체를 되돌리면 씬에서만 고친 다른 값까지 지워진다.
    /// </summary>
    internal IEnumerable<UnityEngine.Object> EditorPreviewTargets()
    {
        if (panel != null) yield return panel;
        if (nameBox != null) yield return nameBox;
        if (nameText != null) yield return nameText;
        if (bodyText != null) yield return bodyText;
        if (nextArrow != null) yield return nextArrow;
        if (slots == null) yield break;
        foreach (var slot in slots)
        {
            if (slot == null) continue;
            if (slot.root != null) { yield return slot.root; yield return slot.root.gameObject; }
            if (slot.image != null) yield return slot.image;
            if (slot.placeholderLabel != null) { yield return slot.placeholderLabel; yield return slot.placeholderLabel.gameObject; }
        }
    }
#endif

    /// <summary>
    /// 대화 중에 패널이 꺼지거나 씬이 바뀌면 입력 차단과 팝업 등록이 남는다. 여기서 확실히 푼다.
    /// 콜백(NPC 창 열기 등)은 버린다. 사라지는 씬 위에서 게임 로직을 돌리지 않기 위해서다(X24-7).
    /// </summary>
    private void OnDisable()
    {
        if (!IsPlaying) return;
        _onComplete = null;
        Finish();
    }
}
