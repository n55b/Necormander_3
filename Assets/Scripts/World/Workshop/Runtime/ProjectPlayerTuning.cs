using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// DATA BALANCE/PLAYER: 플레이어 프리팹 컴포넌트 값의 덮어쓰기. 파일 하나 = 묶음, 키 = owner 컴포넌트의 필드 이름. 키가 없으면 프리팹 값이다.
// 실행 중(strict 아님)에는 모르는 파일·키와 틀린 값을 경고 한 번 뒤 그 값만 건너뛴다(판 차이 허용).
// 저장과 빌드 검증(strict, ProjectWorldValidation)은 거부한다. 저장은 모르는 키를 지우지 않고 남겨 둔 채 거부한다.
internal sealed class ProjectPlayerTuning
{
    internal const string Document="BALANCE/PLAYER";
    internal enum Kind{Number,Whole,Toggle,Choice}   // JSON: Number·Whole = 숫자, Toggle = true/false, Choice = enum 이름 문자열
    // 한 줄 = 한 값. file·key·title은 DATA·검사 계약이라 바꾸지 않는다(옛 5줄의 제목 포함). 순서 = 화면 순서.
    // record는 쓰지 않는다(IsExternalInit이 없어 위치 레코드가 컴파일되지 않는다). 필드 이름·종류는 WorkshopMinionCheck 2가 확인한다.
    internal static readonly (string group,string file,string key,string title,Type owner,Kind kind,float min,float max,float step,string unit)[] Knobs=
    {
        ("이동·공격","movement.json","clearedRoomSprint","클리어 방 질주 배율",typeof(PlayerController),Kind.Number,1,2,.05f,"배"),
        ("이동·공격","movement.json","hurtPushDistance","피격 밀림 거리",typeof(PlayerController),Kind.Number,0,16,.05f,"유닛"),
        ("이동·공격","melee.json","aimAssistDegrees","조준 보정 각도",typeof(MeleeCombatController),Kind.Number,0,12,.5f,"도"),
        ("이동·공격","melee.json","reachAssistDistance","거리 보정 한도",typeof(MeleeCombatController),Kind.Number,0,.25f,.01f,"유닛"),
        ("이동·공격","melee.json","attackWalkSpeedMultiplier","공격 중 걷기 배율",typeof(MeleeCombatController),Kind.Number,0,1,.05f,"배"),
        ("대쉬","dash.json","dashSpeed","대쉬 속도",typeof(MeleeDodgeController),Kind.Number,1,60,.5f,"유닛/초"),
        ("대쉬","dash.json","dashDuration","대쉬 시간",typeof(MeleeDodgeController),Kind.Number,.05f,1,.01f,"초"),
        ("대쉬","dash.json","maxCharges","대쉬 충전 횟수",typeof(MeleeDodgeController),Kind.Whole,1,5,1,"회"),
        ("대쉬","dash.json","rechargeTime","대쉬 충전 시간",typeof(MeleeDodgeController),Kind.Number,.1f,10,.1f,"초"),
        ("소환수 규칙","summons.json","playerDashAttackSource","대쉬 공격을 내는 소환수",typeof(MeleeDodgeController),Kind.Choice,0,0,0,null),
        ("소환수 규칙","summons.json","swapTriggersSkill","스왑 때 대쉬 공격",typeof(PlayerSkillController),Kind.Toggle,0,0,0,null),
        ("소환수 규칙","summons.json","swapAttackRange","스왑 공격 적 탐지 범위",typeof(PlayerSkillController),Kind.Number,0,20,.5f,"유닛"),
        ("소환수 규칙","summons.json","swapCooldown","스왑 재사용 대기",typeof(PlayerSkillController),Kind.Number,0,60,1,"초"),
        ("소환수 규칙","summons.json","swapCooldownMin","스왑 재사용 대기 하한",typeof(PlayerSkillController),Kind.Number,0,60,.5f,"초"),
        ("소환수 규칙","summons.json","swapHasteMode","교대 가속 방식",typeof(PlayerSkillController),Kind.Choice,0,0,0,null),   // 26/12/09 임시 공식
        ("소환수 규칙","summons.json","entryStrikeDelay","진입 일격 지연",typeof(PlayerSkillController),Kind.Number,0,2,.05f,"초"),
        ("소환수 규칙","summons.json","autoAttackInterval","자동 공격 주기",typeof(PlayerSkillController),Kind.Number,.05f,10,.1f,"초"),
        ("소환수 규칙","summons.json","autoAttackRange","자동 공격 발견 범위",typeof(PlayerSkillController),Kind.Number,0,20,.5f,"유닛"),
        ("소환수 규칙","summons.json","autoAttackDamageMultiplier","자동 공격 공통 배율",typeof(PlayerSkillController),Kind.Number,0,5,.05f,"배"),
        ("소환수 규칙","summons.json","standbyInfusionEnabled","현현 효과 사용",typeof(MeleeCombatController),Kind.Toggle,0,0,0,null),
        ("주먹·템포","melee.json","attackTempo","공격 템포",typeof(MeleeCombatController),Kind.Number,.5f,2,.05f,"배"),
        ("주먹·템포","melee.json","attackCooldown","평타 최소 간격",typeof(MeleeCombatController),Kind.Number,0,1,.01f,"초"),
        ("주먹·템포","hands.json","handSpacing","주먹 간격",typeof(PlayerHandAimController),Kind.Number,.5f,2,.05f,"배"),
        ("주먹·템포","hands.json","strikeResponse","주먹 따라오기 · 공격 중",typeof(PlayerHandAimController),Kind.Number,.01f,.15f,.005f,"초"),
        ("주먹·템포","hands.json","returnResponse","주먹 따라오기 · 평소",typeof(PlayerHandAimController),Kind.Number,.035f,.25f,.005f,"초"),
    };
    internal static readonly string[] Groups={"이동·공격","대쉬","소환수 규칙","주먹·템포"};
    private static readonly HashSet<string> warned=new();   // 실행 중 경고는 키마다 한 번
    private Dictionary<string,string> basis;
    private Dictionary<string,JObject> files, saved;

    internal ProjectPlayerTuning(bool strict=false)
    {
        basis=ProjectContentStore.WithDocument(Document,(folder,_)=>ProjectContentStore.Read(folder));
        if(strict) Validate(basis);
        else foreach(string problem in Problems(basis))
            if(warned.Add(problem)) Debug.LogWarning("[DATA] "+Document+"/"+problem+" · 이 값만 건너뜁니다");
        Revert();
    }
    internal bool Dirty=>files.Keys.Union(saved.Keys).Any(f=>!JToken.DeepEquals(Filled(files,f),Filled(saved,f)));
    private static JObject Filled(Dictionary<string,JObject> d,string file)=>d.TryGetValue(file,out var o) && o.HasValues ? o : null;
    // 덮어쓴 값. 없거나 이 판에서 틀린 값이면 null(프리팹 값을 쓴다).
    internal JToken Value(int k)=>files.TryGetValue(Knobs[k].file,out var o) && o.TryGetValue(Knobs[k].key,out var v) && Valid(k,v) ? v : null;
    internal void Set(int k,JToken value)
    {
        var n=Knobs[k];
        if(n.kind==Kind.Number) value=Math.Round(Math.Clamp((double)value,n.min,n.max),4);
        else if(n.kind==Kind.Whole) value=(int)Math.Clamp(Math.Round((double)value),n.min,n.max);
        if(!files.TryGetValue(n.file,out var o)) files[n.file]=o=new JObject();
        o[n.key]=value;
    }
    internal void Reset(int k){ if(files.TryGetValue(Knobs[k].file,out var o)) o.Remove(Knobs[k].key); }
    internal void Revert()
    {
        files=basis.ToDictionary(p=>p.Key,p=>JObject.Parse(p.Value),StringComparer.Ordinal);
        saved=basis.ToDictionary(p=>p.Key,p=>JObject.Parse(p.Value),StringComparer.Ordinal);
    }
    internal void Save()
    {
        var mine=files.Where(p=>p.Value.HasValues).ToDictionary(p=>p.Key,p=>ProjectContentStore.Json(p.Value),StringComparer.Ordinal);
        basis=ProjectContentStore.Save(Document,basis,mine,Validate);
        Revert();
    }
    // 값이 있는 줄만 쓴다: player(또는 자식)의 owner 컴포넌트 필드. 프리팹 Awake 순서와 무관하게 PlayerController.Awake 한 곳에서 부른다.
    internal void ApplyTo(GameObject player)
    {
        for(int k=0;k<Knobs.Length;k++)
        {
            var value=Value(k); var field=Field(k);
            if(value==null || field==null) continue;
            var owner=player.GetComponentInChildren(Knobs[k].owner,true);
            if(owner!=null) field.SetValue(owner,Read(k,value,field.FieldType));
        }
    }
    // 프리팹의 값(화면의 원본값). 컴포넌트·필드가 없으면 null.
    internal static object Default(int k,GameObject prefab)=>
        Field(k) is FieldInfo field && prefab.GetComponentInChildren(Knobs[k].owner,true) is Component owner ? field.GetValue(owner) : null;
    // 줄이 가리키는 직렬화 필드(public 또는 [SerializeField] 인스턴스 필드). 이름이나 종류(Number=float, Whole=int, Toggle=bool, Choice=enum)가 다르면 null.
    internal static FieldInfo Field(int k)
    {
        var n=Knobs[k];
        var field=n.owner.GetField(n.key,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        if(field==null || !(field.IsPublic || field.IsDefined(typeof(SerializeField)))) return null;
        bool kind=n.kind switch
        {
            Kind.Number=>field.FieldType==typeof(float), Kind.Whole=>field.FieldType==typeof(int),
            Kind.Toggle=>field.FieldType==typeof(bool), _=>field.FieldType.IsEnum,
        };
        return kind ? field : null;
    }
    private static object Read(int k,JToken v,Type type)=>Knobs[k].kind switch
    {
        Kind.Toggle=>(object)(bool)v, Kind.Choice=>Enum.Parse(type,(string)v), Kind.Whole=>(int)(float)v, _=>(float)v,
    };
    private static bool Valid(int k,JToken v)
    {
        var n=Knobs[k];
        if(n.kind==Kind.Toggle) return v.Type==JTokenType.Boolean;
        if(n.kind==Kind.Choice) return v.Type==JTokenType.String && Field(k) is FieldInfo f && Enum.GetNames(f.FieldType).Contains((string)v);
        if(v.Type is not (JTokenType.Float or JTokenType.Integer)) return false;
        float x=(float)v;
        return float.IsFinite(x) && x>=n.min && x<=n.max && (n.kind==Kind.Number || x==Mathf.Round(x));
    }
    private static IEnumerable<string> Problems(Dictionary<string,string> files)
    {
        foreach(var pair in files)
        foreach(var field in JObject.Parse(pair.Value).Properties())
        {
            int k=Array.FindIndex(Knobs,n=>n.key==field.Name);
            if(k<0) yield return pair.Key+" · "+field.Name+" · 이 판에 없는 키";
            else if(Knobs[k].file!=pair.Key) yield return pair.Key+" · "+field.Name+" · "+Knobs[k].file+"의 키";
            else if(!Valid(k,field.Value)) yield return pair.Key+" · "+field.Name+" · 값 "+field.Value.ToString(Formatting.None)+"을 쓸 수 없음";
        }
    }
    private static void Validate(Dictionary<string,string> files)
    {
        string problem=Problems(files).FirstOrDefault();
        if(problem!=null) throw new InvalidDataException("플레이어 설정을 확인하세요. "+problem+" · 이 판에 없는 값이면 제작판을 갱신하세요.");
    }
}
