using UnityEngine;

/// <summary>
/// 파훼 성공 연출. 짧은 멈춤 + 몸 흰 번쩍 + 화면 번쩍 + 십자 섬광·가로 빛줄기 + 퍼지는 고리 2개 + 튀는 파편.
/// 색은 파훼 방법(CounterCue)의 색을 받는다. 판정과 기절은 패턴이 맡고 여기는 그림만 맡는다.
/// 멈춤(HitStop) 중에도 흘러야 해서 실제 시간으로 재고, 게임이 일시정지되면 함께 멈춘다.
/// </summary>
[DefaultExecutionOrder(8300)]
public sealed class CounterBurst : MonoBehaviour
{
    private const float FreezeTime = 0.15f, SlowTime = 0.3f, SlowScale = 0.25f, ScreenTime = 0.16f, StarTime = 0.22f, Life = 0.45f, SecondRingDelay = 0.05f;
    private const float ScreenAlpha = 0.45f, DotSize = 0.0625f; // DotSize = 도트 2칸
    private const int ShardCount = 18;

    private struct Shard { public SpriteRenderer sprite; public Vector2 dir; public float speed; }

    private static readonly int MotionOffsetId = Shader.PropertyToID("_PixelMotionOffset");

    private Color _color;
    private SpriteRenderer _body, _white, _screen, _line, _ringA, _ringB, _glare, _core;
    private Shard[] _shards;
    private MaterialPropertyBlock _block;
    private float _age;

    /// <param name="body">하얗게 번쩍일 몸. 없으면 그 부분만 빠진다.</param>
    internal static void Play(Vector2 at, Color color, Material solid, Sprite star, SpriteRenderer body)
    {
        var burst = new GameObject("CounterBurst").AddComponent<CounterBurst>();
        burst.transform.position = at;
        burst.Build(color, solid, star, body);
        // 완전히 멈췄다가 느리게 풀린다. 옵션에서 멈춤·슬로 효과를 끈 사람에게는 걸리지 않는다.
        if (HitStopManager.Instance != null)
        {
            HitStopManager.Instance.DoHitStop(FreezeTime);
            HitStopManager.Instance.DoSlowMotion(SlowTime, SlowScale);
        }
        if (CameraManager.Instance != null) CameraManager.Instance.Request(ImpactKind.BossLanding, Vector2.up, strength: .5f);
    }

    private void Build(Color color, Material solid, Sprite star, SpriteRenderer body)
    {
        _color = color;
        _body = body;
        _block = new MaterialPropertyBlock();
        // 화면 번쩍임은 옵션의 섬광 효과를 끈 사람에게는 보이지 않는다.
        if (PolishFeedback.ExistingEnabled(ExistingFeedbackCue.Flash)) _screen = Shape("Screen", PixelVectorShape.Kind.Rectangle, color, 0);
        _line = Shape("Line", PixelVectorShape.Kind.Rectangle, Color.white, 2);
        _ringA = Shape("Ring A", PixelVectorShape.Kind.Ring, color, 3);
        _ringB = Shape("Ring B", PixelVectorShape.Kind.Ring, Color.white, 4);
        _shards = new Shard[ShardCount];
        for (int i = 0; i < ShardCount; i++)
        {
            float angle = (360f / ShardCount * i + Random.Range(-9f, 9f)) * Mathf.Deg2Rad;
            var tint = i % 3 == 0 ? color : i % 3 == 1 ? Color.white : new Color(1f, .88f, .47f);
            var shard = new Shard { sprite = Shape("Shard", PixelVectorShape.Kind.Rectangle, tint, 5),
                dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), speed = Random.Range(.75f, 1.15f) };
            shard.sprite.transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
            _shards[i] = shard;
        }
        _glare = Star("Glare", star, solid, color, 6);
        _core = Star("Core", star, solid, Color.white, 7);
        if (body != null)
        {
            _white = new GameObject("CounterBurst White").AddComponent<SpriteRenderer>();
            _white.gameObject.layer = body.gameObject.layer;
            _white.transform.SetParent(body.transform, false);
            _white.sharedMaterial = solid;
            _white.color = new Color(1f, 1f, 1f, .8f);
        }
        Draw();
    }

    private SpriteRenderer Shape(string label, PixelVectorShape.Kind kind, Color color, int order)
    {
        var shape = PixelVectorShape.Create(label, kind, color, 30000 + order, parameter: .9f, sortingLayer: SortingLayer.NameToID("World Atmosphere"));
        shape.transform.SetParent(transform, false);
        return shape;
    }

    private SpriteRenderer Star(string label, Sprite star, Material solid, Color color, int order)
    {
        var sprite = new GameObject(label).AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(transform, false);
        sprite.sprite = star;
        sprite.sharedMaterial = solid;
        sprite.color = color;
        sprite.sortingLayerName = "World Atmosphere";
        sprite.sortingOrder = 30000 + order;
        return sprite;
    }

    private void LateUpdate()
    {
        if (HitStopManager.IsPaused) return;
        _age += Time.unscaledDeltaTime;
        if (_age >= Life) { Destroy(gameObject); return; }
        Draw();
    }

    private void Draw()
    {
        float p = Mathf.Clamp01(_age / Life);
        float spread = 1f - (1f - p) * (1f - p) * (1f - p);

        if (_white != null)
        {
            bool on = _body != null && _age < FreezeTime;
            _white.enabled = on;
            if (on)
            {
                _white.sprite = _body.sprite;
                _white.flipX = _body.flipX;
                _white.sortingLayerID = _body.sortingLayerID;
                _white.sortingOrder = _body.sortingOrder + 2;
                _body.GetPropertyBlock(_block);
                Vector4 motion = _block.GetVector(MotionOffsetId);
                _white.GetPropertyBlock(_block);
                _block.SetVector(MotionOffsetId, motion);
                _white.SetPropertyBlock(_block);
            }
        }

        var camera = PixelArtUpscaleRig.RenderCamera != null ? PixelArtUpscaleRig.RenderCamera : Camera.main;
        float viewHeight = camera != null ? camera.orthographicSize * 2f : 12f;
        float viewWidth = camera != null ? viewHeight * camera.aspect : 20f;
        if (_screen != null)
        {
            _screen.enabled = _age < ScreenTime && camera != null;
            if (_screen.enabled)
            {
                Vector3 center = camera.transform.position;
                _screen.transform.position = new Vector3(center.x, center.y, 0f);
                _screen.transform.localScale = new Vector3(viewWidth * 1.1f, viewHeight * 1.1f, 1f);
                _screen.color = Fade(_color, ScreenAlpha * (1f - _age / ScreenTime));
            }
        }

        _line.color = Color.Lerp(Color.white, _color, _age / .2f);
        _line.transform.localScale = new Vector3(viewWidth * (1f - .6f * p), Mathf.Max(DotSize * .5f, .16f * (1f - p)), 1f);

        Ring(_ringA, Mathf.Lerp(.4f, 2.8f, spread), .22f * (1f - p));
        _ringB.enabled = _age > SecondRingDelay;
        if (_ringB.enabled)
        {
            float q = Mathf.Clamp01((_age - SecondRingDelay) / (Life - SecondRingDelay));
            Ring(_ringB, Mathf.Lerp(.2f, 1.7f, 1f - (1f - q) * (1f - q) * (1f - q)), .13f * (1f - q));
        }

        foreach (var shard in _shards)
        {
            float length = Mathf.Lerp(.85f, .08f, p);
            float distance = Mathf.Lerp(.6f, 3.6f, spread) * shard.speed + length * .5f;
            shard.sprite.transform.localPosition = shard.dir * distance;
            shard.sprite.transform.localScale = new Vector3(length, p < .6f ? DotSize : DotSize * .5f, 1f);
        }

        bool star = _age < StarTime;
        _glare.enabled = _core.enabled = star;
        if (star)
        {
            float size = 1.7f * (1f - .6f * _age / StarTime);
            _glare.transform.localScale = new Vector3(size, size, 1f);
            _core.transform.localScale = new Vector3(size * .6f, size * .6f, 1f);
        }
    }

    private static void Ring(SpriteRenderer ring, float radius, float width)
    {
        ring.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
        PixelVectorShape.SetGeometry(ring, PixelVectorShape.Kind.Ring, PixelVectorShape.Stroke.None, 1f - Mathf.Clamp(Mathf.Max(DotSize * .5f, width) / radius, .01f, .9f));
    }

    private static Color Fade(Color color, float alpha) { color.a = alpha; return color; }

    private void OnDestroy() { if (_white != null) Destroy(_white.gameObject); }
}
