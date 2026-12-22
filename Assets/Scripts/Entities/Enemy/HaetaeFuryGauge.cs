using UnityEngine;

/// <summary>
/// 해태의 분노가 얼마나 쌓였는지 체력바 바로 밑에 보여 주는 표시. 돌진이 벽에 박힐 때마다 한 칸씩 켜지고,
/// 다 차면 하얗게 번쩍인다. 프리팹에 두지 않고 코드에서만 만든다(Create).
/// </summary>
public sealed class HaetaeFuryGauge : MonoBehaviour
{
    private const float PipSize = 0.22f, Gap = 0.1f, BelowBar = 0.24f, PopTime = 0.22f;
    private static readonly Color Empty = new Color(0.12f, 0.1f, 0.12f, 0.85f);
    private static readonly Color Lit = new Color(1f, 0.36f, 0.1f, 1f);

    private SpriteRenderer[] _backs, _fills;
    private CharacterHealth _health;
    private int _count;
    private float _litAt = -10f;
    private bool _visible = true;

    public static HaetaeFuryGauge Create(BaseEntity entity, int pips)
    {
        var root = new GameObject("FuryGauge");
        root.transform.SetParent(entity.transform, false);
        var bar = entity.GetComponentInChildren<WorldHPBar>(true);
        var panel = bar != null ? bar.transform.Find("HPPanel") : null;
        root.transform.position = (panel != null ? panel.position : entity.transform.position + Vector3.up * 0.25f) + Vector3.down * BelowBar;
        var gauge = root.AddComponent<HaetaeFuryGauge>();
        gauge.Build(entity, pips);
        return gauge;
    }

    private void Build(BaseEntity entity, int pips)
    {
        _health = entity.Stats != null ? entity.Stats.Health : null;
        _backs = new SpriteRenderer[pips];
        _fills = new SpriteRenderer[pips];
        int layer = SortingLayer.NameToID("World UI");
        float left = -(pips - 1) * (PipSize + Gap) * 0.5f;
        for (int i = 0; i < pips; i++)
        {
            var at = new Vector3(left + i * (PipSize + Gap), 0f, 0f);
            _backs[i] = Pip("Back", Empty, 1000, at, PipSize, layer);
            _fills[i] = Pip("Fill", Lit, 1001, at, PipSize * 0.7f, layer);
        }
        Set(0);
    }

    private SpriteRenderer Pip(string label, Color color, int order, Vector3 at, float size, int layer)
    {
        // 네모를 돌려 세운 마름모: 둥근 섬광 고리나 상태이상 아이콘과 헷갈리지 않는다.
        var pip = PixelVectorShape.Create(label, PixelVectorShape.Kind.Rectangle, color, order, sortingLayer: layer);
        pip.transform.SetParent(transform, false);
        pip.transform.localPosition = at;
        pip.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        pip.transform.localScale = Vector3.one * size;
        return pip;
    }

    public void Set(int count)
    {
        if (count > _count) _litAt = Time.time;
        _count = count;
        Refresh();
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        Refresh();
    }

    private void LateUpdate()
    {
        if (_health != null && _health.IsDead) { gameObject.SetActive(false); return; }
        if (_count > 0) Refresh();
    }

    private void Refresh()
    {
        bool full = _count >= _fills.Length;
        float pop = Mathf.Clamp01(1f - (Time.time - _litAt) / PopTime);
        for (int i = 0; i < _fills.Length; i++)
        {
            _backs[i].enabled = _visible;
            _fills[i].enabled = _visible && i < _count;
            bool latest = full || i == _count - 1;
            _fills[i].transform.localScale = Vector3.one * (PipSize * 0.7f * (1f + (latest ? 0.8f * pop : 0f)));
            _fills[i].color = Color.Lerp(Lit, Color.white, latest ? pop : 0f);
        }
    }
}
