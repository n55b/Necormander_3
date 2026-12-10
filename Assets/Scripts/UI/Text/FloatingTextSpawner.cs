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
    [Tooltip("상태이상/데미지 텍스트 색을 모아둔 팔레트(StatusEffectPalette). 비워두면 Resources의 공용 팔레트(StatusEffectPalette.Shared)를 씁니다.")]
    [SerializeField] private StatusEffectPalette colorConfig;

    private CharacterHealth subscribedHealth;
    private CharacterStatus subscribedStatus;

    public void Initialize(CharacterStat characterStat)
    {
        stats = characterStat;
        // 칸이 빈 프리팹도 공용 팔레트 하나로 색을 정한다. 코드에 색 표를 따로 두면 팔레트와 어긋난다.
        if (colorConfig == null) colorConfig = StatusEffectPalette.Shared;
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

        string text = kind switch { DamagePopupKind.Miss => "MISS", DamagePopupKind.Block => "막음", _ => damage.ToString() };
        Color color = colorConfig != null ? colorConfig.GetDamageColor(dmgType) : Color.white;

        // 보호막·회피는 속성 색 대신 자기 색이다.
        if (kind == DamagePopupKind.Shield || kind == DamagePopupKind.Block) color = colorConfig != null ? colorConfig.shieldColor : Color.grey;
        else if (kind == DamagePopupKind.Miss) color = colorConfig != null ? colorConfig.missColor : Color.gray;

        var manager = FloatingTextManager.Instance;
        if (manager == null) return;
        // 스타일 id 는 CombatText.asset(CombatTextLibrary)의 항목 이름이다. 막타·치명타는 Hit·Combo 위에 얹는 표시라 종류보다 뒤에 본다.
        string style = kind switch
        {
            DamagePopupKind.Miss => "Miss",
            DamagePopupKind.Shield or DamagePopupKind.Block => "Shield",
            _ when subscribedHealth != null && subscribedHealth.CurHP <= 0 && damage > 0 => "Finisher",
            _ when isCritical => "Critical",
            DamagePopupKind.Combo => "Combo",
            _ => "Hit"
        };
        manager.ShowDamage(text, color, DamagePoint, isCritical, style);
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
