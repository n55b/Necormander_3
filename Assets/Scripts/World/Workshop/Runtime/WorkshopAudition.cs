#if UNITY_EDITOR || LEVEL_WORKSHOP
using UnityEngine;

// 제작실의 ▶. 게임의 SoundManager·옵션 효과음 볼륨과 무관한 자기 AudioSource로 낸다(LevelWorkshop에는 SoundManager가 없다).
// 들을 귀(AudioListener)가 없으면 같은 오브젝트에 붙인다. 오브젝트는 지금 씬에 두어 시험 씬으로 가면 함께 사라진다(리스너 두 개 경고 방지).
// Last: 마지막 재생. Playing: 재생할 클립이 걸려 있는가. 배치(-batchmode)는 오디오 출력이 없어 isPlaying을 믿을 수 없으므로 검사는 이 둘을 본다.
internal static class WorkshopAudition
{
    internal static float Volume=1f;   // 미리듣기 볼륨(세션 값, 게임 값 아님)
    internal static (AudioClip clip,float volume,float pitch)? Last { get; private set; }
    internal static bool Playing=>source!=null && source.clip!=null;
    private static AudioSource source;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession(){ Last=null; source=null; }

    internal static void Play(AudioClip clip,float volume=1f,float pitch=1f)
    {
        if(clip==null) return;
        if(source==null)
        {
            source=new GameObject("Workshop Audition").AddComponent<AudioSource>();
            source.playOnAwake=false; source.ignoreListenerPause=true; source.spatialBlend=0; source.priority=0;
        }
        if(Object.FindAnyObjectByType<AudioListener>()==null) source.gameObject.AddComponent<AudioListener>();
        source.clip=clip; source.pitch=pitch; source.volume=Mathf.Clamp01(volume*Volume);
        source.Play();   // PlayOneShot이 아니라 clip으로 내야 ■가 멈춘다
        Last=(clip,volume,pitch);
    }
    // 소리 카드 ▶ 테스트: 묶음의 클립 고르기(직전 피하기)·음높이 범위·음량 변화를 게임과 같게 적용한다. 간격·거리·옵션 볼륨은 보지 않는다.
    internal static void Play(SoundClipGroup group)
    {
        var clip=group?.PickClip();
        if(clip==null) return;
        Play(clip,group.volume*(1f+Random.Range(-group.volumeVariation,group.volumeVariation)),group.PickPitch());
    }
    internal static void Stop()
    {
        if(source==null) return;
        source.Stop(); source.clip=null;
    }
}
#endif
