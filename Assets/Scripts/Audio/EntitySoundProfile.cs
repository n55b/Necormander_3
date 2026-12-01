using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 오브젝트 소리 목록. 소환수 그림 프리팹의 EntitySoundSet이 참조하고, 소환수 데이터의 soundProfile이 소환수마다 덮어쓴다.
/// 위치: Assets/SOData/Sound/Entities (DATA AUDIO/CUES). 제작실 > 게임 콘텐츠 > 사운드 > 오브젝트(인스펙터는 제작실이 편집하는 칸이 읽기 전용).
/// </summary>
[CreateAssetMenu(menuName = "사운드/소리 프로필")]
public sealed class EntitySoundProfile : ScriptableObject
{
    [KoLabel("소리 목록")]
    public List<SoundEntry> sounds = new List<SoundEntry>();

    private void OnValidate() => ProjectParameters.IssueKeys(this, sounds);
}
