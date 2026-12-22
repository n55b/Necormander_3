using UnityEngine;

public class DungeonTeleporter : MonoBehaviour, IInteractable, IInteractionIconAnchor
{
    [SerializeField] private string DungeonSceneName = "BattleScene";

    private PortalDoorVisual _visual;

    public bool Interact(GameObject interactor)
    {
        if (UnityNote.SceneLoader.IsLoading) return false;
        if (GameManager.Instance != null && !GameManager.Instance.SaveCurrentState()) return false;

        return UnityNote.SceneLoader.Load(DungeonSceneName);
    }

    public void OnFocused(GameObject interactor){}
    public void OnLostFocus(GameObject intreactor) {}

    // F 아이콘은 상호작용 콜라이더가 아니라 비석 그림 꼭대기 위에 띄운다.
    public bool TryGetInteractionIconBase(out Vector3 worldPoint)
    {
        if (_visual == null) _visual = GetComponentInChildren<PortalDoorVisual>();
        worldPoint = default;
        return _visual != null && _visual.TryGetPillarTop(out worldPoint);
    }
}
