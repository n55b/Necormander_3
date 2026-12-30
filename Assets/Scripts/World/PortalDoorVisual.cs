using UnityEngine;

/// <summary>방 출입구의 비석 외형을 표시한다. 충돌과 이동은 기존 문이 담당한다.</summary>
[ExecuteAlways]
public sealed class PortalDoorVisual : MonoBehaviour
{
    [Header("포탈 비석")]
    [SerializeField] private SpriteRenderer firstPillar;
    [SerializeField, InspectorName("문 테두리 연출")] private AmbientOutlinePulse edgePulse;
    [SerializeField, InspectorName("비석 윤곽 스프라이트")]
    [Tooltip("비석과 같은 그림을 사용하며 전용 재질이 불투명한 부분의 가장자리만 표시합니다.")]
    private SpriteRenderer edgeOutline;
    [SerializeField] private SpriteRenderer transitionOverlay;
    [SerializeField] private Sprite inactiveSprite;
    [SerializeField] private Sprite activeSprite;
    [InspectorName("비석 높이 보정")]
    [Tooltip("문 위치를 기준으로 비석을 위아래로 옮긴다.")]
    [SerializeField] private float pillarHeight = -1f;
    [InspectorName("비석 크기")]
    [SerializeField, Min(0.01f)] private float pillarScale = 1f;
    [InspectorName("비석을 도트 격자에 맞춤")]
    [Tooltip("반 픽셀 피벗으로 인해 카메라 이동 시 비석 끝이 흔들리는 것을 줄입니다. 비석 위치만 최대 반 도트 보정합니다.")]
    [SerializeField] private bool snapPillarToPixelGrid = true;
    [InspectorName("켜짐·꺼짐 전환 시간")]
    [Tooltip("이전 그림이 새 그림 위에서 사라지는 시간(초). 0이면 즉시 전환한다.")]
    [SerializeField, Min(0f)] private float fadeDuration = .22f;

    [Header("전투 중 숨김")]
    [InspectorName("사라지는 시간")]
    [Tooltip("전투가 시작될 때 살짝 부풀었다가 쪼그라들며 사라지는 시간(초). 0이면 즉시 사라진다.")]
    [SerializeField, Min(0f)] private float vanishDuration = .2f;
    [InspectorName("나타나는 시간")]
    [Tooltip("방을 클리어하면 바닥에서 솟아 통 튀며 제 크기로 돌아오는 시간(초). 0이면 즉시 나타난다.")]
    [SerializeField, Min(0f)] private float appearDuration = .32f;

    private enum Presence { Shown, Vanishing, Hidden, Waiting, Appearing }
    private Presence _presence = Presence.Shown;
    private float _presenceTime, _appearDelay;
    private System.Action _onAppear;

    private bool _open = true;
    private bool _needsRefresh;
    private bool _transitioning;
    private float _fadeElapsed;
    private float _fadeStartAlpha = 1f;
    private float _fadeTime;
    private Color _overlayColor = Color.white;
    private MaterialPropertyBlock _edgeProperties;
    private static readonly int SpriteUVRectId = Shader.PropertyToID("_SpriteUVRect");

    private void OnEnable() { _transitioning = false; if (transitionOverlay != null) transitionOverlay.enabled = false; Refresh(); }
    private void OnDisable()
    {
        _transitioning = false;
        if (transitionOverlay != null) transitionOverlay.enabled = false;
        // 연출 도중 꺼지면 끝난 모습으로 둔다. 다시 켜졌을 때 반쯤 커진 비석이 남지 않는다.
        if (_presence == Presence.Vanishing) Hide();
        else if (_presence == Presence.Waiting || _presence == Presence.Appearing) FinishAppear();
    }
    private void OnValidate() => _needsRefresh = true;

    /// <summary>보이는 비석 그림의 상단 가운데(월드). 상호작용 F 아이콘을 비석 위에 올릴 때 쓴다.</summary>
    public bool TryGetPillarTop(out Vector3 worldPoint)
    {
        worldPoint = default;
        if (firstPillar == null || !firstPillar.enabled || !firstPillar.gameObject.activeInHierarchy || firstPillar.sprite == null) return false;
        Bounds bounds = firstPillar.bounds;
        worldPoint = new Vector3(bounds.center.x, bounds.max.y, firstPillar.transform.position.z);
        return true;
    }

    /// <summary>전투 시작: 비석이 살짝 부풀었다가 쪼그라들며 사라진다. 그림자와 테두리 빛도 함께 사라진다.</summary>
    public void Vanish()
    {
        if (firstPillar == null || _presence == Presence.Vanishing || _presence == Presence.Hidden) return;
        _onAppear = null;
        if (edgePulse != null) edgePulse.SetOpen(false);
        if (_presence == Presence.Waiting || !isActiveAndEnabled || vanishDuration <= 0f) { Hide(); return; }
        _presence = Presence.Vanishing;
        _presenceTime = 0f;
        EmitSparks(WorldSparkField.Kind.Arrival, PillarCenter, 6);
    }

    /// <summary>클리어: delay 초 뒤 비석이 바닥에서 솟아 통 튀며 나타나고 빛이 켜진다. onAppear 는 솟기 시작하는 순간 한 번 불린다.</summary>
    public void Appear(float delay, System.Action onAppear = null)
    {
        SetOpen(true);
        if (firstPillar == null) { onAppear?.Invoke(); return; }
        Hide();
        if (edgePulse != null) edgePulse.SetOpen(false); // 다 솟은 뒤에 켠다
        _onAppear = onAppear;
        _appearDelay = Mathf.Max(0f, delay);
        _presenceTime = 0f;
        _presence = Presence.Waiting;
        if (!isActiveAndEnabled) FinishAppear();
    }

    private void Hide()
    {
        _presence = Presence.Hidden;
        _transitioning = false;
        if (transitionOverlay != null) transitionOverlay.enabled = false;
        if (firstPillar != null) firstPillar.gameObject.SetActive(false); // 그림자(YSortableObject)도 함께 내린다
    }

    private void FinishAppear()
    {
        var started = _onAppear;
        _onAppear = null;
        _presence = Presence.Shown;
        if (firstPillar != null) firstPillar.gameObject.SetActive(true);
        Refresh();
        if (edgePulse != null) edgePulse.SetOpen(_open);
        started?.Invoke();
    }

    private Vector2 PillarCenter => firstPillar != null && firstPillar.sprite != null ? (Vector2)firstPillar.bounds.center : (Vector2)transform.position;

    private static void EmitSparks(WorldSparkField.Kind kind, Vector2 point, int count)
    {
        if (Application.isPlaying) WorldSparkField.Emit(kind, point, Vector2.up, count);
    }

    private void AdvancePresence()
    {
        if (_presence == Presence.Shown || _presence == Presence.Hidden || firstPillar == null) return;
        _presenceTime += Time.deltaTime;
        if (_presence == Presence.Waiting)
        {
            if (_presenceTime < _appearDelay) return;
            var started = _onAppear;
            _onAppear = null;
            _presence = Presence.Appearing;
            _presenceTime = 0f;
            firstPillar.gameObject.SetActive(true);
            Refresh();
            EmitSparks(WorldSparkField.Kind.Dust, PillarCenter + Vector2.down * firstPillar.bounds.extents.y, 6);
            EmitSparks(WorldSparkField.Kind.Arrival, PillarCenter, 8);
            ScalePillar(0f, 0f);
            started?.Invoke();
            return;
        }
        if (_presence == Presence.Vanishing)
        {
            float t = _presenceTime / Mathf.Max(.001f, vanishDuration);
            if (t >= 1f) { Refresh(); Hide(); return; }
            // 맵 에디터의 '뿅'과 같은 움직임: 앞 30%에 118%까지 부풀고 나머지에 0으로 줄어든다.
            float late = Mathf.Clamp01((t - .3f) / .7f);
            float size = t < .3f ? 1f + .18f * (t / .3f) : 1.18f * (1f - late);
            ScalePillar(size * (1f + .1f * late), size * (1f - .1f * late));
            return;
        }
        float p = _presenceTime / Mathf.Max(.001f, appearDuration);
        if (p >= 1f) { FinishAppear(); return; }
        // 앞 절반에 118%까지 솟고, 나머지에 위로 길쭉했다가 제 크기로 돌아온다(맵 에디터의 '통 튀기').
        float rise = p < .5f ? 1.18f * (1f - (1f - p * 2f) * (1f - p * 2f)) : Mathf.Lerp(1.18f, 1f, Mathf.SmoothStep(0f, 1f, p * 2f - 1f));
        float hop = Mathf.Sin(Mathf.PI * p);
        ScalePillar(rise * (1f - .08f * hop), rise * (1f + .2f * hop));
    }

    // 비석 밑변을 바닥에 붙인 채 크기만 바꾼다. 테두리 그림은 비석의 자식이라 함께 커지고 작아진다.
    private void ScalePillar(float x, float y)
    {
        Refresh();
        var sprite = firstPillar.sprite;
        if (sprite == null) return;
        float foot = sprite.pivot.y / Mathf.Max(1f, sprite.pixelsPerUnit) * Mathf.Abs(firstPillar.transform.lossyScale.y);
        firstPillar.transform.position += Vector3.up * (foot * (y - 1f));
        firstPillar.transform.localScale = new Vector3(pillarScale * x, pillarScale * y, pillarScale);
    }

    public void SetOpen(bool open)
    {
        bool changed = _open != open;
        if (changed && Application.isPlaying && isActiveAndEnabled && fadeDuration > 0f && firstPillar != null && transitionOverlay != null && firstPillar.sprite != null)
        {
            Sprite target = open ? activeSprite : inactiveSprite;
            float startAlpha = 1f;
            if (_transitioning && transitionOverlay.enabled && transitionOverlay.sprite == target && _overlayColor.a > .0001f)
                startAlpha = 1f - Mathf.Clamp01(transitionOverlay.color.a / _overlayColor.a);
            transitionOverlay.sprite = firstPillar.sprite;
            _overlayColor = firstPillar.color;
            var startColor = _overlayColor;
            startColor.a *= startAlpha;
            transitionOverlay.color = startColor;
            transitionOverlay.enabled = startAlpha > .001f;
            _fadeElapsed = 0f;
            _fadeStartAlpha = startAlpha;
            _fadeTime = fadeDuration * startAlpha;
            _transitioning = transitionOverlay.enabled;
        }
        else if (changed)
        {
            _transitioning = false;
            if (transitionOverlay != null) transitionOverlay.enabled = false;
        }
        _open = open;
        if (edgePulse != null) edgePulse.SetOpen(open);
        Refresh();
    }

    private void Refresh()
    {
        if (firstPillar == null) return;
        // 문이 상하좌우로 회전해도 비석은 중심에 똑바로 세운다.
        firstPillar.transform.position = transform.position + Vector3.up * pillarHeight;
        firstPillar.transform.rotation = Quaternion.identity;
        firstPillar.transform.localScale = Vector3.one * pillarScale;
        firstPillar.sprite = _open ? activeSprite : inactiveSprite;
        if (snapPillarToPixelGrid && firstPillar.sprite != null)
        {
            var sprite = firstPillar.sprite;
            float ppu = Mathf.Max(1f, sprite.pixelsPerUnit);
            Vector3 scale = firstPillar.transform.lossyScale;
            Vector3 position = firstPillar.transform.position;
            // Sprite pivot이 반 픽셀인 경우에도 그림의 좌하단이 월드 픽셀 격자에 놓이게 한다.
            float offsetX = sprite.pivot.x * Mathf.Abs(scale.x) / ppu;
            float offsetY = sprite.pivot.y * Mathf.Abs(scale.y) / ppu;
            position.x = Mathf.Round((position.x - offsetX) * ppu) / ppu + offsetX;
            position.y = Mathf.Round((position.y - offsetY) * ppu) / ppu + offsetY;
            firstPillar.transform.position = position;
        }
        if (transitionOverlay != null)
        {
            transitionOverlay.transform.SetPositionAndRotation(firstPillar.transform.position, firstPillar.transform.rotation);
            transitionOverlay.transform.localScale = firstPillar.transform.localScale;
            transitionOverlay.sortingLayerID = firstPillar.sortingLayerID;
            transitionOverlay.sortingOrder = firstPillar.sortingOrder + 1;
        }
        if (edgeOutline != null)
        {
            // 비석의 켜짐/꺼짐 그림·피벗·도트 격자 보정과 항상 동일하게 맞춘다.
            edgeOutline.sprite = firstPillar.sprite;
            edgeOutline.transform.SetPositionAndRotation(firstPillar.transform.position, firstPillar.transform.rotation);
            edgeOutline.sortingLayerID = firstPillar.sortingLayerID;
            edgeOutline.sortingOrder = firstPillar.sortingOrder + 2;
            edgeOutline.flipX = firstPillar.flipX;
            edgeOutline.flipY = firstPillar.flipY;
            if (edgeOutline.sprite != null)
            {
                var sprite = edgeOutline.sprite;
                Rect rect = sprite.textureRect;
                var texture = sprite.texture;
                _edgeProperties ??= new MaterialPropertyBlock();
                edgeOutline.GetPropertyBlock(_edgeProperties);
                _edgeProperties.SetVector(SpriteUVRectId, new Vector4(rect.xMin / texture.width, rect.yMin / texture.height,
                    rect.xMax / texture.width, rect.yMax / texture.height));
                edgeOutline.SetPropertyBlock(_edgeProperties);
            }
        }
    }

    private void Update()
    {
        if (_needsRefresh) { _needsRefresh = false; Refresh(); }
        AdvancePresence();
        if (!_transitioning || transitionOverlay == null) return;
        _fadeElapsed += Time.deltaTime;
        float progress = Mathf.Clamp01(_fadeElapsed / Mathf.Max(.001f, _fadeTime));
        var color = _overlayColor;
        color.a *= _fadeStartAlpha * (1f - Mathf.SmoothStep(0f, 1f, progress));
        transitionOverlay.color = color;
        if (progress >= 1f) { transitionOverlay.enabled = false; _transitioning = false; }
    }
}
