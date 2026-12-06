using UnityEngine;
using UnityEngine.UI;

public class FloatingTextSpawner : MonoBehaviour
{

    private CharacterStatus status;
    private CharacterStat stats;

    [SerializeField] private Transform vec_float;
    /// <summary>머리 위 텍스트 지점. 알림 텍스트가 같은 대상을 써야 회복·상태이상 텍스트와 함께 줄이 쌓인다.</summary>
    public Transform FloatPoint => vec_float != null ? vec_float : transform;

    private SpriteRenderer body;
    /// <summary>
    /// 피해 숫자가 시작하는 지점. 피해 숫자 설정(CombatTextLibrary.fallFromCenter)이 켜져 있으면 몸 그림의 중심, 아니면 머리 위 지점.
    /// 그림이 없으면 이 오브젝트 위치를 쓴다.
    /// </summary>
    public Vector3 DamagePoint
    {
        get
        {
            var manager = FloatingTextManager.Instance;
            if (manager == null || !manager.DamageFallsFromCenter) return FloatPoint.position;
            if (body == null) body = GetComponentInParent<SpriteRenderer>();
            if (body == null) body = GetComponentInChildren<SpriteRenderer>();
            if (body == null || body.sprite == null) return transform.position;
            var center = body.bounds.center;
            center.z = transform.position.z;
            return center;
        }
    }


    [Header("색상 설정 (공용)")]
    [Tooltip("상태이상/데미지 텍스트 색을 모아둔 팔레트(StatusEffectPalette). 데미지 숫자는 비워두면 코드 내장 기본값으로 폴백하지만, 상태이상 텍스트는 비우면 아예 뜨지 않습니다.")]
    [SerializeField] private StatusEffectPalette colorConfig;

    private CharacterHealth subscribedHealth;
    private CharacterStatus subscribedStatus;

    public void Initialize(CharacterStat characterStat)
    {
        stats = characterStat;
        status = stats != null ? stats.GetComponent<CharacterStatus>() : null;
        if (isActiveAndEnabled) BindSources(stats != null ? stats.Health : null, status);
    }

    private void OnEnable() => BindSources(stats != null ? stats.Health : null, status);
    private void OnDisable() => BindSources(null, null);

    private void BindSources(CharacterHealth health, CharacterStatus nextStatus)
    {
        if (!ReferenceEquals(subscribedHealth, health))
        {
            if (subscribedHealth != null)
            {
                subscribedHealth.TakeDamageEvent -= ShowDamageText;
                subscribedHealth.TakeHealEvent -= ShowHealText;
            }
            subscribedHealth = health;
            if (health != null)
            {
                health.TakeDamageEvent += ShowDamageText;
                health.TakeHealEvent += ShowHealText;
            }
        }
        if (ReferenceEquals(subscribedStatus, nextStatus)) return;
        if (subscribedStatus != null) subscribedStatus.OnDebuffPopped -= ShowStatusText;
        subscribedStatus = nextStatus;
        if (nextStatus != null) nextStatus.OnDebuffPopped += ShowStatusText;
    }

    private void ShowDamageText(int damage, DamageType dmgType, DamagePopupKind kind, bool isCritical)
    {
        if (FloatingTextManager.Instance != null && !FloatingTextManager.Instance.ShowDamageNumbers) return; // 데미지 텍스트 켜기/끄기 스위치

        string text = kind == DamagePopupKind.Miss ? "MISS" : damage.ToString();
        Color color;

        if (this.transform.gameObject.layer == Layers.Army)
            color = colorConfig != null ? colorConfig.allyHitColor : Color.red;
        else
            color = colorConfig != null ? colorConfig.GetDamageColor(dmgType) : GetDefaultDamageColor(dmgType);

        // 보호막·회피는 속성 색 대신 자기 색이다.
        if (kind == DamagePopupKind.Shield) color = colorConfig != null ? colorConfig.shieldColor : Color.grey;
        else if (kind == DamagePopupKind.Miss) color = colorConfig != null ? colorConfig.missColor : Color.gray;

        var manager = FloatingTextManager.Instance;
        if (manager == null) return;
        // 스타일 id 는 CombatText.asset(CombatTextLibrary)의 항목 이름이다. 막타·치명타는 Hit·Combo 위에 얹는 표시라 종류보다 뒤에 본다.
        string style = kind switch
        {
            DamagePopupKind.Miss => "Miss",
            DamagePopupKind.Shield => "Shield",
            _ when subscribedHealth != null && subscribedHealth.CurHP <= 0 && damage > 0 => "Finisher",
            _ when isCritical => "Critical",
            DamagePopupKind.Combo => "Combo",
            _ => "Hit"
        };
        manager.ShowDamage(text, color, DamagePoint, isCritical, style);
    }

    /// <summary>
    /// colorConfig가 할당되지 않았을 때 사용할 기본 색상 (기존 하드코딩 값과 동일)
    /// </summary>
    private Color GetDefaultDamageColor(DamageType dmgType)
    {
        switch (dmgType)
        {
            case DamageType.Physical: return Color.white;
            case DamageType.Magic: return new Color(0.6f, 0.4f, 1f);
            case DamageType.Fixed: return Color.cyan;
            case DamageType.Freeze: return new Color(0.4f, 0.85f, 1f);
            case DamageType.Poison: return Color.green;
            case DamageType.BloodPop: return Color.yellow;
            case DamageType.Bleed: return Color.red;
            default: return Color.white;
        }
    }

    private void ShowHealText(float amount)
    {
        if (amount <= 0.001f) return;
        string text = $"+{amount:F1}"; // 소수점 첫째자리까지 힐량 표시
        Color color = colorConfig != null ? colorConfig.healColor : Color.green;

        // 알림 텍스트 경로: 보상·상태이상 텍스트와 함께 줄을 쌓아 겹치지 않게 한다.
        FloatingTextManager.ShowNotice(text, color, FloatPoint, preset: "Heal");
    }

    private void ShowStatusText(StatusVisual visual)
    {
        if (FloatingTextManager.Instance == null) return;

        // 팔레트가 없으면 조용히 넘긴다. 여기에 색을 다시 하드코딩해두면 팔레트를 안 꽂은
        // 프리팹이 '그럭저럭 동작'해버려서 배선 누락을 아무도 눈치채지 못한다.
        if (colorConfig == null)
        {
            Debug.LogWarning($"{gameObject.name}: StatusEffectPalette 이 비어 있어 상태이상 텍스트를 띄우지 못했습니다.");
            return;
        }

        // 라벨이 비어 있으면 '이 상태는 텍스트를 안 띄운다'는 뜻이다(예: 경직).
        string label = colorConfig.GetLabel(visual);
        if (string.IsNullOrEmpty(label)) return;

        // 알림 텍스트 경로: 보상·회복 텍스트와 함께 줄을 쌓아 겹치지 않게 한다.
        FloatingTextManager.Instance.Show(label, colorConfig.GetTextColor(visual), FloatPoint, colorConfig.GetPopScale(visual));
    }
}
