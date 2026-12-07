using UnityEngine;

public class DungeonTeleporter : MonoBehaviour, IInteractable
{
    [SerializeField] private string DungeonSceneName = "BattleScene";

public bool Interact(GameObject interactor)
    {
        if (UnityNote.SceneLoader.IsLoading) return false;
        if (GameManager.Instance != null && !GameManager.Instance.SaveCurrentState()) return false;

        return UnityNote.SceneLoader.Load(DungeonSceneName);
    }

    public void OnFocused(GameObject interactor){}
    public void OnLostFocus(GameObject intreactor) {}
}
