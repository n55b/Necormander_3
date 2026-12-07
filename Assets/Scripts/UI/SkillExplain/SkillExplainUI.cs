using UnityEngine;
using AstroNuts.Localization;

/// <summary>C는 왼쪽 스탯, 화살표는 장착 상세 정보. V와 동시에 열 수 있으며 시간을 멈추지 않는다.</summary>
public class SkillExplainUI : Singleton<SkillExplainUI>
{
    [Header("기획 조절 · 동작과 타이밍")]
    [SerializeField, Min(0.02f), Tooltip("정보창의 스탯 수치를 새로 읽는 간격입니다. 작을수록 빠르게 반영되지만 갱신 횟수가 늘어납니다.")]
    private float statsRefreshInterval = 0.2f;

    [Header("UI 패널")]
    [Tooltip("팝업으로 켜고 끌 대상. 비워두면 이 오브젝트 자신을 사용합니다.")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private RectTransform statsPanel;
    [SerializeField] private RectTransform detailsPanel;
    [SerializeField] private TMPro.TextMeshProUGUI expandLabel;
    [SerializeField] private TMPro.TextMeshProUGUI summaryText;
    [SerializeField] private UnityEngine.UI.Image[] summaryIcons;

    [Header("왼쪽 패널: 장비")]
    [UnityEngine.Serialization.FormerlySerializedAs("playerSkillSlots")]
    [SerializeField] private SkillExplainSlotUI[] equipmentSlots = new SkillExplainSlotUI[1];
    [UnityEngine.Serialization.FormerlySerializedAs("guardSlot")]
    [SerializeField] private SkillExplainSlotUI standbySummonSlot;
    [SerializeField] private SkillExplainSlotUI minionHeader;
    [Header("스탯 행 · 배치는 프리팹의 Rows에서 조절")]
    [SerializeField, Tooltip("각 행의 수치 연결입니다. 행의 이름·설명·높이·간격은 프리팹에서 편집합니다.")]
    private StatRow[] statRows;

    private enum StatKind
    {
        [InspectorName("체력")] Health,
        [InspectorName("가드")] Guard,
        [InspectorName("회피 횟수")] DashCharges,
        [InspectorName("물리 공격력")] Attack,
        [InspectorName("마법 공격력")] Magic,
        [InspectorName("방어력")] Defense,
        [InspectorName("회피율")] Evasion,
        [InspectorName("공격 속도")] AttackSpeed,
        [InspectorName("행운")] Luck,
        [InspectorName("치명타 확률")] CritChance,
        [InspectorName("치명타 피해량")] CritDamage,
        [InspectorName("적중률")] Accuracy,
        [InspectorName("기본 공격 배율")] BasicMultiplier,
        [InspectorName("이동 속도")] MoveSpeed,
        [InspectorName("스킬 쿨타임 감소")] SkillCooldown,
        [InspectorName("대시 쿨타임 감소")] DashCooldown,
        [InspectorName("물리 피해 증폭")] PhysicalAmp,
        [InspectorName("마법 피해 증폭")] MagicAmp
    }

    [System.Serializable]
    private sealed class StatRow
    {
        [InspectorName("스탯")] public StatKind kind;
        [InspectorName("수치 글자")] public TMPro.TMP_Text value;
    }

    [Header("오른쪽 패널: 메인 소환수 공격 (0=기본, 1=대쉬, 2=스킬)")]
    [SerializeField] private SkillExplainSlotUI[] linkedSkillSlots = new SkillExplainSlotUI[3];

    [Header("키워드 설명")]
    [Tooltip("설명 속 '취약', '기절' 같은 키워드를 감지해 하이라이트 + 호버 툴팁을 붙입니다. 보상 카드와 동일한 사전을 연결하세요.")]
    [SerializeField] private KeywordDictionary keywordDictionary;

    // UI 소리 설정의 창 이름
    public const string UIName = "PlayerInfo";
    public const string DetailsUIName = "PlayerInfoDetails";

    private bool _isOpen = false;
    private float _nextStatsRefresh;

    public bool IsOpen => _isOpen;
    public bool IsExpanded => _isOpen && detailsPanel != null && detailsPanel.gameObject.activeSelf;

    protected override void OnAwake()
    {
        if (panelRoot == null) panelRoot = gameObject;
        foreach (var slot in equipmentSlots) slot?.EnableScrollableDescription();
        standbySummonSlot?.EnableScrollableDescription();
        foreach (var slot in linkedSkillSlots) slot?.EnableScrollableDescription();
        SetExpanded(false);
        panelRoot.SetActive(false);
    }

    public void Toggle()
    {
        SetOpen(!_isOpen);
    }

    // 전투 중에도 열 수 있는 정보창이다. 팝업 매니저의 Overlay 로 등록한다(시간 정지·입력 차단 없음).
    //   · 주머니와 동시에 열리며 상세 정보가 주머니보다 위에 표시된다.
    //   · 맵/옵션/대화가 떠 있으면 안 열린다. 보상 등 Modal 위에는 얹힌다.
    //   · ESC 로 닫히고, 보상창 등장 시 매니저가 닫는다 — 어느 경로든 OnPanelClosed 로 온다.
    public void SetOpen(bool open)
    {
        if (open == _isOpen) return;
        var mgr = UIPopUpManager.Instance;

        if (open)
        {
            RefreshUI();
            if (mgr != null) { if (!mgr.Open(panelRoot, UIPopUpManager.Layer.Overlay, OnPanelClosed,
                overlayPriority: 1, visualRoot: transform)) return; }
            else panelRoot.SetActive(true);
            _isOpen = true;
            Subscribe();
            UIEventBus.NotifyOpen(UIName);
            SetExpanded(false);
            CommonTooltipUI.Instance?.Hide();
            return;
        }

        if (mgr != null && mgr.IsOpen(panelRoot)) mgr.Close(panelRoot); // → OnPanelClosed
        else { panelRoot.SetActive(false); OnPanelClosed(); }
    }

    // 열려 있는 동안 교대·장착·진화·장비 변경을 바로 반영한다. 교대(SetActiveSummonSlot)도 OnMinionUpdated 를 낸다.
    // 매니저의 OnDestroy 가 대리자를 비우므로 해제는 인스턴스가 살아 있을 때만 한다.
    private InventoryManager _boundInventory;
    private EquipmentInventoryManager _boundEquipment;
    private void Subscribe()
    {
        Unsubscribe();
        _boundInventory = InventoryManager.Instance;
        _boundEquipment = EquipmentInventoryManager.Instance;
        if (_boundInventory != null) _boundInventory.OnMinionUpdated += RefreshUI;
        if (_boundEquipment != null) _boundEquipment.OnEquipmentUpdated += RefreshUI;
    }
    private void Unsubscribe()
    {
        if (_boundInventory != null) _boundInventory.OnMinionUpdated -= RefreshUI;
        if (_boundEquipment != null) _boundEquipment.OnEquipmentUpdated -= RefreshUI;
        _boundInventory = null; _boundEquipment = null;
    }

    private void OnPanelClosed()
    {
        Unsubscribe();
        if (_isOpen) UIEventBus.NotifyClose(UIName); // UI 소리: 닫힘
        _isOpen = false;
        SetExpanded(false);
        CommonTooltipUI.Instance?.Hide();
    }

    private void OnDisable()
    {
        Unsubscribe();
        if (_isOpen) UIPopUpManager.Instance?.Forget(panelRoot);
        _isOpen = false;
        SetExpanded(false);
    }

    public void ToggleDetails()
    {
        if (!_isOpen) return;
        CommonTooltipUI.Instance?.Hide();
        bool expand = !IsExpanded;
        SetExpanded(expand);
        if (expand) UIEventBus.NotifyOpen(DetailsUIName); else UIEventBus.NotifyClose(DetailsUIName);
    }

    private void SetExpanded(bool expanded)
    {
        if (detailsPanel != null) detailsPanel.gameObject.SetActive(expanded);
        if (expandLabel != null) expandLabel.text = expanded ? "<" : ">";
    }

    public bool ContainsScreenPoint(Vector2 point, Camera camera)
        => _isOpen && ((statsPanel != null && statsPanel.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(statsPanel, point, camera))
            || (IsExpanded && detailsPanel.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(detailsPanel, point, camera)));

    public bool IsPointerOverPanel()
    {
        if (!_isOpen) return false;
        // 새 입력 시스템의 마우스(게임 창 실제 해상도 좌표). 마우스가 없으면 패널 위가 아니다.
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null) return false;
        var canvas = GetComponentInParent<Canvas>();
        return ContainsScreenPoint(PixelViewport.PointerForCanvas(canvas, mouse.position.ReadValue()),
            PixelViewport.CanvasCamera(canvas));
    }

    private void Update()
    {
        if (!_isOpen) return;
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (player == null || player.Stat.Health.IsDead) SetOpen(false);
        else if (Time.unscaledTime >= _nextStatsRefresh) RefreshPlayerStats();
    }

    /// <summary>
    /// 현재 장비 / 메인 소환수 정보로 슬롯들을 갱신합니다.
    /// </summary>
    public void RefreshUI()
    {
        PlayerSkillController skillController = null;
        if (GameManager.Instance != null && GameManager.Instance.PLAYERCONTROLLER != null)
        {
            skillController = GameManager.Instance.PLAYERCONTROLLER.GetComponent<PlayerSkillController>();
        }

        RefreshEquipmentSlots();
        RefreshPlayerStats();
        RefreshLinkedSkillSlots();
        // 옛 가드 칸은 대기 중인(필드에 없는) 소환수 칸으로 쓴다. 현현 효과는 교대해 현현해야 발동한다.
        // 활성·대기 소환수는 각각 인벤토리(MainSummon)와 교대 규칙(StandbySummon) 한 곳에서만 읽는다.
        var inventory = InventoryManager.Instance;
        var main = inventory != null ? inventory.MainSummon : null;
        var standby = skillController != null ? skillController.StandbySummon : null;
        string swapPresence = PresenceLine(standby);
        standbySummonSlot?.SetData(standby != null ? standby.minionIcon : null, standby != null ? standby.minionName : "대기 소환수 없음",
            standby != null
                ? MainMinionSelectionUI.Describe(standby) + (swapPresence.Length > 0 ? "\n[교대 후] " + swapPresence : "")
                : "Space 로 교대할 소환수가 없습니다.");
        // 현현 효과는 필드에 나와 있는 소환수 제목 칸에 띄운다(설명 글자가 없으면 자동 공격 칸에 붙는다).
        minionHeader?.SetData(main != null ? main.minionIcon : null,
            main != null ? main.minionName : "미니언 없음", ApplyKeywordHighlighting(PresenceLine(main)));
        var equipment = EquipmentInventoryManager.Instance != null ? EquipmentInventoryManager.Instance.EquippedEquipment?.baseData : null;
        SetSummaryIcon(0, equipment != null ? equipment.icon : null);
        SetSummaryIcon(1, standby != null ? standby.minionIcon : null);
        SetSummaryIcon(2, main != null ? main.minionIcon : null);
        SetSummaryIcon(3, main != null && main.minionSkill != null ? main.minionSkill.icon : null);
        SetSummaryIcon(4, null);
        if (summaryText != null) summaryText.text = "플레이어 정보  [C]";
    }

    private void SetSummaryIcon(int index, Sprite sprite)
    {
        if (summaryIcons == null || index >= summaryIcons.Length || summaryIcons[index] == null) return;
        summaryIcons[index].sprite = sprite;
        summaryIcons[index].enabled = sprite != null;
        summaryIcons[index].transform.parent.gameObject.SetActive(sprite != null);
    }

    private void RefreshEquipmentSlots()
    {
        foreach (var slot in equipmentSlots)
            if (slot != null) FillEquipmentSlot(slot);
    }

    private void RefreshPlayerStats()
    {
        _nextStatsRefresh = Time.unscaledTime + Mathf.Max(0.02f, statsRefreshInterval);
        if (statRows == null) return;
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        var stat = player != null ? player.Stat : null;
        var dodge = player != null ? player.GetComponent<MeleeDodgeController>() : null;
        foreach (var row in statRows)
        {
            if (row == null || row.value == null) continue;
            if (row.kind == StatKind.Guard) { row.value.transform.parent.gameObject.SetActive(false); continue; } // 가드 제거. 직렬화 호환으로 항목만 남긴다.
            row.value.text = stat == null ? "—" : FormatStat(row.kind, stat, dodge);
        }
    }

    /// <summary>소환수가 필드에 현현해 있을 때 평타에 묻히는 효과 한 줄. 없으면 빈 문자열.</summary>
    private static string PresenceLine(UnityEngine.Object minion)
    {
        var main = minion as MainMinionDataSO;
        return main != null && main.HasStandbyInfusion ? MinionStandbyInfusion.DescribeAll(main.standbyInfusions) : "";
    }

    private static string FormatStat(StatKind kind, CharacterStat stat, MeleeDodgeController dodge)
    {
        switch (kind)
        {
            case StatKind.Health: return $"{stat.CURHP:0}/{stat.MAXHP:0}";
            case StatKind.DashCharges: return $"{(dodge != null ? dodge.CurrentCharges : 0)}/{(dodge != null ? dodge.MaxCharges : 0)}";
            case StatKind.Attack: return $"{stat.ATK:0.##}";
            case StatKind.Magic: return $"{stat.MAGIC:0.##}";
            case StatKind.Defense: return $"{stat.DEF:0.##}%";
            case StatKind.Evasion: return $"{stat.EVASION * 100f:0.##}%";
            case StatKind.AttackSpeed: return $"{stat.ATKSPD:0.##}";
            case StatKind.Luck: return $"{stat.LUCK:0.##}%";
            case StatKind.CritChance: return $"{stat.CRIT_CHANCE:0.##}%";
            case StatKind.CritDamage: return $"{stat.CRIT_DAMAGE:0.##}%";
            case StatKind.Accuracy: return $"{stat.ACCURACY * 100f:0.##}%";
            case StatKind.BasicMultiplier: return $"{stat.BASIC_ATK_MULT:0.##}";
            case StatKind.MoveSpeed: return $"{stat.MOVESPEED:0.##}";
            case StatKind.SkillCooldown: return $"{stat.SKILL_CDR * 100f:0.##}%";
            case StatKind.DashCooldown: return $"{stat.DASH_CDR * 100f:0.##}%";
            case StatKind.PhysicalAmp: return $"{stat.PHYS_AMP * 100f:0.##}%";
            case StatKind.MagicAmp: return $"{stat.MAGIC_AMP * 100f:0.##}%";
            default: return "—";
        }
    }

    /// <summary>맨 하단 슬롯: 착용 중인 장비의 이름/효과/강화등급.</summary>
    private void FillEquipmentSlot(SkillExplainSlotUI slot)
    {
        var eq = EquipmentInventoryManager.Instance != null
            ? EquipmentInventoryManager.Instance.EquippedEquipment : null;

        if (eq == null || eq.baseData == null)
        {
            slot.SetData(null, "장비 없음", "장착된 장비가 없습니다.");
            return;
        }

        var so = eq.baseData;
        string title = string.IsNullOrEmpty(so.equipmentName) ? so.name : so.equipmentName;

        // 효과 = 장비 설명(디자이너가 적은 효과 문구) + 강화 등급.
        // '최종 장비' 판정은 강화 상점(CanEnhanceEquipped)과 같다.
        string enhance = System.Array.Exists(so.upgradeOptions ?? System.Array.Empty<EquipmentSO>(), e => e != null)
            ? $"강화 단계 {so.upgradeStage}/3" : "최종 장비";
        string desc = string.IsNullOrEmpty(so.description) ? enhance : $"{enhance}\n{so.description}";

        slot.SetData(so.icon, title, ApplyKeywordHighlighting(desc));
    }

    private void RefreshLinkedSkillSlots()
    {
        // 오른쪽 패널 = 장착 중인 메인 소환수의 3가지 공격 설명.
        //   [0] 자동 공격(finisher)  [1] 대쉬 공격(dashModifier, LShift·스왑)  [2] 우클릭 스킬(minionSkill)
        // 제목 칸과 같은 출처(인벤토리 활성 칸)다. PlayerSkillController.mainSummon 은 같은 이벤트로 동기화되지만 구독 순서에 기대지 않는다.
        var inventory = InventoryManager.Instance;
        MainMinionDataSO main = inventory != null ? inventory.MainSummon : null;

        if (main == null)
        {
            foreach (var slot in linkedSkillSlots)
                if (slot != null) slot.gameObject.SetActive(false);
            return;
        }

        // 제목 칸에 설명 글자가 없으면 현현 효과를 자동 공격 설명 뒤에 붙여 보이게 한다.
        string presence = minionHeader != null && minionHeader.HasDescription ? "" : PresenceLine(main);
        FillLinkedSlot(0, main.finisher.uiIcon,     Fallback(main.finisher.uiTitle, "자동 공격"),
            main.finisher.Describe() + (presence.Length > 0 ? "\n" + presence : ""));
        FillLinkedSlot(1, main.dashModifier.uiIcon, Fallback(main.dashModifier.uiTitle, "대쉬 공격"), main.dashModifier.Describe());

        var sk = main.minionSkill;
        FillLinkedSlot(2, sk != null ? sk.icon : null,
                          sk != null ? Fallback(sk.skillName, "스킬") : "스킬",
                          sk != null ? sk.description : null);
    }

    private void FillLinkedSlot(int i, Sprite icon, string title, string desc)
    {
        if (i < 0 || i >= linkedSkillSlots.Length || linkedSkillSlots[i] == null) return;
        linkedSkillSlots[i].SetData(icon, title, ApplyKeywordHighlighting(desc ?? ""));
    }

    private static string Fallback(string s, string def) => string.IsNullOrEmpty(s) ? def : s;

    /// <summary>
    /// 설명 문장 안에서 키워드 사전에 등록된 단어(예: "취약")를 찾아 색상 + 호버용 <link> 태그로 감싸니다.
    /// (보상 카드와 동일한 방식. 스프라이트 태그는 붙이지 않아 미설정 스프라이트로 인한 "?" 표시를 피합니다.)
    /// </summary>
    private string ApplyKeywordHighlighting(string text)
    {
        return KeywordHighlighter.ApplyTags(text, keywordDictionary);
    }

}
