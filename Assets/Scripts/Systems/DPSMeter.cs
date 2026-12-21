using UnityEngine;
using System.Collections.Generic;
using System.Text;
using UnityEngine.InputSystem;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using TMPro;
using UnityEngine.UI;
#endif

public class DPSMeter : MonoBehaviour
{
    [Header("UI 설정")]
    [Tooltip("DPS 미터를 표시합니다. F5: 창 토글 / Ctrl+F5: 플레이어 스탯 창 토글 / F4: DPS 기록만 초기화")]
    [SerializeField] private bool _showUI = false;

    // 릴리스 빌드(Development Build 체크 해제)에서는 아래 코드 전체가 컴파일되지 않는다.
    // F4/F5 입력, 패널 표시, 피해 기록이 모두 빠지고 에디터와 Development Build에서만 동작한다.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private float _totalDamage = 0f;
    private Dictionary<string, float> _damageBySource = new Dictionary<string, float>();
    private Dictionary<string, Dictionary<string, float>> _damageBySkill = new Dictionary<string, Dictionary<string, float>>();
    private float _startTime = 0f;
    private bool _isRecording = false;

    private GameObject _debugCanvas;
    private TMP_Text _damageLabel;
    private TMP_Text _statsLabel;
    private GameObject _statsPanel;
    private GameObject _damagePanel;
    private bool _showStats;
    private float _resetNoticeUntil;
    private string _statsText = "플레이어를 기다리는 중...";
    private float _nextStatsRefresh;
    private static readonly StatusType[] StatusTypes = (StatusType[])System.Enum.GetValues(typeof(StatusType));

    // GameManager/Data Systems에 이미 배치된 컴포넌트다. GameManager와 함께 교체된다.
    // 자식에서 DontDestroyOnLoad를 호출하면 경고만 발생하므로 별도 영속화를 하지 않는다.

    private void OnEnable()
    {
        DamageEventBus.OnDamageReceived += HandleDamage;
    }

    private void OnDisable()
    {
        DamageEventBus.OnDamageReceived -= HandleDamage;
        if (_debugCanvas != null) _debugCanvas.SetActive(false);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f5Key.wasPressedThisFrame)
        {
            // Ctrl+F5는 스탯 창만 켜고 끈다. 닫혀 있으면 DPS 창과 함께 연다.
            if (keyboard.ctrlKey.isPressed)
            {
                _showStats = !_showUI || !_showStats;
                _showUI = true;
            }
            else _showUI = !_showUI;
            _nextStatsRefresh = 0f;
        }
        if (keyboard != null && keyboard.f4Key.wasPressedThisFrame)
        {
            ResetMeter();
        }

        if (Application.isPlaying)
        {
            if (_showUI && _debugCanvas == null) CreateOverlay();
            if (_debugCanvas != null && _debugCanvas.activeSelf != _showUI)
                _debugCanvas.SetActive(_showUI);
            if (_statsPanel != null && _statsPanel.activeSelf != _showStats)
                _statsPanel.SetActive(_showStats);
        }

        // 닫혀 있을 때는 스탯 조회/문자열 생성을 하지 않는다. 시간 정지 중에도 갱신한다.
        if (_showUI && Time.unscaledTime >= _nextStatsRefresh)
        {
            _statsText = BuildStatsText(GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null);
            _nextStatsRefresh = Time.unscaledTime + 0.1f;
            if (_statsLabel != null) _statsLabel.text = _statsText;
            if (_damageLabel != null)
            {
                _damageLabel.text = BuildDamageText().TrimEnd();
                FitDamagePanel();
            }
        }
    }

    // DPS 창은 내용만큼만 차지한다. 최대 높이를 넘는 글은 휠로 본다.
    private void FitDamagePanel()
    {
        var bounds = (RectTransform)_damagePanel.transform;
        float height = Mathf.Clamp(Mathf.Ceil(_damageLabel.preferredHeight) + 26f, 64f, 170f);
        if (!Mathf.Approximately(bounds.sizeDelta.y, height)) bounds.sizeDelta = new Vector2(bounds.sizeDelta.x, height);
    }

    private void HandleDamage(CharacterHealth target, DamageInfo info)
    {
        if (target == null) return;
        
        var stat = target.Stat;
        // 적이 입은 데미지만 카운트 (플레이어/미니언이 때린 것)
        if (stat == null || !stat.IsEnemy) return; 

        if (!_isRecording)
        {
            _isRecording = true;
            _startTime = Time.time;
        }

        float dmg = info.amount;
        _totalDamage += dmg;

        string sourceName = "Unknown";
        if (info.attacker != null)
        {
            sourceName = info.attacker.name;
        }
        else if (!string.IsNullOrEmpty(info.popupText))
        {
            sourceName = info.popupText; // e.g. "Poison", "Bleed Pop"
        }
        else
        {
            sourceName = info.type.ToString() + " Damage";
        }

        string skillName = string.IsNullOrEmpty(info.popupText) ? (info.category == DamageCategory.BasicAttack ? "Basic Attack" : "Unknown Skill") : info.popupText;

        if (!_damageBySource.ContainsKey(sourceName))
        {
            _damageBySource[sourceName] = 0f;
            _damageBySkill[sourceName] = new Dictionary<string, float>();
        }
        _damageBySource[sourceName] += dmg;

        if (!_damageBySkill[sourceName].ContainsKey(skillName))
        {
            _damageBySkill[sourceName][skillName] = 0f;
        }
        _damageBySkill[sourceName][skillName] += dmg;
    }

    private void ResetMeter()
    {
        _totalDamage = 0f;
        _damageBySource.Clear();
        _damageBySkill.Clear();
        _isRecording = false;
        _startTime = Time.time;
        _resetNoticeUntil = Time.unscaledTime + 1.5f;
        _nextStatsRefresh = 0f;
    }

    private void CreateOverlay()
    {
        _debugCanvas = new GameObject("DPS and Player Stats", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        _debugCanvas.transform.SetParent(transform, false);
        _debugCanvas.layer = LayerMask.NameToLayer("UI");
        var canvas = _debugCanvas.GetComponent<Canvas>();
        // 코드로 만든 Canvas의 기본값은 WorldSpace다. 지정하지 않으면 창이 맵 위에 100x100 유닛 판으로 놓인다.
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.planeDistance = .5f;
        canvas.sortingLayerName = "UI";
        canvas.sortingOrder = 30000;
        _debugCanvas.AddComponent<CanvasCameraBinder>();

        // 640x360 기준. 위쪽 보스 체력바·미니맵과 아래쪽 HUD를 피해 좌우 가장자리에 둔다.
        _damageLabel = CreatePanel("Damage", false, 80f, new Vector2(154f, 64f), "<color=#DBBD9E>DPS</color>  F4 초기화 / F5 닫기", out _damagePanel, 10);
        PixelText.Configure(_damageLabel, 10);
        // 스탯은 전투 화면을 덜 가리게 미니맵 아래 좁은 한 단으로 두고, 넘치는 글은 휠로 본다.
        _statsLabel = CreatePanel("Stats", true, 80f, new Vector2(170f, 232f), "<color=#B1DFCE>플레이어 스탯</color>  휠 스크롤", out _statsPanel);
        PixelText.Configure(_statsLabel, 10);
        _statsPanel.SetActive(_showStats);
    }

    private TMP_Text CreatePanel(string title, bool right, float top, Vector2 size, string heading, out GameObject panel, int headingSize = 12)
    {
        panel = new GameObject(title, typeof(RectTransform), typeof(ScrollRect));
        panel.layer = _debugCanvas.layer;
        var bounds = (RectTransform)panel.transform;
        bounds.SetParent(_debugCanvas.transform, false);
        bounds.anchorMin = bounds.anchorMax = bounds.pivot = new Vector2(right ? 1f : 0f, 1f);
        bounds.anchoredPosition = new Vector2(right ? -8f : 8f, -top);
        bounds.sizeDelta = size;
        UIChrome.Panel(bounds);

        var header = CreateLabel("Heading", bounds);
        header.rectTransform.anchorMin = new Vector2(0f, 1f);
        header.rectTransform.anchorMax = Vector2.one;
        header.rectTransform.offsetMin = new Vector2(8f, -20f);
        header.rectTransform.offsetMax = new Vector2(-8f, -5f);
        header.text = heading;
        PixelText.Configure(header, headingSize);

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
        viewport.gameObject.layer = panel.layer;
        viewport.SetParent(bounds, false);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        // 글자 왼쪽 획이 마스크에 1px 잘리지 않게 마스크를 2px 넓히고, 글은 그만큼 안쪽에 둔다(제목과 같은 줄).
        viewport.offsetMin = new Vector2(6f, 6f);
        viewport.offsetMax = new Vector2(-6f, headingSize < 12 ? -18f : -23f);

        var label = CreateLabel("Content", viewport);
        label.margin = new Vector4(2f, 0f, 2f, 0f);
        var content = label.rectTransform;
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(.5f, 1f);
        content.sizeDelta = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        var fitter = label.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = panel.GetComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 18f;
        return label;
    }

    private static TMP_Text CreateLabel(string objectName, RectTransform parent)
    {
        var label = new GameObject(objectName, typeof(RectTransform), typeof(TextMeshProUGUI))
            .GetComponent<TextMeshProUGUI>();
        label.gameObject.layer = parent.gameObject.layer;
        label.transform.SetParent(parent, false);
        PixelText.Configure(label, 12);
        label.raycastTarget = false;
        return label;
    }

    private string BuildDamageText()
    {
        float duration = _isRecording ? Time.time - _startTime : 0f;
        float dps = duration > 0f ? _totalDamage / duration : 0f;
        var text = new StringBuilder(640);
        if (Time.unscaledTime < _resetNoticeUntil) text.AppendLine("<color=#7CFF9B>기록을 초기화했습니다</color>");
        text.AppendLine($"Total Damage: {_totalDamage:F1}");
        text.AppendLine($"Duration: {duration:F1}s");
        text.AppendLine($"<b>Total DPS: <color=#00FFFF>{dps:F1}</color></b>");
        text.AppendLine("<b><color=orange>[Damage by Source]</color></b>");
        foreach (var source in _damageBySource)
        {
            string sourceName = source.Key.Replace("(Clone)", "").Replace("MinionCaster_", ""); // 좁은 창에 맞게 내부 이름만 뺀다
            float percentage = _totalDamage > 0f ? source.Value / _totalDamage * 100f : 0f;
            text.AppendLine($"- <b>{sourceName}</b>: {source.Value:F0} ({percentage:F0}%)");
            foreach (var skill in _damageBySkill[source.Key])
            {
                float skillPercentage = source.Value > 0f ? skill.Value / source.Value * 100f : 0f;
                text.AppendLine($"  <color=#cccccc>{skill.Key}</color>: {skill.Value:F0} ({skillPercentage:F0}%)");
            }
        }
        return text.ToString();
    }

    private static string BuildStatsText(PlayerController player)
    {
        if (player == null || player.Stat == null) return "플레이어를 기다리는 중...";
        CharacterStat stat = player.Stat;
        var text = new StringBuilder(1400);
        text.AppendLine("<b>[체력 / 방어]</b>");
        text.AppendLine($"체력: {stat.CURHP:F1} / {stat.MAXHP:F1}");
        text.AppendLine($"방어력 (피해 감소): {stat.DEF:F1}%");
        text.AppendLine($"회피율: {stat.EVASION * 100f:F1}%");
        text.AppendLine($"보호막: {(stat.Status != null ? stat.Status.TotalShield : 0f):F1}");
        text.AppendLine($"무적: {(stat.Health != null && stat.Health.Invincible ? "ON" : "OFF")} / 사망: {stat.IsDead}");
        text.AppendLine("\n<b>[공격]</b>");
        text.AppendLine($"물리 공격력: {stat.ATK:F2}");
        text.AppendLine($"마법 공격력: {stat.MAGIC:F2}");
        text.AppendLine($"물리 피해 증폭: {stat.PHYS_AMP * 100f:F1}%");
        text.AppendLine($"마법 피해 증폭: {stat.MAGIC_AMP * 100f:F1}%");
        text.AppendLine($"공격 속도: {stat.ATKSPD:F2}회/초");
        text.AppendLine($"스탯 기준 공격 간격: {stat.AttackInterval:F3}초");
        text.AppendLine($"치명타 확률: {stat.CRIT_CHANCE:F1}%");
        text.AppendLine($"행운 (Luck): {stat.LUCK:F1}%");
        text.AppendLine($"치명타 피해: {stat.CRIT_DAMAGE:F1}%");
        text.AppendLine($"적중률: {stat.ACCURACY * 100f:F1}%");
        text.AppendLine($"기본 공격 스탯 배율: x{stat.BASIC_ATK_MULT:F2}");
        text.AppendLine("장비/미니언의 타격별 배율·모션 시간은 별도 (C: 장착 정보)");
        text.AppendLine("\n<b>[이동 / 재사용]</b>");
        text.AppendLine($"이동 속도: {stat.MOVESPEED:F2}");
        text.AppendLine($"스킬 쿨타임 감소: {stat.SKILL_CDR * 100f:F1}%");
        text.AppendLine($"대쉬 쿨타임 감소: {stat.DASH_CDR * 100f:F1}%");
        var dodge = player.GetComponent<MeleeDodgeController>();
        if (dodge != null)
        {
            text.AppendLine($"대쉬 횟수: {dodge.CurrentCharges} / {dodge.MaxCharges}");
            text.AppendLine($"대쉬 충전 시간: {stat.ApplyDashCooldown(dodge.RechargeTime):F2}초");
            text.AppendLine($"대쉬 충전 진행: {dodge.RechargeProgress * 100f:F1}%");
        }
        var skill = player.GetComponent<PlayerSkillController>();
        if (skill != null)
            text.AppendLine($"소환수 스킬 남은 쿨타임: {skill.GetMainSummonCooldownRemaining():F2}초 / 사용 중: {skill.IsMainSummonBusy} / 스왑 쿨타임: {skill.SwapCooldownRemaining:F2}초");
        text.AppendLine("\n<b>[상태 / 원본값]</b>");
        text.AppendLine($"플레이어 상태: {player.GetPlayerState()}");
        text.AppendLine($"입력 차단: {player.IsInputBlocked} / 행동 불가: {player.IsCCed}");
        if (stat.Status != null)
        {
            text.AppendLine($"슈퍼아머: {stat.Status.HasSuperArmor} ({stat.Status.SuperArmorGauge:F1} / {stat.Status.MaxSuperArmorGauge:F1})");
            text.Append("상태이상:");
            bool any = false;
            foreach (StatusType type in StatusTypes)
            {
                if (type == StatusType.None || !stat.Status.HasStatus(type)) continue;
                text.Append(' ').Append(type);
                any = true;
            }
            text.AppendLine(any ? "" : " 없음");
        }
        text.AppendLine($"기본 최대 체력: {stat.BaseMaxHP:F1}");
        text.AppendLine($"기본 공격력: {stat.BaseAtk:F2}");
        text.AppendLine($"기본 이동 속도: {stat.BaseMoveSpeed:F2}");
        return text.ToString();
    }
#endif
}
