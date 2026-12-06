using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

// 제작실 데이터 화면에 값은 보이지만 DATA로 바꾸지 않는 필드(세이브 이름, 실행 상태 등). 하위 원소까지 막는다.
[AttributeUsage(AttributeTargets.Field)] public sealed class WorkshopReadOnlyAttribute : Attribute {}
// 목록 원소의 숨김 키. DATA 경로가 "목록/@키"로 원소를 가리킨다. 소유 SO의 OnValidate가 ProjectParameters.IssueKeys로 채운다.
[AttributeUsage(AttributeTargets.Field)] public sealed class WorkshopKeyAttribute : Attribute {}

// Project-owned ScriptableObject references use stable IDs. Engine resources retain their serialized wiring.
public static class ProjectParameters
{
    // 세이브·목록 키라 화면에서 뺀다. 아래 표시 이름 표에 있는 원본의 최상위 이름 필드만 연다.
    private static readonly string[] KeyNames={"id","key","itemName","minionName","equipmentName","clusterName"};
    // 세이브 키가 아닌 표시 이름. 판정은 SO의 실제 타입(minionName은 MinionDataSO 선언이라 선언 타입으로 보면 메인 소환수까지 열린다).
    // 변형의 이름은 definition.json title 하나라 변형에서는 열지 않는다.
    private static readonly (Type owner,string field)[] DisplayNames={(typeof(ItemSO),"itemName"),(typeof(EquipmentSO),"equipmentName"),(typeof(EnemyMinionDataSO),"minionName"),
        (typeof(MainMinionDataSO),"minionName"),(typeof(EnemyClusterSO),"clusterName")};
    internal static string DisplayNameField(ScriptableObject target)=>target==null ? null : Array.Find(DisplayNames,n=>n.owner.IsInstanceOfType(target)).field;
    // 기반 클래스에서 물려받았지만 이 타입에는 쓰이지 않는 칸. 판정은 실제 타입(DisplayNames와 같다). DATA 키가 생기지 않게 화면·저장·검증에서 뺀다.
    // AI 패턴(T21): spawnTelegraph(선딜 장판)는 BaseAIPatternSO.OnWindupStart만 읽는다. 원거리·추적 마법사·마법사는 OnWindupStart를 덮어쓰고, 차저는 AttackRoutine을,
    // 본마스터 1·2페이즈는 OnAttack을, 궁수·돌진 엘리트는 Execute를 통째로 덮어써 그 경로에 닿지 않는다.
    // Execute를 덮어쓰는 궁수·돌진 엘리트는 BaseAIPatternSO의 사거리 여유·후퇴·대체 선딜·모션 배율 칸(ExecuteOverrideUnread)도 읽지 않는다.
    // 경로 갱신 간격(chasePathRefreshInterval)은 돌진 엘리트가 ThrottledSetDestination으로 읽으므로 궁수에서만 뺀다.
    // 본마스터는 OnFollow를 그대로 써 후퇴·경로 칸을 읽으므로 숨기지 않는다.
    // 새 하위 패턴이 그 칸을 읽게 되면 여기서 뺀다(WorkshopMonsterCheck 9가 이 표대로 AI 탭 칸을 기대한다).
    internal static readonly string[] ExecuteOverrideUnread={"attackRangeInset","rangedFleeThreshold","fleeTriggerDistance","fleeStepDistance","fleeArrivalDistance",
        "fleeSpreadAngle","fallbackAttackWindup","attackAnimationIntervalRatio"};
    private static readonly (Type owner,string field)[] HiddenFor=new (Type,string)[]{(typeof(EnemyMinionDataSO),"minionType"),(typeof(EnemyMinionDataSO),"minionIcon"),(typeof(EnemyMinionDataSO),"rewardItemData"),
        (typeof(RangedAIPatternSO),"spawnTelegraph"),(typeof(HomingMageAIPatternSO),"spawnTelegraph"),(typeof(EnemyMagicianAIPatternSO),"spawnTelegraph"),
        (typeof(ChargerAIPatternSO),"spawnTelegraph"),(typeof(BoneMasterAIPatternSO),"spawnTelegraph"),(typeof(BoneMasterPhase2AIPatternSO),"spawnTelegraph"),
        (typeof(ArcherBossAIPatternSO),"spawnTelegraph"),(typeof(EliteChargerAIPatternSO),"spawnTelegraph"),(typeof(ArcherBossAIPatternSO),"chasePathRefreshInterval")}
        .Concat(ExecuteOverrideUnread.SelectMany(f=>new[]{(typeof(EliteChargerAIPatternSO),f),(typeof(ArcherBossAIPatternSO),f)})).ToArray();
    // 참조 목록 칸(계획 4.1-6, 소환수 evolutions·장비 upgradeOptions): 짧고 순서 있는 SO 참조 배열을 값 하나("<id>,<id>", 빈 값 = 빈 배열)로 연다. 원소를 따로 펼치지 않는다. 판정은 실제 타입.
    private static readonly (Type owner,string field)[] ReferenceLists={(typeof(MainMinionDataSO),"evolutions"),(typeof(EquipmentSO),"upgradeOptions")};
    // 참조 목록 값의 id들. 빈 칸은 버린다. 같은 id가 두 번이면 틀린 값이다(바인딩 의존성·Parse·굽기가 같이 쓴다).
    internal static string[] ReferenceIds(string value)
    {
        var ids=(value ?? "").Split(',').Where(id=>id.Length>0).ToArray();
        if(ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length) throw new InvalidDataException("같은 항목이 두 번 들어 있습니다. "+value);
        return ids;
    }
    // DesignerInspector(Editor 어셈블리)가 소유 타입에서 막을 칸. 읽기 전용(WorkshopReadOnly)은 Unity가 고치는 칸이라 뺀다.
    public static HashSet<string> EditablePaths(ScriptableObject target)=>new(Fields(target).Where(f=>!f.readOnly).Select(f=>f.path),StringComparer.Ordinal);
    // 애니메이터 상태 이름과 패턴 문구 원본은 보이기만 한다.
    private static readonly string[] ReadOnlyPrefixes={"animState_","label_"};

    internal sealed class Field
    {
        // labels:true일 때만 한글 label과 help·unit·group·scale을 채운다. 아니면 label은 InspectorName 또는 path다.
        internal string path,label,help,unit,group;
        internal float scale=1f;
        internal Type type;
        internal Func<object> read;
        internal Action<object> write;
        internal float min=float.NegativeInfinity,max=float.PositiveInfinity;
        internal bool readOnly;
        internal bool IsReference=>typeof(ScriptableObject).IsAssignableFrom(type);
        internal bool IsReferenceList=>type.IsArray && typeof(ScriptableObject).IsAssignableFrom(type.GetElementType());
        // 그림·음원 참조(Sprite·손 AOC·AudioClip·적 몸 프리팹). 값은 WorkshopCatalog.assets의 키 "<텍스처 GUID>:<조각 이름>"이다. 손 AOC·음원·적 몸은 키 "<GUID>".
        internal bool IsAsset=>!IsReference && typeof(UnityEngine.Object).IsAssignableFrom(type);
        // 음원 목록 칸(SoundClipGroup.clips 등): 값 하나 "<키>,<키>". 같은 키 반복과 빈 칸(빈 토큰 = null)을 그대로 둔다.
        internal bool IsAssetList=>type==typeof(AudioClip[]);
        internal string Format(object value)=>IsReference ? ProjectParameterBindings.Reference((ScriptableObject)value) :
            IsReferenceList ? string.Join(",",((Array)value ?? Array.Empty<object>()).Cast<ScriptableObject>().Where(x=>x!=null).Select(ProjectParameterBindings.Reference)) :
            IsAsset ? WorkshopCatalog.AssetKey((UnityEngine.Object)value) ?? "(기존 연결)" :
            IsAssetList ? string.Join(",",((AudioClip[])value ?? Array.Empty<AudioClip>()).Select(c=>WorkshopCatalog.AssetKey(c) ?? "(기존 연결)")) :
            type==typeof(Color) ? "#"+ColorUtility.ToHtmlStringRGBA((Color)value) :
            Convert.ToString(value,CultureInfo.InvariantCulture);
        internal string Text()=>Format(read());
        internal object Parse(string value)
        {
            if(readOnly) throw new InvalidDataException(label+" 은(는) 읽기 전용입니다.");
            if(IsReference)return ProjectParameterBindings.Resolve(value,type);
            if(IsReferenceList)
            {
                var ids=ReferenceIds(value);
                var array=Array.CreateInstance(type.GetElementType(),ids.Length);
                for(int i=0;i<ids.Length;i++) array.SetValue(ProjectParameterBindings.Resolve(ids[i],type.GetElementType()),i);
                return array;
            }
            if(IsAsset) return value.Length==0 ? null : WorkshopCatalog.FindAsset(value,type);
            if(IsAssetList) return value.Length==0 ? Array.Empty<AudioClip>() :
                value.Split(',').Select(k=>k.Length==0 ? null : (AudioClip)WorkshopCatalog.FindAsset(k,typeof(AudioClip))).ToArray();
            if(type==typeof(Color)) return ColorUtility.TryParseHtmlString(value,out var color) && value.StartsWith("#",StringComparison.Ordinal) ? color :
                throw new InvalidDataException(label+" 색은 #RRGGBBAA입니다.");
            if(type==typeof(string)) return value;
            if(type.IsEnum)
            {
                if(!Enum.IsDefined(type,value)) throw new InvalidDataException("선택 가능한 값: "+string.Join(", ",Enum.GetNames(type)));
                return Enum.Parse(type,value);
            }
            if(type==typeof(bool)) return bool.Parse(value);
            object n=Convert.ChangeType(value,type,CultureInfo.InvariantCulture);
            double number=Convert.ToDouble(n,CultureInfo.InvariantCulture);
            if(double.IsNaN(number)||double.IsInfinity(number)||number<min||number>max) throw new InvalidDataException(label+" 값의 범위를 확인하세요.");
            return n;
        }
    }

    // labels: 표시 사전(DesignerInspectorLabels)으로 한글 라벨을 계산한다. 제작실 화면만 켠다. 적용·바인딩·빌드 검증은 끈다.
    internal static List<Field> Fields(ScriptableObject target,bool labels=false)=>Fields(target,out _,labels);
    private static readonly HashSet<string> warnedKeys=new(StringComparer.Ordinal);
    // keyProblems: [WorkshopKey] 원소의 키가 비었거나 중복된 목록 원소 경로. 그 원소는 인덱스 경로로 떨어진다.
    internal static List<Field> Fields(ScriptableObject target,out List<string> keyProblems,bool labels=false)
    {
        var fields=new List<Field>();
        keyProblems=new List<string>();
        Traverse(target.GetType(),()=>target,_=>{}, "",0,fields,false,keyProblems,labels,null,target);
        foreach(var problem in keyProblems)
            if(warnedKeys.Add(target.name+"/"+problem)) Debug.LogWarning("[DATA] "+target.name+"/"+problem+" · 목록 키가 비었거나 중복돼 순서 번호로 찾습니다.");
        return fields;
    }
    public static void RequireKeys(ScriptableObject target,string document)
    {
        Fields(target,out var problems);
        if(problems.Count>0) throw new InvalidDataException(document+" · 목록 키가 비었거나 중복됩니다. 에셋을 열어 다시 저장하세요: "+string.Join(", ",problems));
    }
    // OnValidate와 코드로 원소를 넣는 에디터 도구가 부른다. 목록 +와 복사가 키까지 복제하므로 비었거나 중복된 키를 새로 발급한다.
    // 불러올 때 발급한 키도 다음 저장에 남도록 소유 에셋을 변경 표시한다. 저장되지 않은 키는 다음 실행에서 바뀐다.
    public static void IssueKeys(UnityEngine.Object owner,IList list)
    {
        if(list==null) return;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<list.Count;i++)
        {
            var value=list[i];
            var key=KeyField(value?.GetType());
            if(key==null || key.GetValue(value) is string id && id.Length>0 && seen.Add(id)) continue;
            string fresh=Guid.NewGuid().ToString("N").Substring(0,12);
            key.SetValue(value,fresh); seen.Add(fresh);
            list[i]=value; // 구조체 원소는 상자 복사본이라 되써야 한다.
#if UNITY_EDITOR
            if(owner!=null) UnityEditor.EditorUtility.SetDirty(owner);
#endif
        }
    }
    private static FieldInfo KeyField(Type type)
    {
        var f=type?.GetField("id");
        return f!=null && f.FieldType==typeof(string) && f.IsDefined(typeof(WorkshopKeyAttribute)) ? f : null;
    }

    // 표시 정보(labels:true). label은 상위 필드 라벨을 " · "로 이은 전체 이름, group은 최상위 필드 위의 Header다.
    private sealed class Meta { internal string label,help,unit,group; internal float scale=1f; }

    private static void Traverse(Type type,Func<object> read,Action<object> write,string prefix,int depth,List<Field> fields,bool locked,List<string> keyProblems,bool labels,Meta parent,ScriptableObject root=null)
    {
        string displayName=depth==0 && !ProjectContentVariants.IsVariant(root) ? DisplayNameField(root) : null;
        for(var t=type;t!=null && t!=typeof(ScriptableObject) && t!=typeof(UnityEngine.Object) && t!=typeof(object);t=t.BaseType)
        {
            string header=null;
            foreach(var f in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
            {
                if(labels && f.GetCustomAttributes<HeaderAttribute>().LastOrDefault() is {} h) header=h.header;
                if(f.IsInitOnly || f.IsNotSerialized || f.IsDefined(typeof(HideInInspector)) ||
                    (!f.IsPublic && !f.IsDefined(typeof(SerializeField)) && !f.IsDefined(typeof(SerializeReference)))) continue;
                if(Array.IndexOf(KeyNames,f.Name)>=0 && f.Name!=displayName || f.Name.EndsWith("Id",StringComparison.Ordinal)) continue;
                if(depth==0 && Array.Exists(HiddenFor,h=>h.owner.IsInstanceOfType(root) && h.field==f.Name)) continue;
                bool readOnly=locked || f.IsDefined(typeof(WorkshopReadOnlyAttribute)) || ReadOnlyPrefixes.Any(p=>f.Name.StartsWith(p,StringComparison.Ordinal));
                Func<object> get=()=>f.GetValue(read());
                void Set(object v) { var owner=read(); f.SetValue(owner,v); if(type.IsValueType) write(owner); }
                Meta meta=null;
                if(labels)
                {
                    var d=DesignerInspectorLabels.Describe(f);
                    meta=new Meta{label=parent==null ? d.label : parent.label+" · "+d.label,help=d.help,unit=d.unit,scale=d.scale,
                        group=parent==null ? header : parent.group};
                }
                // 적의 몸(그림 프리팹): 값은 구운 카탈로그의 적 몸 키(GUID). 보스 패턴(전용 컨트롤러·모션)을 쓰는 적은 Unity에서만 바꾼다.
                if(depth==0 && root is EnemyMinionDataSO foe && f.Name==nameof(EnemyMinionDataSO.minionPrefab))
                { fields.Add(Make(f.FieldType,prefix+f.Name,f.Name,get,Set,readOnly || foe.aiPattern is BossAIPatternSO,meta)); continue; }
                if(depth==0 && Array.Exists(ReferenceLists,r=>r.owner.IsInstanceOfType(root) && r.field==f.Name))
                { fields.Add(Make(f.FieldType,prefix+f.Name,f.Name,get,Set,readOnly,meta)); continue; }
                Add(f.FieldType,get,Set,prefix+f.Name,depth,fields,f,readOnly,keyProblems,meta);
            }
        }
    }

    private static Field Make(Type t,string path,string label,Func<object> read,Action<object> write,bool readOnly,Meta meta)=>
        new Field{type=t,path=path,label=meta?.label ?? label,help=meta?.help,unit=meta?.unit,group=meta?.group,scale=meta?.scale ?? 1f,
            read=read,write=write,readOnly=readOnly};

    private static void Add(Type t,Func<object> read,Action<object> write,string path,int depth,List<Field> fields,FieldInfo info,bool readOnly,List<string> keyProblems,Meta meta)
    {
        if(typeof(UnityEngine.Object).IsAssignableFrom(t))
        {
            if(typeof(ScriptableObject).IsAssignableFrom(t) && t.Assembly==typeof(WorkshopRoom).Assembly || t==typeof(Sprite) || t==typeof(AnimatorOverrideController) || t==typeof(AudioClip))
                fields.Add(Make(t,path,info.Name,read,write,readOnly,meta));
            return;
        }
        // 음원 목록과 색은 값 하나다(위젯·3자 병합 단위). 음원 목록은 아래 null 반환·목록 펼치기보다 먼저 가로챈다.
        if(t==typeof(AudioClip[]) || t==typeof(Color)){ fields.Add(Make(t,path,info.Name,read,write,readOnly,meta)); return; }
        // 정수 벡터: 필드가 private(m_X)라 프로퍼티 x·y·z를 정수 칸 "<칸>/x"로 연다. 상자 사본을 고친 뒤 write로 되쓴다.
        if(t==typeof(Vector2Int) || t==typeof(Vector3Int))
        {
            foreach(string axis in t==typeof(Vector2Int) ? new[]{"x","y"} : new[]{"x","y","z"})
            {
                var prop=t.GetProperty(axis);
                fields.Add(Make(typeof(int),path+"/"+axis,axis,()=>prop.GetValue(read()),v=>{ var o=read(); prop.SetValue(o,v); write(o); },readOnly,
                    meta==null ? null : new Meta{label=meta.label+" · "+axis.ToUpperInvariant(),help=meta.help,unit=meta.unit,group=meta.group,scale=meta.scale}));
            }
            return;
        }
        // 실수 벡터: 공개 필드 x·y·z·w를 숫자 칸 "<칸>/x"로 연다(Traverse의 값 타입 되쓰기).
        // 축 필드(Vector2.x)에는 라벨 사전 줄이 없으므로 설명·단위·배율은 정수 벡터처럼 상위 칸의 것을 쓴다(MinionFinisher.hitBoxSize의 "유닛" 등).
        if(t==typeof(Vector2) || t==typeof(Vector3) || t==typeof(Vector4))
        {
            int first=fields.Count;
            Traverse(t,read,write,path+"/",depth+1,fields,readOnly,keyProblems,meta!=null,meta);
            if(meta!=null) for(int i=first;i<fields.Count;i++){ fields[i].help=meta.help; fields[i].unit=meta.unit; fields[i].scale=meta.scale; }
            return;
        }
        if(t.IsEnum || t==typeof(bool) || t==typeof(string) || t==typeof(int) || t==typeof(byte) || t==typeof(float) || t==typeof(double))
        {
            var field=Make(t,path,info.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? path,read,write,readOnly,meta);
            (field.min,field.max)=Range(info);
            fields.Add(field);
            return;
        }
        if(depth>=6 || read()==null) return;
        if(read() is IList list)
        {
            var element=t.IsArray ? t.GetElementType() : t.IsGenericType ? t.GetGenericArguments()[0] : null;
            if(element==null || typeof(UnityEngine.Object).IsAssignableFrom(element)) return;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<list.Count;i++)
            {
                int index=i;
                var value=list[i];
                var itemType=value?.GetType() ?? element;
                var id=value==null ? null : itemType.GetField("id")?.GetValue(value) as string;
                bool keyed=!string.IsNullOrEmpty(id) && ids.Add(id);
                if(!keyed && KeyField(value?.GetType())!=null) keyProblems.Add(path+"/"+i.ToString(CultureInfo.InvariantCulture));
                string key=keyed ? "@"+Uri.EscapeDataString(id) : i.ToString(CultureInfo.InvariantCulture);
                var itemMeta=meta==null ? null : new Meta{label=meta.label+" "+(i+1).ToString(CultureInfo.InvariantCulture),
                    help=meta.help,unit=meta.unit,group=meta.group,scale=meta.scale};
                Add(typeof(UnityEngine.Object).IsAssignableFrom(element)?element:itemType,
                    ()=>((IList)read())[index],v=>((IList)read())[index]=v,path+"/"+key,depth+1,fields,info,readOnly,keyProblems,itemMeta);
            }
            return;
        }
        var concrete=read().GetType();
        if(concrete.IsSerializable && concrete.Assembly==typeof(ProjectParameters).Assembly)
            Traverse(concrete,read,write,path+"/",depth+1,fields,readOnly,keyProblems,meta!=null,meta);
    }

    // 칸의 값 범위: [Range] > [KoLabel(이름, 최소, 최대)](인스펙터 슬라이더와 같은 범위, X25-9) > [Min] > 무한. Field.Parse가 스테퍼·적용·빌드 검증에서 지킨다.
    internal static (float min,float max) Range(FieldInfo info)
    {
        if(info.GetCustomAttribute<RangeAttribute>() is {} range) return (range.min,range.max);
        if(info.GetCustomAttribute<KoLabelAttribute>() is {hasMax:true} ko) return (ko.min,ko.max);
        return (info.GetCustomAttribute<MinAttribute>()?.min ?? float.NegativeInfinity,float.PositiveInfinity);
    }

    private static readonly Dictionary<ScriptableObject,Dictionary<string,object>> originals=new();
    internal static bool Applied(ScriptableObject source)=>source!=null && originals.ContainsKey(source);
    internal static string Original(ScriptableObject source,Field field)=>originals.TryGetValue(source,out var values) &&
        values.TryGetValue(field.path,out var original) ? field.Format(original) : field.Text();
    private static readonly HashSet<string> skipped=new(StringComparer.Ordinal);
    // known: 이 소스의 지금 구조로 만든 칸 표(DraftStore의 값 한 칸 쓰기). 없으면 여기서 만든다.
    internal static void Apply(ScriptableObject source,JObject values,IReadOnlyDictionary<string,Field> known=null)
    {
        if(values.Count==0 && !Applied(source)) return;
        IReadOnlyDictionary<string,Field> fields=known ?? Fields(source).ToDictionary(f=>f.path,StringComparer.Ordinal);
        var pending=new Dictionary<Field,object>();
        foreach(var pair in values)
        {
            try
            {
                if(!fields.TryGetValue(pair.Key,out var field) || pair.Value.Type!=JTokenType.String)
                    throw new InvalidDataException(source.name+" 에 없는 필드: "+pair.Key);
                pending[field]=field.Parse((string)pair.Value);
            }
            catch(Exception error) when(ProjectContentStore.IsDataError(error))
            {   // 다른 판에서 만든 문서: 이 항목만 건너뛰고 나머지는 적용한다. 빌드 검증(ValidatePublished)과 Save 검증은 그대로 막는다.
                if(skipped.Add(source.name+"/"+pair.Key)) Debug.LogWarning("[DATA] "+error.Message+" · 이 항목만 건너뜁니다.");
            }
        }
        if(originals.TryGetValue(source,out var prior))
            foreach(var p in prior) if(fields.TryGetValue(p.Key,out var f)) f.write(p.Value);
        var baseline=new Dictionary<string,object>();
        foreach(var pair in pending)
        {
            baseline[pair.Key.path]=pair.Key.read();
            pair.Key.write(pair.Value);
        }
        if(baseline.Count==0) originals.Remove(source); else originals[source]=baseline;
        if(Reflect.TryGetValue(source.GetType(),out var reflect)) reflect.refresh?.Invoke(source);
    }
    // SO 타입별 반영 방법: 즉시 갱신이 필요하면 refresh(Apply 끝에서 부른다), 상태 줄의 반영 시점 문구는 when.
    internal static readonly Dictionary<Type,(string when,Action<ScriptableObject> refresh)> Reflect=new()
    {
        [typeof(StatusBalanceSO)]=("다음 부여부터",null),   // StatusRules가 부여마다 읽는다
        // 파괴된 주머니는 Unity 가짜 null이라 ?.로 거르지 못한다. ProjectStructure.Apply 뒤에도 이 값 적용이 오므로 효과 목록 변경도 여기서 반영된다.
        [typeof(ItemSO)]=("주머니 효과는 바로, 상점 진열은 다음 상점 생성부터",_=>{ if(ItemPouch.Instance!=null) ItemPouch.Instance.Refresh(); }),
        [typeof(GrowthRegistrySO)]=("다음 보상·새 게임부터",null),
        [typeof(ShopRegistrySO)]=("다음 상점 생성부터",null),
        [typeof(EnemyMinionDataSO)]=("다음에 나오는 적부터",null),   // BaseEntity.Initialize가 소환할 때 읽는다
        [typeof(EnemyClusterSO)]=("다음 웨이브부터",null),          // NormalRoomEvent가 웨이브마다 군집을 고른다
        [typeof(EnemyClusterRegistrySO)]=("다음 웨이브부터",null),
        [typeof(MinionRegistrySO)]=("다음 층부터",null),             // 층 엘리트는 층을 만들 때 뽑는다(MapGenerator.PickFloorElite)
        [typeof(MapGenerationDataSO)]=("다음 층 생성부터",null),
        [typeof(MainMinionDataSO)]=("바로(다음 공격·시전부터) · 마을·보상 후보는 다음에 열 때부터",null),   // 시전·자동 공격·대쉬가 쓸 때마다 SO를 읽는다
        [typeof(MinionActionSkillSO)]=("다음 시전부터",null),
        [typeof(EquipmentSO)]=("평타·손 모양·세렌디피티는 바로 · 패시브는 다음 장착·층부터",null),   // 스탯형 패시브는 장착·플레이어 생성 때 계산해 붙인다
        [typeof(EntitySoundProfile)]=("바로(다음 소리부터)",null),   // EntitySoundSet이 재생할 때마다 프로필 목록을 읽는다
        // 사운드 화면(이관 계획 P6 명세 7.6). UI 소리의 창 이름 찾기 캐시는 창 목록이 바뀌면 비운다. 플레이어 소리는 재생할 때마다 읽는다.
        [typeof(UISoundSettings)]=("바로",s=>((UISoundSettings)s).InvalidateCache()),
        [typeof(PlayerAttackSoundData)]=("바로",null),
        // 화면·연출 설정 SO(이관 계획 P6 명세 4.3). 렌즈는 읽기 전용이라 CameraSettingsSO.Changed(렌즈 다시 적용)는 부르지 않는다.
        // 방향 표시·공격 전조 외곽선(색·굵기)은 공용 재질이 Changed 때만 복사하므로 그 재질만 다시 칠한다.
        [typeof(CameraSettingsSO)]=("바로",_=>PixelVectorShape.ApplyStyle()),
        [typeof(HitBoxColorConfigSO)]=("다음 판정부터",null),
        [typeof(FeedbackCatalog)]=("다음 재생부터",null),
        [typeof(AtmosphereLibrary)]=("바로",null),
        [typeof(TerrainReliefProfile)]=("다음 층부터",null),           // WallContactShadows.BuildForFloor / BindScene에서만 굽는다(층 생성·씬 연결 때 한 번)
        [typeof(ParticleLibrary)]=("바로",null),                       // WorldSparkField가 방출할 때마다 예산을 읽는다
        [typeof(TextMotionLibrary)]=("다음 표시부터",null),
        [typeof(CombatTextLibrary)]=("다음 표시부터",null),
        [typeof(StatusEffectPalette)]=("다음 표시부터",s=>((StatusEffectPalette)s).ClearLookup()),
        [typeof(UISkinSettings)]=("바로",_=>UISkinSettings.NotifyChanged()),   // 켜진 스킨 부품(UISkinPart)이 다시 칠한다
        [typeof(UIChrome)]=("다음에 여는 창부터",null),
    };
    internal static string When(ScriptableObject source)=>source!=null && Reflect.TryGetValue(source.GetType(),out var r) ? r.when : null;
    internal static void Restore()
    {
        foreach(var pair in originals.Keys.ToArray()) if(pair!=null) Apply(pair,new JObject());
        originals.Clear();
    }

    internal static JObject Values(Dictionary<string,string> files) =>
        files.TryGetValue("parameters.json",out var json)?JObject.Parse(json):new JObject();
    internal static Dictionary<string,string> Snapshot(string document)=>
        ProjectContentStore.WithDocument(document,(folder,_)=>ProjectContentStore.Read(folder));
    // files: parameters.json 밖 초안 파일(definition.json·LISTS·MEMBERS·removed.json). null이면 basis의 것을 그대로 둔다. 호출자는 DraftStore.Save 하나다.
    // 새 원소의 값 경로는 구조를 적용해야 생기므로 병합 결과의 구조를 먼저 적용하고 키를 검사한다. 실패하면 basis 상태로 되돌린다.
    internal static Dictionary<string,string> Save(ProjectParameterBindings.Entry entry,Dictionary<string,string> basis,JObject edits,Dictionary<string,string> files=null)
    {
        string document=entry.Document; var target=entry.source;
        var next=files!=null ? new Dictionary<string,string>(files,StringComparer.Ordinal) :
            basis.Where(p=>p.Key!="parameters.json").ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        next.Remove("parameters.json");
        if(edits.Count>0) next["parameters.json"]=ProjectContentStore.Json(edits);
        Dictionary<string,string> saved;
        try
        {
            saved=ProjectContentStore.Save(document,basis,next,merged=>{
                ProjectStructure.Validate(entry,merged,ProjectParameterBindings.Source,ProjectParameterBindings.StartingItems());
                ProjectStructure.Apply(entry,merged);
                RequireKeys(target,document);
                var fields=Fields(target).ToDictionary(f=>f.path);
                foreach(var p in Values(merged))
                {
                    if(!fields.TryGetValue(p.Key,out var f)) throw new InvalidDataException("이 판에 없는 항목 "+p.Key+" · 제작판을 갱신하세요");
                    f.Parse((string)p.Value);
                }
                // 저장 뒤 참조가 삭제 표시한 콘텐츠를 가리키면 안 된다(빌드 검증과 같은 규칙). 이 문서 자신의 삭제 표시는 뺀다.
                var removed=ProjectStructure.RemovedIds(); removed.Remove(entry.id);
                var saved=Values(merged);
                ProjectStructure.RequireNoRemovedReference(document,fields.Values,f=>(string)saved[f.path] ?? Original(target,f),removed);
            });
        }
        catch{ ProjectStructure.Apply(entry,basis); Apply(target,Values(basis)); throw; }
        ProjectStructure.Apply(entry,saved);
        Apply(target,Values(saved));
        ProjectParameterBindings.Rebuild();
        return saved;
    }
}
