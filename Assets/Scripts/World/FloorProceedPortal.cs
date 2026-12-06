using UnityEngine;

public class FloorProceedPortal : MonoBehaviour, IInteractable
{
    private bool departing;

    public string InteractionPrompt => "Proceed to Next Floor";

    private void Awake()
    {
        // 프리팹의 BoxCollider2D도 재사용해야 감지되는 콜라이더에 따라 F 아이콘 높이가 바뀌지 않는다.
        var col = GetComponent<Collider2D>();
        if (col == null)
        {
            var circle = gameObject.AddComponent<CircleCollider2D>();
            circle.radius = 0.5f; // 동적 생성 시 기본값 할당
            col = circle;
        }
        col.isTrigger = true;

        var rb = GetComponent<Rigidbody2D>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        // 상호작용 레이어가 존재하면 설정, 없으면 Default 사용
        int interactableLayer = Layers.Interactable;
        gameObject.layer = interactableLayer != -1 ? interactableLayer : Layers.Default;
    }

    /// <summary>
    /// 엘리트·보스 방이 클리어되면 다음 층 포탈을 연다. 방 안에 미리 놓은 포탈이면 켜고, 프리팹이면 방 중앙에 만들고,
    /// 비어 있으면 이 컴포넌트만 단 포탈을 방 중앙에 만든다.
    /// </summary>
    internal static void OpenFor(GameObject portalObject, RoomInstance room)
    {
        Vector3 center = room.transform.position + (Vector3)room.centerOffset;
        if (portalObject == null)
        {
            var portal = new GameObject("FloorProceedPortal");
            portal.transform.position = center;
            portal.AddComponent<FloorProceedPortal>();
        }
        else if (portalObject.scene.IsValid()) portalObject.SetActive(true);
        else Instantiate(portalObject, center, Quaternion.identity);
    }

    public bool Interact(GameObject interactor)
    {
        if (departing || GameManager.Instance == null || !GameManager.Instance.GoToNextFloor()) return false;

        PolishFeedback.PlaySound(FeedbackCue.PortalArrive, transform.position);
        departing = true;
        foreach (var col in GetComponents<Collider2D>()) col.enabled = false;
        if (TryGetComponent<AmbientOutlinePulse>(out var outline))
        {
            outline.SetOpen(false);
            Destroy(gameObject, outline.FadeDuration);
        }
        else Destroy(gameObject);
        return true;
    }
    public void OnFocused(GameObject interactor){}
    public void OnLostFocus(GameObject interactor){}
}
