using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// One lock and recovery record per document; game saves and local autosaves use their own roots.
public static class ProjectContentStore
{
#if UNITY_EDITOR
    internal static Action<string> AfterReplacementForCheck;
#endif
    public static string Root => Path.Combine(ProjectDataConnection.Checkout ?? Application.streamingAssetsPath,"DATA");
    internal static bool Authoring => ProjectDataConnection.Checkout!=null;
    internal static string State => Path.Combine(ProjectDataConnection.Checkout,"Library","ProjectContent");
    public static void RecoverPending()
    {
        if(ProjectDataConnection.Checkout==null || !Directory.Exists(State))return;
        var journals=Directory.GetFiles(State,"pending.json",SearchOption.AllDirectories);
        foreach(string path in journals)
        {
            string document=Path.GetDirectoryName(path).Substring(State.Length+1).Replace('\\','/');
            // 잠긴 문서·틀린 경로 하나가 나머지 문서의 복구를 막지 않게 한다.
            try{ WithDocument(document,(_,journal)=>true); }
            catch(Exception error) when(IsDataError(error)){ Debug.LogWarning("[DATA] "+document+" 저장 복구를 건너뜁니다 · "+error.Message); }
        }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void RecoverOnStartup()=>TryReadPublished("저장 복구",RecoverPending);
    internal static string Json(JToken value) => value.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n";
    private static readonly HashSet<string> reported=new();
    // 문서 내용이나 디스크 문제로 난 예외. 그 문서만 건너뛰고 게임 기본값을 쓴다.
    // InvalidCastException: 배열 원소가 문자열이 아닌 문서(Values<string>()).
    internal static bool IsDataError(Exception error)=>error is IOException or InvalidDataException or JsonException or
        ArgumentException or FormatException or OverflowException or KeyNotFoundException or InvalidCastException;
    internal static bool TryReadPublished(string document,Action read)
    {
        try{read();reported.Remove(document);return true;}
        catch(Exception error) when(IsDataError(error))
        {
            if(reported.Add(document)) Debug.LogWarning("[DATA] "+document+" · "+error.Message+" · 게임 기본값을 사용합니다.");
            return false;
        }
    }
    internal static string PathFor(string folder, string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Contains('\\') || relative.Contains(':') ||
            relative.Split('/').Any(part => part is "" or "." or "..")) throw new InvalidDataException("잘못된 DATA 경로: " + relative);
        return Path.Combine(folder, relative);
    }

    internal static void ReplaceFile(string path, string value)
    {
        if (value == null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            { writer.Write(value); writer.Flush(); stream.Flush(true); }
            // 백신·색인기가 방금 읽은 파일을 잠깐 잡고 있으면 Replace가 "바꿀 파일을 제거할 수 없습니다"로 실패한다. 잠깐 기다려 다시 한다.
            for (int attempt = 1; ; attempt++)
            {
                try { if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path); break; }
                catch (Exception error) when (attempt < 40 && error is IOException or UnauthorizedAccessException && !(error is FileNotFoundException or DirectoryNotFoundException))
                {
                    // 재시도가 실제로 일어나는지 로그로 남긴다(잠금이 아니라 저장 경로의 회귀라면 같은 파일에서 매번 보인다).
                    Debug.LogWarning($"[Workshop] {Path.GetFileName(path)} 바꾸기 재시도 {attempt}: {error.Message}");
                    System.Threading.Thread.Sleep(50);
                }
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    // 기록대로 마저 쓴다. 그사이 밖에서 바뀐 파일은 디스크 값을 두고(문서를 게임 기본값에 묶어 두지 않는다) 기록을 옆으로 옮겨 쓰려던 값을 남긴다.
    // 돌려주는 값: 디스크 값을 둔 파일.
    private static List<string> Finish(string document, string folder, string journal, JArray writes)
    {
        var skipped = new List<string>();
        foreach (JObject entry in writes)
        {
            string path = PathFor(folder, (string)entry["file"]);
            string actual = File.Exists(path) ? File.ReadAllText(path) : null;
            string after = (string)entry["after"];
            if (actual == after) continue;
            if (actual != (string)entry["before"]) { skipped.Add((string)entry["file"]); continue; }
            ReplaceFile(path, after);
#if UNITY_EDITOR
            AfterReplacementForCheck?.Invoke(path);
#endif
        }
        if (skipped.Count > 0) SetAside(document, journal, "저장 복구 중 외부 변경: " + string.Join(", ", skipped) + " · 디스크 값을 둡니다");
        else File.Delete(journal);
        return skipped;
    }
    // 복구 기록을 pending.conflict-<UTC 시각>.json으로 옮긴다. 다음 접근이 같은 기록에 다시 걸리지 않는다.
    private static void SetAside(string document, string journal, string why)
    {
        string stem = Path.Combine(Path.GetDirectoryName(journal), "pending.conflict-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
        string aside = stem + ".json";
        for (int n = 2; File.Exists(aside); n++) aside = stem + "-" + n.ToString(CultureInfo.InvariantCulture) + ".json";
        File.Move(journal, aside);
        Debug.LogWarning("[DATA] " + document + " " + why + ". 저장하려던 값: " + aside);
    }

    internal static T WithDocument<T>(string document, Func<string,string,T> action)
    {
        string folder = PathFor(Root, document);
        if (ProjectDataConnection.Checkout==null) return action(folder, null);
        string state = PathFor(State, document);
        Directory.CreateDirectory(state);
        using var guard = new FileStream(Path.Combine(state, "write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string journal = Path.Combine(state, "pending.json");
        if (File.Exists(journal))
        {
            JArray writes = null;
            try
            {
                writes = JArray.Parse(File.ReadAllText(journal));
                if (writes.Any(t => t is not JObject)) throw new JsonReaderException("기록 원소가 객체가 아닙니다");
            }
            catch (JsonException error) { SetAside(document, journal, "저장 복구 기록을 읽지 못했습니다(" + error.Message + ")"); writes = null; }
            if (writes != null) Finish(document, folder, journal, writes);
        }
        return action(folder, journal);
    }

    private static string Value(Dictionary<string,string> map, string key) => map.TryGetValue(key, out var v) ? v : null;
    private static JToken Parse(string json) => json == null ? null : JToken.Parse(json);
    internal sealed class Conflict : IOException
    {
        internal readonly string field;
        internal readonly JToken basis, mine, disk;
        internal bool useMine;
        internal Conflict(string field,JToken basis,JToken mine,JToken disk) : base("서로 다르게 바뀐 항목: "+field)
        { this.field=field; this.basis=basis; this.mine=mine; this.disk=disk; }
    }
    internal static JToken Merge(JToken basis, JToken mine, JToken disk, string path, Dictionary<string,Conflict> choices)
    {
        if (JToken.DeepEquals(mine, basis)) return disk;
        if (JToken.DeepEquals(disk, basis) || JToken.DeepEquals(mine, disk)) return mine;
        if ((basis == null || basis is JObject) && mine is JObject m && disk is JObject d)
        {
            var result = new JObject();
            foreach (string key in m.Properties().Concat(d.Properties()).Select(p=>p.Name).Distinct().OrderBy(k=>k,StringComparer.Ordinal))
            {
                var next = Merge(basis?[key], m[key], d[key], path + "/" + key,choices);
                if (next != null) result.Add(key, next.DeepClone());
            }
            return result;
        }
        if(choices!=null && choices.TryGetValue(path,out var choice) && JToken.DeepEquals(choice.basis,basis) &&
            JToken.DeepEquals(choice.mine,mine) && JToken.DeepEquals(choice.disk,disk)) return choice.useMine ? mine : disk;
        throw new Conflict(path,basis,mine,disk);
    }

    internal static Dictionary<string,string> Read(string folder)
    {
        var files = new Dictionary<string,string>(StringComparer.Ordinal);
        if (Directory.Exists(folder))
            foreach (string path in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
                files.Add(path.Substring(folder.Length + 1).Replace('\\','/'), File.ReadAllText(path));
        return files;
    }

    internal static Dictionary<string,string> Save(string document, Dictionary<string,string> basis,
        Dictionary<string,string> mine, Action<Dictionary<string,string>> validate, Dictionary<string,Conflict> choices=null)
    {
        if (!Authoring) throw new InvalidOperationException("프로젝트 데이터 저장은 연결된 제작실에서 사용하세요.");
        return WithDocument(document, (folder,journal) =>
        {
            var disk = Read(folder);
            var merged = new Dictionary<string,string>(disk, StringComparer.Ordinal);
            var changes = new JArray();
            foreach (var key in basis.Keys.Union(mine.Keys).OrderBy(k=>k,StringComparer.Ordinal))
            {
                // 값 파일은 없음 = 빈 값이라 칸 단위로 합친다(DraftStore.Recover와 같다). 모든 칸을 되돌린 저장이 동료가 고친 다른 칸과 통째로 충돌하지 않게.
                // 합친 결과가 비면 파일을 지운다. 구조·정의 파일은 그대로 null = 지움이다.
                bool values = key == "parameters.json";
                JToken Side(Dictionary<string,string> map) => Parse(Value(map,key)) ?? (values ? new JObject() : null);
                var previous = Side(basis); var desired = Side(mine);
                if (JToken.DeepEquals(previous,desired)) continue;
                var current = Parse(Value(disk,key));
                var next = Merge(previous,desired,current ?? (values ? new JObject() : null),document+"/"+key,choices);
                if (values && next is JObject { Count: 0 }) next = null;
                if (JToken.DeepEquals(current,next)) continue;
                string value = next == null ? null : Json(next);
                if (value == null) merged.Remove(key); else merged[key] = value;
                changes.Add(new JObject { ["file"]=key, ["before"]=Value(disk,key), ["after"]=value });
            }
            validate(merged);
            if (changes.Count > 0)
            {
                ReplaceFile(journal, Json(changes));
                // 잠금 안이라 닿지 않지만 디스크 값을 둔 파일이 있으면 성공으로 알리지 않는다.
                var skipped = Finish(document, folder, journal, changes);
                if (skipped.Count > 0) throw new IOException("저장 중 외부 변경으로 쓰지 못한 파일: " + string.Join(", ", skipped));
            }
            return merged;
        });
    }
}
