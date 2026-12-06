using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

/// <summary>
/// 모든 형태(원형, 사각형 등)의 장판/히트박스 프리팹에 공용으로 붙일 수 있는 스크립트입니다.
/// Trigger Collider2D를 이용해 들어온 적에게 데미지를 줍니다.
/// </summary>
public class BaseHitBox : MonoBehaviour
{
    // 아군/적 히트박스 색·투명도 팔레트. 전용 에셋을 Resources.Load 로 한 번 읽어 캐시한다
    // (DamageTextColorConfigSO 와 같은 '공용 색 config' 패턴 — GameManager 커플링 없음).
    // 에셋은 이름이 'Resources' 인 폴더 아래면 아무데나 OK(중첩 가능 — 예: Assets/Resources/HitBoxColorConfig.asset).
    // Unity 는 프로젝트 내 모든 'Resources' 폴더를 하나로 합쳐 보므로 스프라이트용 Assets/Resources 와 안 섞여도 된다.
    // 못 찾으면 하드코딩 색으로 폴백한다.
    private static HitBoxColorConfigSO _colorConfig;
    private static bool _colorConfigLoaded;
    // 못 찾은 결과(null)도 기억하므로 도메인 리로드를 끈 플레이 진입에서 다시 읽게 비운다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetColorConfig() { _colorConfig = null; _colorConfigLoaded = false; }
    private static HitBoxColorConfigSO ColorConfig
    {
        get
        {
            if (!_colorConfigLoaded)
            {
                _colorConfig = Resources.Load<HitBoxColorConfigSO>("HitBoxColorConfig");
                _colorConfigLoaded = true;
                if (_colorConfig == null)
                    Debug.LogWarning("<color=orange>[BaseHitBox]</color> Resources 에서 'HitBoxColorConfig' 를 못 찾았습니다 — 하드코딩 색(아군 파랑/적 빨강)으로 폴백합니다. " +
                                     "에셋을 이름이 'Resources' 인 폴더 아래(예: Assets/Resources/)에 이름 'HitBoxColorConfig' 로 두세요.");
            }
            return _colorConfig;
        }
    }
    [Header("설정")]
    [Tooltip("장판이 유지되는 시간 (0이면 무한유지)")]
    public float duration = 0.5f; 
    public bool destroyOnFinish = true; 
    
    [Tooltip("지속 데미지 여부 (체크 시 주기적으로 데미지, 해제 시 1회 타격)")]
    public bool isContinuousDamage = false;
    public float damageTickRate = 0.5f;

    private enum PreviewShape { Sprite, Rectangle, Ellipse }
    [Header("외형: 선택 사항")]
    [SerializeField] private PreviewShape previewShape;

    [Tooltip("장판이 찰 때 크기가 점점 커질 내부 이미지(Transform)")]
    public Transform fillingTransform;
    [Tooltip("가득 찼을 때의 최대 로컬 스케일")]
    public Vector3 maxFillScale = Vector3.one;

    private SpriteRenderer[] previewRenderers;
    private bool threatWindup;

    private void Awake()
    {
        if (previewShape == PreviewShape.Sprite) return;

        var shape = previewShape == PreviewShape.Ellipse ? PixelVectorShape.Kind.Ellipse : PixelVectorShape.Kind.Rectangle;
        int effectsLayer = WorldDepthOrder.GroundEffectsLayerId;
        if (GetComponentInParent<SortingGroup>() != null)
        {
            if (!TryGetComponent<SortingGroup>(out var groundGroup)) groundGroup = gameObject.AddComponent<SortingGroup>();
            groundGroup.sortAtRoot = true;
            groundGroup.sortingLayerID = effectsLayer;
        }
        previewRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        foreach (var renderer in previewRenderers)
        {
            renderer.sortingLayerID = effectsLayer;
            bool isFill = fillingTransform != null && renderer.transform.IsChildOf(fillingTransform);
            var stroke = isFill ? PixelVectorShape.Stroke.None : PixelVectorShape.Stroke.Highlight;
            if (renderer.maskInteraction == SpriteMaskInteraction.VisibleOutsideMask)
                stroke = PixelVectorShape.Stroke.Boundary;
            PixelVectorShape.Apply(renderer, shape, stroke);
            if (PixelVectorShape.IsApplied(renderer)) renderer.maskInteraction = SpriteMaskInteraction.None;
        }

        foreach (var mask in GetComponentsInChildren<SpriteMask>(true)) mask.enabled = false;
        // The execution lane used two extra world-width lines on top of the vector boundary.
        if (TryGetComponent<AmbientOutlinePulse>(out var pulse) && pulse.CatalogCue == ExistingFeedbackCue.ExecutionLane)
        {
            pulse.enabled = false;
            foreach (var line in GetComponentsInChildren<LineRenderer>(true)) line.enabled = false;
        }
    }

    [Header("타격 효과")]
    [Tooltip("적중 시 생성할 타격 이펙트 프리팹 (HitEffect)")]
    public GameObject hitEffectPrefab;
    [Tooltip("적중 시 함께 생성할 파티클 이펙트 프리팹 (예: MeleeHitSparkEffect)")]
    public GameObject hitParticlePrefab;
    [Tooltip("빙결(Freeze) 상태인 대상을 때렸을 때 타격 이펙트에 입힐 색상")]
    public Color frozenHitEffectColor = Color.blue;


    [HideInInspector] public float hitEffectAngle = 0f; // 히트 이펙트 전용 실제(월드) 방향 각도. 부모(공격자) 미러링 보정과는 무관하게 실제 타격 방향을 그대로 담습니다.

    public enum FillStyle { [UnityEngine.InspectorName("균일")] Uniform, [UnityEngine.InspectorName("가로")] Horizontal }
    [Tooltip("장판 차오르는 방식 (Uniform: 점방사형, Horizontal: 로딩바형)")]
    public FillStyle fillStyle = FillStyle.Uniform;

    private DamageInfo _damageInfo;
    // 마리오네트: 모션/펄스는 유지하고 확정된 적중의 추가 피해만 시간차를 둔다.
    public int HitsPerContact { get; set; } = 1;
    public float ContactHitInterval { get; set; }
    private static bool ApplyContact(IDamageable target, DamageInfo info)
    {
        if (target is CharacterHealth health) return health.ApplyDamage(info);
        target.TakeDamage(info);
        return true;
    }

    private bool DealContactDamage(IDamageable target)
    {
        if (target.IsDead) return false;
        bool showEffect = ApplyContact(target, _damageInfo);
        int remaining = Mathf.Max(1, HitsPerContact) - 1;
        if (remaining == 0 || target.IsDead) return showEffect;
        if (ContactHitInterval > 0f && target is MonoBehaviour receiver && receiver.isActiveAndEnabled)
        {
            // 히트박스 수명이 끝나거나 공격을 취소해도 이미 적중한 추가타는 누락하지 않는다.
            // 대상이 사라지거나 비활성화되면 대상의 코루틴과 함께 취소된다.
            receiver.StartCoroutine(RepeatContactDamage(receiver, target, _damageInfo, remaining,
                ContactHitInterval, hitEffectPrefab, hitParticlePrefab, hitEffectAngle, frozenHitEffectColor));
            return showEffect;
        }
        for (int i = 0; i < remaining && !target.IsDead; i++)
        {
            var info = _damageInfo;
            info.feedbackHitIndex = i + 1;
            showEffect |= ApplyContact(target, info);
        }
        return showEffect;
    }

    private static System.Collections.IEnumerator RepeatContactDamage(MonoBehaviour receiver, IDamageable target,
        DamageInfo info, int remaining, float interval, GameObject effectPrefab, GameObject particlePrefab,
        float angle, Color frozenColor)
    {
        for (int i = 0; i < remaining; i++)
        {
            yield return new WaitForSeconds(interval);
            if (receiver == null || !receiver.isActiveAndEnabled || target.IsDead) yield break;
            bool frozen = IsTargetFrozen(receiver, target);
            info.feedbackHitIndex = i + 1;
            Vector3 impactPosition = ImpactPosition(receiver, effectPrefab);
            Transform impactTarget = receiver.transform;
            bool showEffect = ApplyContact(target, info);
            if (showEffect)
                SpawnHitEffect(impactPosition, frozen, effectPrefab, particlePrefab, angle, frozenColor, impactTarget);
        }
    }
    private LayerMask _targetLayer;
    private bool _isInitialized = false;
    private float _elapsed;
    // 대상별 '지금까지 때린 횟수'. 공용 타이머를 쓰면 첫 번째 적이 틱을 독점한다.
    // 다음 '시각'이 아니라 '횟수'를 들고 있는 게 핵심 — 아래 OnTriggerStay2D 주석 참조.
    private readonly Dictionary<IDamageable, int> _tickCount = new Dictionary<IDamageable, int>();

    // 1회 타격 시 중복 타격 방지
    private HashSet<IDamageable> _hitTargets = new HashSet<IDamageable>();
    private System.Action<CharacterHealth> _onHitEnemy;
    /// <summary>
    /// 판정이 켜지는 순간 한 번 낼 연출 효과음(시전음). 상자를 만든 패턴이 Init 전에 넣는다(직렬화하지 않는다).
    /// 예전엔 활성화마다 공격자 브레인이 마법사 패턴인지 봤다(X16-6b). FeedbackCue 에 '없음' 값이 없어 nullable 이다.
    /// </summary>
    internal FeedbackCue? ActivateCue;

    // 이벤트 펄스로만 타격하는 모드(넉백 없는 다단히트용). true 면 OnTriggerStay2D 자동타격을 끄고,
    // PulseDamageOverlapping() 호출 때마다 겹친 대상을 1회씩 때린다 — OnTriggerStay 재호출(대상이 안 움직여
    // 리지드바디가 잠들면 안 옴)에 의존하지 않아, 넉백 없는 스킬도 다단히트가 온전히 들어간다.
    private bool _manualHitOnly;
    private AttackGraze graze;
    private readonly List<Collider2D> _overlapScratch = new List<Collider2D>();
    private readonly HashSet<IDamageable> _pulseTargets = new HashSet<IDamageable>();
    private readonly List<(Collider2D collider, IDamageable target)> pulseContacts = new();
    private readonly List<Vector2> pulseImpacts = new();
    private int triggerFeedbackFrame = -1;
    private float triggerSpacing;

    /// <summary>이벤트 펄스 전용 타격 모드 on/off. 이벤트당 다단히트(useEvent) 경로에서 켠다.</summary>
    public void SetManualHitOnly(bool value) => _manualHitOnly = value;

    // ── 바깥에서 '이 히트박스가 뭘 때리려는지' 읽기 위한 창구 ──────────────
    // 우클릭 카운터/가드가 쓴다: 판정 영역에 들어온 적 히트박스를, 그게 나를 때리기 '전에' 되받아치려면
    // 실려 있는 피해량과 공격자를 알아야 한다. 읽기 전용이라 판정 경로에는 영향이 없다.

    /// <summary>이 히트박스가 실어 나르는 피해 정보.</summary>
    public DamageInfo Info => _damageInfo;

    /// <summary>선딜이 끝나 실제로 때릴 수 있는 상태인가. 윈드업(콜라이더 꺼짐) 중이면 false.</summary>
    public bool IsLive => _isInitialized && TryGetComponent<Collider2D>(out var c) && c.enabled;

    /// <summary>대상 레이어에 이 레이어가 포함되는가.</summary>
    public bool Targets(int layer) => (_targetLayer.value & (1 << layer)) != 0;

    /// <summary>
    /// 이미 누군가를 때렸는가. 히트박스는 타격 후에도 duration 이 끝날 때까지 콜라이더를 켠 채로
    /// 남아 있어서, 이걸 안 보면 '맞고 지나간 잔해'를 아직 살아있는 공격으로 착각한다
    /// (우클릭 카운터가 맞은 뒤에 눌러도 성공해버렸다).
    /// </summary>
    public bool HasHitAnyone => _hitTargets.Count > 0 || _tickCount.Count > 0;

    /// <summary>
    /// '이미 때린 대상' 기록을 지운다. 다음 물리 스텝에 범위 안 대상들을 다시 한 번 때린다.
    ///
    /// 애니메이션의 OnHitEvent 하나 = 타격 하나로 쓰기 위한 것. 적 공격 클립이 2타면 OnHitEvent 를
    /// 2번 박는 것과 같은 방식이라(BaseEntity 의 [애니메이션 작업자 가이드라인] 참조), 타격 시점이
    /// 그림에 직접 박혀 있어서 시간 배분을 따로 계산할 필요가 없다.
    /// </summary>
    public void ResetHitTargets() => _hitTargets.Clear();

    /// <summary>
    /// 지금 이 히트박스와 겹친 대상들을 즉시 1회씩 때린다(이 호출 = 1타).
    /// OnTriggerStay2D 의 매 프레임 재호출에 기대지 않는 '확정 타격'이라, 대상이 안 움직여
    /// 리지드바디가 잠들어도(넉백 없는 다단히트 등) 타격이 씹히지 않는다. 이벤트당 다단히트가 이걸 쓴다.
    /// </summary>
    public void PulseDamageOverlapping()
    {
        if (!_isInitialized) return;
        var col = GetComponent<Collider2D>();
        if (col == null || !col.enabled) return;

        ContactFilter2D filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(_targetLayer);
        _overlapScratch.Clear();
        col.Overlap(filter, _overlapScratch);
        _pulseTargets.Clear();
        pulseContacts.Clear();
        pulseImpacts.Clear();
        _damageInfo.impactPulse++;

        foreach (var hit in _overlapScratch)
        {
            if (hit == null) continue;
            var damageable = hit.TryGetComponent(out IDamageable own) ? own
                : hit.GetComponentInParent<IDamageable>()
                ?? hit.GetComponentInChildren<IDamageable>();
            if (damageable == null || damageable.IsDead || !_pulseTargets.Add(damageable)) continue;
            pulseContacts.Add((hit, damageable));
        }
        _damageInfo.pulseTargetCount = pulseContacts.Count;
        float spacing = PixelViewport.WorldUnitsPerPixel * 24f;
        foreach (var (hit, damageable) in pulseContacts)
        {
            if (hit == null || damageable.IsDead) continue;
            bool wasFrozen = IsTargetFrozen(hit, damageable); // 빙결은 피격 즉시 풀리므로 때리기 전에 읽는다
            Vector3 impactPosition = ImpactPosition(hit, hitEffectPrefab);
            Transform impactTarget = hit.transform;
            // onHitEnemy(끌어당김·밀치기·현현 추가 상태이상)는 실제로 맞았을 때만 — 무적·회피·사망을 뚫으면 안 된다.
            bool landed = DealContactDamage(damageable);
            if (landed && (pulseContacts.Count <= 12 || ReservePulseImpact(impactPosition, spacing)))
                SpawnHitEffect(impactPosition, wasFrozen, impactTarget);
            if (landed && damageable is CharacterHealth ch) _onHitEnemy?.Invoke(ch);
        }
        _damageInfo.pulseTargetCount = 0;
        pulseContacts.Clear();
        _pulseTargets.Clear();
        _overlapScratch.Clear();
    }

    private bool ReservePulseImpact(Vector2 position, float spacing)
    {
        // Nearby bodies already flash and emit individual sparks. Share only the large overlay.
        foreach (var previous in pulseImpacts)
            if ((previous - position).sqrMagnitude < spacing * spacing) return false;
        pulseImpacts.Add(position);
        return true;
    }

    public void Init(DamageInfo damageInfo, LayerMask targetLayer, float overrideDuration = -1f, float startDelay = 0f, bool isAlly = false, System.Action<CharacterHealth> onHitEnemy = null)
    {
        _onHitEnemy = onHitEnemy;
        // 지속 장판은 가드 영역 스캔과 직접 피격 양쪽에서 제외한다.
        damageInfo.bypassGuard |= isContinuousDamage;
        _damageInfo = damageInfo;
        _targetLayer = targetLayer;
        
        if (overrideDuration > 0)
            duration = overrideDuration;

        // [아군/적 히트박스 색·투명도] 외곽선+채움 스프라이트를 팔레트 색으로 물들인다(알파=투명도).
        ApplyTeamColor(isAlly);
        threatWindup = !isAlly && startDelay > 0 && previewRenderers != null;
        if (previewRenderers != null && !threatWindup)
            foreach (var renderer in previewRenderers) PixelVectorShape.SetThreatCue(renderer, Vector4.zero);
        SetThreatProgress(0, startDelay);

        // 선딜레이가 끝날 때까지 콜라이더 비활성화
        var col = GetComponent<Collider2D>();
        if (col != null && startDelay > 0f)
        {
            col.enabled = false;
        }

        if (fillingTransform != null)
        {
            fillingTransform.localScale = Vector3.zero; // 시각적 크기 0으로 초기화
        }

        if (startDelay > 0f)
        {
            StartCoroutine(DelayRoutine(startDelay, col));
        }
        else
        {
            if (fillingTransform != null) fillingTransform.localScale = maxFillScale;
            ActivateHitBox();
        }

        if (destroyOnFinish && duration > 0)
        {
            // startDelay가 있으므로 파괴 시간도 늦춰야 함
            Destroy(gameObject, duration + startDelay);
        }
    }

    /// <summary>
    /// 아군/적에 따라 히트박스의 외곽선·채움 스프라이트를 팔레트 색으로 물들인다. 색의 알파가 곧 투명도다.
    /// 채움 = fillingTransform 밑 스프라이트, 나머지 = 외곽선으로 취급한다(마스크는 SpriteRenderer 가 아니라 안 건드림).
    ///
    /// Init 이 이걸 부르지만, 텔레그래프(윈드업)가 Init 보다 '먼저' 뜨는 히트박스(미니언 스킬/마무리는 Init 을
    /// OnHit 판정창에서 늦게 호출한다)는 스폰 직후 이 메서드를 직접 불러야 윈드업부터 팀 색이 나온다 — 그래서 public.
    /// 설정 에셋(Resources/HitBoxColorConfig)이 없으면 하드코딩 파랑/빨강으로 폴백한다(그때도 외곽선+채움 둘 다).
    /// </summary>
    public void ApplyTeamColor(bool isAlly)
    {
        var cfg = ColorConfig;
        Color fill, outline;
        if (cfg != null)
        {
            fill    = isAlly ? cfg.allyFill    : cfg.enemyFill;
            outline = isAlly ? cfg.allyOutline : cfg.enemyOutline;
        }
        else
        {
            // 폴백(설정 에셋 없음): 하드코딩 파랑/빨강. 외곽선 불투명 + 채움 반투명.
            outline = isAlly ? new Color(0.2f, 0.6f, 1f, 1f)    : new Color(1f, 0.2f, 0.2f, 1f);
            fill    = isAlly ? new Color(0.2f, 0.6f, 1f, 0.35f) : new Color(1f, 0.2f, 0.2f, 0.35f);
        }

        foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sr == null) continue;
            bool isFill = fillingTransform != null &&
                          (sr.transform == fillingTransform || sr.transform.IsChildOf(fillingTransform));
            Color c = isFill ? fill : outline;
            // 적 히트박스는 '투명도(알파)'를 프리팹 값 그대로 두고 색조(RGB)만 바꾼다. 조준선 텔레그래프처럼
            // 의도적으로 거의 투명한 '전체 배경' 스프라이트를 불투명하게 덮어, 차오름 연출을 가려버리는 회귀 방지.
            // 아군 히트박스는 설정한 투명도를 그대로 반영한다(요청 기능 — 외곽선/채움/전체 투명도 제어).
            if (!isAlly) c.a = sr.color.a;
            sr.color = c;
        }

        // 아군(소환수) 범위 표시는 디버그 스위치를 따른다 (Tools > 기획 > 플레이테스트 > 소환수 공격 범위 표시). 판정은 영향 없음.
        if (isAlly) AllyRangeDisplay.Register(this);
    }

    private void OnDestroy() => AllyRangeDisplay.Unregister(this);

    private void SetThreatProgress(float progress, float delay)
    {
        if (!threatWindup) return;
        var cue = PixelVectorShape.ThreatCue(progress, delay);
        foreach (var renderer in previewRenderers) PixelVectorShape.SetThreatCue(renderer, cue);
    }

    private System.Collections.IEnumerator DelayRoutine(float delay, Collider2D col)
    {
        float timer = 0f;
        while (timer < delay)
        {
            timer += Time.deltaTime;
            float progress = Mathf.Clamp01(timer / delay);
            SetThreatProgress(progress, delay);
            
            if (fillingTransform != null)
            {
                if (fillStyle == FillStyle.Horizontal)
                {
                    // 두께(Y,Z)는 처음부터 최대로 유지하고 가로(X)만 0에서 최대로 커지는 로딩바 방식
                    Vector3 startScale = new Vector3(0f, maxFillScale.y, maxFillScale.z);
                    fillingTransform.localScale = Vector3.Lerp(startScale, maxFillScale, progress);
                }
                else
                {
                    // 점 하나에서부터 상하좌우로 둥글게 커지는 방식
                    fillingTransform.localScale = Vector3.Lerp(Vector3.zero, maxFillScale, progress);
                }
            }
            
            yield return null;
        }

        ForceActivate();
    }

    /// <summary>
    /// 외부에서 강제로 선딜레이를 끝내고 즉시 데미지 판정을 시작할 때 호출합니다. (애니메이션 이벤트 연동용)
    /// </summary>
    public void ForceActivate()
    {
        if (_isInitialized) return; // 이미 활성화되었다면 무시

        SetThreatProgress(1, 0);
        StopAllCoroutines(); // 진행 중이던 DelayRoutine 취소

        if (fillingTransform != null) fillingTransform.localScale = maxFillScale;
        
        var col = GetComponent<Collider2D>();
        if (col != null) col.enabled = true;
        
        ActivateHitBox();

        // 애니메이션 타격 프레임에 강제 발동된 시점으로부터 duration만큼 유지 후 삭제
        if (destroyOnFinish && duration > 0)
        {
            Destroy(gameObject, duration);
        }
    }

    private void ActivateHitBox()
    {
        if (!_isInitialized && ActivateCue.HasValue)
        {
            PolishFeedback.PlaySound(ActivateCue.Value, transform.position);
            ActivateCue = null; // 한 상자에 한 번
        }
        if (!_isInitialized) graze.Arm(GetComponent<Collider2D>(), _targetLayer, _damageInfo.amount);
        _isInitialized = true;
        _elapsed = 0f;
        _tickCount.Clear(); // 대상별 타격 횟수 초기화 (첫 접촉 시 즉시 1타)
    }

    private void Update()
    {
        if (!_isInitialized) return;

        if (!_manualHitOnly) graze.Sample();
        if (isContinuousDamage)
        {
            _elapsed += Time.deltaTime;
        }
    }

    private void OnTriggerStay2D(Collider2D col)
    {
        if (!_isInitialized) return;
        if (col.gameObject.layer == Layers.Player) graze.Cancel();
        if (_manualHitOnly) return; // 이벤트 펄스 전용 모드 — 자동타격 안 함(PulseDamageOverlapping 로만 때린다)

        // 타겟 레이어 검사. 폭탄 항아리는 어느 편의 공격이든 맞는다. 대상 마스크 0은 시각 전용 예고라 항아리도 때리지 않는다.
        if (((1 << col.gameObject.layer) & _targetLayer) == 0 && (_targetLayer.value == 0 || !TrapBombBarrel.IsPot(col))) return;

        var damageable = col.GetComponent<IDamageable>();
        if (damageable == null) damageable = col.GetComponentInParent<IDamageable>();
        if (damageable == null) damageable = col.GetComponentInChildren<IDamageable>();

        if (damageable != null && !damageable.IsDead)
        {
            if (isContinuousDamage)
            {
                // 지속 데미지 (장판). 틱은 '대상별'로 센다 —
                // 예전엔 공용 타이머를 첫 번째 적이 리셋해버려서, N타짜리 장판이 범위 안 적들에게
                // N타를 '나눠주는' 꼴이었다 (적 3명이면 각자 ~N/3타). 소환수 액티브가 "범위 내의
                // 적에게 5번의 피해"를 표방하므로 각 적이 온전히 N타를 받아야 한다.
                // 마감 시각을 '관측된 _elapsed + tickRate' 로 재예약하면 매 틱의 초과분이
                // 다음 마감에 누적돼, 5타짜리는 마지막 1타가 히트박스 수명 밖으로 밀려난다
                // (60fps 에서 드리프트 0.083s vs 여유 0.100s — 프레임이 한 번만 튀어도 4타).
                // 그래서 절대 격자로 센다: n 번째 타격은 항상 n * tickRate 지점.
                _tickCount.TryGetValue(damageable, out int n);   // 없으면 0 -> _elapsed >= 0 -> 즉시 1타
                if (_elapsed >= n * damageTickRate)
                {
                    bool wasFrozen = IsTargetFrozen(col, damageable); // 빙결은 피격 즉시 풀리므로 때리기 전에 읽는다
                    Vector3 impactPosition = ImpactPosition(col, hitEffectPrefab);
                    Transform impactTarget = col.transform;
                    _damageInfo.impactPulse = n;
                    PrepareTriggerFeedback();
                    bool landed = DealContactDamage(damageable);
                    if (landed && ShowTriggerImpact(impactPosition))
                        SpawnHitEffect(impactPosition, wasFrozen, impactTarget);
                    _tickCount[damageable] = n + 1;

                    if (landed && damageable is CharacterHealth ch) _onHitEnemy?.Invoke(ch); // 맞았을 때만(펄스와 같은 규칙)
                }
            }
            else
            {
                // 단발성 히트박스 (1번만 타격)
                if (!_hitTargets.Contains(damageable))
                {
                    _hitTargets.Add(damageable);
                    bool wasFrozen = IsTargetFrozen(col, damageable); // 빙결은 피격 즉시 풀리므로 때리기 전에 읽는다
                    Vector3 impactPosition = ImpactPosition(col, hitEffectPrefab);
                    Transform impactTarget = col.transform;
                    PrepareTriggerFeedback();
                    bool landed = DealContactDamage(damageable);
                    if (landed && ShowTriggerImpact(impactPosition))
                        SpawnHitEffect(impactPosition, wasFrozen, impactTarget);

                    if (landed && damageable is CharacterHealth ch) _onHitEnemy?.Invoke(ch); // 맞았을 때만(펄스와 같은 규칙)
                }
            }
        }
    }

    private void PrepareTriggerFeedback()
    {
        if (triggerFeedbackFrame == Time.frameCount) return;
        triggerFeedbackFrame = Time.frameCount;
        _damageInfo.pulseTargetCount = 0;
        pulseImpacts.Clear();
        if ((_targetLayer.value & Layers.EnemyMask) == 0 || CharacterStatus.ActiveEnemies.Count <= 12) return;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(_targetLayer);
        GetComponent<Collider2D>().Overlap(filter, _overlapScratch);
        _damageInfo.pulseTargetCount = _overlapScratch.Count;
        triggerSpacing = PixelViewport.WorldUnitsPerPixel * 24f;
        _overlapScratch.Clear();
    }

    private bool ShowTriggerImpact(Vector2 position)
        => _damageInfo.pulseTargetCount <= 12 || ReservePulseImpact(position, triggerSpacing);



    /// <summary>
    /// 적중 위치에 타격 이펙트(HitEffect)를 생성합니다.
    /// </summary>
    private void SpawnHitEffect(Vector3 position, bool frozenTarget, Transform target)
        => SpawnHitEffect(position, frozenTarget, hitEffectPrefab, hitParticlePrefab, hitEffectAngle, frozenHitEffectColor, target);

    private static Vector3 ImpactPosition(Component target, GameObject effectPrefab)
    {
        // 반드시 피해 처리 전에 저장한다. 막타는 Die()에서 충돌체를 꺼 bounds를 비운다.
        if (effectPrefab != null && effectPrefab.TryGetComponent<ImpactFeedback>(out _))
        {
            var col = target as Collider2D;
            if (col == null && !target.TryGetComponent(out col)) col = target.GetComponentInParent<Collider2D>();
            if (col != null && col.enabled && col.gameObject.activeInHierarchy) return col.bounds.center;
        }
        return target.transform.position;
    }

    private static void SpawnHitEffect(Vector3 position, bool frozenTarget, GameObject hitEffectPrefab,
        GameObject hitParticlePrefab, float hitEffectAngle, Color frozenHitEffectColor, Transform target)
    {
        if (hitEffectPrefab != null)
        {
            Quaternion rotation = Quaternion.Euler(0f, 0f, hitEffectAngle);
            var impactPrefab = hitEffectPrefab.GetComponent<ImpactFeedback>();
            var impact = impactPrefab != null ? ImpactFeedback.Spawn(impactPrefab, position, rotation) : null;
            var pooledPrefab = impact == null ? hitEffectPrefab.GetComponent<PooledHitEffect>() : null;
            var pooled = pooledPrefab != null ? PooledHitEffect.Spawn(pooledPrefab, position, rotation, frozenTarget, frozenHitEffectColor) : null;
            if (impact != null) impact.FollowTarget(target);
            if (pooled != null) pooled.FollowTarget(target);
            GameObject effect = impact != null
                ? impact.gameObject
                : pooled != null ? pooled.gameObject : Instantiate(hitEffectPrefab, position, rotation);
            if (frozenTarget && pooled == null) { if (impact != null) impact.SetTint(frozenHitEffectColor); else TintEffect(effect, frozenHitEffectColor); }
            if (impact == null && pooled == null) Destroy(effect, 1.0f);
        }

        if (hitParticlePrefab != null)
        {
            var pooledPrefab = hitParticlePrefab.GetComponent<PooledHitEffect>();
            var pooled = pooledPrefab != null ? PooledHitEffect.Spawn(pooledPrefab, position, Quaternion.Euler(0f, 0f, hitEffectAngle), frozenTarget, frozenHitEffectColor) : null;
            if (pooled != null) pooled.FollowTarget(target);
            if (pooled == null)
            {
                GameObject particle = Instantiate(hitParticlePrefab, position, Quaternion.Euler(0f, 0f, hitEffectAngle));
                if (frozenTarget) TintEffect(particle, frozenHitEffectColor);
                Destroy(particle, 1.0f);
            }
        }
    }

    /// <summary>
    /// 이펙트 인스턴스를 지정 색으로 물들인다. HitEffect 는 SpriteRenderer, 파티클 계열은 ParticleSystem 이라
    /// 둘 다 처리한다(자식까지 포함). 알파는 원본 값을 유지해 페이드 연출을 깨지 않는다.
    /// </summary>
    private static void TintEffect(GameObject effect, Color tint)
    {
        if (effect == null) return;

        foreach (var sr in effect.GetComponentsInChildren<SpriteRenderer>(true))
        {
            sr.color = new Color(tint.r, tint.g, tint.b, sr.color.a);
        }

        foreach (var ps in effect.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            Color baseColor = main.startColor.color;
            main.startColor = new Color(tint.r, tint.g, tint.b, baseColor.a);
        }
        foreach (var line in effect.GetComponentsInChildren<LineRenderer>(true))
        {
            line.startColor = new Color(tint.r, tint.g, tint.b, line.startColor.a);
            line.endColor = new Color(tint.r, tint.g, tint.b, line.endColor.a);
        }
    }

    /// <summary>
    /// 타격 대상이 지금 빙결 상태인지. 반드시 TakeDamage '전'에 읽어야 한다 —
    /// 피해가 들어가면 CharacterStatus.OnDirectDamageTaken 이 빙결을 즉시 해제하므로,
    /// 때린 뒤에 물으면 항상 false 가 되어 푸른 이펙트가 절대 안 나온다.
    /// </summary>
    private static bool IsTargetFrozen(Component target, IDamageable receiver)
    {
        if (receiver is CharacterHealth health && health.Stat != null && health.Stat.Status != null)
            return health.Stat.Status.HasStatus(StatusType.Freeze);
        if (target == null) return false;
        var status = target.TryGetComponent(out CharacterStatus own) ? own
            : target.GetComponentInParent<CharacterStatus>()
            ?? target.GetComponentInChildren<CharacterStatus>();
        return status != null && status.HasStatus(StatusType.Freeze);
    }
}
