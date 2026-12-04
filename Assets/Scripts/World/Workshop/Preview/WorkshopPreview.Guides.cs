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
    private readonly List<Transform> guideEdges = new();
    private static readonly Color32 GridColor=new(255,255,255,46);
    private const int MaxGridLines=2000, MinGridPixels=6;
    private readonly List<Transform> gridLines=new();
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
        int line=0;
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
        for (int i=line;i<gridLines.Count;i++) gridLines[i].gameObject.SetActive(false);

        void Line(Vector3 center,float w,float h)
        {
            if (line==gridLines.Count)
            {
                var node=AddMarker(stage.transform,GridColor,1);
                node.name="Grid line"; node.GetComponent<SpriteRenderer>().sortingOrder=14990;
                gridLines.Add(node);
            }
            var n=gridLines[line++];
            n.gameObject.SetActive(true);
            n.position=center;
            n.localScale=new Vector3(Mathf.Abs(w),Mathf.Abs(h),1);
        }
    }

    private void PositionGuide(float pixel)
    {
        int edge=0;
        if (Guide.HasValue)
        {
            var g=Guide.Value;
            Vector3 a=World(new Vector3(g.xMin,g.yMin)), b=World(new Vector3(g.xMax,g.yMax));
            float w=b.x-a.x, h=b.y-a.y;
            Line(new Vector3((a.x+b.x)*.5f,a.y),w,pixel); Line(new Vector3((a.x+b.x)*.5f,b.y),w,pixel);
            Line(new Vector3(a.x,(a.y+b.y)*.5f),pixel,h); Line(new Vector3(b.x,(a.y+b.y)*.5f),pixel,h);
        }
        for (int i=edge;i<guideEdges.Count;i++) guideEdges[i].gameObject.SetActive(false);
        PositionGrid(pixel);
        PositionCamera(pixel);
        void Line(Vector3 center,float width,float height)
        {
            if (edge==guideEdges.Count)
            {
                var line=AddMarker(stage.transform,new Color(.57f,.92f,.79f,.38f),1);
                line.name="Size guide"; line.GetComponent<SpriteRenderer>().sortingOrder=14980;
                guideEdges.Add(line);
            }
            var node=guideEdges[edge++];
            node.gameObject.SetActive(true);
            node.position=center;
            node.localScale=new Vector3(Mathf.Abs(width),Mathf.Abs(height),1);
        }
    }
}
#endif
