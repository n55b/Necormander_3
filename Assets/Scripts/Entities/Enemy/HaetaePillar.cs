using System.Collections;
using UnityEngine;

/// <summary>
/// 해태가 바닥을 내려찍어 세우는 돌기둥. 심판의 돌진·박치기·찍기 도약을 막고, 바닥 내려찍기와 분노 때 뒤에 숨을 수 있다.
/// 내구도가 없어 한 번에 부서진다: 위 공격을 막았을 때, 찍기가 착지한 범위에 걸쳤을 때, 내려찍기에서 플레이어를 막아 줬을 때,
/// 분노가 터졌을 때(전부. 그 자리에서 새 기둥이 다시 솟는다). 휩쓸기·뒷발차기·도넛과 플레이어·소환수의 공격에는 부서지지 않는다.
/// 주인이 죽거나 사라지면 스스로 무너진다.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public sealed class HaetaePillar : MonoBehaviour
{
    [SerializeField, Tooltip("몸을 막는 충돌체. 다 솟은 뒤에 켜진다.")]
    private Collider2D body;
    [SerializeField, Tooltip("적이 돌아서 걷게 하는 길 찾기 장애물.")]
    private UnityEngine.AI.NavMeshObstacle obstacle;
    [SerializeField, Min(0.01f), Tooltip("바닥에서 솟는 시간(초).")]
    private float riseTime = 0.18f;
    [SerializeField, Min(0.1f), Tooltip("솟을 때 그 자리에 있던 플레이어를 기둥 중심에서 이만큼 떨어진 곳까지 밀어낸다(월드 단위).")]
    private float pushDistance = 2f;
    [SerializeField, Min(0.01f), Tooltip("밀어내는 데 걸리는 시간(초).")]
    private float pushTime = 0.12f;

    private SpriteRenderer _sprite;
    private BaseEntity _owner;
    private Collider2D _ownerBody;
    private bool _ignoringOwner;

    public bool IsBroken { get; private set; }

    private void Awake()
    {
        _sprite = GetComponent<SpriteRenderer>();
        if (body != null) body.enabled = false;
        if (obstacle != null) obstacle.enabled = false;
    }

    /// <summary>솟기 시작한다. pushed 가 있으면 그 플레이어를 기둥 밖으로 밀어낸다.</summary>
    public void Rise(BaseEntity owner, PlayerController pushed)
    {
        _owner = owner;
        _ownerBody = owner != null ? owner.GetComponent<Collider2D>() : null;
        StartCoroutine(RiseRoutine(pushed));
    }

    private IEnumerator RiseRoutine(PlayerController pushed)
    {
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, transform.position, Vector2.up, 10);
        Vector2 from = pushed != null ? (Vector2)pushed.transform.position : Vector2.zero;
        Vector2 to = pushed != null ? FindPushTarget(from) : Vector2.zero;
        float total = Mathf.Max(riseTime, pushed != null ? pushTime : 0f);
        for (float t = 0f; t < total;)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / riseTime);
            // 앞 70%에 112%까지 솟고 제 크기로 내려앉는다. 피벗이 밑변이라 바닥에서 자라난다.
            float height = p < .7f ? 1.12f * (p / .7f) : Mathf.Lerp(1.12f, 1f, (p - .7f) / .3f);
            transform.localScale = new Vector3(1f, height, 1f);
            if (pushed != null) pushed.TeleportTo(Vector2.Lerp(from, to, Mathf.Clamp01(t / pushTime)));
            yield return null;
        }
        transform.localScale = Vector3.one;

        if (body != null)
        {
            // 해태는 밀려나지 않는다. 몸 안에서 솟았으면 벗어날 때까지 서로 통과시켜 끼지 않게 한다.
            if (_ownerBody != null && IsOwnerInside())
            {
                Physics2D.IgnoreCollision(body, _ownerBody, true);
                _ignoringOwner = true;
            }
            body.enabled = true;
        }
        if (!_ignoringOwner && obstacle != null) obstacle.enabled = true;
    }

    private bool IsOwnerInside()
    {
        // 꺼진 충돌체는 거리를 잴 수 없어 중심 거리로 본다.
        var circle = body as CircleCollider2D;
        float reach = (circle != null ? circle.radius : .6f) + _ownerBody.bounds.extents.x + .05f;
        Vector2 center = (Vector2)transform.position + body.offset;
        return Vector2.Distance(center, _ownerBody.bounds.center) < reach;
    }

    // 플레이어가 있던 쪽으로 먼저 밀고, 막혀 있으면 가까운 각도부터 돌려 본다.
    private Vector2 FindPushTarget(Vector2 from)
    {
        Vector2 center = transform.position;
        Vector2 away = from - center;
        if (away.sqrMagnitude < .01f) away = _owner != null ? center - (Vector2)_owner.transform.position : Vector2.down;
        if (away.sqrMagnitude < .01f) away = Vector2.down;
        away.Normalize();
        int blocked = Layers.WallObjectMask | Layers.UnsteppableMask;
        for (int i = 0; i < 8; i++)
        {
            float angle = 45f * ((i + 1) / 2) * (i % 2 == 0 ? 1f : -1f);
            Vector2 point = center + (Vector2)(Quaternion.Euler(0f, 0f, angle) * away) * pushDistance;
            if (Physics2D.OverlapCircle(point, .4f, blocked) == null) return point;
        }
        return center + away * pushDistance;
    }

    private void Update()
    {
        if (IsBroken) return;
        if (_owner == null || (_owner.Stats != null && _owner.Stats.IsDead)) { Break(); return; }
        if (_ignoringOwner && _ownerBody != null && !IsOwnerInside())
        {
            Physics2D.IgnoreCollision(body, _ownerBody, false);
            _ignoringOwner = false;
            if (obstacle != null) obstacle.enabled = true;
        }
    }

    /// <summary>충돌체가 서 있는 기둥이면 부수고 true.</summary>
    public static bool TryBreak(Collider2D hit)
    {
        if (hit == null || !hit.TryGetComponent(out HaetaePillar pillar) || pillar.IsBroken) return false;
        pillar.Break();
        return true;
    }

    public void Break()
    {
        if (IsBroken) return;
        IsBroken = true;
        StopAllCoroutines();
        if (body != null) body.enabled = false;
        if (obstacle != null) obstacle.enabled = false;
        Vector2 center = _sprite != null ? (Vector2)_sprite.bounds.center : (Vector2)transform.position;
        PolishFeedback.Play(FeedbackCue.PropBreak, center, Vector2.up);
        WorldSparkField.Emit(WorldSparkField.Kind.Wall, center, Vector2.up, 14);
        WorldSparkField.Emit(WorldSparkField.Kind.Dust, transform.position, Vector2.up, 10);
        Destroy(gameObject);
    }
}
