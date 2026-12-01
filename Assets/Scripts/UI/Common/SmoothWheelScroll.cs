using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// 설명 스크롤의 휠 이동. 휠 한 칸 = 내용 글의 한 줄이고, 목표까지 실제 시간으로 짧게 미끄러진다(상점이 시간을 멈춰도 동작).
/// ScrollRect의 휠 이동만 끄고(감도 0) 드래그·스크롤바·끝 고정은 ScrollRect가 그대로 맡는다.
/// 다른 코드가 위치를 바꾸면(Setup의 맨 위 복귀, 드래그) 진행 중인 이동을 버린다.
/// </summary>
[RequireComponent(typeof(ScrollRect))]
public class SmoothWheelScroll : MonoBehaviour, IScrollHandler
{
    private const float LinesPerNotch = 1f;
    private const float EaseTime = .035f; // 지수 감속 시간 상수. 약 0.1초에 목표의 95%에 닿는다.

    private ScrollRect scroll;
    private float target, written;
    private bool moving;

    public static void Attach(ScrollRect scroll)
    {
        if (scroll != null && !scroll.TryGetComponent<SmoothWheelScroll>(out _)) scroll.gameObject.AddComponent<SmoothWheelScroll>();
    }

    private void Awake()
    {
        scroll = GetComponent<ScrollRect>();
        scroll.scrollSensitivity = 0f;
    }

    private void OnDisable() => moving = false;

    public void OnScroll(PointerEventData eventData)
    {
        if (scroll.content == null || !scroll.vertical) return;
        float range = Range();
        if (range <= 0f) return;
        // 입력 모듈은 휠 한 칸을 scrollDeltaPerTick(기본 6)으로 보낸다.
        float tick = EventSystem.current != null && EventSystem.current.currentInputModule is InputSystemUIInputModule module &&
            module.scrollDeltaPerTick > 0f ? module.scrollDeltaPerTick : 6f;
        float notches = eventData.scrollDelta.y / tick;
        scroll.StopMovement(); // 드래그를 놓은 뒤의 관성 이동이 남아 있으면 휠이 넘겨받는다(아니면 바깥 변경으로 읽혀 휠이 버려진다).
        if (!moving) target = scroll.verticalNormalizedPosition;
        target = Mathf.Clamp01(target + notches * LinesPerNotch * LineHeight() / range);
        written = scroll.verticalNormalizedPosition;
        moving = true;
    }

    private void LateUpdate()
    {
        if (!moving) return;
        float now = scroll.verticalNormalizedPosition, range = Range();
        if (range <= 0f || Mathf.Abs(now - written) * range > .5f) { moving = false; return; }
        float next = Mathf.Lerp(now, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / EaseTime));
        if (Mathf.Abs(next - target) * range < .5f) { next = target; moving = false; }
        scroll.verticalNormalizedPosition = next;
        written = scroll.verticalNormalizedPosition;
    }

    private float Range() => scroll.content.rect.height - (scroll.viewport != null ? scroll.viewport : (RectTransform)transform).rect.height;

    /// <summary>내용 글의 줄 간격(캔버스 논리 픽셀). 두 줄 이상이면 줄 간격 설정(lineSpacing)까지 든 기준선 사이 거리.</summary>
    private float LineHeight()
    {
        var text = scroll.content.GetComponentInChildren<TMP_Text>();
        if (text == null) return 14f;
        var info = text.textInfo;
        if (info == null || info.lineCount == 0) return text.fontSize * 1.2f;
        float pitch = info.lineCount > 1 ? info.lineInfo[0].baseline - info.lineInfo[1].baseline : 0f;
        return pitch > 0f ? pitch : info.lineInfo[0].lineHeight;
    }
}
