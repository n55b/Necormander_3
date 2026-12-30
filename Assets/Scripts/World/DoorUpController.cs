using UnityEngine;

public class DoorUpController : MonoBehaviour
{
    [SerializeField] private GameObject openDoor;
    [SerializeField] private GameObject closeDoor;
    [SerializeField] private PortalDoorVisual portalVisual;

    [Tooltip("문이 벽 방향에 맞춰 회전돼도(MapGenerator가 Door Up을 90/180/-90도 돌려서 재사용) " +
             "회전하지 않고 항상 똑바로 서 있을 자식 오브젝트 이름. 위치는 벽 방향을 따라가고 회전만 고정된다.")]
    [SerializeField] private string[] keepUprightChildNames = { "DoorDownObject" };

    private Collider2D[] barriers;
    internal static readonly System.Collections.Generic.HashSet<DoorUpController> Closed = new();
    internal Collider2D[] Barriers => barriers ??= closeDoor != null ? closeDoor.GetComponentsInChildren<Collider2D>(true) : System.Array.Empty<Collider2D>();
    private void OnEnable() => PublishBarrier(closeDoor != null && closeDoor.activeSelf);
    private void OnDisable() => PublishBarrier(false);
    private void PublishBarrier(bool blocked)
    {
        if (!(blocked ? Closed.Add(this) : Closed.Remove(this))) return;
        var atmosphere=WorldAtmosphere.Current;
        if(atmosphere!=null && atmosphere.Floor!=null) atmosphere.Floor.DoorChanged(this,blocked);
    }

    private void Awake()
    {
        KeepChildrenUpright();
        // 맵 생성 직후 연결된 문은 열려 있다. 전투가 시작되면 CloseDoor가 장벽을 켠다.
        if (portalVisual != null)
        {
            closeDoor.SetActive(false);
            openDoor.SetActive(true);
            portalVisual.SetOpen(true);
        }
    }

    private void KeepChildrenUpright()
    {
        if (keepUprightChildNames == null) return;
        foreach (var childName in keepUprightChildNames)
        {
            if (string.IsNullOrEmpty(childName)) continue;
            Transform child = transform.Find(childName);
            if (child != null) child.rotation = Quaternion.identity;
        }
    }
    
    private bool _closed;

    /// <param name="delay">비석이 다시 솟기까지 기다리는 시간(초). 문이 여러 개인 방에서 하나씩 나타나게 한다.</param>
    public void OpenDoor(float delay = 0f)
    {
        bool reopened = _closed;
        _closed = false;
        closeDoor.SetActive(false);
        openDoor.SetActive(true);
        PublishBarrier(false);
        KeepChildrenUpright();
        if (portalVisual == null) { if (reopened) PlayOpenFeedback(); }
        else if (reopened) portalVisual.Appear(delay, PlayOpenFeedback);
        else portalVisual.SetOpen(true);
    }

    public void CloseDoor()
    {
        _closed = true;
        openDoor.SetActive(false);
        // 비석 문은 전투 동안 비석도 장벽도 두지 않는다. 폭 4짜리 장벽이 넓은 바닥 한가운데 서서 옆·뒤 틈에 플레이어가 끼었다.
        // 방을 가두는 것은 방의 울타리·지형이고, 방 이동은 DoorController 의 트리거가 꺼져서 막힌다.
        bool blocked = portalVisual == null;
        closeDoor.SetActive(blocked);
        PublishBarrier(blocked);
        if (portalVisual != null) portalVisual.Vanish();
    }

    private void PlayOpenFeedback()
    {
        if (PolishFeedback.Player != null && (PolishFeedback.Player.transform.position - transform.position).sqrMagnitude < 225f)
            PolishFeedback.Play(FeedbackCue.DoorOpen, transform.position, Vector2.up);
    }
}
