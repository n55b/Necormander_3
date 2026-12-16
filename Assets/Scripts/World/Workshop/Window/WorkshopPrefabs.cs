#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// What kind of room a prefab is. The tag decides the folder a saved room goes to.
internal enum RoomTag { Normal, Elite, Boss, Reward, Shop, Augment, Spawn, Tutorial }

// Saves workshop rooms as real room prefabs under "Room Map Prefabs/<Tag>/Variants".
// Registering a saved prefab in RoomPrefabData stays a manual step in the inspector.
public static class WorkshopPrefabs
{
    internal const string Root = "Assets/Prefabs/Map/Room Map Prefabs";
    internal static readonly RoomTag[] Tags = (RoomTag[])Enum.GetValues(typeof(RoomTag));
    // Set by the editor assembly; rebuilding the catalog needs editor-only code.
    public static Action RebuildCatalog;
    // 방 프리팹을 저장·삭제한 횟수. 프리팹 내용을 읽는 캐시(초안 목록 WorkshopDrafts.List, 몬스터 화면 배선 색인)가 굽기 없이도 다시 읽게 한다.
    internal static int Changes;

#if UNITY_EDITOR
    internal static bool Available => true;
#else
    internal static bool Available => false;
#endif

    internal static string Label(RoomTag tag) => tag switch
    {
        RoomTag.Normal => "일반", RoomTag.Elite => "엘리트", RoomTag.Boss => "보스", RoomTag.Reward => "보상",
        RoomTag.Shop => "상점", RoomTag.Augment => "증강", RoomTag.Spawn => "시작", _ => "튜토리얼"
    };
    internal static string ShortLabel(RoomTag tag) => tag == RoomTag.Tutorial ? "튜토" : Label(tag);
    internal static string Folder(RoomTag tag) => tag == RoomTag.Tutorial ? Root + "/Tutorial" : Root + "/" + tag + "/Variants";
    private static string Prefix(RoomTag tag) => tag == RoomTag.Tutorial ? "Tutorial_" : "Room_" + tag;
    internal static string PathFor(RoomTag tag, string name) => Folder(tag) + "/" + name + ".prefab";
    private static RoomType? TypeFor(RoomTag tag) => tag switch
    {
        RoomTag.Normal => RoomType.Normal, RoomTag.Elite => RoomType.Elite, RoomTag.Boss => RoomType.Boss,
        RoomTag.Reward => RoomType.Reward, RoomTag.Shop => RoomType.Shop, RoomTag.Augment => RoomType.Augment,
        RoomTag.Spawn => RoomType.Spawn, _ => null
    };

    internal static string PathOf(WorkshopCatalog.Template template)
    {
#if UNITY_EDITOR
        return template?.room != null ? AssetDatabase.GetAssetPath(template.room.gameObject) : null;
#else
        return null;
#endif
    }

    internal static RoomTag TagOf(WorkshopCatalog.Template template)
    {
        if (template.tutorialOrder > 0) return RoomTag.Tutorial;
        string path = PathOf(template);
        if (!string.IsNullOrEmpty(path))
        {
            if (path.StartsWith(Root + "/Tutorial/", StringComparison.Ordinal)) return RoomTag.Tutorial;
            foreach (var tag in Tags)
                if (path.StartsWith(Root + "/" + tag + "/", StringComparison.Ordinal)) return tag;
        }
        return template.type switch
        {
            RoomType.Elite => RoomTag.Elite, RoomType.Boss => RoomTag.Boss, RoomType.Reward => RoomTag.Reward,
            RoomType.Shop or RoomType.EnhanceShop => RoomTag.Shop, RoomType.Augment => RoomTag.Augment,
            RoomType.Spawn => RoomTag.Spawn, _ => RoomTag.Normal
        };
    }

    // 게임이 쓰는 방: 방 풀(RoomPrefabData)에 든 방과 튜토리얼 순서(MapGenerationDataSO.tutorialRooms)에 든 방.
    internal static bool IsRegistered(WorkshopCatalog catalog, WorkshopCatalog.Template template) =>
        template.tutorialOrder > 0 || (catalog.roomPool != null && template.room != null &&
        catalog.roomPool.roomEntries.Any(entry => entry.prefabs != null && entry.prefabs.Contains(template.room.gameObject)));

    // 방 삭제를 막는 이유(여럿이면 ' · '로 잇는다), 막을 것이 없으면 null. 지우면 튜토리얼·던전 생성이 깨지거나
    // 그 방을 원본으로 쓰는 초안이 말없이 '원본 방이 삭제되었습니다'로 잠긴다. 그 방 자신의 초안(id == 방 id)은 삭제가 함께 지운다.
    internal static string DeleteBlocker(WorkshopCatalog catalog, WorkshopCatalog.Template t, IEnumerable<WorkshopDrafts.Entry> drafts)
    {
        var reasons = new List<string>();
        if (t.tutorialOrder > 0) reasons.Add("튜토리얼 순서에 든 방");
        else if (IsRegistered(catalog, t)) reasons.Add("RoomPrefabData에 등록된 방 · 등록을 먼저 해제하세요");
        var users = drafts.Where(d => d.error == null && d.doc.template == t.id && d.doc.id != t.id).Select(d => d.doc.title).ToList();
        if (users.Count > 0) reasons.Add("이 방을 원본으로 쓰는 초안 " + users.Count + "개 · " + string.Join(", ", users.Take(2)));
        return reasons.Count == 0 ? null : string.Join(" · ", reasons);
    }

    // 고정 적을 둘 수 있는 방: 일반 전투(NormalRoomEvent)가 있어야 저장한 적이 웨이브로 나온다.
    internal static bool AllowsEnemies(WorkshopCatalog.Template t) => t.room.TryGetComponent<NormalRoomEvent>(out _);

    // 저장 태그가 원본 방의 이벤트와 맞는지. 게임은 roomType이 아니라 방의 IRoomEvent(RoomInstance)로 동작하므로
    // 일반 방을 '보스'로 저장하면 보스 방 자리에 일반 전투가 돈다. 튜토리얼 방은 이벤트가 섞여 있어 늘 맞는다.
    internal static bool EventFits(WorkshopCatalog.Template t, RoomTag tag)
    {
        t.room.TryGetComponent<IRoomEvent>(out var ev);
        return tag switch
        {
            RoomTag.Normal or RoomTag.Augment => ev is NormalRoomEvent,
            RoomTag.Elite => ev is EliteRoomEvent, RoomTag.Boss => ev is BossRoomEvent, RoomTag.Reward => ev is RewardRoomEvent,
            RoomTag.Shop => ev is ShopRoomEvent, RoomTag.Spawn => ev is SpawnRoomEvent, _ => true
        };
    }

    // The base a new empty room borrows its doors, tilemap layers and room events from.
    internal static WorkshopCatalog.Template BaseFor(WorkshopCatalog catalog, RoomTag tag) =>
        catalog.rooms.Where(t => TagOf(t) == tag).OrderByDescending(t => t.inPool)
            .ThenBy(t => t.title, NaturalOrder.Instance).FirstOrDefault();

    // "Room_Normal 9" → "Room_Normal 10"; "Tutorial_07" → "Tutorial_08". A bare "Room_Elite" counts as 1.
    internal static string SuggestName(RoomTag tag, WorkshopCatalog catalog)
    {
        string prefix = Prefix(tag);
        var names = catalog.rooms.Select(t => t.title).ToList();
#if UNITY_EDITOR
        if (AssetDatabase.IsValidFolder(Folder(tag)))
            names.AddRange(AssetDatabase.FindAssets("t:Prefab", new[] { Folder(tag) })
                .Select(guid => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid))));
#endif
        int highest = 0;
        var pattern = new Regex("^" + Regex.Escape(prefix) + (tag == RoomTag.Tutorial ? @"(\d+)$" : @"(?: (\d+))?$"));
        foreach (string name in names)
        {
            var match = pattern.Match(name);
            if (!match.Success) continue;
            highest = Math.Max(highest, match.Groups[1].Success ? int.Parse(match.Groups[1].Value) : 1);
        }
        return tag == RoomTag.Tutorial ? prefix + (highest + 1).ToString("D2") : prefix + " " + (highest + 1);
    }

    internal static string CheckName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return "방 이름을 입력하세요.";
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.StartsWith("."))
            return "이름에 쓸 수 없는 문자가 있습니다.";
        return null;
    }

    // Half the distance between opposite exits, in cells. Medium matches the average normal room.
    internal static readonly (string label, int x, int y)[] Sizes = { ("작게", 22, 15), ("보통", 30, 22), ("크게", 40, 28) };

    // A fresh document over a base template: every authored tile erased, every editable object removed,
    // and one exit per side laid out as an exact cross around cell (0, 0).
    // 상점 주인: 상점 방의 기능 배치물(ShopNPC 진열, EnhanceShopNPC 강화). 새 빈 방도 이것은 남긴다.
    internal static bool IsShopKeeper(Transform node) =>
        node != null && (node.GetComponent<ShopNPC>() != null || node.GetComponent<EnhanceShopNPC>() != null);

    internal const string ShopKeeperProblem = "상점 방에 상점 NPC가 없습니다 · 새 상점 방을 다시 만들거나 기존 상점 방을 복제하세요.";

    // 상점 태그로 저장할 방에 남는 상점 주인이 하나도 없는지. 팔레트에는 NPC가 없으니 원본 방의 NPC 중 지우지 않은 것만 센다.
    internal static bool MissingShopKeeper(WorkshopCatalog.Template template, WorkshopRoom doc, RoomTag tag)
    {
        if (tag != RoomTag.Shop || template?.room == null || doc == null) return false;
        var root = template.room.transform;
        var removed = new HashSet<Transform>(doc.pieces
            .Where(p => p != null && p.removed && !string.IsNullOrEmpty(p.source))
            .Select(p => WorkshopCatalog.Resolve(root, p.source)).Where(t => t != null));
        return !root.GetComponentsInChildren<Transform>(true).Any(n => IsShopKeeper(n) && !removed.Contains(n));
    }

    internal static WorkshopRoom Empty(WorkshopCatalog.Template template, string title, int size = 1)
    {
        var doc = WorkshopRoom.Create(template);
        doc.title = title;
        var root = template.room.transform;
        doc.clearTiles = true;
        doc.singleDoors = true;
        var ground = WorkshopCatalog.Map(root, 0);
        Func<Vector2Int, Vector3> cellLocal = null;
        if (ground != null)
        {
            // New rooms are centred on cell (0, 0) so the cursor reads X 0 Y 0 at the middle of the cross.
            var center = Vector2Int.zero;
            var cellSize = ground.GetComponentInParent<Grid>()?.cellSize ?? Vector3.one;
            Vector3 Local(Vector2Int cell) => root.InverseTransformPoint(ground.transform.TransformPoint(
                new Vector3((cell.x + .5f) * cellSize.x, (cell.y + .5f) * cellSize.y, 0)));
            cellLocal = Local;
            var reach = Sizes[Mathf.Clamp(size, 0, Sizes.Length - 1)];
            var existing = new HashSet<Vector2Int>(root.GetComponentsInChildren<RoomAnchor>(true).Select(a => a.direction));
            foreach (var direction in new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down })
            {
                // Tutorial rooms are chained in a fixed order; they keep only the sides their base already uses.
                if (template.tutorialOrder > 0 && !existing.Contains(direction)) continue;
                doc.SetDoor(direction, Local(center + new Vector2Int(direction.x * reach.x, direction.y * reach.y)));
            }
        }
        int keepers = 0;
        foreach (var node in root.GetComponentsInChildren<Transform>(true))
        {
            if (!WorkshopGeometry.IsEditablePiece(root, node)) continue;
            string key = WorkshopCatalog.PathOf(root, node);
            // 상점 주인(ShopNPC·EnhanceShopNPC)은 방의 기능이라 지우지 않는다. 빈 바닥 밖에 서지 않게 가운데 양옆(±6칸, 상호작용 범위가 겹치지 않는 간격)으로 옮긴다.
            // 옮긴 배치물이라 sourceName을 남겨, 바탕 방이 바뀌어 경로가 다른 오브젝트를 가리키면 초안 목록이 잡게 한다.
            if (IsShopKeeper(node))
            {
                var spot = cellLocal != null ? cellLocal(new Vector2Int(keepers++ % 2 == 0 ? -6 : 6, 2)) : root.InverseTransformPoint(node.position);
                doc.pieces.Add(new WorkshopRoom.Piece { id = key, source = key, sourceName = node.name, local = spot });
                continue;
            }
            // sourceName은 비운다: 새 빈 방은 바탕의 배치물을 모두 지우므로 바탕 방이 바뀌어 경로가 밀려도 결과가 같다.
            // 이름을 남기면 바탕(보통 DefaultRoom)을 저장할 때마다 그 바탕으로 만든 새 방 초안이 모두 '열 수 없음'으로 잠긴다.
            doc.pieces.Add(new WorkshopRoom.Piece { id = key, source = key, local = root.InverseTransformPoint(node.position), removed = true });
        }
        return doc;
    }

    internal static string Save(WorkshopRoom doc, WorkshopCatalog catalog, RoomTag tag, string name)
    {
#if UNITY_EDITOR
        string problem = CheckName(name);
        if (problem != null) throw new IOException(problem);
        name = name.Trim();
        var template = catalog.FindRoom(doc.template) ?? throw new IOException("원본 방을 찾을 수 없습니다.");
        string source = PathOf(template);
        string target = PathFor(tag, name);
        if (target != source && File.Exists(target)) throw new IOException("같은 이름의 방이 이미 있습니다 · " + target);
        doc.Validate(catalog);
        // 방 이벤트 규칙은 Validate가 아니라 여기서 막는다: Validate에 넣으면 규칙 전에 만든 초안이 열리지도 않아 고칠 수 없다.
        if (!EventFits(template, tag)) throw new IOException("이 방의 이벤트와 맞지 않는 태그입니다 · " + Label(tag));
        if (MissingShopKeeper(template, doc, tag)) throw new IOException(ShopKeeperProblem);
        int enemies = AllowsEnemies(template) ? 0 : doc.pieces.Count(p => string.IsNullOrEmpty(p.source) && !p.removed && catalog.FindPiece(p.catalog)?.enemy == true);
        if (enemies > 0) throw new IOException("일반 전투가 없는 방에 고정 적 " + enemies + "개 · 지운 뒤 저장하세요.");
        EnsureFolder(Folder(tag));
        var root = PrefabUtility.LoadPrefabContents(source);
        try
        {
            AssembleSaved(doc, root, catalog, tag);
            PrefabUtility.SaveAsPrefabAsset(root, target, out bool saved);
            if (!saved) throw new IOException("프리팹을 저장하지 못했습니다 · " + target);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); Changes++; }
        RebuildCatalog?.Invoke();
        return target;
#else
        throw new InvalidOperationException("프리팹 저장은 Unity 에디터에서 사용할 수 있습니다.");
#endif
    }

    internal static void Delete(WorkshopCatalog catalog, WorkshopCatalog.Template template)
    {
#if UNITY_EDITOR
        // 목록의 삭제 버튼이 이미 막지만, 다른 길로 불러도 같은 관문을 지난다.
        if (DeleteBlocker(catalog, template, WorkshopDrafts.List(catalog)) is string blocker) throw new IOException(blocker);
        string path = PathOf(template) ?? throw new IOException("삭제할 프리팹을 찾을 수 없습니다.");
        Changes++;
        if (!AssetDatabase.MoveAssetToTrash(path)) throw new IOException("프리팹을 삭제하지 못했습니다 · " + path);
        WorkshopDrafts.Delete(template.id);
        RebuildCatalog?.Invoke();
#else
        throw new InvalidOperationException("프리팹 삭제는 Unity 에디터에서 사용할 수 있습니다.");
#endif
    }

    internal static void Reveal(string path)
    {
#if UNITY_EDITOR
        var asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null) return;
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
#endif
    }

#if UNITY_EDITOR
    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    // 저장 쪽 조립(WorkshopGeometry.Assemble, trial = false). 자동 점검 '방 · 조립 일치'가 F6 시험 쪽과 비교한다.
    internal static void AssembleSaved(WorkshopRoom doc, GameObject root, WorkshopCatalog catalog, RoomTag tag)
    {
        WorkshopGeometry.Assemble(doc, root.transform, catalog, tag == RoomTag.Tutorial, false,
            (prefab, parent) => (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent));
        var type = TypeFor(tag);
        if (type.HasValue) root.GetComponent<RoomInstance>().roomType = type.Value;
    }
#endif
}

// One recovery slot per room, overwritten while editing and removed by a real save.
// Kept under the project's Library folder so it never reaches Git and never piles up.
internal static class WorkshopDrafts
{
    internal sealed class Entry
    {
        internal WorkshopRoom doc;
        internal DateTime time;
        internal string error;
    }
    internal static string Folder => TestFolder ?? Path.Combine(ProjectDataConnection.Checkout ?? Application.persistentDataPath, "Library", "LevelWorkshop", "Drafts");
    // Set only by the editor self check, so its throwaway room never lands next to the user's drafts.
    internal static string TestFolder;
    internal static string PathFor(string id) =>
        Guid.TryParseExact(id, "N", out _) ? Path.Combine(Folder, id + ".json") : throw new InvalidDataException("방 ID가 유효하지 않습니다.");
    internal static void Write(string id, string json)
    {
        string path = PathFor(id);
        pending.Remove(path);   // 늦게 도는 옛 쓰기가 이 값을 덮지 않게
        ProjectContentStore.ReplaceFile(path, json);
    }
    internal static void Delete(string id)
    {
        string path = PathFor(id);
        pending.Remove(path);
        if (File.Exists(path)) File.Delete(path);
    }

    // 편집마다 쓰는 복구(방 편집의 Recover)는 fsync라 2만 칸 방에서 편집 한 번이 길어진다. 경로째 모아 Tick이 0.5초에 한 번 쓴다(DraftStore와 같다).
    // 남은 쓰기는 Flush가 바로 쓴다: 목록 읽기(List), 시험 시작(Play), 창 비활성·파괴, Application.quitting, 스크립트 다시 불러오기 전, 검사가 폴더를 읽기 전.
    // ponytail: 강제 종료 직전 0.5초의 편집은 잃는다. 줄이려면 간격을 줄인다.
    private static readonly Dictionary<string, string> pending = new(StringComparer.Ordinal);
    private static float next;
    internal static void WriteSoon(string id, string json) => pending[PathFor(id)] = json;   // 경로는 지금 폴더(점검의 TestFolder 포함)로 정한다
    internal static void Tick() { if (pending.Count > 0 && Time.realtimeSinceStartup >= next) Flush(); }
    internal static void Flush()
    {
        next = Time.realtimeSinceStartup + .5f;
        if (pending.Count == 0) return;
        var writes = pending.ToArray();
        pending.Clear();
        foreach (var (path, json) in writes)
            try { ProjectContentStore.ReplaceFile(path, json); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.LogWarning("[Workshop] 방 임시 저장을 쓰지 못했습니다 · " + path + " · " + e.Message); }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        pending.Clear(); read.Clear();
        Application.quitting -= Flush; Application.quitting += Flush;
#if UNITY_EDITOR
        AssemblyReloadEvents.beforeAssemblyReload -= Flush; AssemblyReloadEvents.beforeAssemblyReload += Flush;
#endif
    }

    // 읽은 초안(경로 → 파일 시각·길이와 그 결과). 목록을 그릴 때마다 모든 파일을 다시 읽지 않는다.
    // 파일이 바뀌면(시각·길이) 그 파일만 다시 읽고, 원본 카탈로그(굽기가 방 배열을 새로 만든다)·방 저장·삭제(WorkshopPrefabs.Changes)가 바뀌면 모두 다시 읽는다.
    // 방을 열 때(Begin) 그 문서는 편집할 실물이 되므로 Release가 여기서 뺀다: 편집 중인 문서를 목록이 들고 있지 않는다.
    private static readonly Dictionary<string, (DateTime time, long length, Entry entry)> read = new(StringComparer.Ordinal);
    private static (WorkshopCatalog catalog, WorkshopCatalog.Template[] rooms, int changes) readFor;
    internal static void Release(WorkshopRoom doc)
    {
        foreach (var path in read.Where(r => r.Value.entry.doc == doc).Select(r => r.Key).ToArray()) read.Remove(path);
    }

    internal static List<Entry> List(WorkshopCatalog catalog)
    {
        Flush();
        var list = new List<Entry>();
        if (readFor != (catalog, catalog.rooms, WorkshopPrefabs.Changes)) { read.Clear(); readFor = (catalog, catalog.rooms, WorkshopPrefabs.Changes); }
        if (!Directory.Exists(Folder)) { read.Clear(); return list; }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in Directory.GetFiles(Folder, "*.json"))
        {
            var file = new FileInfo(path);
            seen.Add(path);
            if (read.TryGetValue(path, out var known) && known.time == file.LastWriteTimeUtc && known.length == file.Length) { list.Add(known.entry); continue; }
            var entry = new Entry { time = file.LastWriteTimeUtc };
            try
            {
                var doc = JsonUtility.FromJson<WorkshopRoom>(File.ReadAllText(path)) ?? throw new InvalidDataException("임시 저장을 읽을 수 없습니다.");
                var template = catalog.FindRoom(doc.template) ?? throw new InvalidDataException("원본 방이 삭제되었습니다.");
                // 원본 프리팹이 바뀌어도(저장·바탕 편집) 작업을 잠그지 않되, 고친 원본 배치물이 아직 같은 오브젝트를 가리키는지
                // 이름으로 대조한다. id가 형제 순서 경로라 원본에서 오브젝트가 빠지면 같은 경로가 다른 오브젝트를 옮기거나 지운다.
                // ponytail: 이름만 비교해 같은 이름 형제(예: Torch 둘) 사이의 밀림은 못 잡는다. 필요하면 원본 로컬 위치도 기록해 대조한다.
                // sourceName이 없는 옛 초안은 대조 없이 연다(잠가 두지 않는다).
                if (doc.baseRevision != template.revision)
                {
                    var root = template.room.transform;
                    if (doc.pieces.Any(p => p != null && !string.IsNullOrEmpty(p.source) && !string.IsNullOrEmpty(p.sourceName) &&
                                            WorkshopCatalog.Resolve(root, p.source)?.name != p.sourceName))
                        throw new InvalidDataException("원본 방이 바뀌어 고친 배치물이 맞지 않습니다 · 이 초안은 열 수 없습니다.");
                    doc.baseRevision = template.revision;
                }
                doc.Validate(catalog);
                entry.doc = doc;
            }
            catch (Exception error)
            {
                entry.error = error.Message;
                entry.doc = new WorkshopRoom { id = Path.GetFileNameWithoutExtension(path), title = Path.GetFileNameWithoutExtension(path) };
            }
            read[path] = (entry.time, file.Length, entry);
            list.Add(entry);
        }
        foreach (var gone in read.Keys.Where(p => !seen.Contains(p)).ToArray()) read.Remove(gone);
        return list.OrderByDescending(e => e.time).ToList();
    }

    internal static string NextNewName(IEnumerable<Entry> drafts)
    {
        int highest = 0;
        foreach (var entry in drafts)
        {
            var match = Regex.Match(entry.doc?.title ?? "", @"^NewMap(\d+)$");
            if (match.Success) highest = Math.Max(highest, int.Parse(match.Groups[1].Value));
        }
        return "NewMap" + (highest + 1).ToString("D2");
    }
}

// "Room_Normal 2" sorts before "Room_Normal 10".
internal sealed class NaturalOrder : IComparer<string>
{
    internal static readonly NaturalOrder Instance = new();
    public int Compare(string a, string b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (D(a[i]) && D(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && D(a[i])) i++;
                while (j < b.Length && D(b[j])) j++;
                int byValue = long.Parse(a.Substring(si, Math.Min(18, i - si))).CompareTo(long.Parse(b.Substring(sj, Math.Min(18, j - sj))));
                if (byValue != 0) return byValue;
            }
            else
            {
                int byChar = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                if (byChar != 0) return byChar;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
        // ASCII 숫자만: char.IsDigit은 전각 '１' 같은 숫자도 참이라 long.Parse가 예외를 던져 방 목록 정렬이 깨진다.
        static bool D(char c) => c >= '0' && c <= '9';
    }
}
#endif
