using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 모든 NPC의 베이스 클래스. IInteractable을 구현합니다.
///
/// PlayerController.CheckForInteractable()이 매 프레임 OverlapCircle로 감지하고
/// OnFocused / OnLostFocus / Interact를 직접 호출합니다.
/// → Trigger 콜라이더 불필요. NPC에는 IInteractable 감지용 CircleCollider2D만 남겨두면 됩니다.
///
/// 하위 클래스 사용법:
///   public class ShopNPC : NPCBase
///   {
///       public override string InteractionPrompt => "E : 상점 열기";
///       public override bool Interact(GameObject interactor) { ... return true; }
///   }
/// </summary>
public class NPCBase : MonoBehaviour, IInteractable
{
    [Header("팝업 UI")]
    [SerializeField] protected PopupSystem popupSystem;

    [Header("NPC 표시 이름")]
    // Object.name(게임오브젝트 이름)을 가리지 않도록 displayName이다. 씬에는 옛 키 'name'으로 저장돼 있다.
    // 이 값이 UI 소리 창 키(PopupSystem.npcName)이므로 글자를 바꾸면 그 NPC 창 소리가 끊긴다.
    [SerializeField, FormerlySerializedAs("name")] public string displayName = "";

    [SerializeField] private string workshopId;
    [SerializeField] private Transform workshopActor;
    internal string WorkshopId => workshopId;
    internal Transform WorkshopActor => workshopActor;
    internal string WorkshopGreeting { get; set; }

    internal bool InteractWithGreeting(GameObject interactor)
    {
        if (string.IsNullOrWhiteSpace(WorkshopGreeting) || DialogueUI.Instance == null)
            return Interact(interactor);
        if (DialogueUI.Instance.IsPlaying) return false;
        DialogueUI.Instance.PlayGreeting(workshopActor.name, string.IsNullOrEmpty(displayName) ? workshopActor.name : displayName,
            WorkshopGreeting, () => { if (this != null && interactor != null) Interact(interactor); });
        return true;
    }

    // ─── IInteractable ────────────────────────────────────────────────
    public virtual string InteractionPrompt => "F : 상호작용";

    /// <summary>
    /// 플레이어가 E키를 눌렀을 때 호출됩니다.
    /// 서브클래스에서 override해서 대화/상점/스킬세팅 등 원하는 동작을 구현하세요.
    /// </summary>
    public virtual bool Interact(GameObject interactor)
    {
        popupSystem?.ShowPopup();
        return true;
    }

    /// <summary>
    /// PlayerController가 이 NPC를 가장 가까운 대상으로 선택했을 때 호출됩니다.
    /// F 아이콘은 PlayerController가 모든 IInteractable에 공통 표시하므로 여기서는 별도 처리하지 않습니다.
    /// </summary>
    public virtual void OnFocused(GameObject interactor)
    {
        // F 아이콘은 PlayerController가 실제 선택한 대상 하나에만 공통으로 표시한다.
    }

    /// <summary>
    /// 플레이어가 범위를 벗어나거나 더 가까운 다른 대상이 생겼을 때 호출됩니다.
    /// 기본 동작: 아이콘 숨김 + 팝업 닫기
    /// </summary>
    public virtual void OnLostFocus(GameObject interactor)
    {
        popupSystem?.HidePopup();
    }

    // ─── 기존 호환 ────────────────────────────────────────────────────
    /// <summary>기존 코드에서 InteractNPC()를 직접 호출하던 곳과의 호환.</summary>
    public void InteractNPC() => Interact(null);
}
