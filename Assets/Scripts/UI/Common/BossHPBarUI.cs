using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 엘리트·보스방 상단 체력바. 방 이벤트가 소환 시점에 ShowFor, 클리어 시점에 Hide 를 호출한다.
/// </summary>
public class BossHPBarUI : MonoBehaviour
{
    public static BossHPBarUI Instance { get; private set; }

    [Header("UI")]
    [SerializeField] private GameObject root;             // 켜고 끌 패널
    [SerializeField] private Image fillImage;             // Filled / Horizontal
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI hpText;

    private CharacterHealth _health;

    /// <summary>
    /// 체력바 아래에 뭔가를 달아야 할 때 쓰는 부모(= 켜고 끌 패널 자체).
    /// 여기 붙은 것은 체력바가 숨을 때 같이 숨는다. <see cref="BossCounterPipsUI"/> 가 쓴다.
    /// </summary>
    public RectTransform PipAnchor => root != null ? root.transform as RectTransform : transform as RectTransform;

    private void Awake()
    {
        Instance = this;
        if (root != null) root.SetActive(false);
    }

    private void OnDestroy()
    {
        Unbind();
        if (Instance == this) Instance = null;
    }

    /// <summary>엘리트·보스를 상단 체력바에 건다. 이름은 데이터의 표시 이름, 없으면 오브젝트 이름.
    /// CharacterHealth 는 자식 CharacterStatStuff 에 붙어 있고 스폰 직후엔 아직 Setup 전일 수 있다.</summary>
    public static void ShowFor(GameObject target, EnemyMinionDataSO data)
    {
        if (Instance == null || target == null) return;
        var stat = target.TryGetComponent(out CharacterStat own) ? own : target.GetComponentInChildren<CharacterStat>(true);
        if (stat == null) return;
        if (stat.Health == null) stat.Setup();
        if (stat.Health == null) return;
        Instance.Show(stat.Health, data != null && !string.IsNullOrEmpty(data.minionName) ? data.minionName : target.name);
    }

    public void Show(CharacterHealth health, string bossName)
    {
        Unbind();
        _health = health;
        if (_health == null) return;

        _health.UpdateHPBar += Refresh;
        _health.OnDeath     += Hide;

        if (nameText != null) nameText.text = bossName;
        UIOpenMotion.SetVisible(root, true);

        Refresh();
    }

    public void Hide()
    {
        Unbind();
        UIOpenMotion.SetVisible(root, false);
    }

    private void Unbind()
    {
        if (_health == null) return;
        _health.UpdateHPBar -= Refresh;
        _health.OnDeath     -= Hide;
        _health = null;
    }

    private void Refresh()
    {
        if (_health == null || fillImage == null) return;

        float max   = _health.MaxHP;
        float ratio = max > 0f ? Mathf.Clamp01(_health.CurHP / max) : 0f;

        fillImage.fillAmount = ratio;
        if (hpText != null)
            hpText.text = $"{Mathf.CeilToInt(Mathf.Max(_health.CurHP, 0f))} / {Mathf.CeilToInt(max)}";
    }
}