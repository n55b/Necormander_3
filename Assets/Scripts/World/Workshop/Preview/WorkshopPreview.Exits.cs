#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

// Exit passages: the cells the dungeon opens behind each exit (RoomAnchor.PassageCells, the same call the game makes).
// Any of them without floor is filled with the generation floor tile in game, so the editor marks them while painting.
internal sealed partial class WorkshopPreview
{
    internal static readonly Color32 ExitFrameColor = new(246, 96, 84, 235);
    internal static readonly Color32 ExitGapColor = new(246, 96, 84, 110);
    internal static readonly Color32 ExitLandingColor = new(255, 212, 103, 235);
    private readonly MarkerPool exitEdges = new("Exit passage frame");
    private readonly MarkerPool exitMarks = new("Exit passage cell");
    private bool exitsHidden;

    private Tilemap PassageGrid => maps[1] != null ? maps[1] : Ground;

    private RoomAnchor ExitAnchor(Vector2Int direction, Transform node)
    {
        if (!node.TryGetComponent(out RoomAnchor anchor)) anchor = node.gameObject.AddComponent<RoomAnchor>();
        anchor.direction = direction;
        return anchor;
    }

    internal readonly struct ExitPassage
    {
        public readonly Vector2Int direction;
        public readonly Vector3Int[] cells, missing;
        public readonly Vector3Int landing;
        public ExitPassage(Vector2Int direction, Vector3Int[] cells, Vector3Int[] missing, Vector3Int landing)
        { this.direction = direction; this.cells = cells; this.missing = missing; this.landing = landing; }
    }

    internal List<ExitPassage> ExitPassages()
    {
        var result = new List<ExitPassage>();
        var grid = PassageGrid;
        if (grid == null || Ground == null) return result;
        foreach (var pair in doors)
        {
            var anchor = ExitAnchor(pair.Key, pair.Value);
            var cells = anchor.PassageCells(grid, false).ToArray();
            var missing = cells.Where(cell => !Ground.HasTile(cell)).ToArray();
            result.Add(new ExitPassage(pair.Key, cells, missing, grid.WorldToCell(anchor.ArrivalPoint(grid))));
        }
        return result;
    }

    internal void ShowExitPassages(bool visible)
    {
        exitsHidden = !visible;
        UpdateExitPassages();
    }

    // Thin red frame around each passage, translucent red on cells still without floor, a small mark where players land.
    internal void UpdateExitPassages()
    {
        exitEdges.Begin(this); exitMarks.Begin(this);
        if (!exitsHidden)
        {
            float pixel = 1f / Density;
            foreach (var exit in ExitPassages())
            {
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                foreach (var cell in exit.cells)
                {
                    var (a, b) = CellCorners(Ground, cell);
                    lo = Vector3.Min(lo, a); hi = Vector3.Max(hi, b);
                }
                float w = hi.x - lo.x, h = hi.y - lo.y;
                Edge(new Vector3((lo.x + hi.x) * .5f, hi.y - pixel * .5f), w, pixel);
                Edge(new Vector3((lo.x + hi.x) * .5f, lo.y + pixel * .5f), w, pixel);
                Edge(new Vector3(lo.x + pixel * .5f, (lo.y + hi.y) * .5f), pixel, h);
                Edge(new Vector3(hi.x - pixel * .5f, (lo.y + hi.y) * .5f), pixel, h);
                foreach (var cell in exit.missing)
                {
                    var (a, b) = CellCorners(Ground, cell);
                    Mark((a + b) * .5f, b - a, ExitGapColor, 14965);
                }
                var (la, lb) = CellCorners(Ground, exit.landing);
                Mark((la + lb) * .5f, (lb - la) * .4f, ExitLandingColor, 14986);
            }
        }
        exitEdges.End(); exitMarks.End();

        void Edge(Vector3 center, float width, float height) => exitEdges.Next(center, width, height, ExitFrameColor, 14985);
        void Mark(Vector3 center, Vector3 size, Color32 color, int order) => exitMarks.Next(center, size.x, size.y, color, order);
    }
}
#endif
