using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class WorkshopGeometry
{
    // 방 프리팹의 배치물 묶음 이름. 저장된 방 프리팹에 이미 이 이름으로 들어 있으니 값은 바꾸지 않는다.
    // NormalRoomEvent는 이름이 아니라 묶음 참조(tutorialEnemiesRoot)를 직렬화한다.
    internal const string DecorateGroup = "DecorateObject", TrapGroup = "TrapObject";
    internal const string TutorialEnemies = "Tutorial Enemies";
    // 제작실이 놓은 고정 적. 프리팹 저장과 F6 시험이 같은 이름을 찾아 다시 쓴다.
    internal const string WorkshopEncounter = "Workshop encounter";

    public static bool IsEditablePiece(Transform root, Transform t)
    {
        if (t == null || t == root || t.parent == null || !t.IsChildOf(root)) return false;
        string group = t.parent.name;
        return group == DecorateGroup || group == TrapGroup || group == TutorialEnemies || group == WorkshopEncounter;
    }

    // Every anchor after the first one facing the same way.
    public static List<RoomAnchor> ExtraAnchors(Transform root)
    {
        var seen = new HashSet<Vector2Int>();
        return root.GetComponentsInChildren<RoomAnchor>().Where(anchor => !seen.Add(anchor.direction)).ToList();
    }

    public static void ApplyTiles(WorkshopRoom doc, Transform root, WorkshopCatalog library)
    {
        if (doc.clearTiles)
            for (int layer = 0; layer < WorkshopCatalog.Layers.Length; layer++)
                WorkshopCatalog.Map(root, layer)?.ClearAllTiles();
        foreach (var group in doc.cells.GroupBy(c => c.layer))
        {
            var map = WorkshopCatalog.Map(root,group.Key);
            if (map == null) throw new System.IO.InvalidDataException("방에 타일 레이어가 없습니다.");
            var cells = group.ToArray();
            map.SetTiles(cells.Select(c => (Vector3Int)c.at).ToArray(),cells.Select(c => library.Tile(c.tile)).ToArray());
            var styled=cells.Where(c=>c.style>0).Select(c=>{
                var style=doc.styles[c.style-1];
                var at=(Vector3Int)c.at;
                var tile=library.Tile(c.tile);
                return new TileChangeData(at,tile,style.color,tile is Tile ? style.matrix : map.GetTransformMatrix(at));
            }).ToArray();
            if(styled.Length>0) map.SetTiles(styled,true);
            if (library.tiles.Any(entry => entry.tile is WorkshopTerrainTile && map.ContainsTile(entry.tile)))
                map.RefreshAllTiles();
        }
    }

    // 방별 카메라 범위. 문서가 고치지 않았으면 프리팹 값을 그대로 둔다(시험 플레이와 프리팹 저장이 같이 쓴다).
    public static void ApplyCamera(WorkshopRoom doc, RoomInstance room)
    {
        if (doc == null || room == null || !doc.cameraEdited) return;
        room.useCameraBox = doc.cameraUseBox;
        room.cameraBox = doc.cameraUseBox ? doc.cameraBox : default;
    }

    // 방 문서 하나를 방 오브젝트에 조립한다. F6 시험(MapGenerator, trial = true)과 프리팹 저장(WorkshopPrefabs.Save, trial = false)이
    // 같은 순서를 써서 시험한 방이 저장될 방과 같다(D1-027·084). 순서: 타일 → 카메라 → 출구 → 원본 배치물 해석 →
    // 새 배치물 추가 → 지우기 → 웨이브 → 고정 적 연결. 원본 배치물 id가 형제 순서 경로라 추가·삭제 전에 모두 해석한다.
    // create: 새 배치물 생성(null = Object.Instantiate, 저장은 프리팹 연결을 남기는 PrefabUtility.InstantiatePrefab).
    // 지우기: 시험은 숨긴다(방이 초기화 때 켜진 출구만 모은다). 저장은 지우고, 중첩 프리팹 안이라 지울 수 없으면 숨긴다.
    // tutorial: 고정 적을 기존 'Tutorial Enemies'에 넣는다. 그 밖의 방은 'Workshop encounter'를 찾거나 꺼진 채로 만든다.
    public static void Assemble(WorkshopRoom doc, Transform origin, WorkshopCatalog library, bool tutorial, bool trial,
        System.Func<GameObject,Transform,GameObject> create = null)
    {
        ApplyTiles(doc, origin, library);
        ApplyCamera(doc, origin.GetComponent<RoomInstance>());
        foreach (var exit in doc.exits)
        {
            var anchor = origin.GetComponentsInChildren<RoomAnchor>().FirstOrDefault(a => a.direction == exit.direction);
            if (anchor == null)
            {
                anchor = new GameObject("Workshop door").AddComponent<RoomAnchor>();
                anchor.transform.SetParent(origin, false);
                anchor.direction = exit.direction;
            }
            anchor.transform.position = origin.TransformPoint(exit.local);
        }
        var removed = new List<GameObject>();
        foreach (var piece in doc.pieces.Where(p => !string.IsNullOrEmpty(p.source)))
        {
            var target = WorkshopCatalog.Resolve(origin, piece.source);
            if (target == null) continue;   // 원본에서 빠진 배치물: 초안 목록이 이름으로 막지만 옛 초안은 건너뛴다
            if (piece.removed) removed.Add(target.gameObject);
            else target.position = origin.TransformPoint(piece.local);
        }
        Transform Group(string name, bool hidden)
        {
            var group = origin.Find(name);
            if (group != null) return group;
            group = new GameObject(name).transform;
            group.SetParent(origin, false);
            if (hidden) group.gameObject.SetActive(false);
            return group;
        }
        var combat = origin.GetComponent<NormalRoomEvent>();
        // 튜토리얼 방의 고정 적 묶음은 시험이 적을 더하지 않아도 연결해야 TutorialFlow 밖에서 나온다.
        Transform encounter = tutorial ? origin.Find(TutorialEnemies) : null;
        foreach (var piece in doc.pieces.Where(p => string.IsNullOrEmpty(p.source) && !p.removed))
        {
            var item = library.FindPiece(piece.catalog);
            if (item == null || item.prefab == null) continue;
            Transform parent;
            if (item.enemy)
            {
                if (encounter == null) encounter = tutorial ? Group(TutorialEnemies, false) : Group(WorkshopEncounter, true);
                parent = encounter;
            }
            else parent = Group(item.trap ? TrapGroup : DecorateGroup, false);
            var instance = create != null ? create(item.prefab, parent) : Object.Instantiate(item.prefab, parent);
            instance.transform.position = origin.TransformPoint(piece.local);
        }
        if (doc.singleDoors) removed.AddRange(ExtraAnchors(origin).Select(anchor => anchor.gameObject));
        foreach (var gone in removed)
        {
            if (gone == null) continue;
            if (trial) { gone.SetActive(false); continue; }
            try { Object.DestroyImmediate(gone); }
            catch (System.InvalidOperationException) { if (gone != null) gone.SetActive(false); }
        }
        if (doc.waves.Count > 0 && combat != null)
            combat.ConfigureWaves(doc.waves.Select(id => library.FindCluster(id).asset).ToArray());
        // 저장은 튜토리얼 묶음을 연결하지 않는다(TutorialFlow가 그 방의 적을 쓴다). 시험은 늘 연결한다.
        if (encounter != null && combat != null && (!tutorial || trial)) combat.SetWorkshopEnemies(encounter);
    }
}
