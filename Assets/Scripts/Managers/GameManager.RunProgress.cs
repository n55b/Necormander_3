using UnityEngine;

public partial class GameManager
{
    private const float DefaultCheckpointHP = 10f;
    private SaveData _loadedSaveData;
    private CharacterHealth _runPlayerHealth;
    // 세이브를 레지스트리 없이 불러왔으면 성장 상태가 비어 있다. 이 상태로 저장하면 원본 체크포인트를 덮으므로 막는다.
    private bool _saveBlocked;

    private void InitializeRunGrowth()
    {
        bool hasSave = _loadedSaveData != null;
        var registry = dataManager != null ? dataManager.GET_GROWTH_REGISTRY() : null;
        _saveBlocked = hasSave && registry == null;
        if (_saveBlocked)
            Debug.LogError("[GameManager] GrowthRegistry가 없어 세이브를 복원하지 못했습니다. 원본을 덮지 않도록 저장을 막습니다.");

        inventoryManager?.Initialize(hasSave);
        playerSkillInventoryManager?.Initialize();
        if (hasSave)
        {
            inventoryManager?.LoadFromData(_loadedSaveData, registry);
            playerSkillInventoryManager?.LoadFromData(_loadedSaveData, registry);
        }

        itemPouch?.Initialize(hasSave, registry);
        if (hasSave) itemPouch?.LoadFromData(_loadedSaveData, registry);
        RestaurantRun.Initialize(_loadedSaveData, currentFloor);
    }

    private void RestoreRunHealth()
    {
        _runPlayerHealth = playerController.GetComponentInChildren<CharacterHealth>();
        // Equipment and pouch stat modifiers have already been applied by SpawnPlayer.
        if (_runPlayerHealth != null && _loadedSaveData != null)
            _runPlayerHealth.SetHP(_loadedSaveData.playerHP);
        _loadedSaveData = null;
    }

    public bool SaveCurrentState() => TrySaveRunAtFloor(currentFloor);

    private bool TrySaveRunAtFloor(int floor)
    {
        var data = new SaveData
        {
            currentFloor = floor,
            // 같은 층 저장은 지금 지도를, 다음 층·던전 입장은 새 지도를 정해 둔다. 다음 씬은 이 값으로 만든다(SavedLayoutSeed).
            layoutSeed = floor == currentFloor && mapGenerator != null && mapGenerator.LastLayoutSeed is int now && now != 0
                ? now : Random.Range(1, int.MaxValue),
            playerHP = _runPlayerHealth != null ? _runPlayerHealth.CurHP : DefaultCheckpointHP
        };

        inventoryManager?.SaveToData(data);
        playerSkillInventoryManager?.SaveToData(data);
        itemPouch?.SaveToData(data);
        RestaurantRun.SaveToData(data);
        // 두 포털(DungeonTeleporter·FloorProceedPortal)이 모두 여기를 지나므로 실패 안내는 한 곳에서 낸다. 포털은 남아 다시 시도할 수 있다.
        if (_saveBlocked || !SaveSystem.Save(data))
        {
            FloatingTextManager.ShowOnPlayer("저장하지 못했습니다. 잠시 후 다시 시도하세요", Color.yellow);
            return false;
        }
        return true;
    }
}
