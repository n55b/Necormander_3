#if UNITY_EDITOR || LEVEL_WORKSHOP
using System;
using System.Collections.Generic;
using UnityEngine;

// 제작실 재생 기록(이관 계획 P6 명세 D16·6.4 검토). 시험 씬에서도 남도록 정적이다. 최근 40줄, 새 줄이 앞, 줄 머리 HH:mm:ss.
// 소리는 효과음의 문 하나(SoundClipGroup.Played)만 듣는다. 주인으로 출처를 가른다: 사운드 세트 = 오브젝트, 연출 카탈로그 = 게임 행동,
// 플레이어 소리 데이터 = 플레이어, 그 밖(스킬·적 데이터 등) = 주인 이름. 주인 없는 소리(UI 호버·클릭, 대화 글자음)는 줄을 채우지 않게 적지 않는다.
// 창 열림·닫힘(UIEventBus)은 소리가 아니라 창 사건이라 따로 받는다.
// 막힌 소리의 까닭은 기록하지 않는다. 사운드 화면 소리 카드의 정적 판정('왜 안 나는지')이 대신한다.
// 읽는 곳: 사운드 화면 미리보기 열(제작실), 튜닝 F7 소리 탭(시험 중).
internal static class SoundLog
{
    private const int Limit=40;
    private static readonly List<string> lines=new();
    internal static IReadOnlyList<string> Lines=>lines;
    internal static int Version { get; private set; }   // 줄이 바뀔 때마다 오른다(화면이 이 값을 보고 글을 다시 쓴다)

    // 도메인 재로드를 끈 플레이에서도 두 번 달리지 않게 뗀 뒤 단다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Subscribe()
    {
        lines.Clear(); Version++;
        SoundClipGroup.Played-=OnSound; SoundClipGroup.Played+=OnSound;
        UIEventBus.OnUIOpen-=OnOpen; UIEventBus.OnUIOpen+=OnOpen;
        UIEventBus.OnUIClose-=OnClose; UIEventBus.OnUIClose+=OnClose;
    }
    internal static void Clear(){ lines.Clear(); Version++; }
    private static void Add(string line)
    {
        lines.Insert(0,DateTime.Now.ToString("HH:mm:ss")+" "+line);
        if(lines.Count>Limit) lines.RemoveAt(Limit);
        Version++;
    }
    private static void OnSound(AudioClip clip,UnityEngine.Object owner,string what)
    {
        if(owner==null) return;
        string name=string.IsNullOrEmpty(what) ? "?" : what;
        if(owner is EntitySoundSet set) Add("오브젝트 · "+set.name+" · "+name+" · "+Name(clip));
        else if(owner is FeedbackCatalog) Add("게임 행동 · "+name+" · "+Name(clip));
        else if(owner is PlayerAttackSoundData) Add("플레이어 · "+name+" · "+Name(clip));
        else Add(owner.name+" · "+name+" · "+Name(clip));
    }
    private static void OnOpen(string ui)=>Window("창 열림",ui);
    private static void OnClose(string ui)=>Window("창 닫힘",ui);
    // 목록에 없는 창은 기본 소리가 난다(UISoundSettings.PlayWindow). 옛 사운드 테스트 툴과 같은 글.
    private static void Window(string what,string ui)
    {
        var settings=UISoundSettings.Active;
        Add(what+" · "+ui+(settings==null || settings.FindWindow(ui)==null ? " (목록에 없음 → 기본 소리)" : ""));
    }
    private static string Name(AudioClip clip)=>clip!=null ? clip.name : "(없음)";
}
#endif
