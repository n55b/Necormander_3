using UnityEngine;

/// <summary>
/// '툭 튀기'(크기가 잠깐 커졌다 돌아오는 연출) 공용 처리. 모양은 UI 스킨 설정의 '툭 튀는 모양 곡선'을 따른다.
/// UIBarMotion · UISkillSlotMotion 이 같이 쓴다.
/// </summary>
public class UIPunch
{
    private RectTransform _target;
    private Vector3 _baseScale, _written;
    private float _time = -1f, _duration, _amount;

    public bool IsPlaying => _time >= 0f;

    /// <summary>움직일 대상을 정한다.</summary>
    public void Bind(RectTransform target)
    {
        if (_target == target || target == null) return;
        _target = target;
    }

    /// <summary>재생 중이 아니면 지금 크기를 '원래 크기'로 잡는다. 활성(1.15)·대기(0.9) 칸처럼 다른 코드가 바꾼 크기를 지킨다.</summary>
    public void Play(float amount, float duration)
    {
        if (_target == null || duration <= 0f || amount <= 1.0001f) return;
        if (_time < 0f) _written = _baseScale = _target.localScale;
        _amount = amount; _duration = duration; _time = 0f;
    }

    public void Tick(float dt)
    {
        if (_time < 0f || _target == null) return;
        // 재생 중 다른 코드가 크기를 바꿨으면(교대로 활성↔대기) 그 값을 새 원래 크기로 삼는다.
        if (_target.localScale != _written) _baseScale = _target.localScale;
        _time += dt;
        float k = Mathf.Clamp01(_time / _duration);
        _written = _baseScale * Mathf.Lerp(1f, _amount, UISkinSettings.EvaluatePunch(k));
        _target.localScale = _written;
        if (k >= 1f) Stop();
    }

    /// <summary>재생 중일 때만 원래 크기로 되돌린다. 멈춰 있으면 크기를 건드리지 않는다.</summary>
    public void Stop()
    {
        if (_time < 0f) return;
        _time = -1f;
        if (_target != null) _target.localScale = _baseScale;
    }
}
