#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

// The room drawing on the workbench: stage, copied artwork and cleanup.
// A rendering-only copy keeps traps, enemy AI, shops and persistent events dormant.
internal sealed partial class WorkshopPreview : System.IDisposable
{
    public const int Width = 434, Height = 272;
    private readonly GameObject stage;
    private readonly Camera camera;
    private readonly Material unlit;
    private readonly Dictionary<Texture,Material> spriteMaterials = new();
    private readonly Transform art;
    private readonly Dictionary<string,Transform> pieces = new();
    private readonly Dictionary<string, SpriteRenderer[]> artwork = new();
    // 이 그림을 만든 문서와 원본 프리팹 배치물 키. SyncPieces가 같은 문서의 배치물 변경만 다시 만들지 않고 맞춘다.
    private readonly WorkshopRoom built;
    private readonly HashSet<string> original;
    private readonly Dictionary<Vector2Int,Transform> doors = new();
    private readonly Sprite marker;
    private Transform brush, startMarker;
    public bool Walkable(Vector3 point)
    {
        bool Covers(Tilemap map)=>map!=null && map.HasTile(map.WorldToCell(point));
        return Covers(Ground) && !Covers(maps[1]) && !Covers(maps[3]);
    }

    private readonly Tilemap[] maps = new Tilemap[4];
    // The texture the window shows: the screen-sized frame composed by WorkshopPreview.Smooth.cs. legacyFrame is
    // the pixel-exact fallback, used only when the smooth shader is missing.
    public RenderTexture Frame => smoothActive ? screenFrame : legacyFrame;
    private readonly RenderTexture legacyFrame;
    private int viewWidth = Width, viewHeight = Height;
    // The map's size in window pixels, whichever texture is shown.
    public int ViewWidth => viewWidth;
    public Vector2 Center;
    public int Zoom = 1;
    public Tilemap Ground => maps[0];
    public Tilemap Map(int layer) => maps[layer];
    public Vector3 World(Vector3 local) => art.TransformPoint(local);
    public Vector3 Local(Vector3 world) => art.InverseTransformPoint(world);
    public IEnumerable<KeyValuePair<string,Transform>> Pieces => pieces;
    public string PieceName(string key) => pieces.TryGetValue(key,out var value) ? value.name : "";
    private const int Layer = 31;

    public WorkshopPreview(WorkshopCatalog.Template source, WorkshopRoom doc, WorkshopCatalog library,bool comparison=false)
    {
        stage = new GameObject("Room drawing");
        stage.transform.position = new Vector3(comparison ? 8192 : 4096,4096);
        unlit = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));
        marker = Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,Texture2D.whiteTexture.width,Texture2D.whiteTexture.height),
            Vector2.one*.5f,Texture2D.whiteTexture.width);
        art = Copy(source.room.transform,stage.transform,source.room.transform,true);
        built = doc; original = new HashSet<string>(pieces.Keys);
        for (int i=0; i<maps.Length; i++) maps[i]=WorkshopCatalog.Map(art,i);
        WorkshopGeometry.ApplyTiles(doc,art,library);
        foreach (var anchor in source.room.GetComponentsInChildren<RoomAnchor>())
            if (!doors.ContainsKey(anchor.direction)) MarkDoor(anchor.direction,source.room.transform.InverseTransformPoint(anchor.transform.position),anchor.doorInset);
        foreach (var e in doc.exits) MarkDoor(e.direction,e.local);
        foreach (var item in doc.pieces)
        {
            if (string.IsNullOrEmpty(item.source))
            {
                if (item.removed) continue;
                var piece = library.FindPiece(item.catalog);
                var node = Copy(piece.prefab.transform,art,null,true);
                pieces[item.id] = node;

            }
            if (pieces.TryGetValue(item.id,out var obj))
            { obj.position = World(item.local); obj.gameObject.SetActive(!item.removed); }
        }
        foreach (var piece in pieces)
        {
            artwork[piece.Key] = piece.Value.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(renderer => renderer.sprite != marker).ToArray();
            if (!artwork[piece.Key].Any(Visible) && piece.Value.gameObject.activeInHierarchy)
                AddMarker(piece.Value, WorkshopUI.Paper, .4f);
        }
        var holder = new GameObject("Workshop camera");
        holder.transform.SetParent(stage.transform,false);
        camera = holder.AddComponent<Camera>();
        camera.orthographic=true; camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color32(28,27,38,255); camera.cullingMask=(1<<Layer)|(1<<OverlayLayer);
        camera.nearClipPlane=.1f; camera.farClipPlane=100; camera.depth=-90;
        camera.transparencySortMode = TransparencySortMode.CustomAxis;
        camera.transparencySortAxis = Vector3.up;
        camera.allowHDR=false; camera.allowMSAA=false;
        legacyFrame = new RenderTexture(Width,Height,16) {name="Workshop map",filterMode=FilterMode.Point};
        legacyFrame.Create(); camera.targetTexture=legacyFrame;
        float cellWidth=Vector3.Distance(Ground.CellToWorld(Vector3Int.zero),Ground.CellToWorld(Vector3Int.right));
        nativeDensity=16f/Mathf.Max(.001f,cellWidth);
        CellWidth=cellWidth;
        SetupSmooth();
        Overview();
        // An empty room has nothing to centre on yet; the fitted view shows its exits instead.
        if (maps.Any(map => map != null && map.GetUsedTilesCount() > 0)) Home();
    }

    // 배치물만 바뀐 같은 문서(놓기·붙여넣기·지우기)를 처음부터 다시 만들지 않고 생성자와 같은 상태로 맞춘다(2만 칸 방에서 재생성은 수백 ms):
    // 새로 놓은 것은 더하고(AddPiece), 지운 새 배치물은 없애고, 모든 배치물의 위치와 켜짐을 문서대로 둔다.
    // 다른 문서(실행 취소·복원은 문서를 바꾼다)거나 카탈로그에 없는 배치물이 있으면 아무것도 바꾸지 않고 false(처음부터 다시 만든다).
    internal bool SyncPieces(WorkshopRoom doc, WorkshopCatalog library)
    {
        if (disposed || doc != built) return false;
        var wanted = new HashSet<string>();
        foreach (var item in doc.pieces)
        {
            if (!string.IsNullOrEmpty(item.source) || item.removed) continue;
            if (!pieces.ContainsKey(item.id) && library.FindPiece(item.catalog) == null) return false;
            wanted.Add(item.id);
        }
        foreach (var key in pieces.Keys.Where(k => !original.Contains(k) && !wanted.Contains(k)).ToArray())
        {
            var node = pieces[key];
            pieces.Remove(key); artwork.Remove(key);
            if (node != null) { node.gameObject.SetActive(false); Object.Destroy(node.gameObject); }
        }
        foreach (var item in doc.pieces)
        {
            if (wanted.Contains(item.id) && !pieces.ContainsKey(item.id)) AddPiece(item.id, library.FindPiece(item.catalog), item.local);
            if (pieces.TryGetValue(item.id, out var obj)) { obj.position = World(item.local); obj.gameObject.SetActive(!item.removed); }
        }
        return true;
    }

    // 새로 만든 그림이 가질 전체 보기 배율을 지금 내용으로 다시 잰다(SyncPieces 뒤). 생성자는 안내 사각형·시작점 표시 전에 재고,
    // 타일이 있으면 Home이 줌을 바꿔 OpenMap의 ResizeFrame이 다시 재지 않으므로 기본 크기(Width×Height)로 잰 값이 남는다. 가운데·줌은 그대로다.
    internal void RefitOverview()
    {
        var guide = Guide; bool start = startMarker != null && startMarker.gameObject.activeSelf;
        Guide = null; if (start) startMarker.gameObject.SetActive(false);
        int w = viewWidth, h = viewHeight;
        if (maps.Any(map => map != null && map.GetUsedTilesCount() > 0)) { viewWidth = Width; viewHeight = Height; }
        overviewDensity = Mathf.Min(nativeDensity * Steps[^1], FitDensity(ContentBounds()));
        viewWidth = w; viewHeight = h;
        Guide = guide; if (start) startMarker.gameObject.SetActive(true);
        if (Zoom == 0) SetView();
    }

    private Transform Copy(Transform src, Transform parent, Transform root, bool first)
    {
        var go = new GameObject(src.name) { layer=Layer };
        // Minimap icons have their own gameplay camera; they never belong to the room artwork.
        bool mapIcon=src.gameObject.layer==Layers.MiniMap || src.name=="MiniMapIcons";
        var dst = go.transform;
        dst.SetParent(parent,false);
        dst.localPosition=first ? Vector3.zero : src.localPosition;
        dst.localRotation=first ? Quaternion.identity : src.localRotation;
        dst.localScale=src.localScale;
        if (src.TryGetComponent<UnityEngine.Rendering.SortingGroup>(out var group))
        {
            var copy=go.AddComponent<UnityEngine.Rendering.SortingGroup>();
            copy.sortingLayerID=group.sortingLayerID; copy.sortingOrder=group.sortingOrder;
            copy.sortAtRoot=group.sortAtRoot; copy.enabled=group.enabled;
        }
        if (src.TryGetComponent<Grid>(out var grid))
        {
            var copy=go.AddComponent<Grid>(); copy.cellSize=grid.cellSize; copy.cellGap=grid.cellGap;
            copy.cellLayout=grid.cellLayout; copy.cellSwizzle=grid.cellSwizzle;
        }
        if (src.TryGetComponent<Tilemap>(out var map))
        {
            var copy=go.AddComponent<Tilemap>();
            copy.tileAnchor=map.tileAnchor; copy.orientation=map.orientation; copy.color=map.color;
            if (map.orientation==Tilemap.Orientation.Custom) copy.orientationMatrix=map.orientationMatrix;
            var bounds=map.cellBounds;
            if (bounds.size.x>0 && bounds.size.y>0)
            {
                var end=bounds.max-Vector3Int.one;
                int count=map.GetTilesRangeCount(bounds.min,end);
                if (count>0)
                {
                    var positions=new Vector3Int[count]; var tiles=new TileBase[count];
                    map.GetTilesRangeNonAlloc(bounds.min,end,positions,tiles);
                    var data=new TileChangeData[count];
                    for (int i=0;i<count;i++)
                        data[i]=new TileChangeData(positions[i],tiles[i],map.GetColor(positions[i]),map.GetTransformMatrix(positions[i]));
                    copy.SetTiles(data,true);
                }
            }
            if (src.TryGetComponent<TilemapRenderer>(out var original))
            {
                var r=go.AddComponent<TilemapRenderer>();
                r.mode=original.mode; r.sortOrder=original.sortOrder; Setup(r,original);
            }
        }
        if (src.TryGetComponent<SpriteRenderer>(out var sprite) && sprite.sprite != null)
        {
            var r=go.AddComponent<SpriteRenderer>(); r.sprite=sprite.sprite; r.color=sprite.color;
            r.spriteSortPoint=sprite.spriteSortPoint;
            r.flipX=sprite.flipX; r.flipY=sprite.flipY; r.drawMode=sprite.drawMode;
            if (r.drawMode!=SpriteDrawMode.Simple) r.size=sprite.size;
            Setup(r,sprite);
            r.sharedMaterial=SpriteMaterial(sprite.sprite.texture);
        }
        if (root!=null && WorkshopGeometry.IsEditablePiece(root,src))
            pieces[WorkshopCatalog.PathOf(root,src)]=dst;
        for (int i=0;i<src.childCount;i++) Copy(src.GetChild(i),dst,root,false);
        // Saved fixed enemies wait in an inactive group until combat starts; the workbench still shows them.
        go.SetActive(!mapIcon && (first || src.gameObject.activeSelf || src.name == WorkshopGeometry.WorkshopEncounter));
        return dst;
    }
    private void Setup(Renderer copy,Renderer original)
    {
        copy.sharedMaterial=unlit; copy.sortingLayerID=original.sortingLayerID;
        copy.sortingOrder=original.sortingOrder; copy.enabled=original.enabled;
    }
    // Each sprite sheet owns a material binding. Changing visible tile chunks must not
    // replace the atlas sampled by a prop that happens to share its draw batch.
    private Material SpriteMaterial(Texture texture)
    {
        if (!spriteMaterials.TryGetValue(texture,out var material))
            spriteMaterials.Add(texture,material=new Material(unlit){mainTexture=texture});
        return material;
    }

    private Transform AddMarker(Transform parent,Color color,float scale)
    {
        // Markers, frames and grid lines are overlays: drawn after the room, at screen resolution when smooth.
        var go=new GameObject("Map marker") {layer=OverlayLayer};
        go.transform.SetParent(parent,false);
        go.transform.localScale=new Vector3(scale,scale,1);
        var r=go.AddComponent<SpriteRenderer>();
        r.sprite=marker; r.color=color; r.sharedMaterial=unlit; r.sortingLayerName="UI"; r.sortingOrder=15000;
        return go.transform;
    }

    // 줌·이동마다 다시 놓는 선과 칸 표시(크기 안내·격자·카메라 범위·출구·덮개 윤곽·선택 윤곽).
    // Begin 뒤 Next로 하나씩 놓고 End가 이번에 쓰지 않은 꼬리를 끈다. 색·순서는 Next마다 다시 쓴다
    // (같은 값을 다시 쓰는 묶음은 보이는 것이 바뀌지 않는다). 편집 효과(effectPool)는 수명이 달라 따로 둔다.
    private sealed class MarkerPool
    {
        private readonly string name;
        private readonly List<Transform> nodes = new();
        private WorkshopPreview owner;
        private int used;
        public MarkerPool(string name) => this.name = name;
        public void Begin(WorkshopPreview preview) { owner = preview; used = 0; }
        public void Next(Vector3 center, float width, float height, Color color, int order = 15000)
        {
            if (used == nodes.Count)
            {
                var created = owner.AddMarker(owner.stage.transform, color, 1);
                created.name = name;
                nodes.Add(created);
            }
            var node = nodes[used++];
            node.gameObject.SetActive(true);
            node.position = center;
            node.localScale = new Vector3(Mathf.Abs(width), Mathf.Abs(height), 1);
            var r = node.GetComponent<SpriteRenderer>();
            r.color = color; r.sortingOrder = order;
        }
        public void End() { for (int i = used; i < nodes.Count; i++) nodes[i].gameObject.SetActive(false); }
    }

    // 칸 한 개의 월드 모서리(낮은 쪽, 높은 쪽). 타일맵 셀 크기가 음수여도 낮은 쪽이 먼저 온다.
    private static (Vector3 low, Vector3 high) CellCorners(Tilemap map, Vector3Int cell)
    {
        var a = map.CellToWorld(cell);
        var b = map.CellToWorld(cell + new Vector3Int(1, 1, 0));
        return (Vector3.Min(a, b), Vector3.Max(a, b));
    }

    private bool disposed;
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        StopFeedback();
        // Scene unload may destroy either root first. The render target and material are owned here.
        if (camera!=null)
        {
            camera.enabled=false;
            camera.targetTexture=null;
        }
        if (stage!=null)
        {
            stage.SetActive(false);
            Object.Destroy(stage);
        }
        if (legacyFrame!=null)
        {
            legacyFrame.Release();
            Object.Destroy(legacyFrame);
        }
        DisposeSmooth();
        if (outlinedTile != null) Object.Destroy(outlinedTile.sprite);
        Object.Destroy(outlinedTile);
        Object.Destroy(outlineTexture);
        Object.Destroy(overlayTile);
        DestroyCoverage();
        Object.Destroy(marker);
        foreach (var material in spriteMaterials.Values) Object.Destroy(material);
        Object.Destroy(unlit);
    }
}
#endif
