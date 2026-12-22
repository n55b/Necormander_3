using UnityEngine;

/// <summary>섬광의 색으로 알리는 대응 방법. 빨강만 '파훼할 수 없으니 피하라'는 뜻이다.</summary>
public enum CounterCue
{
    [InspectorName("평타 (노랑)")] PlayerAttack,
    [InspectorName("미니언 스킬 (주황)")] SummonSkill,
    [InspectorName("미니언 스왑 (청록)")] SummonSwap,
    [InspectorName("페이크 (보라)")] Fake,
    [InspectorName("회피만 가능 (빨강)")] DodgeOnly,
}

/// <summary>
/// 파훼 타이밍이 열리는 순간 적 몸의 한 지점(뿔·방울 등)에서 십자 섬광을 한 번 터뜨린다.
/// 섬광 = '지금부터', 고리가 가운데 점에 닿는 순간 = '패턴이 나간다'. 표시만 맡고 파훼 판정은 패턴이 맡는다.
/// 패턴 코루틴이 강제로 끊겨도 파훼 시간이 지나면 스스로 꺼진다.
/// </summary>
[DefaultExecutionOrder(8200)] // 본체의 정렬·위치 보정(PixelActorMotion 1000, CharacterVisualFeedback 8100) 뒤에 따라간다
public sealed class CounterFlash : MonoBehaviour
{
    private static readonly int MotionOffsetId = Shader.PropertyToID("_PixelMotionOffset");
    private const float ConfirmPop = 0.2f; // 눌렀다는 반짝임의 길이
    private const float PopTime = 0.05f, HoldUntil = 0.12f, FlashEnd = 0.28f;
    private const float CloseGlint = 0.12f, FreezeLimit = 1f; // 고리가 닿은 뒤의 반짝임 / 파훼 대기 표시가 남을 수 있는 최대 시간

    [SerializeField, Tooltip("단색 실루엣 재질(Pixel_CounterFlash). 비우면 섬광이 나오지 않는다.")]
    private Material flashMaterial;
    [SerializeField, Tooltip("십자 섬광 그림(CounterFlash_Star).")]
    private Sprite starSprite;
    [SerializeField, Tooltip("섬광이 붙을 몸 그림. 비우면 이 오브젝트의 스프라이트를 쓴다.")]
    private SpriteRenderer body;
    [SerializeField, Min(0.1f), Tooltip("섬광 크기 배율.")]
    private float flashScale = 1f;
    [SerializeField, Tooltip("파훼할 수 있는 시간 동안 줄어드는 고리를 함께 보여 준다.")]
    private bool showTimingRing = true;
    [SerializeField, Min(0.1f), Tooltip("고리가 처음 나타날 때의 반지름(월드 단위).")]
    private float ringStartRadius = 1.7f;
    [SerializeField, Tooltip("파훼에 성공해 터지는 순간의 소리(챙!). 공용 카운터 성공음 위에 겹쳐 난다.")]
    private SoundClipGroup successSound = new SoundClipGroup();

    private Transform _root;
    private SpriteRenderer _glare, _core, _ring, _dot;
    private float _frozenAt = -1f, _confirmedAt = -1f;
    private MaterialPropertyBlock _bodyBlock;
    private CharacterHealth _health;
    private PixelActorMotion _picture;
    private Vector2 _offset;
    private float _startedAt, _window;
    private bool _shown;

    public static Color ColorOf(CounterCue cue)
    {
        switch (cue)
        {
            case CounterCue.PlayerAttack: return new Color(1f, 0.88f, 0.15f);
            case CounterCue.SummonSkill: return new Color(1f, 0.48f, 0.08f);
            case CounterCue.SummonSwap: return new Color(0.1f, 0.95f, 0.8f);
            case CounterCue.DodgeOnly: return new Color(1f, 0.14f, 0.12f);
            default: return new Color(0.7f, 0.3f, 1f);
        }
    }

    /// <summary>
    /// 섬광을 한 번 터뜨리고 window 초 동안 고리를 줄인다. offset 은 그림이 뒤집히지 않았을 때(왼쪽 보기)의
    /// 몸 기준 위치다. 이 컴포넌트가 없는 적은 아무 일도 없다.
    /// </summary>
    public static void Show(BaseEntity entity, CounterCue cue, Vector2 offset, float window)
    {
        if (entity != null && entity.TryGetComponent(out CounterFlash flash)) flash.Show(cue, offset, window);
    }

    public static void Stop(BaseEntity entity)
    {
        if (entity != null && entity.TryGetComponent(out CounterFlash flash)) flash.Hide();
    }

    /// <summary>파훼를 눌렀다: 고리를 하얗게 멈춘다. 성공 폭발(PlaySuccess)이 터질 때까지 '눌렸다'는 표시로 남는다.</summary>
    public static void Freeze(BaseEntity entity)
    {
        if (entity == null || !entity.TryGetComponent(out CounterFlash flash) || !flash._shown || flash._frozenAt >= 0f) return;
        flash._frozenAt = Time.time;
        flash._ring.color = Color.white;
        flash.Sync();
    }

    /// <summary>파훼를 눌렀지만 적은 멈추지 않는 경우: 고리가 하얗게 바뀌며 한 번 반짝이고 계속 줄어든다.</summary>
    public static void Confirm(BaseEntity entity)
    {
        if (entity == null || !entity.TryGetComponent(out CounterFlash flash) || !flash._shown || flash._confirmedAt >= 0f) return;
        flash._confirmedAt = Time.time;
        flash._ring.color = Color.white;
        flash.Sync();
    }

    /// <summary>파훼 성공 연출(CounterBurst). 떠 있던 섬광은 끄고 같은 자리에서 터뜨린다.</summary>
    public static void PlaySuccess(BaseEntity entity, CounterCue cue, Vector2 offset)
    {
        if (entity == null) return;
        PolishFeedback.Play(FeedbackCue.CounterSuccess, entity.transform.position, Vector2.up)?.FollowOrigin(entity.transform);
        if (!entity.TryGetComponent(out CounterFlash flash)) return;
        flash.successSound.Play(entity.transform.position, flash, "파훼 성공");
        if (!flash.Prepare()) return;
        flash.Hide();
        CounterBurst.Play(flash.WorldPoint(offset), ColorOf(cue), flash.flashMaterial, flash.starSprite, flash.body);
    }

    // 본체는 셰이더에서 위치를 보정받는다. 같은 값을 더해야 뿔·방울에서 떨어지지 않는다.
    private Vector3 WorldPoint(Vector2 offset)
    {
        body.GetPropertyBlock(_bodyBlock);
        Vector3 motion = _bodyBlock.GetVector(MotionOffsetId);
        if (_picture == null) TryGetComponent(out _picture);
        if (_picture != null) motion.y -= _picture.Lift; // 하늘에 떠 있어도 신호는 내려올 자리에 보인다
        return body.transform.TransformPoint(new Vector3(body.flipX ? -offset.x : offset.x, offset.y, 0f)) + motion;
    }

    private void Show(CounterCue cue, Vector2 offset, float window)
    {
        if (window <= 0f || !Prepare()) return;
        Color color = ColorOf(cue);
        _glare.color = _ring.color = color;
        _frozenAt = _confirmedAt = -1f;
        _core.color = Color.white;
        _offset = offset;
        _window = window;
        _startedAt = Time.time;
        _shown = true;
        _root.gameObject.SetActive(true);
        Sync();
    }

    private void Hide()
    {
        _shown = false;
        if (_root != null) _root.gameObject.SetActive(false);
    }

    private bool Prepare()
    {
        if (body == null) body = GetComponent<SpriteRenderer>();
        if (body == null || flashMaterial == null || starSprite == null) return false;
        if (_root != null) return true;

        _bodyBlock = new MaterialPropertyBlock();
        _health = GetComponentInChildren<CharacterHealth>();
        _root = new GameObject("CounterFlash").transform;
        _root.gameObject.layer = body.gameObject.layer;
        _root.SetParent(body.transform, false);
        _ring = PixelVectorShape.Create("Ring", PixelVectorShape.Kind.Ring, Color.white, 0, parameter: 0.9f);
        _ring.gameObject.layer = body.gameObject.layer;
        _ring.transform.SetParent(_root, false);
        _dot = PixelVectorShape.Create("Dot", PixelVectorShape.Kind.Ellipse, Color.white, 0);
        _dot.gameObject.layer = body.gameObject.layer;
        _dot.transform.SetParent(_root, false);
        _dot.transform.localScale = new Vector3(0.1875f, 0.1875f, 1f); // 도트 6칸
        _glare = CreateStar("Glare");
        _core = CreateStar("Core");
        return true;
    }

    private SpriteRenderer CreateStar(string layerName)
    {
        var star = new GameObject(layerName).AddComponent<SpriteRenderer>();
        star.gameObject.layer = body.gameObject.layer;
        star.transform.SetParent(_root, false);
        star.sprite = starSprite;
        star.sharedMaterial = flashMaterial;
        return star;
    }

    private void LateUpdate()
    {
        if (!_shown) return;
        bool over = _frozenAt >= 0f ? Time.time - _frozenAt >= FreezeLimit : Time.time - _startedAt >= Mathf.Max(_window + CloseGlint, FlashEnd) && Time.time - _confirmedAt >= ConfirmPop;
        if (body == null || over || (_health != null && _health.IsDead)) { Hide(); return; }
        Sync();
    }

    private void Sync()
    {
        bool frozen = _frozenAt >= 0f;
        float t = (frozen ? _frozenAt : Time.time) - _startedAt;

        _root.position = WorldPoint(_offset);

        // 빠르게 터지고(0.05초) 잠깐 머문 뒤, 위아래부터 가늘어지며 사라진다.
        // 고리가 가운데에 닿는 순간 한 번 더 작게 반짝이고, 눌러서 멈춘 동안은 작은 별이 남는다.
        float width = 0f, height = 0f;
        if (frozen) width = height = 0.45f;
        else if (t >= _window)
        {
            float glint = Mathf.Clamp01(1f - (t - _window) / CloseGlint);
            width = 0.75f * glint;
            height = 0.75f * glint;
        }
        else if (t < FlashEnd)
        {
            float pop = Mathf.Lerp(0.35f, 1f, t / PopTime);
            float fade = Mathf.InverseLerp(HoldUntil, FlashEnd, t);
            width = pop * (1f - 0.25f * fade);
            height = pop * (1f - 0.75f * fade);
        }
        if (_confirmedAt >= 0f)
        {
            float pop = 0.85f * Mathf.Clamp01(1f - (Time.time - _confirmedAt) / ConfirmPop);
            width = Mathf.Max(width, pop);
            height = Mathf.Max(height, pop);
        }
        _glare.enabled = _core.enabled = width > 0.01f;
        var size = new Vector3(width, height, 1f) * flashScale;
        _glare.transform.localScale = size;
        _core.transform.localScale = size * 0.55f;

        // 고리는 같은 속도로 줄어 정확히 _window 초에 가운데 점과 만난다.
        float radius = ringStartRadius * (1f - Mathf.Clamp01(t / _window));
        if (frozen) radius = Mathf.Max(radius, 0.35f); // 닿은 뒤에 눌러도 멈춘 고리가 보이게
        _dot.enabled = showTimingRing && (frozen || t < _window);
        _ring.enabled = _dot.enabled && radius > 0.03f;
        if (_ring.enabled)
        {
            _ring.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            // 고리 굵기는 크기와 상관없이 도트 2칸(0.0625)이다. 그보다 작아지면 꽉 찬 원이 된다.
            PixelVectorShape.SetGeometry(_ring, PixelVectorShape.Kind.Ring, PixelVectorShape.Stroke.None, Mathf.Clamp01(1f - 0.0625f / radius));
        }

        int layer = body.sortingLayerID, order = body.sortingOrder;
        _ring.sortingLayerID = _dot.sortingLayerID = _glare.sortingLayerID = _core.sortingLayerID = layer;
        _ring.sortingOrder = order + 3; // 슈퍼아머 외곽선(+1)보다 앞
        _glare.sortingOrder = order + 4;
        _core.sortingOrder = order + 5;
        _dot.sortingOrder = order + 6;
    }

    private void OnDisable() => Hide();

#if UNITY_EDITOR
    // 플레이 모드에서 컴포넌트 이름을 오른쪽 클릭해 색을 확인한다.
    [ContextMenu("섬광 미리보기/노랑 (평타)")] private void PreviewPlayer() => Preview(CounterCue.PlayerAttack);
    [ContextMenu("섬광 미리보기/주황 (미니언 스킬)")] private void PreviewSkill() => Preview(CounterCue.SummonSkill);
    [ContextMenu("섬광 미리보기/청록 (미니언 스왑)")] private void PreviewSwap() => Preview(CounterCue.SummonSwap);
    [ContextMenu("섬광 미리보기/보라 (페이크)")] private void PreviewFake() => Preview(CounterCue.Fake);
    [ContextMenu("섬광 미리보기/빨강 (회피)")] private void PreviewDodge() => Preview(CounterCue.DodgeOnly);
    private void Preview(CounterCue cue) { if (Application.isPlaying) Show(cue, new Vector2(-0.875f, 1.5f), 0.5f); }
#endif
}
