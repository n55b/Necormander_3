using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// 야전식당 메타 진행(런이 끝나도 남는 것, 노션 9번 저장): 페소, 해금한 일반 레시피와 ★, 공개된 특산 힌트, 해금한 특산 레시피,
/// 소환수 선호 발견 기록, 메뉴 늘리기 횟수와 지금 후보. 런 세이브(save_data.json)와 별도 파일이라 게임 오버·튜토리얼 완료가 런 세이브를
/// 지워도 남는다. 쓰기는 SaveSystem과 같이 임시 파일 → 교체(이전 파일은 .bak)이고, 읽지 못하면 .bak → 처음 상태 순이다.
/// </summary>
public static class RestaurantMeta
{
    private const string FileName = "restaurant_meta.json";
    private static RestaurantMetaData _data;
    private static bool _primaryGood;   // 본 파일을 읽었다(아니면 저장해도 .bak을 손상된 본 파일로 덮지 않는다)
    private static bool _blocked;       // 이 판이 모르는 판의 파일이 있다: 덮어쓰지 않는다(SaveSystem과 같다)
    private static readonly object FileLock = new object();

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { _data = null; _primaryGood = false; _blocked = false; Changed = null; }

    private static string FilePath => Path.Combine(WorkshopTrial.Active ? WorkshopTrial.SaveFolder : Application.persistentDataPath, FileName);

    /// <summary>지금 메타 데이터(처음 읽을 때 파일에서, 없으면 시작 상태).</summary>
    public static RestaurantMetaData Data
    {
        get
        {
            if (_data == null)
            {
                var primary = Read(FilePath, out bool unsupported);
                _blocked = unsupported; _primaryGood = primary != null;
                bool backupUnsupported = false;
                _data = primary ?? Read(FilePath + ".bak", out backupUnsupported) ?? Seed();
                _blocked |= primary == null && backupUnsupported;
                if (_blocked) Debug.LogWarning("[RestaurantMeta] 이 판이 모르는 판의 식당 기록이 있어 저장하지 않습니다(파일은 그대로 둡니다).");
            }
            return _data;
        }
    }

    // ── 읽기·쓰기 ─────────────────────────────────────────────────────
    private static RestaurantMetaData Read(string path, out bool unsupported)
    {
        unsupported = false;
        try
        {
            if (!File.Exists(path)) return null;
            var data = new RestaurantMetaData { version = 0 };
            JsonUtility.FromJsonOverwrite(File.ReadAllText(path), data);
            if (data.version > RestaurantMetaData.CURRENT_VERSION) { unsupported = true; return null; }   // 모르는 판은 건드리지 않는다
            if (data.version <= 0) return null;
            data.Normalize();
            MigrateKeys(data);
            return data;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
        {
            Debug.LogWarning("[RestaurantMeta] 읽지 못했습니다: " + path + " · " + e.Message);
            return null;
        }
    }

    // 이름을 바꾼 요리·소환수의 옛 키(formerAssetNames)를 지금 이름으로 옮긴다. 찾지 못한 키는 원문 그대로 둔다.
    private static void MigrateKeys(RestaurantMetaData data)
    {
        static void Foods(List<string> keys)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                var food = RestaurantData.FindFood(keys[i]);
                if (food != null && food.name != keys[i]) keys[i] = food.name;
            }
        }
        Foods(data.unlockedRecipes); Foods(data.recipeStarNames); Foods(data.revealedHints);
        Foods(data.unlockedSpecials); Foods(data.expandCandidates);
        var prefs = RestaurantData.Preferences?.preferences;
        if (prefs == null) return;
        for (int i = 0; i < data.discoveredPreferences.Count; i++)
        {
            var match = prefs.Find(p => p != null && p.minion != null && p.minion.MatchesSaveKey(data.discoveredPreferences[i]));
            if (match != null) data.discoveredPreferences[i] = match.minion.name;
        }
    }

    /// <summary>새 프로필: '처음부터 해금' 일반 레시피, 그 레시피에 연결된 특산 레시피의 힌트.</summary>
    private static RestaurantMetaData Seed()
    {
        var data = new RestaurantMetaData();
        foreach (var food in RestaurantData.Foods())
            if (food.kind == FoodKind.Normal && food.startsUnlocked && !food.onHold) data.unlockedRecipes.Add(food.name);
        RevealLinkedHints(data);
        return data;
    }

    private static void RevealLinkedHints(RestaurantMetaData data)
    {
        foreach (var special in RestaurantData.Foods().Where(f => f.kind == FoodKind.Special && f.linkedRecipe != null))
            if (data.unlockedRecipes.Contains(special.linkedRecipe.name) && !data.revealedHints.Contains(special.name))
                data.revealedHints.Add(special.name);
    }

    public static bool Save()
    {
        lock (FileLock)
        {
            var data = Data;
            if (_blocked) return false;
            string path = FilePath, temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data, true));
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(payload, 0, payload.Length);
                    file.Flush(flushToDisk: true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, _primaryGood ? path + ".bak" : null);
                else File.Move(temporary, path);
                _primaryGood = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RestaurantMeta] 저장하지 못했습니다: " + e.Message);
                return false;
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>파일을 지우고 처음 상태로 되돌린다(데모 실행 초기화·검사).</summary>
    public static void DeleteFile()
    {
        lock (FileLock)
        {
            try { File.Delete(FilePath + ".bak"); File.Delete(FilePath); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning("[RestaurantMeta] 지우지 못했습니다: " + e.Message); }
            _data = null; _primaryGood = false; _blocked = false;
        }
    }

    private static void Commit() { Save(); Changed?.Invoke(); }

    // ── 레시피 ─────────────────────────────────────────────────────────
    /// <summary>메뉴에 올릴 수 있나: 고정 요리는 늘, 일반은 마을에서 해금, 특산은 요리사에게서 해금.</summary>
    public static bool IsRecipeUnlocked(FoodSO food)
    {
        if (food == null) return false;
        if (food.kind == FoodKind.Fixed) return true;
        return food.kind == FoodKind.Special ? Data.unlockedSpecials.Contains(food.name) : Data.unlockedRecipes.Contains(food.name);
    }
    public static bool IsHintRevealed(FoodSO special) => special != null && (Data.revealedHints.Contains(special.name) || Data.unlockedSpecials.Contains(special.name));

    /// <summary>일반 레시피 해금(마을 메뉴 늘리기). 연결된 특산 레시피의 힌트가 함께 공개된다.</summary>
    public static void UnlockRecipe(FoodSO recipe)
    {
        if (recipe == null || recipe.kind != FoodKind.Normal || Data.unlockedRecipes.Contains(recipe.name)) return;
        Data.unlockedRecipes.Add(recipe.name);
        Data.expandCandidates.Clear();
        RevealLinkedHints(Data);
        Commit();
    }

    /// <summary>특산 레시피 영구 해금(재료를 들고 요리사에게 말을 걸 때). 재료는 쓰지 않는다.</summary>
    public static bool UnlockSpecial(FoodSO special)
    {
        if (special == null || special.kind != FoodKind.Special || Data.unlockedSpecials.Contains(special.name)) return false;
        Data.unlockedSpecials.Add(special.name);
        Commit();
        return true;
    }

    /// <summary>연구 ★(해금하면 ★1). 특산 요리는 ResearchRecipe(연결된 일반 레시피)로 묻는다.</summary>
    public static int StarsOf(FoodSO recipe)
    {
        if (recipe == null) return 1;
        int i = Data.recipeStarNames.IndexOf(recipe.name);
        return i >= 0 && i < Data.recipeStars.Count ? Mathf.Max(1, Data.recipeStars[i]) : 1;
    }
    public static void SetStars(FoodSO recipe, int stars)
    {
        if (recipe == null) return;
        int i = Data.recipeStarNames.IndexOf(recipe.name);
        if (i < 0) { Data.recipeStarNames.Add(recipe.name); Data.recipeStars.Add(stars); }
        else Data.recipeStars[i] = stars;
        Commit();
    }

    // ── 페소 ──────────────────────────────────────────────────────────
    public static int Coins => Data.coins;
    public static void AddCoins(int amount)
    {
        if (amount <= 0) return;
        Data.coins += amount;
        Commit();
    }
    public static bool SpendCoins(int amount)
    {
        if (amount < 0 || Data.coins < amount) return false;
        Data.coins -= amount;
        Commit();
        return true;
    }

    // ── 선호 발견·메뉴 늘리기 ─────────────────────────────────────────
    public static bool IsPreferenceDiscovered(MainMinionDataSO minion) => minion != null && Data.discoveredPreferences.Contains(minion.name);
    /// <summary>처음 발견이면 기록하고 true.</summary>
    public static bool DiscoverPreference(MainMinionDataSO minion)
    {
        if (minion == null || Data.discoveredPreferences.Contains(minion.name)) return false;
        Data.discoveredPreferences.Add(minion.name);
        Commit();
        return true;
    }
    public static int ExpandCount => Data.expandCount;
    public static void CountExpand() { Data.expandCount++; Commit(); }
    public static void SetExpandCandidates(IEnumerable<FoodSO> candidates)
    {
        Data.expandCandidates.Clear();
        Data.expandCandidates.AddRange(candidates.Where(f => f != null).Select(f => f.name));
        Commit();
    }
}

/// <summary>식당 메타 저장 파일의 JSON 계약(restaurant_meta.json). 필드를 더할 때는 옛 파일이 기본값으로 읽히게 둔다.</summary>
[Serializable]
public class RestaurantMetaData
{
    public const int CURRENT_VERSION = 1;
    public int version = CURRENT_VERSION;
    public int coins;
    public List<string> unlockedRecipes = new List<string>();
    public List<string> recipeStarNames = new List<string>();
    public List<int> recipeStars = new List<int>();
    public List<string> revealedHints = new List<string>();
    public List<string> unlockedSpecials = new List<string>();
    public List<string> discoveredPreferences = new List<string>();
    public int expandCount;
    public List<string> expandCandidates = new List<string>();

    /// <summary>빠진 목록을 채우고 길이가 어긋난 ★ 목록을 맞춘다(손으로 고친 파일·옛 판).</summary>
    public void Normalize()
    {
        unlockedRecipes ??= new List<string>(); recipeStarNames ??= new List<string>(); recipeStars ??= new List<int>();
        revealedHints ??= new List<string>(); unlockedSpecials ??= new List<string>(); discoveredPreferences ??= new List<string>();
        expandCandidates ??= new List<string>();
        while (recipeStars.Count < recipeStarNames.Count) recipeStars.Add(1);
        if (recipeStars.Count > recipeStarNames.Count) recipeStars.RemoveRange(recipeStarNames.Count, recipeStars.Count - recipeStarNames.Count);
        coins = Mathf.Max(0, coins);
    }
}
