using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

/// <summary>
/// PlayerState UI - 플레이어 체력, 골드, 부활 타이머 표시.
/// 소환수 스킬 칸 2개(활성 표시·각 쿨타임)와 스왑 쿨타임 표시.
/// </summary>
public class PlayerStateUI : MonoBehaviour
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Range(0f, 1f), Tooltip("사용할 수 없는 스킬 아이콘의 불투명도입니다. 0이면 숨기고 1이면 원래 밝기로 표시합니다.")]
    private float unavailableSkillAlpha = 0.2f;

    /// <summary>
    /// 스킬 슬롯 1개의 UI 요소.
    /// - SkillIcon    : 스킬 아이콘 Image (Sprite 교체)
    /// - CooldownFill : 쿨타임 마스크 Image (별도 오버레이 오브젝트 권장)
    ///                  null 이면 SkillIcon 자체에 Filled 타입 적용
    /// - CooldownText : 남은 초 텍스트 (선택)
    /// </summary>
    [System.Serializable]
    public class SkillSlotUI
    {
        [Tooltip("슬롯 루트 오브젝트")]
        public GameObject SlotRoot;
        [System.NonSerialized] public int shownCooldownTenths = -1;
        [Tooltip("스킬 아이콘 Image")]
        public Image SkillIcon;
        [Tooltip("쿨타임 Fill Image (null이면 SkillIcon에 Filled 타입 적용)")]
        public Image CooldownFill;
        [Tooltip("쿨타임 남은 초 텍스트 (선택)")]
        public TextMeshProUGUI CooldownText;
    }

    // ─────────────────────────────────────────────────────────────────────
    // Inspector 필드
    // ─────────────────────────────────────────────────────────────────────
    [Header("독립적으로 반응하는 HUD 그룹")]
    [SerializeField] private RectTransform[] motionGroups;
    [SerializeField] private RectTransform[] idleGroups;

    [Header("체력 설정")]
    [SerializeField] private Image hpSprite;
    [Tooltip("보호막 게이지. 체력바와 같은 자리에 '뒤쪽'으로 깔린다 — 앞의 체력바가 왼쪽을 덮으므로 " +
             "체력이 끝나는 지점부터 보호막 색이 이어져 보인다.\n" +
             "보호막이 최대 체력을 넘기면 바의 눈금 자체가 늘어나 빨간 부분이 비율상 줄어든다(롤 방식).\n" +
             "무채색 스프라이트라 Image 의 Color 로 원하는 색을 낼 수 있다.")]
    [SerializeField] private Image shieldSprite;
    [SerializeField] private TextMeshProUGUI hpText;
    [SerializeField, Min(.01f), Tooltip("회복 구슬 도착 후 체력바와 숫자가 회복량만큼 차오르는 시간(초)입니다. 실제 체력은 회복 순간 즉시 적용됩니다.")]
    private float healFillDuration = .24f;
    [SerializeField, Tooltip("가로는 구슬 도착 후 시간, 세로는 체력바 회복 진행률(0~1)입니다.")]
    private AnimationCurve healFillCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    [Header("스왑 쿨타임 바 (HUD 프리팹에 배치)")]
    [UnityEngine.Serialization.FormerlySerializedAs("guardGaugeFill")]
    [SerializeField] private Image swapCooldownFill;
    [UnityEngine.Serialization.FormerlySerializedAs("guardGaugeText")]
    [SerializeField] private TextMeshProUGUI swapCooldownText;
    [UnityEngine.Serialization.FormerlySerializedAs("guardReadyColor")]
    [SerializeField] private Color swapReadyColor = new Color(0.2f, 0.6f, 1f, 1f);
    [UnityEngine.Serialization.FormerlySerializedAs("guardBrokenColor")]
    [SerializeField] private Color swapUnavailableColor = new Color(0.5f, 0.5f, 0.5f, 1f);
    [SerializeField, Tooltip("교대 준비 + 스왑 탐지 범위 안에 반응형 상태이상(출혈·취약)이 가득 찬 적이 있을 때 스왑 게이지 채움 색이 이 색으로 바뀌고 테두리가 이 색으로 빛납니다. 켜진 버프 줄 글자색도 이 색입니다(26/12/04).")]
    private Color swapBurstColor = new Color(1f, 0.85f, 0.2f, 1f);
    [SerializeField, Min(0f), Tooltip("스왑 게이지 테두리 빛남의 깜빡임 속도(초당 횟수)입니다. 0이면 깜빡이지 않고 켜져 있습니다.")]
    private float swapBurstPulseRate = 2.5f;
    [SerializeField, Min(0f), Tooltip("스왑 게이지 테두리 빛남의 두께(UI 픽셀)입니다.")]
    private float swapGlowWidth = 1f;
    [SerializeField, Tooltip("빛낼 테두리. 비우면 스왑 글자의 부모(스왑 게이지 틀 BG_SwapCooldown)를 쓴다.")]
    private Graphic swapGlowFrame;

    [Header("소환수 스킬 칸 활성 표시 (임시값)")]
    [SerializeField, Min(0.1f), Tooltip("활성 소환수 칸의 크기 배율.")] private float activeSlotScale = 1.15f;
    [SerializeField, Min(0.1f), Tooltip("대기 소환수 칸의 크기 배율.")] private float standbySlotScale = 0.9f;
    [SerializeField, Range(0f, 1f), Tooltip("대기 소환수 아이콘의 불투명도.")] private float standbyIconAlpha = 0.6f;
    [SerializeField, Tooltip("활성 소환수 아이콘의 외곽선 색.")] private Color activeOutlineColor = new Color(1f, 0.85f, 0.25f, 1f);

    [Header("골드 설정")]
    [SerializeField] private TextMeshProUGUI goldText;

    [Header("대쉬 / 소환수 스킬 칸 (슬롯 1 · 슬롯 2)")]
    [SerializeField] private DashCooldownUI dashCooldownUI;
    [UnityEngine.Serialization.FormerlySerializedAs("guardSlot")]
    [UnityEngine.Serialization.FormerlySerializedAs("skillSlotQ")]
    [SerializeField] private SkillSlotUI secondSummonSlot;
    [UnityEngine.Serialization.FormerlySerializedAs("skillSlotR")]
    [SerializeField] private SkillSlotUI minionSkillSlot;

    // ─────────────────────────────────────────────────────────────────────
    // 런타임
    // ─────────────────────────────────────────────────────────────────────
    private CharacterHealth       _playerHealth;
    private CharacterStatus       _playerStatus;   // 보호막 잔량 소스
    private PlayerSkillController _skillCtrl;
    private SkillSlotUI[]         _skillSlots;
    private int shownSwapTenths = int.MinValue;
    private int _lastGold = int.MinValue; // dirty 비교용
    private sealed class HealingDisplay
    {
        public float amount, elapsed, progress;
        public bool arrived;
        public float Hidden => amount * (1f - progress);
    }
    private readonly List<HealingDisplay> _healing = new List<HealingDisplay>();
    private float _lastActualHP, _lastMaxHP, _displayedHP;
    private int _lastShownHP = -1, _lastShownMaxHP = -1, _lastShownShield = -1;

    [Tooltip("체력 숫자 뒤에 붙는 보호막 수치 (+N) 의 색")]
    [SerializeField] private Color shieldTextColor = new Color(0.75f, 0.93f, 1f, 1f);



    // ─────────────────────────────────────────────────────────────────────
    // 초기화
    // ─────────────────────────────────────────────────────────────────────
    private InventoryManager boundInventory;

    private void Unsubscribe()
    {
        if (!ReferenceEquals(_playerHealth, null))
        {
            _playerHealth.UpdateHPBar -= RefreshHP;
            _playerHealth.OnHealthRestored -= AnimateHealing;
        }
        if (!ReferenceEquals(boundInventory, null)) boundInventory.OnMinionUpdated -= RefreshSkillIcons;
        boundInventory = null;
    }

    public void Initialize(CharacterHealth playerHealth)
    {
        Unsubscribe();
        _healing.Clear();
        _playerHealth = playerHealth;
        shownSwapTenths = int.MinValue;
        if (playerHealth != null)
        {
            if (!TryGetComponent(out CombatHudMotion motion)) motion = gameObject.AddComponent<CombatHudMotion>();
            if (motionGroups != null)
                for (int i = 0; i < motionGroups.Length; i++) HudMotionElement.Attach(motionGroups[i], i * .71f);
            if (idleGroups != null)
                for (int i = 0; i < idleGroups.Length; i++)
                    HudMotionElement.Attach(idleGroups[i], i * 1.56f, HudMotionElement.Motion.Idle);
            motion.Bind(playerHealth.GetComponentInParent<PlayerController>());
        }
        _skillSlots   = new SkillSlotUI[] { minionSkillSlot, secondSummonSlot };

        // 보호막은 CharacterHealth 가 아니라 같은 오브젝트의 CharacterStatus 가 들고 있다.
        _playerStatus = _playerHealth != null ? _playerHealth.GetComponent<CharacterStatus>() : null;

        if (_playerHealth != null)
        {
            _lastActualHP = _playerHealth.CurHP;
            _lastMaxHP = _playerHealth.MaxHP;
            _playerHealth.UpdateHPBar += RefreshHP;
            _playerHealth.OnHealthRestored += AnimateHealing;
            RefreshHP();
        }

        RefreshGold();

        // PlayerSkillController 연결
        if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            _skillCtrl = GameManager.Instance.PLAYERCONTROLLER.GetComponent<PlayerSkillController>();

        // 인벤토리 변경될 때마다 스킬 아이콘 자동 갱신
        boundInventory = InventoryManager.Instance;
        if (boundInventory != null) boundInventory.OnMinionUpdated += RefreshSkillIcons;


        // Fill 초기 비활성화
        foreach (var s in _skillSlots)
        {
            if (s == null) continue;
            if (s.CooldownFill != null) { s.CooldownFill.fillAmount = 0f; s.CooldownFill.gameObject.SetActive(false); }
            if (s.CooldownText != null) s.CooldownText.text = "";
        }

        // Dash 쿨타임 UI
        if (dashCooldownUI != null)
        {
            if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
                dashCooldownUI.Initialize(GameManager.Instance.PLAYERCONTROLLER);
        }

        RefreshSkillIcons();
        Debug.Log("<color=green>[PlayerStateUI]</color> HUD Initialized.");
    }

    private void OnDestroy() => Unsubscribe();

    private void Update()
    {
        RefreshGold();
        AdvanceHealing(Time.unscaledDeltaTime);
        RefreshBars();   // 보호막은 피해/회복 이벤트 없이도 변한다 → 폴링
        RefreshSwapCooldown();
        UpdateSkillCooldowns();
    }

    // ─────────────────────────────────────────────────────────────────────
    // HP
    // ─────────────────────────────────────────────────────────────────────
    #region HP
    /// <summary>피해는 즉시, 회복 표시는 구슬 도착에 맞춰 갱신한다.</summary>
    public void RefreshHP()
    {
        if (_playerHealth == null) return;
        RefreshBars();
    }

    private void AnimateHealing(float amount)
    {
        var overlay = FeedbackOverlay.Instance;
        if (!isActiveAndEnabled || hpSprite == null || !hpSprite.isActiveAndEnabled || overlay == null || amount <= 0f) return;
        var heal = new HealingDisplay { amount = amount };
        _healing.Add(heal);
        // 실제 회복은 완료됐다. HUD만 날아오는 회복량을 표시에서 잠시 보류한다.
        bool started = overlay.Pulse(FeedbackCue.Heal, _playerHealth.transform.position,
            screenDestination: () => HealingDestination(heal),
            onFinished: reached =>
            {
                if (this == null) return;
                if (reached) heal.arrived = true;
                else _healing.Remove(heal);
                RefreshBars();
            });
        if (!started) _healing.Remove(heal);
    }

    private void AdvanceHealing(float dt)
    {
        if (!PolishFeedback.Enabled(FeedbackCue.Heal)) { _healing.Clear(); return; }
        for (int i = _healing.Count - 1; i >= 0; i--)
        {
            var heal = _healing[i];
            if (!heal.arrived) continue;
            heal.elapsed += dt;
            float t = Mathf.Clamp01(heal.elapsed / Mathf.Max(.01f, healFillDuration));
            // 잘못 꺾은 곡선도 체력바를 되감거나 실제 체력보다 높게 만들지 않는다.
            heal.progress = Mathf.Max(heal.progress, Mathf.Clamp01(healFillCurve.Evaluate(t)));
            if (t >= 1f) _healing.RemoveAt(i);
        }
    }

    private Vector2? HealingDestination(HealingDisplay heal)
    {
        if (this == null || !isActiveAndEnabled || hpSprite == null || !hpSprite.isActiveAndEnabled ||
            _playerHealth == null || _playerHealth.IsDead || !_healing.Contains(heal)) return null;
        float hidden = 0f, before = 0f;
        foreach (var pending in _healing) hidden += pending.Hidden;
        foreach (var pending in _healing)
        {
            if (pending == heal) break;
            before += pending.Hidden;
        }
        float shield = _playerStatus != null ? _playerStatus.TotalShield : 0f;
        float denominator = Mathf.Max(_playerHealth.MaxHP, _playerHealth.CurHP + shield);
        // 이번 회복으로 채워질 빈 구간의 중앙. 연속 회복은 각자의 구간으로 들어간다.
        float ratio = Mathf.Clamp01((_playerHealth.CurHP - hidden + before + heal.Hidden * .5f) / Mathf.Max(.001f, denominator));
        var rect = hpSprite.rectTransform;
        Vector3 world;
        if ((hpSprite.sprite == null || hpSprite.type != Image.Type.Filled) && rect.parent is RectTransform track)
        {
            // 단색 바는 anchorMax 자체가 줄어든다. 이미 줄어든 바가 아닌 전체 트랙을 기준으로 한다.
            float left = track.rect.xMin + rect.offsetMin.x;
            float right = track.rect.xMax + rect.offsetMax.x;
            world = track.TransformPoint(new Vector3(Mathf.Lerp(left, right, ratio),
                rect.localPosition.y + rect.rect.center.y, 0));
        }
        else world = rect.TransformPoint(new Vector3(Mathf.Lerp(rect.rect.xMin, rect.rect.xMax, ratio), rect.rect.center.y, 0));
        return PixelViewport.CanvasToGamePoint(hpSprite.canvas, world);
    }

    private void OnDisable()
    {
        _healing.Clear();
        RefreshBars();
    }

    /// <summary>
    /// 체력바 + 보호막바를 함께 그린다. 둘을 한 함수에 묶은 이유는 <b>서로의 눈금을 공유</b>하기 때문이다.
    ///
    /// [롤 방식 — 바 길이는 고정, 눈금이 늘어난다]
    /// 바 전체가 나타내는 양은 최대 체력이 아니라 max(최대 체력, 현재 체력 + 보호막) 이다.
    /// 보호막이 최대 체력을 밀어내면 눈금이 그만큼 늘어나므로, 빨간 부분이 비율상 줄어들고 그 자리를
    /// 흰색이 차지한다. 보호막이 사라지면 눈금이 원래대로 줄어 빨간 바가 다시 꽉 찬다.
    /// (바가 배경 프레임 밖으로 삐져나가는 게 아니다 — 전체 길이는 그대로다.)
    ///
    /// 매 프레임 도는 이유: 보호막은 '피해/회복' 이벤트 없이도 변한다(가드 성공으로 생기고 5초 뒤 만료).
    /// UpdateHPBar 에만 묶으면 그 순간들을 통째로 놓친다. 숫자는 표시할 정수가 바뀔 때만 갱신한다.
    /// </summary>
    private void RefreshBars()
    {
        if (hpSprite == null || _playerHealth == null || _playerHealth.MaxHP <= 0f) return;

        // 피해·사망·최대 체력 변경은 즉시 실제 값으로 합류한다. 오래된 구슬이 체력을 다시 올려 보이게 하지 않는다.
        if (_playerHealth.CurHP < _lastActualHP || !Mathf.Approximately(_lastMaxHP, _playerHealth.MaxHP) || _playerHealth.IsDead)
            _healing.Clear();
        _lastActualHP = _playerHealth.CurHP;
        _lastMaxHP = _playerHealth.MaxHP;
        float hidden = 0f;
        foreach (var heal in _healing) hidden += heal.Hidden;
        _displayedHP = Mathf.Max(0f, _playerHealth.CurHP - hidden);

        float shield = _playerStatus != null ? _playerStatus.TotalShield : 0f;
        float denom = Mathf.Max(_playerHealth.MaxHP, _playerHealth.CurHP + shield);
        // 눈금이 바뀌면(보호막·최대 체력) 게이지 연출이 기억한 값도 같은 비율로 옮긴다. 안 그러면 보호막을 얻는 순간 피격 잔상이, 잃는 순간 회복 번쩍임이 뜬다.
        if (_lastDenom > 0f && !Mathf.Approximately(_lastDenom, denom) && HpMotion != null) HpMotion.Rescale(_lastDenom / denom);
        _lastDenom = denom;

        SetFill(hpSprite, _displayedHP / denom);
        int shownHP = (int)_displayedHP, maxHP = (int)_playerHealth.MaxHP;
        // 보호막은 소수로 남을 수 있어 올림으로 표시한다(0.4 남아도 '+1'). 없으면 괄호 자체를 숨긴다.
        int shownShield = shield > 0.01f ? Mathf.CeilToInt(shield) : 0;
        if (hpText != null && (shownHP != _lastShownHP || maxHP != _lastShownMaxHP || shownShield != _lastShownShield))
        {
            hpText.text = shownShield > 0
                ? $"{shownHP} / {maxHP} <color=#{ColorUtility.ToHtmlStringRGBA(shieldTextColor)}>(+{shownShield})</color>"
                : $"{shownHP} / {maxHP}";
            _lastShownHP = shownHP; _lastShownMaxHP = maxHP; _lastShownShield = shownShield;
        }

        RefreshLifeSegments();

        if (shieldSprite == null) return;
        // 보호막이 없으면 두 바의 폭이 같아져 가장자리가 1픽셀 삐져나올 수 있다. 아예 끈다.
        bool show = shield > 0.01f;
        if (shieldSprite.enabled != show) shieldSprite.enabled = show;
        // 보호막바는 '보호막만큼'이 아니라 '체력+보호막'까지 채운다. 체력바 뒤에 깔려 있어서
        // 앞의 빨간 바가 왼쪽을 가리고 그 오른쪽만 흰색으로 보인다 = 오프셋 계산이 필요 없다.
        if (show) SetFill(shieldSprite, (_displayedHP + shield) / denom);
    }

    private float _lastDenom;

    // ── 목숨 칸(아이템 목숨, 26/12/09) ─────────────────────────────────────
    // 목숨 모드에서만 체력 바를 목숨 수만큼 칸으로 나눈다(구분선 = 목숨 수 - 1개). 체력은 주머니가 남은 목숨 비율로 맞추므로 바가 1칸씩 닳는다.
    // 숫자는 '목숨 남은 / 전체'로 바꾼다. 목숨 효과가 없으면 구분선을 끄고 원래 숫자로 돌아간다.
    private readonly List<Image> _lifeTicks = new List<Image>();
    private int _lifeTotal = -1, _lifeLeft = -1;
    private string _lifeText;
    [SerializeField, Tooltip("목숨 칸 구분선 색(아이템 목숨을 가졌을 때만).")]
    private Color lifeTickColor = new Color(0f, 0f, 0f, .85f);

    private void RefreshLifeSegments()
    {
        var pouch = ItemPouch.Instance;
        int total = pouch != null && pouch.LivesMode ? pouch.LivesTotal : 0;
        int left = total > 0 ? pouch.LivesLeft : 0;
        if (total != _lifeTotal)
        {
            _lifeTotal = total;
            var track = hpSprite.rectTransform.parent as RectTransform;
            if (track == null) track = hpSprite.rectTransform;
            int need = Mathf.Max(0, total - 1);
            while (_lifeTicks.Count < need)
            {
                var go = new GameObject("목숨 칸 " + (_lifeTicks.Count + 1), typeof(RectTransform), typeof(Image));
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                go.transform.SetParent(track, false);
                _lifeTicks.Add(image);
            }
            for (int i = 0; i < _lifeTicks.Count; i++)
            {
                var tick = _lifeTicks[i];
                bool on = i < need;
                tick.gameObject.SetActive(on);
                if (!on) continue;
                var rect = tick.rectTransform;
                float x = (i + 1) / (float)total;
                rect.anchorMin = new Vector2(x, 0f); rect.anchorMax = new Vector2(x, 1f);
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(1f, 0f);
                tick.color = lifeTickColor;
                rect.SetAsLastSibling();
            }
            _lifeLeft = -1;
            if (total == 0) { _lastShownHP = -1; _lifeText = null; }   // 원래 숫자로 다시 쓰게 한다
        }
        if (total == 0 || hpText == null) return;
        if (left != _lifeLeft || _lifeText == null) { _lifeLeft = left; _lifeText = $"목숨 {left} / {total}"; }
        if (hpText.text != _lifeText) hpText.text = _lifeText;
    }
    private UIBarMotion _hpMotion;
    private bool _hpMotionSearched;
    // 체력바(hpSprite)를 읽는 게이지 연출. 프리팹에서 같은 Image 를 가리키는 자식 하나다(없으면 null).
    private UIBarMotion HpMotion
    {
        get
        {
            if (_hpMotionSearched) return _hpMotion;
            _hpMotionSearched = true;
            foreach (var m in GetComponentsInChildren<UIBarMotion>(true))
                if (m.fill == hpSprite) { _hpMotion = m; break; }
            return _hpMotion;
        }
    }

    private static void SetFill(Image img, float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Abs(img.fillAmount - value) > 0.0005f) img.fillAmount = value;
        // 단색 바, 또는 9분할(Sliced) 스킨 바는 fillAmount 가 먹지 않으므로 실제 너비(anchorMax)를 바꾼다.
        // (9분할이라 바가 줄어도 양 끝 모양·하이라이트가 찌그러지지 않는다)
        if (img.sprite == null || img.type != Image.Type.Filled)
        {
            var anchor = new Vector2(value, 1f);
            if (img.rectTransform.anchorMax != anchor) img.rectTransform.anchorMax = anchor;
        }
    }
    #endregion

    // ─────────────────────────────────────────────────────────────────────
    // Gold
    // ─────────────────────────────────────────────────────────────────────
    #region Gold
    public void RefreshGold()
    {
        if (InventoryManager.Instance == null || goldText == null) return;
        int gold = InventoryManager.Instance.GOLD;
        if (gold == _lastGold) return;
        bool gained = _lastGold != int.MinValue && gold > _lastGold;
        _lastGold = gold;
        goldText.SetText("{0}", gold);
        if (gained)
        {
            if (!goldText.TryGetComponent<TMPTextEffectPlayer>(out var effect))
                effect = goldText.gameObject.AddComponent<TMPTextEffectPlayer>();
            effect.PlayPreset("Reward");
        }
    }
    #endregion


    // ─────────────────────────────────────────────────────────────────────
    // 소환수 스킬 칸 + 쿨타임 + 스왑
    // ─────────────────────────────────────────────────────────────────────
    #region Skill Cooldowns

    /// <summary>
    /// 소환수 스킬 칸을 갱신합니다. 인덱스 0/1 이 소환수 슬롯 0/1 입니다.
    /// InventoryManager.OnMinionUpdated에 등록되어 장착/스왑 시 자동 호출됩니다.
    /// </summary>
    public void RefreshSkillIcons()
    {
        if (_skillCtrl == null && GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
            _skillCtrl = GameManager.Instance.PLAYERCONTROLLER.GetComponent<PlayerSkillController>();
        if (_skillSlots == null) return;
        for (int i = 0; i < _skillSlots.Length; i++)
            if (_skillSlots[i] != null) RefreshSummonSlot(_skillSlots[i], i);
    }

    private void UpdateSkillCooldowns()
    {
        if (_skillCtrl == null || _skillSlots == null) return;
        for (int i = 0; i < _skillSlots.Length; i++)
            if (_skillSlots[i] != null) UpdateSummonCooldown(_skillSlots[i], i);
    }

    private void RefreshSwapCooldown()
    {
        var inventory = InventoryManager.Instance;
        if (_skillCtrl == null || inventory == null) return;
        bool canSwap = inventory.EquippedSummonCount >= InventoryManager.SLOT_COUNT;
        float remaining = _skillCtrl.SwapCooldownRemaining;
        float duration = _skillCtrl.SwapCooldownDuration;
        RefreshSwapBuffs();
        float ready = !canSwap ? 0f : (duration > 0f ? 1f - Mathf.Clamp01(remaining / duration) : 1f);
        // 교대 준비 + 진입 일격이 칠 적의 반응형 스택이 가득 찼으면 스왑 게이지 색이 바뀌고 테두리가 빛난다(26/12/04 피드백: 적 아이콘 효과 대신).
        bool fullReady = FullBurstReady(canSwap && remaining <= 0f);
        RefreshSwapGlow(fullReady);
        if (swapCooldownFill != null)
        {
            SetFill(swapCooldownFill, ready);
            swapCooldownFill.color = fullReady ? swapBurstColor : canSwap && remaining <= 0f ? swapReadyColor : swapUnavailableColor;
        }
        if (swapCooldownText == null) return;
        int tenths = !canSwap ? -2 : remaining > 0 ? Mathf.RoundToInt(remaining*10) : fullReady ? -3 : -1;
        if (tenths == shownSwapTenths) return;
        shownSwapTenths = tenths;
        if (!canSwap) swapCooldownText.SetText("스왑 불가");
        else if (remaining > 0f) swapCooldownText.SetText("스왑 {0:1}", remaining);
        else if (fullReady) swapCooldownText.SetText("터뜨리기 [Space]");
        else swapCooldownText.SetText("스왑 가능 [Space]");
    }

    // 교대 UI 옆 내 버프(교대 템포·반응 추격, 26/12/04). 전용 아이콘 전까지 스왑 글자 아래 줄에 이름과 남은 시간을 쓴다.
    // 줄은 스왑 글자를 복제해 만든다(HUD 프리팹을 건드리지 않음). 아이콘 아트가 나오면 이 줄을 아이콘 칸으로 바꾼다.
    private TextMeshProUGUI _swapBuffText;
    private string _shownSwapBuffs;
    private readonly System.Text.StringBuilder _swapBuffBuilder = new System.Text.StringBuilder();
    private readonly List<(EquipmentEventBuffPassive passive, float remaining)> _activeSwapBuffs = new List<(EquipmentEventBuffPassive passive, float remaining)>();
    private readonly List<(string label, int seconds)> _shownSwapBuffKey = new List<(string label, int seconds)>();

    private void RefreshSwapBuffs()
    {
        var equipment = EquipmentInventoryManager.Instance;
        if (swapCooldownText == null || equipment == null) return;
        equipment.ActiveEventBuffs(_activeSwapBuffs);
        // 문구의 입력(버프 수·이름·보이는 정수 초)이 같으면 문자열을 다시 만들지 않는다(매 프레임 할당 방지).
        bool same = _activeSwapBuffs.Count == _shownSwapBuffKey.Count;
        for (int i = 0; same && i < _activeSwapBuffs.Count; i++)
            same = _shownSwapBuffKey[i].label == _activeSwapBuffs[i].passive.label
                && _shownSwapBuffKey[i].seconds == Mathf.CeilToInt(_activeSwapBuffs[i].remaining);
        if (same) return;
        _shownSwapBuffKey.Clear();
        foreach (var (passive, remaining) in _activeSwapBuffs)
            _shownSwapBuffKey.Add((passive.label, Mathf.CeilToInt(remaining)));
        _swapBuffBuilder.Clear();
        foreach (var (passive, remaining) in _activeSwapBuffs)
        {
            if (_swapBuffBuilder.Length > 0) _swapBuffBuilder.Append("  ");
            // 장비가 적은 패시브 이름(label)을 그대로 쓴다. 강화 장비는 '교대 템포 강화'처럼 자기 이름이 나온다.
            string name = !string.IsNullOrEmpty(passive.label) ? passive.label : "버프";
            _swapBuffBuilder.Append(name).Append(' ').Append(Mathf.CeilToInt(remaining));
        }
        string text = _swapBuffBuilder.ToString();
        if (text == _shownSwapBuffs) return;
        _shownSwapBuffs = text;
        if (_swapBuffText == null)
        {
            if (text.Length == 0) return;
            _swapBuffText = Instantiate(swapCooldownText, swapCooldownText.transform.parent);
            _swapBuffText.name = "Swap buffs";
            var rect = _swapBuffText.rectTransform;
            rect.anchoredPosition -= new Vector2(0f, Mathf.Max(8f, swapCooldownText.rectTransform.rect.height));
            _swapBuffText.color = swapBurstColor;
        }
        _swapBuffText.SetText(text);
    }

    /// <summary>
    /// 교대 준비(swapReady)이고, 지금 교대하면 진입 일격이 칠 적(PlayerSkillController.FindEntryStrikeTarget)이 가득 찬 반응형 상태이상을 가졌는가.
    /// 예고와 실제 교대가 어긋나지 않게 대상은 교대와 같은 함수로 고른다(범위 안 다른 적을 따로 세지 않는다).
    /// </summary>
    private bool FullBurstReady(bool swapReady)
    {
        var incoming = swapReady ? _skillCtrl.StandbySummon : null;
        return incoming != null && PlayerSkillController.CanBurstFull(_skillCtrl.FindEntryStrikeTarget(incoming), incoming);
    }

    // 스왑 게이지 틀에 붙이는 외곽선. 빛날 때만 켜고, 색 알파를 깜빡인다(HUD 프리팹은 건드리지 않음).
    private Outline _swapGlow;
    private void RefreshSwapGlow(bool on)
    {
        if (_swapGlow == null)
        {
            if (!on) return;
            var frame = swapGlowFrame != null ? swapGlowFrame : swapCooldownText != null ? swapCooldownText.transform.parent.GetComponent<Graphic>() : null;
            if (frame == null) return;
            _swapGlow = frame.gameObject.AddComponent<Outline>();
            _swapGlow.useGraphicAlpha = false;
        }
        _swapGlow.enabled = on;
        if (!on) return;
        float pulse = swapBurstPulseRate > 0f ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * swapBurstPulseRate * Mathf.PI * 2f) : 1f;
        var color = swapBurstColor; color.a *= pulse;
        _swapGlow.effectColor = color;
        _swapGlow.effectDistance = new Vector2(swapGlowWidth, -swapGlowWidth);
    }

    private void RefreshSummonSlot(SkillSlotUI slot, int index)
    {
        var inventory = InventoryManager.Instance;
        MainMinionDataSO summon = inventory != null ? inventory.GetSummonAt(index) : null;
        bool has = summon != null;
        bool active = has && inventory.ActiveSummonSlot == index;

        if (slot.SlotRoot != null)
        {
            if (!slot.SlotRoot.activeSelf) slot.SlotRoot.SetActive(true);
            slot.SlotRoot.transform.localScale = Vector3.one * (active ? activeSlotScale : standbySlotScale);
            // 칸 아래 조작 안내. 프리팹의 기존 글자를 그대로 쓴다.
            var keyLabel = slot.SlotRoot.transform.Find("Text (TMP)")?.GetComponent<TMP_Text>();
            if (keyLabel != null) keyLabel.text = active ? "우클릭" : has ? "대기" : "";
        }

        if (slot.SkillIcon != null)
        {
            slot.SkillIcon.enabled = has;
            var outline = slot.SkillIcon.GetComponent<Outline>();
            if (outline == null) outline = slot.SkillIcon.gameObject.AddComponent<Outline>();
            outline.effectColor = activeOutlineColor;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            outline.enabled = active;

            var tooltip = slot.SkillIcon.GetComponent<SkillTooltipTrigger>();
            if (has)
            {
                slot.SkillIcon.sprite = summon.minionIcon != null ? summon.minionIcon : summon.ResolveIcon();
                slot.SkillIcon.color  = new Color(1f, 1f, 1f, active ? 1f : standbyIconAlpha);
                slot.SkillIcon.type   = Image.Type.Simple;

                if (tooltip == null) tooltip = slot.SkillIcon.gameObject.AddComponent<SkillTooltipTrigger>();
                string desc = summon.ResolveDescription();
                if (!string.IsNullOrEmpty(desc)) tooltip.SetData(summon.ResolveTitle(), desc);
                else tooltip.Clear();
            }
            else
            {
                slot.SkillIcon.sprite = null;
                if (tooltip != null) tooltip.Clear();
                slot.SkillIcon.color = new Color(1f, 1f, 1f, unavailableSkillAlpha);
            }
        }

        // 쿨타임 표시는 UpdateSummonCooldown 이 매 프레임 다시 그린다(스왑해도 이어진다).
        if (!has)
        {
            if (slot.CooldownFill != null) { slot.CooldownFill.fillAmount = 0f; slot.CooldownFill.gameObject.SetActive(false); }
            slot.shownCooldownTenths = -1;
            if (slot.CooldownText != null) slot.CooldownText.text = "";
        }
    }

    private void UpdateSummonCooldown(SkillSlotUI slot, int index)
    {
        var summon = InventoryManager.Instance != null ? InventoryManager.Instance.GetSummonAt(index) : null;
        if (summon == null || summon.minionSkill == null) return;

        float maxCd     = _skillCtrl.GetSummonCooldownDuration(index);
        float remaining = _skillCtrl.GetSummonCooldownRemaining(index);
        bool  onCd      = remaining > 0.05f;
        float fill      = (maxCd > 0f && onCd) ? Mathf.Clamp01(remaining / maxCd) : 0f;

        if (slot.CooldownFill != null)
        {
            bool isActive = slot.CooldownFill.gameObject.activeSelf;
            if (isActive != onCd) slot.CooldownFill.gameObject.SetActive(onCd);
            if (onCd) slot.CooldownFill.fillAmount = fill;
        }
        else if (slot.SkillIcon != null)
        {
            slot.SkillIcon.type          = Image.Type.Filled;
            slot.SkillIcon.fillMethod    = Image.FillMethod.Radial360;
            slot.SkillIcon.fillClockwise = false;
            slot.SkillIcon.fillAmount    = onCd ? fill : 1f;
        }

        if (slot.CooldownText != null)
        {
            int tenths = onCd ? Mathf.RoundToInt(remaining * 10) : -1;
            if (tenths == slot.shownCooldownTenths) return;
            slot.shownCooldownTenths = tenths;
            if (onCd)
                slot.CooldownText.SetText("{0:1}", remaining);
            else if (slot.CooldownText.text.Length > 0)
                slot.CooldownText.text = "";
        }
    }
    #endregion

}
