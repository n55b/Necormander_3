#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

// Size guide, grid and layer visibility.
internal sealed partial class WorkshopPreview
{
    // ---------- Size guide, grid and layer visibility ----------

    public Rect? Guide;
    private readonly MarkerPool guideEdges = new("Size guide");
    private static readonly Color32 GridColor=new(255,255,255,46);
    private static readonly Color GuideColor=new(.57f,.92f,.79f,.38f);
    private const int MaxGridLines=2000, MinGridPixels=6;
    private readonly MarkerPool gridLines=new("Grid line");
    private bool gridShown;
    private Vector3Int gridLow, gridHigh;

    public void SetLayerVisible(int layer, bool visible)
    {
        if (maps[layer]!=null && maps[layer].TryGetComponent<TilemapRenderer>(out var renderer)) renderer.enabled=visible;
    }

    // The grid is drawn as lines one screen pixel wide, placed again at every zoom (like the exit frames).
    // A tile texture with 1-texel lines lost lines below 100%: the map is scaled down without filtering,
    // so at 50% every other texel column is dropped and most grid lines vanished.
    public void ShowGrid(bool visible)
    {
        gridShown=visible;
        if (visible)
        {
            var bounds=ContentBounds();
            gridLow=Ground.WorldToCell(bounds.min)-new Vector3Int(6,6,0);
            gridHigh=Ground.WorldToCell(bounds.max)+new Vector3Int(6,6,0);
        }
        PositionGrid(1f/Density);
    }

    private void PositionGrid(float pixel)
    {
        gridLines.Begin(this);
        if (gridShown && (gridHigh.x-gridLow.x)+(gridHigh.y-gridLow.y)<MaxGridLines)
        {
            // Each line sits on the first texel row or column inside its cell, as the old tile did (left and top edge).
            Vector3 low=Ground.CellToWorld(gridLow), high=Ground.CellToWorld(gridHigh+new Vector3Int(1,1,0));
            float width=high.x-low.x, height=high.y-low.y;
            // Zoomed far out (fit, 25%) a line on every cell would cover the room; draw every 2nd or 4th cell
            // so lines stay at least MinGridPixels apart. They still fall on cell edges.
            int step=1;
            while (CellWidth*Density*step<MinGridPixels && step<64) step*=2;
            for (int x=gridLow.x;x<=gridHigh.x+1;x++)
            {
                if (((x%step)+step)%step!=0) continue;
                float at=Ground.CellToWorld(new Vector3Int(x,0,0)).x;
                Line(new Vector3(at+pixel*.5f,(low.y+high.y)*.5f),pixel,height);
            }
            for (int y=gridLow.y;y<=gridHigh.y+1;y++)
            {
                if (((y%step)+step)%step!=0) continue;
                float at=Ground.CellToWorld(new Vector3Int(0,y,0)).y;
                Line(new Vector3((low.x+high.x)*.5f,at-pixel*.5f),width,pixel);
            }
        }
        gridLines.End();

        void Line(Vector3 center,float w,float h) => gridLines.Next(center,w,h,GridColor,14990);
    }

    private void PositionGuide(float pixel)
    {
        guideEdges.Begin(this);
        if (Guide.HasValue)
        {
            var g=Guide.Value;
            Vector3 a=World(new Vector3(g.xMin,g.yMin)), b=World(new Vector3(g.xMax,g.yMax));
            float w=b.x-a.x, h=b.y-a.y;
            Line(new Vector3((a.x+b.x)*.5f,a.y),w,pixel); Line(new Vector3((a.x+b.x)*.5f,b.y),w,pixel);
            Line(new Vector3(a.x,(a.y+b.y)*.5f),pixel,h); Line(new Vector3(b.x,(a.y+b.y)*.5f),pixel,h);
        }
        guideEdges.End();
        PositionGrid(pixel);
        PositionCamera(pixel);
        void Line(Vector3 center,float width,float height) => guideEdges.Next(center,width,height,GuideColor,14980);
    }
}
#endif
