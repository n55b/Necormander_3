using UnityEngine;

/// <summary>
/// 모든 투사체의 기반 클래스입니다.
/// 기본적인 직선 이동과 충격 판정을 처리합니다.
/// </summary>
public class Projectile : MonoBehaviour
{
    [Header("기본 투사체 설정")]
    [SerializeField] protected float speed = 15f;
    [SerializeField] protected float lifeTime = 3f;
    [SerializeField] protected bool rotateToDirection = true; // 날아가는 궤적 방향으로 오브젝트를 회전시킬지 여부 (구체형 등은 false)
    [SerializeField, Tooltip("벡터 화살의 로컬 표시 크기. 둘 중 한 축이 0이면 프리팹의 스프라이트를 사용합니다.")]
    private Vector2 vectorArrowSize;
    [SerializeField, KoLabel("발사 효과음 종류"), Tooltip("화살은 궁수 발사, 마법탄은 발사 섬광. 소리 파일과 볼륨은 Feedback Catalog에서 조절합니다.")]
    private FeedbackCue launchSound = FeedbackCue.ProjectileLaunch;

    private AttackGraze graze;
    private float nextFeedbackTrail;
    private AirborneShadow flightShadow;

    private void UpdateFlightShadow()
    {
        if (flightShadow != null)
            flightShadow.SetFloor((Vector2)transform.position + Vector2.down * .35f);
    }
    protected virtual bool IsGuiding => false;
    protected float _damage;
    protected LayerMask _targetLayer;
    protected GameObject _shooter;
    protected Vector2 _direction;
    public GameObject Shooter => _shooter;
    /// <summary>이 투사체가 대상에 주는 피해. 이름은 옛 가드 판정에서 왔고, 지금은 모든 투사체 피해가 이 값을 쓴다.</summary>
    public virtual DamageInfo GuardInfo => new DamageInfo(_damage, DamageType.Physical, _shooter,
        isRanged: true, hitFrom: HitFromPoint);

    protected System.Collections.Generic.HashSet<Collider2D> _ignoredColliders = new System.Collections.Generic.HashSet<Collider2D>();
    // 한 번 맞히면 끝. Destroy 는 프레임 끝이라 같은 스텝에 겹친 두 대상이 둘 다 맞던 것을 막는다.
    private bool _consumed;
    private Collider2D _collider;
    // 겹침·쓸기 결과는 즉시 소비하므로 모든 투사체가 함께 쓴다(Update·Init 은 메인 스레드에서 차례로 돈다).
    private static readonly Collider2D[] OverlapHits = new Collider2D[20];
    private static readonly System.Collections.Generic.List<RaycastHit2D> SweepHits = new System.Collections.Generic.List<RaycastHit2D>(8);
    private static readonly System.Comparison<RaycastHit2D> ByDistance = (a, b) => a.distance.CompareTo(b.distance);

    /// <summary>
    /// 피격 방향 호환 정보. 충돌점 대신 비행 방향을 되짚어 발사자와 비행 방향이 다른 유도탄도 표현한다.
    /// </summary>
    protected Vector2 HitFromPoint => (Vector2)transform.position - _direction * 2f;

    private void Awake()
    {
        if (vectorArrowSize.x <= 0f || vectorArrowSize.y <= 0f || !TryGetComponent<SpriteRenderer>(out var renderer)) return;
        PixelVectorShape.Apply(renderer, PixelVectorShape.Kind.ProjectileArrow, PixelVectorShape.Stroke.Boundary);
        PixelVectorShape.SetLocalSize(renderer, vectorArrowSize);
    }

    public virtual void Init(Vector2 targetPos, float damage, LayerMask targetLayer, GameObject shooter, float customSpeed, float customLifeTime, bool playLaunchSound = true)
    {
        nextFeedbackTrail = Time.time;
        if (shooter != null && shooter.layer == Layers.Enemy && TryGetComponent<SpriteRenderer>(out var picture))
        {
            if (!picture.TryGetComponent(out flightShadow)) flightShadow = picture.gameObject.AddComponent<AirborneShadow>();
            UpdateFlightShadow();
        }
        _targetLayer = targetLayer;
        
        if (GameManager.Instance != null && GameManager.Instance.testMode_DisableAutoBattle)
        {
            if (shooter != null && shooter.layer == Layers.Enemy)
            {
                _targetLayer.value &= ~(1 << Layers.Army);
            }
        }

        _damage = damage;
        _shooter = shooter;
        speed = customSpeed;
        lifeTime = customLifeTime;

        // 방향 계산 및 초기 회전/반전 설정
        _direction = (targetPos - (Vector2)transform.position).normalized;
        if (rotateToDirection)
        {
            float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.AngleAxis(angle, Vector3.forward);
            transform.localScale = new Vector3(Mathf.Abs(transform.localScale.x), transform.localScale.y, transform.localScale.z);
        }
        else
        {
            transform.localScale = new Vector3(Mathf.Sign(_direction.x) * Mathf.Abs(transform.localScale.x), transform.localScale.y, transform.localScale.z);
        }

        // 일정 시간 후 자동 파괴
        CancelInvoke(nameof(Expire));
        Invoke(nameof(Expire), Mathf.Max(.01f, lifeTime));
        PolishFeedback.Play(FeedbackCue.ProjectileLaunch, transform.position, -_direction,playSound:false);
        if (playLaunchSound) PolishFeedback.PlaySound(launchSound, transform.position);

        // 초기 겹쳐 있는 콜라이더 오버랩 체크
        _collider = GetComponent<Collider2D>();
        graze.Arm(_collider, _targetLayer, damage, projectile: true);
        if (_collider != null)
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = true;

            int count = _collider.Overlap(filter, OverlapHits);
            for (int i = 0; i < count && !_consumed; i++)
            {
                Collider2D otherCol = OverlapHits[i];
                // 겹쳐 있는 것이 벽/장애물이면 안전구역 진입 전까지 임시 무시(벽에 붙어 쏜 탄이 바로 사라지지 않게)
                if (otherCol != null && ((Layers.WallMask) & (1 << otherCol.gameObject.layer)) != 0)
                    _ignoredColliders.Add(otherCol);
                else TryHit(otherCol); // 대상·항아리는 비행 중 판정과 같은 규칙으로 즉시 맞힌다
            }
            System.Array.Clear(OverlapHits, 0, count);
        }
    }

    protected virtual void Update()
    {
        graze.Sample();
        Move();
        UpdateFlightShadow();
        if (Time.time >= nextFeedbackTrail && PolishFeedback.Catalog != null)
        {
            nextFeedbackTrail = Time.time + PolishFeedback.Catalog.trailInterval;
            WorldSparkField.Emit(WorldSparkField.Kind.Projectile, transform.position, -_direction, 1);
        }
    }

    protected virtual void Move()
    {
        // 회전 여부(rotateToDirection)와 무관하게 항상 조준한 월드 방향(_direction)으로 비행하도록 월드 좌표 이동 적용.
        // Translate 만 하면 한 프레임 이동량(30fps 화살 ≈ 0.25u, 프레임이 튀면 그 몇 배)이 얇은 몸(1×0.2)·벽을 건너뛴다.
        // 키네마틱 트리거에는 연속 충돌이 없으니, 이번 이동 구간을 충돌체 모양으로 쓸어 가장 가까운 대상부터 맞힌다.
        float step = speed * Time.deltaTime;
        if (_consumed || step <= 0f) return;
        Vector3 start = transform.position;
        if (_collider != null && _collider.enabled)
        {
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(Layers.WallMask | _targetLayer.value | Layers.ObjectMask);
            // 물리 자세는 다음 스텝에야 transform 을 따라오므로, 지금 transform 자세에서 쏜다.
            _collider.Cast(start, transform.eulerAngles.z, _direction, filter, SweepHits, step);
            SweepHits.Sort(ByDistance);
            foreach (var hit in SweepHits)
            {
                transform.position = start + (Vector3)(_direction * hit.distance);
                if (TryHit(hit.collider)) { SweepHits.Clear(); return; }
            }
            SweepHits.Clear();
        }
        transform.position = start + (Vector3)(_direction * step);
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        TryHit(other);
    }

    /// <summary>
    /// 투사체의 유일한 적중 판정(겹친 채 생성·비행 중 쓸기·트리거). 벽이면 사라지고, 대상 레이어거나 폭탄 항아리면
    /// 피해를 주고 사라진다. 맞혀서 사라졌으면 true. 쏜 본체와 생성 때 겹친 벽(_ignoredColliders)은 건너뛴다.
    /// </summary>
    private bool TryHit(Collider2D other)
    {
        if (_consumed || other == null || other.gameObject == _shooter || _ignoredColliders.Contains(other)) return false;
        int layer = other.gameObject.layer;
        if (layer == Layers.Player || layer == Layers.PlayerDash) graze.Contact(other);
        // 1. 벽이나 장애물에 부딪히면 파괴
        if (((Layers.WallMask) & (1 << layer)) != 0)
        {
            _consumed = true;
            OnHitObstacle(other);
            return true;
        }

        // 2. 타겟 레이어와 충돌 체크. 폭탄 항아리는 어느 편의 투사체든 맞는다.
        if ((_targetLayer.value & (1 << layer)) == 0 && !TrapBombBarrel.IsPot(other)) return false;
        var damageable = other.GetComponent<IDamageable>();
        if (damageable == null) damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null) damageable = other.GetComponentInChildren<IDamageable>();
        if (damageable == null || damageable.IsDead) return false;

        // isRanged: 투사체는 attacker 로 '쏜 본체'를 넘기기 때문에, 이 표식이 없으면 맞은 쪽에서
        // 화살인지 주먹인지 구분할 방법이 없다.
        // hitFrom: 맞은 쪽이 '어디서 날아왔는지'를 알아야 방향 판정을 할 수 있다.
        // attacker 는 쏜 본체라, 유도탄이면 실제 비행 방향과 전혀 다른 곳을 가리킨다.
        _consumed = true;
        if (_collider != null) _collider.enabled = false;
        damageable.TakeDamage(GuardInfo);
        PolishFeedback.PlaySound(FeedbackCue.WallHit, transform.position);
        Destroy(gameObject);
        return true;
    }

    protected virtual void OnTriggerExit2D(Collider2D other)
    {
        if (_ignoredColliders.Contains(other))
        {
            _ignoredColliders.Remove(other);
        }
    }

    private void Expire()
    {
        _consumed = true;
        PolishFeedback.Play(FeedbackCue.ProjectileExpire, transform.position, _direction);
        Destroy(gameObject);
    }

    protected virtual void OnHitObstacle(Collider2D other)
    {
        graze.Cancel();
        WorldSparkField.Emit(WorldSparkField.Kind.Wall, other.ClosestPoint(transform.position), -_direction, 9);
        PolishFeedback.Play(FeedbackCue.WallHit, transform.position, -_direction);
        PolishFeedback.Play(FeedbackCue.GroundHit, transform.position);
        Destroy(gameObject);
    }

    /// <summary>관통형 파생 투사체가 대상을 통과한 뒤 호출하는 연출 훅. 기본 탄은 관통하지 않는다.</summary>
    protected void FeedbackPierced(Vector3 point) => PolishFeedback.Play(FeedbackCue.PierceHit,point,_direction);
    public Vector2 Direction => _direction;
    public LayerMask TargetLayer => _targetLayer;
}
