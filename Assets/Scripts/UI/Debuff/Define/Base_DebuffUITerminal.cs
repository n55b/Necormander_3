using UnityEngine;

/// <summary>
/// 유닛 머리 위 상태이상 아이콘 표시의 진입점.
///
/// 구 DebuffStackType(취약/상처/부식/골절) 오버로드는 삭제됐다.
/// 상태이상은 StatusType 하나로 일원화한다. 스택을 갖는 상태이상(비폭)도
/// value 로 스택 수를 넘기면 되므로 별도 타입이 필요 없다.
/// </summary>
public abstract class Base_DebuffUITerminal : MonoBehaviour
{
    public abstract void UpdateUI(StatusType type, float value);
    public abstract void RemoveIcon(StatusType type);
    public abstract void RemoveAll();

    /// <summary>
    /// 교대 진입 일격 예고(26/12/04): 교대 준비 + 반경 안이면, 들어올 소환수(incoming)가 터뜨릴 반응형 아이콘을 강조한다. on=false 면 끈다.
    /// 머리 위 아이콘이 없는 유닛(플레이어)은 아무것도 안 한다.
    /// </summary>
    public virtual void SetBurstHighlight(StatusType incoming, bool on) { }
}
