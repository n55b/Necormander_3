using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class WorkshopCatalog : ScriptableObject
{
    // Loaded at runtime with Resources.Load("WorkshopCatalog"); editor tools find it here.
    public const string AssetPath = "Assets/Resources/WorkshopCatalog.asset";
    [Serializable] public sealed class Template
    {
        public string id, revision, title;
        public RoomInstance room;
        public RoomType type;
        public int tutorialOrder;
        public bool inPool;
    }
    [Serializable] public sealed class TileEntry
    {
        public string id;
        public TileBase tile;
        public Sprite Sample => SampleOf(tile);
        // 재료 목록·도장 보관함 그림이 같이 쓰는 타일 대표 그림.
        public static Sprite SampleOf(TileBase tile) => tile switch
        {
            WorkshopTerrainTile terrain => terrain.PaletteSprite,
            Tile plain => plain.sprite,
            AnimatedTile animated when animated.m_AnimatedSprites is { Length: >0 } => animated.m_AnimatedSprites[0],
            _ => null
        };
        public string Title => tile is WorkshopTerrainTile terrain ? terrain.Title : tile.name;
    }
    // trap: a prefab from Assets/Prefabs/Traps. Placed like a prop; the material list shows traps on their own tab.
    [Serializable] public sealed class Piece { public string id; public GameObject prefab; public bool enemy, trap; }

    [Serializable] public sealed class Cluster { public string id; public EnemyClusterSO asset; }
    public Cluster[] clusters = Array.Empty<Cluster>();
    public Cluster FindCluster(string id) => Array.Find(clusters, entry => entry.id == id);

#if UNITY_EDITOR || LEVEL_WORKSHOP
    // 원본 TTF(약 22MB)는 제작실의 자유 입력만 쓴다. 배포판에서는 필드가 없어 Resources 카탈로그가 글꼴을 끌고 들어가지 않는다.
    [Serializable] public sealed class EditableFont { public TMPro.TMP_FontAsset bitmap; public Font source; }
    public EditableFont[] editableFonts = Array.Empty<EditableFont>();
#endif
    private readonly Dictionary<TMPro.TMP_FontAsset,TMPro.TMP_FontAsset> liveFonts = new();

    // Only free-form author text needs glyphs outside the shipped static atlas.
    internal TMPro.TMP_FontAsset FontForInput(TMPro.TMP_FontAsset bitmap)
    {
#if UNITY_EDITOR || LEVEL_WORKSHOP
        if (liveFonts.TryGetValue(bitmap,out var face) && face!=null) return face;
        var entry=Array.Find(editableFonts,item=>item.bitmap==bitmap);
        if (entry?.source==null) return bitmap;
        face=TMPro.TMP_FontAsset.CreateFontAsset(entry.source,Mathf.RoundToInt(bitmap.faceInfo.pointSize),1,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode.RASTER_HINTED,2048,2048,TMPro.AtlasPopulationMode.Dynamic,false);
        face.name=bitmap.name+" (workshop)";
        face.atlasTexture.filterMode=FilterMode.Point;
        face.atlasTexture.wrapMode=TextureWrapMode.Clamp;
        liveFonts[bitmap]=face;
        return face;
#else
        return bitmap;   // 배포판에는 원본 TTF가 없다
#endif
    }

    internal void ReleaseInputFonts()
    {
        foreach (var face in liveFonts.Values) if (face!=null) Destroy(face);
        liveFonts.Clear();
    }

    // DATA의 그림·손·음원 참조 후보. 키는 "<텍스처 GUID>:<조각 이름>"(주 에셋은 "<GUID>"). WorkshopBuild.Bake가 굽는다.
    // 플레이어 빌드에는 GUID가 없으므로 DATA의 그림·음원 값은 이 표로만 풀린다.
    // title: 손 AOC는 폴더 이름(이름이 모두 ViperHand), 음원은 Resources/Sound 아래 경로(확장자 없음), 적 몸은 프리팹 이름. preview: 손 AOC(Idle 클립의 손 첫 그림)·적 몸(첫 그림). 그림 줄은 비움.
    [Serializable] public sealed class AssetRef { public string key; public UnityEngine.Object asset; public string title; public Sprite preview; }
    public AssetRef[] assets = Array.Empty<AssetRef>();
    internal const string BodyFolder = "Assets/Prefabs/Enemy";   // 적 몸 후보 폴더(BakeBodies, 몬스터 화면 안내)
    // 아이템 화면 크게 보기의 주머니 실물(Assets/Prefabs/UI/PouchUI.prefab, Resources 밖이라 여기서 참조한다).
    public GameObject pouchPreview;

    private static WorkshopCatalog loaded;
    private static Dictionary<string,UnityEngine.Object> buildAssets;   // 빌드 씬의 DATA 키 표(ProjectParameterBindings.assets). 카탈로그보다 먼저 본다
    private static AssetRef[] indexedAssets;
    private static Dictionary<string,UnityEngine.Object> assetsByKey;
    private static Dictionary<UnityEngine.Object,string> keysByAsset;
    internal static WorkshopCatalog Shared => loaded != null ? loaded : loaded = Resources.Load<WorkshopCatalog>("WorkshopCatalog");
    // 편집 모드 재굽기가 assets 배열을 바꾸면 색인을 다시 만든다.
    private static void IndexAssets()
    {
        var table = Shared != null ? Shared.assets ?? Array.Empty<AssetRef>() : Array.Empty<AssetRef>();
        if (indexedAssets == table && assetsByKey != null) return;
        assetsByKey = new Dictionary<string,UnityEngine.Object>(StringComparer.Ordinal);
        keysByAsset = new Dictionary<UnityEngine.Object,string>();
        foreach (var entry in table)
        {
            if (entry?.asset == null || string.IsNullOrEmpty(entry.key)) continue;
            assetsByKey.TryAdd(entry.key, entry.asset);
            keysByAsset.TryAdd(entry.asset, entry.key);
        }
        indexedAssets = table;
    }
    // null → "", 표에 없으면 null.
    internal static string AssetKey(UnityEngine.Object asset)
    {
        if (asset == null) return "";
        IndexAssets();
        return keysByAsset.TryGetValue(asset, out var key) ? key : null;
    }
    // 빌드가 씬마다 넣은 키 표를 더한다. null이면 비운다(SubsystemRegistration).
    internal static void AddBuildAssets(AssetRef[] table)
    {
        if (table == null) { buildAssets = null; return; }
        buildAssets ??= new Dictionary<string,UnityEngine.Object>(StringComparer.Ordinal);
        foreach (var entry in table)
            if (entry?.asset != null && !string.IsNullOrEmpty(entry.key)) buildAssets[entry.key] = entry.asset;
    }
    internal static UnityEngine.Object FindAsset(string key, Type type)
    {
        // 빌드 표에 있으면 카탈로그(방 프리팹 전체)를 읽지 않는다. 없으면 예전처럼 카탈로그에서 찾는다.
        if (key != null && buildAssets != null && buildAssets.TryGetValue(key, out var built) && type.IsInstanceOfType(built)) return built;
        IndexAssets();
        if (key != null && assetsByKey.TryGetValue(key, out var asset) && type.IsInstanceOfType(asset)) return asset;
        throw new System.IO.InvalidDataException("원본 카탈로그에 없는 그림·소리입니다. 원본 카탈로그를 다시 구우세요: " + key);
    }
#if UNITY_EDITOR
    // WorkshopBuild.Bake가 부른다(ProjectParameters.Fields는 런타임 어셈블리 internal이다).
    // SOData·Resources의 Sprite 필드가 지금 가리키는 시트의 모든 조각(키 = 텍스처 GUID + ":" + 조각 이름)과
    // 플레이어 몸(PlayerEquipmentVisualController의 Animator)과 같은 기본 컨트롤러를 쓰는 손 AOC(키 = GUID), Resources/Sound 아래 음원(키 = GUID). 전체를 키 순으로.
    public static AssetRef[] BakeAssets(GameObject player)
    {
        var sheets = ProjectParameterBindings.All()
            .SelectMany(e => ProjectParameters.Fields(e.source).Where(f => f.type == typeof(Sprite)).Select(f => f.read() as Sprite))
            .Where(s => s != null && s.texture != null).Select(s => UnityEditor.AssetDatabase.GetAssetPath(s.texture))
            .Where(p => !string.IsNullOrEmpty(p)).Distinct().OrderBy(p => p, StringComparer.Ordinal);
        var sprites = sheets.SelectMany(path => UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
                .Select(s => new AssetRef { key = UnityEditor.AssetDatabase.AssetPathToGUID(path) + ":" + s.name, asset = s }))
            .GroupBy(a => a.key).Select(g => g.First());
        return sprites.Concat(BakeHands(player)).Concat(BakeSounds()).Concat(BakeBodies()).OrderBy(a => a.key, StringComparer.Ordinal).ToArray();
    }

    // 적 몸(EnemyMinionDataSO.minionPrefab 후보): Prefabs/Enemy 바로 아래에서 BaseEntity와 애니메이터 컨트롤러가 있는 프리팹.
    // 보스·엘리트 하위 폴더는 전용 몸이라, 컨트롤러 없는 바탕 Enemy.prefab은 몸이 아니라 뺀다. 제목 = 프리팹 이름, 미리보기 = 첫 그림.
    private static IEnumerable<AssetRef> BakeBodies() =>
        UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { BodyFolder })
            .Select(guid => (guid, path: UnityEditor.AssetDatabase.GUIDToAssetPath(guid)))
            .Where(x => System.IO.Path.GetDirectoryName(x.path).Replace('\\', '/') == BodyFolder)
            .Select(x => (x.guid, body: UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(x.path)))
            .Where(x => x.body != null && x.body.GetComponent<BaseEntity>() != null && x.body.GetComponentInChildren<Animator>(true)?.runtimeAnimatorController != null)
            .Select(x => new AssetRef { key = x.guid, asset = x.body, title = x.body.name,
                preview = x.body.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r.sprite != null)?.sprite });

    // 음원은 모두 Resources/Sound 아래다(밖의 음원은 AssetKey가 null → "(기존 연결)"로 드러난다).
    private static IEnumerable<AssetRef> BakeSounds() =>
        UnityEditor.AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Sound" })
            .Select(guid => (guid, path: UnityEditor.AssetDatabase.GUIDToAssetPath(guid)))
            .Select(x => new AssetRef { key = x.guid, asset = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(x.path),
                title = System.IO.Path.ChangeExtension(x.path.Substring("Assets/Resources/Sound/".Length), null) });

    // 손 후보 판정은 런타임(PlayerEquipmentVisualController.SynchronizeEquipment)과 같다: 기본 컨트롤러가 몸의 원래 컨트롤러와 같은 AOC.
    private static IEnumerable<AssetRef> BakeHands(GameObject player)
    {
        var visual = player != null ? player.GetComponentInChildren<PlayerEquipmentVisualController>(true) : null;
        var animator = visual != null ? visual.GetComponent<Animator>() : null;
        var body = BaseOf(animator != null ? animator.runtimeAnimatorController : null);
        if (body == null)
        {
            Debug.LogWarning("[Workshop] 플레이어 몸 컨트롤러를 찾지 못해 손 후보를 굽지 않았습니다");
            return Enumerable.Empty<AssetRef>();
        }
        return UnityEditor.AssetDatabase.FindAssets("t:AnimatorOverrideController", new[] { "Assets" })
            .Select(UnityEditor.AssetDatabase.GUIDToAssetPath)
            .Select(path => (path, aoc: UnityEditor.AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path)))
            .Where(x => x.aoc != null && BaseOf(x.aoc) == body)
            .Select(x => new AssetRef { key = UnityEditor.AssetDatabase.AssetPathToGUID(x.path), asset = x.aoc,
                title = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(x.path)), preview = HandPreview(x.aoc) })
            .ToArray();
    }

    // PlayerEquipmentVisualController.GetBaseController와 같은 32단 루프(그 함수는 private다).
    private static RuntimeAnimatorController BaseOf(RuntimeAnimatorController controller)
    {
        for (int depth = 0; depth < 32 && controller is AnimatorOverrideController; depth++)
            controller = ((AnimatorOverrideController)controller).runtimeAnimatorController;
        return controller is AnimatorOverrideController ? null : controller;
    }

    // Idle 덮어쓰기 클립(없으면 첫 덮어쓰기)의 Hand m_Sprite 첫 키. PlaytestRegressionCheck가 같은 방식으로 손 그림을 읽는다.
    private static Sprite HandPreview(AnimatorOverrideController aoc)
    {
        var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        aoc.GetOverrides(pairs);
        var clips = pairs.Select(p => p.Value).Where(c => c != null).ToArray();
        var clip = clips.FirstOrDefault(c => c.name.Contains("Idle")) ?? clips.FirstOrDefault();
        if (clip == null) return null;
        var bindings = UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip)
            .Where(b => b.path == "Hand" && b.propertyName == "m_Sprite").ToArray();
        if (bindings.Length == 0) return null;
        var keys = UnityEditor.AnimationUtility.GetObjectReferenceCurve(clip, bindings[0]);
        return keys != null && keys.Length > 0 ? keys[0].value as Sprite : null;
    }
#endif

    // The tile tab copies the Unity tile palettes listed in WorkshopBuild.Palettes: x counts columns from the left,
    // y rows from the top, both from the palette's first used cell. tile is a TileEntry id.
    [Serializable] public struct PaletteCell { public string palette, tile; public int x, y; }
    public PaletteCell[] paletteCells = Array.Empty<PaletteCell>();

    public string[] villageActors = Array.Empty<string>();
    public Template[] rooms;
    public TileEntry[] tiles;
    public Piece[] pieces;
    public MapGenerationDataSO generation;
    public GameObject playerPrefab;
    public DialogueTableSO dialogueTable;
    public RoomPrefabDataSO roomPool;
    // 층 엘리트 후보: 게임과 같은 규칙(MapGenerator.EligibleFloorElites)을 실행 중 몬스터 등록부에 적용한다.
    // 목록은 Rebuild가 DATA 가입·변형을 반영해 둔 것이고 등급은 살아 있는 값이라 일반 ↔ 엘리트 변경과 새 몬스터가 바로 보인다.
    // 등록부는 바인딩에서 찾는다. 편집기 플레이는 DATA에 구조 문서가 없으면 콘텐츠 화면을 열기 전까지 등록부를 묶지 않으므로
    // 그때는 게임처럼 GameManager 프리팹의 DataManager가 가리키는 등록부(원본 그대로)를 읽는다.
    internal EnemyMinionDataSO[] Elites
    {
        get
        {
            var registry = ProjectParameterBindings.Registries().OfType<MinionRegistrySO>().FirstOrDefault();
            if (registry != null) return MapGenerator.EligibleFloorElites(registry.eliteMinionData, registry.enemyMinionData).ToArray();
#if UNITY_EDITOR
            var manager = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/GameManager.prefab")?.GetComponentInChildren<DataManager>(true);
            return MapGenerator.EligibleFloorElites(manager).ToArray();
#else
            return Array.Empty<EnemyMinionDataSO>();
#endif
        }
    }
    public Template DefaultRoom => rooms.FirstOrDefault(r => r.inPool && r.type == RoomType.Normal) ?? rooms[0];
    public Template FindRoom(string id) => Array.Find(rooms, r => r.id == id);
    // A template whose prefab was deleted or re-created keeps its old entry until the catalog is rebuilt.
    // Such entries are hidden so one stale room cannot break every list that draws it.
    private void OnEnable()
    {
        if (rooms == null) return;
        int before = rooms.Length;
        rooms = rooms.Where(r => r != null && r.room != null).ToArray();
        if (rooms.Length != before)
            Debug.LogWarning($"[Workshop] 프리팹을 찾을 수 없는 방 {before - rooms.Length}개를 목록에서 제외했습니다. Tools/제작실/원본 카탈로그 다시 굽기로 다시 만드세요.");
    }
    private TileEntry[] indexedTiles;
    private Dictionary<string,TileBase> tilesById;
    private Dictionary<TileBase,string> idsByTile;
    private void IndexTiles()
    {
        if (indexedTiles==tiles && tilesById!=null) return;
        tilesById=tiles.ToDictionary(entry=>entry.id,entry=>entry.tile);
        idsByTile=tiles.ToDictionary(entry=>entry.tile,entry=>entry.id);
        indexedTiles=tiles;
    }
    public TileBase Tile(string id)
    {
        IndexTiles();
        return id!=null && tilesById.TryGetValue(id,out var tile) ? tile : null;
    }
    public string Id(TileBase tile)
    {
        IndexTiles();
        return tile!=null && idsByTile.TryGetValue(tile,out var id) ? id : null;
    }
    public Piece FindPiece(string id) => Array.Find(pieces, p => p.id == id);
    // 시험장 허수아비. 전투 없는 방에 바로 서 있어야 하므로 소품(enemy=false)으로 굽는다.
    public const string DummyName = "Enemy Scarecrow";
    public Piece Dummy => Array.Find(pieces, p => p.prefab != null && p.prefab.name == DummyName);

    public static readonly string[] Layers = { "Ground", "Wall", "Shadow", "Unsteppable" };
    public static Tilemap Map(Transform room, int layer) =>
        Array.Find(room.GetComponentsInChildren<Tilemap>(true), map => map.name == Layers[layer]);

    // Sibling indices address an authored instance within a content-hashed template.
    public static string PathOf(Transform root, Transform node) =>
        node == root ? "" : PathOf(root,node.parent) + "/" + node.GetSiblingIndex();
    public static Transform Resolve(Transform root, string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        foreach (var token in path.Substring(1).Split('/'))
        {
            if (!int.TryParse(token,out int index) || index < 0 || index >= root.childCount) return null;
            root = root.GetChild(index);
        }
        return root;
    }
}
