using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// 통합 타일맵을 읽는 지형 질의(바닥·벽·물·발소리 색). 직렬화된 global* 타일맵 칸은 MapGenerator.cs에 두어 인스펙터 순서를 유지한다.
public partial class MapGenerator
{
    public TileBase GroundTileAt(Vector3 position) => globalGroundTilemap != null
        ? globalGroundTilemap.GetTile(globalGroundTilemap.WorldToCell(position)) : null;
    public Color FootstepColor(Vector3 position)
    {
        var settings=PolishFeedback.Catalog;
        if (settings==null) return Color.white;
        if (TryGetNearbyWater(position,out _)) return settings.waterColor;
        var tile=globalGroundTilemap!=null?globalGroundTilemap.GetTile(globalGroundTilemap.WorldToCell(position)):null;
        if (tile==null) return settings.dirtColor;
        // 발걸음마다 tile.name(새 문자열)을 읽지 않게 타일 종류별 판정을 한 번만 한다. 물 판정은 주변 칸이라 캐시하지 않는다.
        if (!_stoneTiles.TryGetValue(tile,out bool stone))
        {
            string name=tile.name;
            _stoneTiles[tile]=stone=name.IndexOf("stone",System.StringComparison.OrdinalIgnoreCase)>=0
                ||name.IndexOf("rock",System.StringComparison.OrdinalIgnoreCase)>=0
                ||name.IndexOf("brick",System.StringComparison.OrdinalIgnoreCase)>=0;
        }
        return stone?settings.stoneColor:settings.dirtColor;
    }
    private readonly Dictionary<TileBase,bool> _stoneTiles=new();

    public bool TryGetNearbyWater(Vector3 position, out Vector3 water)
    {
        water=position;
        if(globalUnsteppableTilemap==null) return false;
        var cell=globalUnsteppableTilemap.WorldToCell(position);
        for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++)
        {
            var c=cell+new Vector3Int(x,y,0);
            if(!globalUnsteppableTilemap.HasTile(c)) continue;
            var p=globalUnsteppableTilemap.GetCellCenterWorld(c);
            if(globalGroundTilemap!=null&&globalGroundTilemap.HasTile(globalGroundTilemap.WorldToCell(p))) continue;
            if(globalWallTilemap!=null&&globalWallTilemap.HasTile(globalWallTilemap.WorldToCell(p))) continue;
            water=p; return true;
        }
        return false;
    }

    /// <summary>
    /// 캐릭터가 착지할 수 있는 바닥인가. Ground가 있으면 그 아래 Unsteppable(물)은 허용하지만,
    /// Ground가 없거나 Wall이 겹친 자리는 허용하지 않는다.
    /// </summary>
    public bool TryGetGroundLandingPoint(Vector2 worldPos, float radius, out Vector2 landingPoint)
    {
        landingPoint = worldPos;
        return HasGroundSupport(worldPos, Vector2.one * (Mathf.Max(0f, radius) * 2f));
    }

    /// <summary>발 충돌체 전체(모서리 포함)가 Ground 위인지 검사한다. 물 위 Ground는 허용한다.</summary>
    public bool HasGroundSupport(Vector2 center, Vector2 size)
    {
        if (HasWallInBounds(center, size)) return false;
        if (globalGroundTilemap == null) return true;
        Vector2 half = Vector2.Max(Vector2.zero, size * .5f - Vector2.one * SkillCombatUtil.ContactTolerance);
        var min = globalGroundTilemap.WorldToCell(center - half);
        var max = globalGroundTilemap.WorldToCell(center + half);
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
                if (!globalGroundTilemap.HasTile(new Vector3Int(x, y, min.z))) return false;
        return true;
    }

    public bool HasWallInBounds(Vector2 center, Vector2 size)
    {
        if (globalWallTilemap == null) return false;
        // 벽에 기대 선 몸이 물리 접촉 허용치만큼 파고든 것은 벽 칸 안으로 보지 않는다(벽 두께 0.5에 비해 무시할 만큼 작다).
        Vector2 half = Vector2.Max(Vector2.zero, size * .5f - Vector2.one * SkillCombatUtil.ContactTolerance);
        var min = globalWallTilemap.WorldToCell(center - half);
        var max = globalWallTilemap.WorldToCell(center + half);
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
                if (IsWallIn(new Vector3Int(x, y, min.z), center - half, center + half)) return true;
        return false;
    }

    private static readonly Collider2D[] wallProbe = new Collider2D[16];
    private Collider2D wallShape; // SetupFinalColliders가 만든 벽 합성 충돌체

    /// <summary>
    /// 벽 칸 cell이 월드 사각형 [min, max]를 막는가. 벽 충돌체는 타일 그림을 따라 만들어져 절벽 밑단처럼 칸 일부만 덮을 수 있고,
    /// 걷는 몸은 그 빈 부분에 들어선다. 그 자리를 벽 안으로 보면 대시가 모든 방향으로 막힌다. 그래서 칸에 벽 충돌체가 있으면 실제로 덮은
    /// 곳만 벽으로 보고, 벽 충돌체가 전혀 없는 칸(합치기 전이거나 그림이 비어 있는 칸)은 칸 전체를 벽으로 본다. 소품 충돌체는 세지 않는다.
    /// </summary>
    private bool IsWallIn(Vector3Int cell, Vector2 min, Vector2 max)
    {
        if (!globalWallTilemap.HasTile(cell)) return false;
        Vector2 a = globalWallTilemap.CellToWorld(cell), b = globalWallTilemap.CellToWorld(cell + new Vector3Int(1, 1, 0));
        Vector2 cellMin = Vector2.Min(a, b), cellMax = Vector2.Max(a, b);
        if (!SolidWallIn(cellMin + Vector2.one * .01f, cellMax - Vector2.one * .01f)) return true;
        Vector2 from = Vector2.Max(min, cellMin) - Vector2.one * .0005f, to = Vector2.Min(max, cellMax) + Vector2.one * .0005f;
        return from.x < to.x && from.y < to.y && SolidWallIn(from, to);
    }

    private bool SolidWallIn(Vector2 min, Vector2 max)
    {
        if (wallShape == null) return false;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Layers.WallMask);
        int count = Physics2D.OverlapArea(min, max, filter, wallProbe);
        for (int i = 0; i < count; i++)
            if (wallProbe[i] == wallShape) return true;
        return false;
    }

    /// <summary>진행선 중간에 Ground로 덮이지 않은 Unsteppable 타일이 있는지 확인한다.</summary>
    public bool HasUnsteppableBetween(Vector2 from, Vector2 dir, float distance)
    {
        if (globalUnsteppableTilemap == null || dir == Vector2.zero || distance <= 0f) return false;

        dir.Normalize();
        const float Step = 0.1f;
        int steps = Mathf.CeilToInt(distance / Step);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 point = from + dir * Mathf.Min(i * Step, distance);
            bool unsteppable = globalUnsteppableTilemap.HasTile(globalUnsteppableTilemap.WorldToCell(point));
            bool ground = globalGroundTilemap != null &&
                          globalGroundTilemap.HasTile(globalGroundTilemap.WorldToCell(point));
            if (unsteppable && !ground)
                return true;
        }
        return false;
    }

    /// <summary>진행선에서 처음 만나는 Wall 타일 직전까지의 이동 가능 거리.</summary>
    public float GetDistanceBeforeWall(Vector2 from, Vector2 dir, float distance, float clearance = 0f)
    {
        if (globalWallTilemap == null || dir == Vector2.zero || distance <= 0f) return distance;

        dir.Normalize();
        const float Step = 0.1f;
        int steps = Mathf.CeilToInt(distance / Step);
        for (int i = 1; i <= steps; i++)
        {
            float d = Mathf.Min(i * Step, distance);
            Vector2 point = from + dir * d;
            if (!IsWallIn(globalWallTilemap.WorldToCell(point), point, point)) continue;

            return Mathf.Max(0f, d - Step - Mathf.Max(0f, clearance));
        }
        return distance;
    }
}
