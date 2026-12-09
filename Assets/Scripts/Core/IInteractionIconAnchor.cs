using UnityEngine;

/// <summary>
/// 상호작용 대상이 F 아이콘을 띄울 지점을 직접 알려줄 때 구현한다.
/// 구현하지 않은 대상은 기존처럼 콜라이더(또는 월드 UI) 위에 아이콘이 뜬다.
/// </summary>
public interface IInteractionIconAnchor
{
    /// <summary>
    /// 아이콘의 '아래 끝'이 놓일 월드 좌표(보통 스프라이트 상단 가운데)를 돌려준다.
    /// false 를 돌려주면 기본 위치 계산을 사용한다.
    /// </summary>
    bool TryGetInteractionIconBase(out Vector3 worldPoint);
}
