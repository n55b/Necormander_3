using UnityEngine;

/// <summary>
/// 야전식당 방(RoomType.Restaurant). 전투 없는 특수방이라 들어오면 바로 클리어(문이 닫히지 않는다)하고, 방 가운데에 요리사를 세운다.
/// 전용 방 프리팹이 없으면 보상방 모양을 빌리고(RoomPrefabDataSO), RoomInstance.Initialize가 Adopt로 방 이벤트를 이것으로 바꾼다.
/// </summary>
public class RestaurantRoomEvent : MonoBehaviour, IRoomEvent
{
    private RestaurantNPC _cook;
    private RoomInstance _room;

    /// <summary>빌린 방(보상방 등)의 다른 방 이벤트와 보상 상자를 걷고 식당 이벤트를 붙인다. 이미 식당 방이면 그대로.</summary>
    public static RestaurantRoomEvent Adopt(RoomInstance room)
    {
        var existing = room.GetComponent<RestaurantRoomEvent>();
        if (existing != null) return existing;
        foreach (var behaviour in room.GetComponents<MonoBehaviour>())
            if (behaviour is IRoomEvent) DestroyImmediate(behaviour);
        foreach (var box in room.GetComponentsInChildren<EliteRewardBox>(true)) box.gameObject.SetActive(false);
        return room.gameObject.AddComponent<RestaurantRoomEvent>();
    }

    private void Start()
    {
        _room = GetComponent<RoomInstance>();
        EnsureCook();
    }

    public void OnPlayerEnter(RoomInstance room)
    {
        _room = room;
        EnsureCook();
        RestaurantRun.BeginFloor(GameManager.Instance != null ? GameManager.Instance.currentFloor : 1);
        if (room != null && !room.isCleared) room.MarkCleared();   // 문이 닫히지 않게(상점과 같다)
        if (_cook != null) _cook.OnRoomEntered();
    }

    public void OnRoomCleared(RoomInstance room) { }

    private void EnsureCook()
    {
        if (_cook != null) return;
        var rules = RestaurantData.Rules;
        if (rules == null || rules.cookPrefab == null)
        {
            Debug.LogWarning("[Restaurant] 식당 규칙에 요리사 프리팹이 없습니다. 식당 방에 요리사가 서지 않습니다.");
            return;
        }
        var room = _room != null ? _room : GetComponent<RoomInstance>();
        Vector3 center = room != null ? room.transform.position + (Vector3)room.centerOffset : transform.position;
        var go = Instantiate(rules.cookPrefab, center, Quaternion.identity, transform);
        go.name = "RestaurantCook";
        if (!go.TryGetComponent(out _cook)) _cook = go.AddComponent<RestaurantNPC>();
    }
}
