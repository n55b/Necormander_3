#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using UnityEngine;
using UnityEngine.EventSystems;

// 포인터·선택 훅 하나. WorkshopUI.Hover는 enter·select에 설명 칸을 달고(마우스 올림과 키보드 선택),
// RoomWorkshopWindow.HintOn은 enter·exit에 상태 줄 안내를 단다(떠나거나 꺼지면 원래 문구로). 지도 버튼은 키보드 선택에 반응하지 않는다.
internal sealed class WorkshopHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
{
    internal Action enter, exit, select;
    public void OnPointerEnter(PointerEventData _)=>enter?.Invoke();
    public void OnPointerExit(PointerEventData _)=>exit?.Invoke();
    public void OnSelect(BaseEventData _)=>select?.Invoke();
    private void OnDisable()=>exit?.Invoke();
}
#endif
