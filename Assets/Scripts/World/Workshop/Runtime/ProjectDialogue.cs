using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class ProjectDialogue
{
    internal const string Folder="DIALOGUE/LINES";
    // 원문 언어. 번역 문서의 순서·빈 줄은 이 문서와 비교한다(DialogueTable.asset의 fallbackLocale과 같다).
    private const string Source="ko";
    internal readonly string id,locale;
    private Dictionary<string,string> basis;
    internal List<string> order;
    internal Dictionary<string,DialogueLine> lines;
    private string Document=>Folder+"/"+id+"/"+locale;
    private static string Token(string token)
    {
        if(string.IsNullOrWhiteSpace(token)||token.Length>128||token.Any(c=>!char.IsLetterOrDigit(c)&&c!='_'&&c!='-'))
            throw new InvalidDataException("대사 ID에는 글자, 숫자, 밑줄, 붙임표를 사용하세요.");
        return token;
    }
    internal static string[] Ids()
    {
        var root=Path.Combine(ProjectContentStore.Root,Folder);
        return Directory.Exists(root)?Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.Ordinal).ToArray():Array.Empty<string>();
    }
    internal ProjectDialogue(string id,string locale,IEnumerable<DialogueLine> initial=null)
    {
        this.id=Token(id);this.locale=Token(locale);
        basis=ProjectContentStore.WithDocument(Document,(folder,_)=>ProjectContentStore.Read(folder));
        order=new();lines=new();
        if(basis.Count>0) Read(basis);
        else if(initial!=null)
            foreach(var line in initial)
            {
                string key="line-"+(order.Count+1).ToString("D3");
                order.Add(key);lines.Add(key,new DialogueLine{id=id,cast=line.cast,speaker=line.speaker,displayName=line.displayName,text=line.text});
            }
    }
    private void Read(Dictionary<string,string> files)
    {
        if(!files.TryGetValue("order.json",out string json)) throw new InvalidDataException("대사 순서가 없습니다. "+Document);
        var keys=JArray.Parse(json).Values<string>().ToList();
        if(keys.Count>1024 || keys.Distinct().Count()!=keys.Count || keys.Count+1!=files.Count)
            throw new InvalidDataException("대사 줄 수와 순서를 확인하세요. "+Document);
        var content=new Dictionary<string,DialogueLine>();
        foreach(var key in keys)
        {
            var data=JObject.Parse(files[Token(key)+".json"]);
            var text=(string)data["text"] ?? throw new InvalidDataException("대사 본문이 없습니다.");
            if(text.Length>8192) throw new InvalidDataException("대사 한 줄이 너무 깁니다.");
            content.Add(key,new DialogueLine{id=id,cast=(data["cast"] as JArray)?.Values<string>().ToArray(),
                speaker=(string)data["speaker"]??"",displayName=(string)data["displayName"]??"",text=text});
        }
        order=keys;lines=content;
    }
    internal void Save()
    {
        var files=new Dictionary<string,string>{["order.json"]=ProjectContentStore.Json(new JArray(order))};
        foreach(var key in order)
        {
            var line=lines[key];
            files[Token(key)+".json"]=ProjectContentStore.Json(new JObject{["cast"]=line.cast==null ? null : new JArray(line.cast),
                ["speaker"]=line.speaker??"",["displayName"]=line.displayName??"",["text"]=line.text??""});
        }
        var saved=ProjectContentStore.Save(Document,basis,files,f=>{
            var copy=(ProjectDialogue)MemberwiseClone();copy.Read(f);
        });
        Read(saved);basis=saved;
    }
    private static bool Exists(string id,string code)=>File.Exists(Path.Combine(ProjectContentStore.Root,Folder,id,code,"order.json"));
    private static bool Empty(DialogueLine line)=>string.IsNullOrWhiteSpace(line.text);
    // 빈 줄 채우기용 원문. 원문 문서가 깨져도 멀쩡한 번역 문서를 버리지 않는다(빈 줄은 빈 채로 둔다).
    private static Dictionary<string,DialogueLine> FallbackLines(string id,string fallback)
    {
        try { return new ProjectDialogue(id,fallback).lines; }
        catch(Exception e) { Debug.LogWarning("[ProjectDialogue] "+id+"/"+fallback+" 원문을 읽지 못해 빈 줄을 채우지 않습니다: "+e.Message); return null; }
    }
    // 언어별 문서를 통째로 고른다(언어 → 언어 앞부분 → fallback). 번역 문서의 빈 본문은 fallback 문서의 같은 키 줄 본문으로 채운다(X25-12):
    // 덜 번역된 줄이 빈 대사로 뜨지 않게 한다(CSV의 빈 번역 칸 규칙과 같다). 키가 fallback에 없으면 빈 채로 둔다.
    internal static void Apply(string locale,string fallback,Dictionary<string,List<DialogueLine>> lookup)
    {
        foreach(var id in Ids())
        foreach(var code in new[]{locale,locale.Split('-')[0],fallback}.Distinct())
        {
            if(!Exists(id,code)) continue;
            if(ProjectContentStore.TryReadPublished(Folder+"/"+id+"/"+code,()=>{
                var doc=new ProjectDialogue(id,code);
                var basis=code!=fallback && Exists(id,fallback) && doc.lines.Values.Any(Empty) ? FallbackLines(id,fallback) : null;
                lookup[id]=doc.order.Select(key=>{
                    var line=doc.lines[key];
                    return basis!=null && Empty(line) && basis.TryGetValue(key,out var original) ?
                        new DialogueLine{id=line.id,cast=line.cast,speaker=line.speaker,displayName=line.displayName,text=original.text} : line;
                }).ToList();
            }))break;
        }
    }
    // 빌드 검증: 모든 문서를 읽어 형식 오류는 막고, 번역 문서가 원문(ko)과 순서가 다르거나 빈 줄이 있으면 경고만 한다(빈 줄은 Apply가 원문으로 채운다).
    // 돌려주는 경고 목록은 ProjectDataBakeCheck가 본다.
    public static List<string> ValidatePublished()
    {
        var warnings=new List<string>();
        foreach (string id in Ids())
        {
            var source=Exists(id,Source) ? new ProjectDialogue(id,Source) : null;
            foreach (string path in Directory.GetDirectories(Path.Combine(ProjectContentStore.Root,Folder,id)))
            {
                var doc=new ProjectDialogue(id,Path.GetFileName(path));
                if(doc.locale==Source) continue;
                if(source!=null && !doc.order.SequenceEqual(source.order)) warnings.Add(doc.Document+" · 줄 순서가 "+Source+" 문서와 다릅니다.");
                int empty=doc.order.Count(key=>Empty(doc.lines[key]));
                if(empty>0) warnings.Add(doc.Document+" · 빈 줄 "+empty+"개 · 게임은 "+Source+" 문장을 보입니다.");
            }
        }
        foreach(var warning in warnings) Debug.LogWarning("[DATA] "+warning);
        return warnings;
    }
}
