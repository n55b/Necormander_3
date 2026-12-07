using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 화면 전체를 덮는 검은 커튼(ScreenFadeCanvas)의 페이드. 문·지도 이동이 FullScreenFader.FadeOutIn(신호, 콜백)으로 직접 부른다.
///
/// 연출의 양(시간/유지/색/커브)은 반응 목록의 줄마다 있고, 부르는 쪽이 신호 이름으로 줄을 고른다.
/// 내부의 '보이는 정도'(1 = 화면 보임)는 커튼 알파의 반대다 — 화면이 사라진다 = 커튼이 나타난다.
/// </summary>
[DisallowMultipleComponent]
public class Fader : MonoBehaviour
{
    [System.Serializable]
    public class Reaction
    {
        [Tooltip("이 줄이 어느 페이드에 대한 설정인지. 커튼은 신호를 듣지 않고, 문·지도 이동이 직접 부르면서 " +
                 "이 이름으로 줄을 찾아 아래 수치만 쓴다.")]
        public FadeSignal signal = FadeSignal.방이동;

        [Tooltip("사라지거나 나타나는 데 걸리는 시간(초).")]
        public float duration = 0.3f;

        [Tooltip("완전히 가려진 채로 머무는 시간(초). 이 사이에 부르는 쪽의 암전 콜백이 불린다.")]
        public float holdDuration = 0.1f;

        [Tooltip("빨라졌다 느려지는 모양. 기본은 부드러운 EaseInOut.")]
        public AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Tooltip("커튼 색. 흰 페이드/붉은 페이드용.")]
        public Color color = Color.black;
    }

    [Tooltip("페이드 종류별 수치. 부르는 코드가 종류 이름으로 줄을 찾아 그 수치로 페이드한다.\n" +
             "줄이 없으면 경고와 함께 맨 윗줄을 쓴다.")]
    [SerializeField] private List<Reaction> reactions = new List<Reaction> { new Reaction() };

    private static readonly Reaction Fallback = new Reaction();

    // DungeonLayoutCheck가 이름으로 읽어 지도 이동 페이드가 끝났는지 본다.
    private Coroutine _running;
    private System.Action _onInterrupted;

    // 보이는 정도. 1 = 화면 보임, 0 = 암전. 커튼이 없을 때(검사가 빈 오브젝트에 붙일 때)의 출발점이기도 하다.
    private float _visible = 1f;

    /// <summary>화면 전체 페이드는 세상에 하나뿐이므로 Fader도 하나만 두고 모두가 공유한다.
    /// 검은 커튼(씬이 바뀌어도 안 죽음) 위에 얹혀 있어서, 이걸 부른 오브젝트가 도중에 파괴돼도 페이드가 끝까지 돈다.
    /// 양은 ScreenFadeCanvas 프리팹의 Fader 반응 목록에서 조절한다.
    ///
    /// 이 씬에 ScreenFadeCanvas를 안 넣어뒀으면 null. 부르는 쪽은 반드시 null이어도 '할 일'은 하도록 짜야 한다
    /// (연출만 생략, 이동/로드는 정상 수행 — 검은 화면에 갇히는 것보다 낫다).</summary>
    public static Fader FullScreenFader
    {
        get
        {
            var ctrl = ScreenCurtain.Instance;
            if (ctrl == null)
            {
                if (!_warnedNoCurtain && Application.isPlaying)
                {
                    _warnedNoCurtain = true;
                    Debug.LogWarning("[Fader] 이 씬에 ScreenFadeCanvas가 없어서 화면 페이드가 생략된다. " +
                                     "Assets/Prefabs/UI/ScreenFadeCanvas 프리팹을 씬에 하나 넣어라.");
                }
                return null;
            }

            var f = ctrl.GetComponent<Fader>();
            if (f == null) f = ctrl.gameObject.AddComponent<Fader>(); // 프리팹에 빠져 있어도 기본 줄로 페이드한다
            return f.isActiveAndEnabled ? f : null;
        }
    }

    private static bool _warnedNoCurtain;

    private void OnDisable()
    {
        // 도중에 꺼지면 코루틴이 죽으면서 반투명인 채로 굳는다. 암전인 채 방치하지 않도록 화면을 드러내고 끝낸다.
        if (_running != null)
        {
            Interrupt();
            SetVisibleInstant(true, Row(FadeSignal.없음));
        }
    }

    /// <summary>이 종류의 설정 줄을 찾는다. 없으면 맨 윗줄로 폴백하되 반드시 경고한다 —
    /// 조용히 딴 줄 수치로 도는 게 제일 찾기 힘든 사고다(0.1초 암전 사이에 보스가 튀어나오는 식).</summary>
    public float FadeDuration(FadeSignal signal) => Row(signal).duration;

    private Reaction Row(FadeSignal signal)
    {
        foreach (var r in reactions)
        {
            if (r != null && r.signal == signal) return r;
        }

        if (signal != FadeSignal.없음)
        {
            Debug.LogWarning($"[Fader] '{name}'의 반응 목록에 '{signal}' 줄이 없어서 맨 윗줄 수치로 대신한다. " +
                             $"ScreenFadeCanvas의 Fader에 '{signal}' 줄을 추가해라.", this);
        }
        return reactions.Count > 0 && reactions[0] != null ? reactions[0] : Fallback;
    }

    /// <summary>어느 신호의 줄로 할지 고르고, 텔레포트처럼 런타임 대상이 필요한 일을 암전 순간에 끼워넣는다.
    /// 커튼이 이미 쓰이는 중이면 앞 페이드를 끊고(onInterrupted) 새로 시작한다.</summary>
    public void FadeOutIn(FadeSignal signal, System.Action onBlackoutCallback, System.Action onCompleteCallback = null, System.Action onInterrupted = null)
        => Play(FadeOutInRoutine(Row(signal), onBlackoutCallback, onCompleteCallback), onInterrupted);

    private void Interrupt()
    {
        if (_running == null) return;
        StopCoroutine(_running);
        _running = null;
        var cleanup = _onInterrupted;
        _onInterrupted = null;
        cleanup?.Invoke();
    }

    private void Play(IEnumerator routine, System.Action onInterrupted = null)
    {
        if (!isActiveAndEnabled) { onInterrupted?.Invoke(); return; }
        Interrupt();
        _onInterrupted = onInterrupted;
        _running = StartCoroutine(routine);
    }

    private IEnumerator FadeOutInRoutine(Reaction r, System.Action onBlackoutCallback, System.Action onCompleteCallback)
    {
        yield return FadeTo(0f, r);

        // 완전히 가려진 순간. '무슨 일이 일어날지'는 부르는 쪽이 들고 넘긴다 — Fader는 어떻게 보일지만 안다.
        // (Fader에 할 일을 꽂아두면 커튼을 모두가 공유하니 딴 페이드 때도 같이 터진다.)
        // 콜백의 예외는 기록만 한다. 여기서 코루틴이 멈추면 커튼이 검은 채 남고 완료 콜백(문 이동의 입력 복구)이 불리지 않는다.
        try { onBlackoutCallback?.Invoke(); }
        catch (System.Exception e) { Debug.LogException(e, this); }

        if (r.holdDuration > 0f && PolishFeedback.ExistingEnabled(ExistingFeedbackCue.Fade))
        {
            float t = 0f;
            while (t < r.holdDuration && PolishFeedback.ExistingEnabled(ExistingFeedbackCue.Fade)) { t += Time.unscaledDeltaTime; yield return null; }
        }

        yield return FadeTo(1f, r);
        _running = null;
        _onInterrupted = null;
        onCompleteCallback?.Invoke();
    }

    /// <summary>순수 보간만. 완료 처리는 밖(FadeOutInRoutine)에서 한다.
    /// 시간은 항상 unscaled: 히트스톱/일시정지 중에도 페이드는 흘러야 하고, 안 그러면 화면이 검은 채로 멈춘다.</summary>
    private IEnumerator FadeTo(float goalVisible, Reaction r)
    {
        CanvasGroup curtain = ResolveCurtain(r);
        SetBlocking(goalVisible, curtain);

        // 내 기억(_visible)이 아니라 커튼의 '실제' 상태에서 이어간다.
        // 안 그러면 남(SceneLoader 등)이 깜깜하게 해둔 화면을 물려받을 때 한 번 번쩍인다.
        float start = curtain != null ? 1f - curtain.alpha : _visible;
        float t = 0f;
        while (t < r.duration && r.duration > 0f && PolishFeedback.ExistingEnabled(ExistingFeedbackCue.Fade))
        {
            t += Time.unscaledDeltaTime;
            Apply(Mathf.LerpUnclamped(start, goalVisible, r.curve.Evaluate(Mathf.Clamp01(t / r.duration))), curtain);
            yield return null;
        }
        Apply(goalVisible, curtain);
    }

    /// <summary>씬의 검은 커튼. ScreenFadeCanvas가 없으면 null이고 페이드는 시간만 흐른다.</summary>
    private CanvasGroup ResolveCurtain(Reaction r)
    {
        var ctrl = ScreenCurtain.Instance;
        if (ctrl == null) return null;

        ctrl.SetColor(r.color); // 색은 신호마다 다를 수 있어서 매번 맞춰준다
        return ctrl.Group;
    }

    private void SetVisibleInstant(bool visible, Reaction r)
    {
        CanvasGroup curtain = ResolveCurtain(r);
        SetBlocking(visible ? 1f : 0f, curtain);
        Apply(visible ? 1f : 0f, curtain);
    }

    /// <summary>visible(1=보임)을 커튼 알파로 칠한다. 커튼이라 반대로 뒤집는다.</summary>
    private void Apply(float visible, CanvasGroup curtain)
    {
        _visible = visible;
        if (curtain != null) curtain.alpha = 1f - visible; // 화면이 사라진다 = 커튼이 나타난다
    }

    /// <summary>암전 중엔 뒤쪽 버튼이 안 눌려야 한다. 페이드 시작 시점에 바로 확정한다.</summary>
    private void SetBlocking(float goalVisible, CanvasGroup curtain)
    {
        if (curtain != null) curtain.blocksRaycasts = goalVisible <= 0.5f;
    }

    [ContextMenu("Test - FadeOutIn")]
    private void TestFadeOutIn() => FadeOutIn(FadeSignal.방이동, null);
}
