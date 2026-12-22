using UnityEngine;

/// <summary>
/// 플레이어가 하단 HUD 패널과 화면상에서 겹치거나 가까워지면 그 패널을 반투명하게 만든다.
///
/// [판정 방식]
/// 플레이어 몸 스프라이트 영역과 패널 영역을 둘 다 640×360 논리 화면 좌표(PixelViewport)로 옮겨 비교한다.
/// 업스케일 배율·레터박스·캔버스 기준 해상도와 상관없이 "화면에서 실제로 겹치는가"로 판단한다.
/// 패널마다 따로 판정하므로 플레이어가 가린 패널만 흐려진다.
///
/// [투명도]
/// 패널 루트의 CanvasGroup alpha 를 조절한다(없으면 런타임에 붙인다). 자식의 CanvasGroup·연출과는 곱해지므로 충돌하지 않는다.
/// 반투명 상태에서도 클릭은 그대로 된다.
/// </summary>
[DisallowMultipleComponent]
public class HudProximityFade : MonoBehaviour
{
    [Header("기획 조절 · 하단 UI 반투명")]
    [SerializeField, Tooltip("플레이어가 가까이 오면 흐려질 패널들입니다. 패널마다 따로 판정합니다.")]
    private RectTransform[] targets;

    [SerializeField, Range(0f, 1f), Tooltip("플레이어가 가까이 있을 때 패널의 불투명도입니다. 0이면 완전히 숨기고 1이면 변화가 없습니다.")]
    private float nearAlpha = 0.35f;

    [SerializeField, Min(0f), Tooltip("패널 둘레로 이만큼 가까워지면 흐려지기 시작합니다. 단위는 화면 640×360 기준 픽셀입니다.")]
    private float nearPadding = 6f;

    [SerializeField, Min(0f), Tooltip("흐려진 뒤에는 이만큼(픽셀) 더 멀어져야 원래대로 돌아옵니다. 경계에서 깜빡이는 것을 막습니다.")]
    private float exitExtraPadding = 4f;

    [SerializeField, Min(0.01f), Tooltip("흐려지는 데 걸리는 시간(초)입니다.")]
    private float fadeOutDuration = 0.12f;

    [SerializeField, Min(0.01f), Tooltip("다시 선명해지는 데 걸리는 시간(초)입니다.")]
    private float fadeInDuration = 0.25f;

    [SerializeField, Tooltip("판정에 쓸 플레이어 몸 스프라이트의 자식 이름입니다. 못 찾으면 플레이어의 첫 SpriteRenderer 를 씁니다.\n" +
                             "무기를 든 손(Hand)은 휘두름 범위까지 포함해 크기 때문에 쓰지 않습니다.")]
    private string playerBodyName = "Body";

    private CanvasGroup[] _groups;
    private bool[] _near;
    private Canvas _canvas;
    private PlayerController _player;
    private Renderer _playerBody;
    private readonly Vector3[] _corners = new Vector3[4];

    private void Awake() => EnsureGroups();

    private void OnDisable()
    {
        // HUD 가 꺼졌다 켜질 때 흐린 상태로 남지 않게 한다.
        if (_groups == null) return;
        for (int i = 0; i < _groups.Length; i++)
        {
            if (_groups[i] != null) _groups[i].alpha = 1f;
            _near[i] = false;
        }
    }

    private void LateUpdate()
    {
        if (targets == null || targets.Length == 0) return;
        if (_groups == null || _groups.Length != targets.Length) EnsureGroups();

        bool hasPlayer = TryGetPlayerRect(out Rect playerRect);
        float dt = Time.unscaledDeltaTime;
        float range = Mathf.Max(0.01f, 1f - nearAlpha);

        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            var group = _groups[i];
            if (target == null || group == null) continue;

            bool near = false;
            if (hasPlayer && target.gameObject.activeInHierarchy && TryGetPanelRect(target, out Rect panelRect))
            {
                float pad = _near[i] ? nearPadding + exitExtraPadding : nearPadding;
                near = Overlaps(panelRect, playerRect, pad);
            }
            _near[i] = near;

            float goal = near ? nearAlpha : 1f;
            float duration = near ? fadeOutDuration : fadeInDuration;
            if (!Mathf.Approximately(group.alpha, goal))
                group.alpha = Mathf.MoveTowards(group.alpha, goal, range * dt / duration);
        }
    }

    private void EnsureGroups()
    {
        int count = targets != null ? targets.Length : 0;
        _groups = new CanvasGroup[count];
        _near = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (targets[i] == null) continue;
            if (!targets[i].TryGetComponent(out _groups[i])) _groups[i] = targets[i].gameObject.AddComponent<CanvasGroup>();
        }
    }

    /// <summary>플레이어 몸 스프라이트가 화면(640×360 논리 좌표)에서 차지하는 영역.</summary>
    private bool TryGetPlayerRect(out Rect rect)
    {
        rect = default;
        var gm = GameManager.Instance;
        var player = gm != null ? gm.PLAYERCONTROLLER : null;
        if (player != _player)
        {
            _player = player;
            _playerBody = FindBody(player);
        }
        if (_player == null || !_player.isActiveAndEnabled) return false;

        Bounds bounds = _playerBody != null && _playerBody.enabled && _playerBody.gameObject.activeInHierarchy
            ? _playerBody.bounds
            : new Bounds(_player.transform.position, Vector3.zero);

        if (!PixelViewport.TryWorldToGamePoint(bounds.min, out Vector2 a) ||
            !PixelViewport.TryWorldToGamePoint(bounds.max, out Vector2 b)) return false;
        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    /// <summary>패널이 화면(640×360 논리 좌표)에서 차지하는 영역.</summary>
    private bool TryGetPanelRect(RectTransform target, out Rect rect)
    {
        rect = default;
        if (_canvas == null) _canvas = target.GetComponentInParent<Canvas>();
        if (_canvas == null) return false;
        target.GetWorldCorners(_corners);
        Vector2 a = PixelViewport.CanvasToGamePoint(_canvas, _corners[0]);
        Vector2 b = PixelViewport.CanvasToGamePoint(_canvas, _corners[2]);
        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return true;
    }

    private static bool Overlaps(Rect panel, Rect player, float padding)
        => player.xMax >= panel.xMin - padding && player.xMin <= panel.xMax + padding &&
           player.yMax >= panel.yMin - padding && player.yMin <= panel.yMax + padding;

    private Renderer FindBody(PlayerController player)
    {
        if (player == null) return null;
        if (!string.IsNullOrEmpty(playerBodyName))
        {
            var body = player.transform.Find(playerBodyName);
            if (body != null && body.TryGetComponent(out SpriteRenderer sr)) return sr;
        }
        return player.GetComponentInChildren<SpriteRenderer>();
    }
}
