using System.Collections.Generic;

[System.Serializable]
public class SaveData
{
    // v2 uses asset names for equipment and summon references. Preserve JSON field names.
    public const int CURRENT_VERSION = 2;

    public int saveVersion = CURRENT_VERSION;

    public int currentFloor;
    // 그 층 지도의 배치 시드. 이어하기가 같은 지도를 다시 만든다. 0 = 없음(필드가 없던 세이브는 새 무작위 지도).
    public int layoutSeed;
    public float playerHP;
    public int gold;
    public List<CoreSlotSaveData> slots = new List<CoreSlotSaveData>();
    public List<TreasureSaveData> treasures = new List<TreasureSaveData>();

    public EquipmentSaveData equipment; // 착용 장비 한 자루. null = 없음(스킬은 장비로만 얻으므로 초반엔 null).

    // The pouch restores owned copies in order. Earlier v2 files can include empty strings and a slot count.
    public int pouchSlotCount;
    public List<string> pouchItemNames = new List<string>();
    // [아이템 성장 목표] 아이템(세이브 이름)마다 진행도. 두 목록은 같은 순서다. 필드가 없던 세이브는 빈 목록으로 읽혀 0부터 센다(26/12/09).
    public List<string> pouchGoalItems = new List<string>();
    public List<float> pouchGoalProgress = new List<float>();
    // [아이템 목숨] 이번 판에 잃은 목숨 수(26/12/09). 필드가 없던 세이브는 0.
    public int pouchLivesLost;

    // [증강] 증강 방 보상으로 누적된 최대 체력. 페널티는 방 하나짜리라 저장할 게 없다.
    public float augmentMaxHpBonus;

    // [메인 소환수 강화] 보상방에서 올린 단계(0 ~ MAX_LEVEL). 로드 때 현재 최대치로 잘린다. 필드가 없던 세이브는 0 으로 읽혀 호환된다.
    public int mainSummonEnhanceLevel;

    // [소환수 2슬롯] 2번째 칸의 강화 단계와 활성 슬롯. 필드가 없던 세이브는 0 으로 읽혀 호환된다.
    public int secondSummonEnhanceLevel;
    public int activeSummonSlot;

    // [야전식당] 버프 요리·이번 층 식사·특산 재료·처치 수. 필드가 없던 세이브는 null로 읽히고 새 런 상태로 시작한다.
    public RestaurantRunSaveData restaurant;
}

[System.Serializable]
public class EquipmentSaveData
{
    public string equipmentSOName;                          // EquipmentSO 에셋 이름
    public int enhanceLevel;                                // 쓰기만 한다. 불러올 때 장비의 upgradeStage로 다시 정한다(JSON 필드 유지)
    public float serendipityElapsed;
    public float moveBuffRemaining;
}

[System.Serializable]
public class CoreSlotSaveData
{
    // Asset names distinguish variants that share a CommandData value.
    public string equippedMinionName;
    // 퇴역: 읽고 무시. 옛 v2 세이브에 들어 있고 세이브 호환 검사 픽스처가 quantity = 1을 쓰므로 선언만 남긴다.
    // (칸 파괴·마리 수는 없어졌다. 퇴역한 equippedThrowAbilityName·evolutionIndex 키는 JsonUtility가 무시한다.)
    public bool isShattered;
    public int quantity;
}

[System.Serializable]
public class TreasureSaveData
{
    public string treasureSOAddress; // TreasureSO name or itemName
    public int stackCount;
}
