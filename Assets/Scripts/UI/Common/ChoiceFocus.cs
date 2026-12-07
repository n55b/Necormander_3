using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 고르기 창(보상·마을 소환수·강화 상점이 쓰는 RewardSelectionUI)의 강조를 EventSystem 선택 하나로 모은다.
// 열면 창 자신(그림 없는 이 컴포넌트)이 선택을 쥐어 어떤 카드도 강조되지 않는다. 이 상태에서 방향키·WASD·패드 이동(OnMove)이
// 오면 첫 조작부를 고르고, 그다음부터는 조작부의 Navigation대로 옮긴다. 마우스를 올린 조작부가 곧 선택이고 떠나면 창으로 돌아간다
// (UIHoverMotion이 Hover·Leave를 부르고 이 창 안에서는 호버를 따로 그리지 않는다). 클릭과 Submit은 선택된 조작부가 그대로 받는다.
// 창 바탕 클릭: 창이 선택을 쥐고 있으면 ISelectHandler를 찾아 올라온 입력 모듈이 여기서 멈춘다. 카드가 선택된 채 바탕을 누르면
// 입력 모듈(m_DeselectOnBackgroundClick)이 선택을 null로 비우므로 LateUpdate가 창으로 되돌린다. null이면 방향키가 갈 곳이 없다.
// 게임 전체에 '호버 = 선택'을 걸지 않는 이유: 선택된 HUD 버튼은 Submit(엔터·패드)에 눌리고, 입력칸은 선택이 옮겨지면 편집이 끝난다.
[DisallowMultipleComponent]
public sealed class ChoiceFocus : MonoBehaviour, IMoveHandler, ISelectHandler
{
    private Selectable first;

    // 창을 연 뒤 부른다. first는 첫 방향키가 고를 조작부다(보상 창은 첫 카드, 카드가 없으면 건너뛰기).
    public static void Open(GameObject panel, Selectable first)
    {
        if (panel == null) return;
        if (!panel.TryGetComponent(out ChoiceFocus focus)) focus = panel.AddComponent<ChoiceFocus>();
        focus.first = first;
        // 호버를 선택으로 바꾸는 쪽은 UIHoverMotion이다. 보통 PixelArtUpscaleRig가 0.2초마다 붙이지만 열자마자 올린 마우스도 받게 여기서 먼저 붙인다.
        foreach (var control in panel.GetComponentsInChildren<Selectable>(true))
            if (!control.TryGetComponent<UIHoverMotion>(out _)) control.gameObject.AddComponent<UIHoverMotion>();
        focus.Rest();
    }

    // 선택을 창 자신에게 돌린다. 보이는 강조가 없다.
    private void Rest()
    {
        var events = EventSystem.current;
        if (events != null && !events.alreadySelecting) events.SetSelectedGameObject(gameObject);
    }

    internal void Hover(Selectable control)
    {
        if (control != null && control.IsInteractable()) control.Select();
    }

    // 다른 조작부로 바로 옮겨 가면 Leave 뒤 Hover가 이어 와 그쪽이 선택된다.
    internal void Leave(GameObject control)
    {
        var events = EventSystem.current;
        if (events != null && events.currentSelectedGameObject == control) Rest();
    }

    // 창이 선택을 쥐고 있을 때만 온다(조작부가 선택되면 그 조작부가 이동을 받는다). Use로 같은 프레임의 Submit을 넘긴다.
    public void OnMove(AxisEventData e)
    {
        if (first == null || !first.IsActive() || !first.IsInteractable()) return;
        first.Select();
        e.Use();
    }

    public void OnSelect(BaseEventData e) { }

    private void LateUpdate()
    {
        var events = EventSystem.current;
        if (events != null && events.currentSelectedGameObject == null) Rest();
    }

    // 닫힌 창이 선택을 쥔 채 남지 않게 한다. 다음 창·HUD의 방향키가 꺼진 창으로 가지 않는다.
    private void OnDisable()
    {
        var events = EventSystem.current;
        if (events == null || events.alreadySelecting) return;
        var selected = events.currentSelectedGameObject;
        if (selected != null && selected.transform.IsChildOf(transform)) events.SetSelectedGameObject(null);
    }
}
