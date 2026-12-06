using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

[Serializable]
public sealed class WorkshopRoom
{
    [Serializable] public sealed class Cell { public int layer; public Vector2Int at; public string tile; public int style; }
    [Serializable] public sealed class Piece
    {
        public string id, catalog, source;
        // 원본 배치물(source)을 처음 고칠 때 그 자리에 있던 오브젝트 이름. id가 형제 순서 경로라 원본 방이 바뀌면
        // 같은 경로가 다른 오브젝트를 가리킬 수 있다. 초안 목록(WorkshopDrafts.List)이 판이 다를 때 이 이름으로 대조한다. 옛 파일은 null.
        public string sourceName;
        public Vector3 local;
        public bool removed;
    }
    [Serializable] public sealed class Exit { public Vector2Int direction; public Vector3 local; }
    [Serializable] public sealed class TileStyle { public Matrix4x4 matrix; public Color color; }
    public List<TileStyle> styles = new();
    public List<string> waves = new();
    // An empty room starts from a cleared copy of its base: every authored tile is dropped before cells apply.
    public bool clearTiles;
    // Keeps one exit per direction; bases such as the boss room carry several alternatives per side.
    public bool singleDoors;
    // 카메라 범위(CameraRoomBounds). cameraEdited가 꺼져 있으면 원본 방 프리팹의 설정을 그대로 둔다.
    // 켜져 있으면 cameraUseBox가 그 방의 박스 사용 여부, cameraBox가 박스다(방 루트 기준 좌표, 물체·출구 위치와 같다).
    public bool cameraEdited, cameraUseBox;
    public Rect cameraBox;
    public const float MinCameraBox = .5f;   // 타일 한 칸
    public const int MaxWaves = 8;
    public int version = 2, seed = 907;
    public string id, title, template, baseRevision;
    public List<Cell> cells = new();
    [NonSerialized] private Dictionary<(int, Vector2Int), Cell> cellIndex;
    public List<Piece> pieces = new();
    public List<Exit> exits = new();

    public static WorkshopRoom Create(WorkshopCatalog.Template source) => new()
    {
        id = Guid.NewGuid().ToString("N"), title = source.title + " · 복사본",
        template = source.id, baseRevision = source.revision
    };

    // An unedited document for an existing room prefab: same id and name, no changes yet.
    public static WorkshopRoom FromTemplate(WorkshopCatalog.Template source)
    {
        var room = Create(source);
        room.id = source.id; room.title = source.title;
        return room;
    }

    public void Validate(WorkshopCatalog library)
    {
        if (version == 1)
        {
            styles = new List<TileStyle>();
            waves = new List<string>();
            version = 2;
        }
        if (version != 2 || !Guid.TryParseExact(id,"N",out _) || string.IsNullOrWhiteSpace(title))
            throw new InvalidDataException("방 파일의 형식 또는 이름을 확인하세요.");
        var asset = library.FindRoom(template);
        if (asset == null || asset.revision != baseRevision)
            throw new InvalidDataException("원본 방의 버전이 다릅니다. 같은 제작 빌드에서 열어 주세요.");
        if (cells == null || pieces == null || exits == null || cells.Count > 131072 || pieces.Count > 2048 || exits.Count > 4)
            throw new InvalidDataException("방의 편집 범위를 초과했습니다.");
        if (styles == null || styles.Count > 131072 || styles.Any(style => style==null || !ValidStyle(style.matrix,style.color)) ||
            waves == null || waves.Count > MaxWaves || waves.Any(id=>library.FindCluster(id)==null) ||
            (waves.Count>0 && asset.room.GetComponent<NormalRoomEvent>()==null))
            throw new InvalidDataException("방의 타일 모양 또는 전투 설정을 확인하세요.");
        var keys = new HashSet<(int,Vector2Int)>();
        foreach (var c in cells)
            if (c == null || c.layer < 0 || c.layer >= WorkshopCatalog.Layers.Length ||
                c.style<0 || c.style>styles.Count || !keys.Add((c.layer,c.at)) || Math.Abs((long)c.at.x)>1024 || Math.Abs((long)c.at.y)>1024 ||
                (!string.IsNullOrEmpty(c.tile) && library.Tile(c.tile) == null))
                throw new InvalidDataException("읽을 수 없는 타일이 있습니다.");
        var ids = new HashSet<string>();
        foreach (var p in pieces)
            if (p == null || string.IsNullOrEmpty(p.id) || !ids.Add(p.id) || !ValidPoint(p.local) ||
                (string.IsNullOrEmpty(p.source) ? library.FindPiece(p.catalog) == null :
                 !WorkshopGeometry.IsEditablePiece(asset.room.transform,WorkshopCatalog.Resolve(asset.room.transform,p.source))))
                throw new InvalidDataException("오브젝트 참조를 확인하세요.");
        if (cameraEdited && cameraUseBox && !ValidCameraBox(cameraBox))
            throw new InvalidDataException("카메라 범위 박스의 위치와 크기를 확인하세요.");
        var directions = new HashSet<Vector2Int>();
        foreach (var e in exits)
            if (e == null || !ValidPoint(e.local) || !RoomConnectivity.IsCardinal(e.direction) || !directions.Add(e.direction))
                throw new InvalidDataException("출구의 위치와 방향을 확인하세요.");
    }
    internal static bool ValidCameraBox(Rect box) =>
        float.IsFinite(box.x) && float.IsFinite(box.y) && float.IsFinite(box.width) && float.IsFinite(box.height) &&
        box.width >= MinCameraBox && box.height >= MinCameraBox && ValidPoint(box.min) && ValidPoint(box.max);
    // 이 문서가 방에 주는 카메라 설정: 자기 편집이 있으면 그것, 없으면 원본 프리팹의 것.
    internal (bool useBox, Rect box) CameraFor(RoomInstance basis) =>
        cameraEdited ? (cameraUseBox, cameraBox) : basis != null ? (basis.useCameraBox, basis.cameraBox) : (false, default);
    // 편집 범위(±512). 클릭·붙여넣기·끌기·방향키가 같은 규칙을 쓴다(RoomWorkshopWindow.PlaceProblem).
    internal static bool ValidPoint(Vector3 p) => Mathf.Abs(p.x)<=512 && Mathf.Abs(p.y)<=512 && Mathf.Abs(p.z)<=10;

    internal static bool ValidStyle(Matrix4x4 matrix, Color color)
    {
        for(int i=0;i<16;i++)
            if(!float.IsFinite(matrix[i])) return false;
        for(int i=0;i<4;i++)
            if(!float.IsFinite(color[i])) return false;
        return true;
    }
    public int StyleFor(Matrix4x4 matrix, Color color)
    {
        int index=styles.FindIndex(s=>s.matrix.Equals(matrix) && s.color.Equals(color));
        if(index>=0) return index+1;
        styles.Add(new TileStyle {matrix=matrix,color=color});
        return styles.Count;
    }
    public void Paint(int layer, Vector2Int cell, string tile, int style=0)
    {
        if (cellIndex==null || cellIndex.Count!=cells.Count)
            cellIndex=cells.ToDictionary(c=>(c.layer,c.at));
        if (!cellIndex.TryGetValue((layer,cell),out var entry))
        {
            entry=new Cell { layer=layer, at=cell };
            cells.Add(entry);
            cellIndex.Add((layer,cell),entry);
        }
        entry.tile=tile;
        entry.style=style;
    }
    public void SetDoor(Vector2Int direction, Vector3 local)
    {
        var entry = exits.Find(e => e.direction == direction);
        if (entry == null) exits.Add(new Exit { direction=direction, local=local });
        else entry.local = local;
    }
    public string Serialize()
    {
        cells.Sort((a,b) => a.layer != b.layer ? a.layer.CompareTo(b.layer) :
            a.at.y != b.at.y ? a.at.y.CompareTo(b.at.y) : a.at.x.CompareTo(b.at.x));
        // 압축 JSON: 실행 취소 스냅샷·복구 파일·SameAsSaved 비교가 모두 이 문자열을 쓰고 읽을 때는 FromJson이라 옛 들여쓴 파일도 열린다.
        // 사람이 읽는 도장 파일(WorkshopStamp)은 들여쓴 채로 둔다.
        return JsonUtility.ToJson(this);
    }
}

public static class WorkshopFiles
{
    public static void WriteAtomic(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using (var writer = new StreamWriter(stream))
            { writer.Write(contents); writer.Flush(); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
