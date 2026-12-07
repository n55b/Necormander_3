using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class RoomConnectivity
{
    internal static bool IsCardinal(Vector2Int direction) => Mathf.Abs(direction.x) + Mathf.Abs(direction.y) == 1;
    internal static bool IsTerminalEncounter(RoomType type) => type is RoomType.Elite or RoomType.Boss;

    public static bool TryGetFacingAnchors(RoomInstance a, RoomInstance b, bool requireUnused,
        out RoomAnchor anchorA, out RoomAnchor anchorB)
    {
        anchorA = anchorB = null;
        if (a == null || b == null) return false;

        Vector2Int direction = b.gridPosition - a.gridPosition;
        if (!IsCardinal(direction)) return false;

        anchorA = a.anchors.FirstOrDefault(anchor => anchor != null &&
            anchor.direction == direction && (!requireUnused || !anchor.isUsed));
        anchorB = b.anchors.FirstOrDefault(anchor => anchor != null &&
            anchor.direction == -direction && (!requireUnused || !anchor.isUsed));
        return anchorA != null && anchorB != null;
    }

    /// <summary>배치 계획의 문 짝짓기. 두 방이 맞닿고 서로 마주 보는 문 방향을 가졌을 때만 문 하나가 된다.
    /// 생성(DungeonLayoutPlanner)과 검사(RoomTilemapCheck)가 같은 규칙을 쓴다.</summary>
    internal static List<DungeonLayout.Door> PairDoors(IReadOnlyList<DungeonLayout.Room> rooms)
    {
        var doors = new List<DungeonLayout.Door>();
        for (int i = 0; i < rooms.Count; i++)
        {
            for (int j = i + 1; j < rooms.Count; j++)
            {
                var direction = rooms[j].Cell - rooms[i].Cell;
                if (IsCardinal(direction) && rooms[i].Doors.Contains(direction) &&
                    rooms[j].Doors.Contains(-direction))
                    doors.Add(new DungeonLayout.Door(i, j));
            }
        }
        return doors;
    }

    /// <summary>0번(스폰) 방에서 문을 따라 모든 방에 닿는지. stopAtEncounters면 엘리트·보스 방에는 닿되
    /// 그 너머로는 지나가지 않는다(일반·보스 층). 튜토리얼·엘리트 아레나는 끊지 않는다.</summary>
    internal static bool HasAccess(IReadOnlyList<DungeonLayout.Room> rooms, IReadOnlyList<DungeonLayout.Door> doors,
        bool stopAtEncounters)
    {
        var neighbors = rooms.Select(_ => new List<int>()).ToArray();
        foreach (var door in doors)
        {
            neighbors[door.From].Add(door.To);
            neighbors[door.To].Add(door.From);
        }
        var visited = new HashSet<int> { 0 };
        var queue = new Queue<int>();
        queue.Enqueue(0);
        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            if (stopAtEncounters && IsTerminalEncounter(rooms[index].Type)) continue;
            foreach (int next in neighbors[index])
                if (visited.Add(next)) queue.Enqueue(next);
        }
        return visited.Count == rooms.Count;
    }

    /// <summary>들어가면 전투가 걸리는 방(중앙 전투 트리거를 다는 방). 나머지(생성·상점·강화 상점·보상)는 입장 즉시 이벤트를 연다.</summary>
    internal static bool IsCombat(RoomType type) => type is RoomType.Normal or RoomType.Elite or RoomType.Boss or RoomType.Augment;
}
