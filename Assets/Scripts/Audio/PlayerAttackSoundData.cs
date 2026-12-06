using UnityEngine;

/// <summary>
/// 플레이어 전투 사운드 데이터 ScriptableObject. 휘두르기·구르기·피격 소리.
/// 적을 맞힌 소리는 연출 카탈로그 '79 타격음 층 분리'에 있다(적중마다 한 겹).
/// 생성: Assets 우클릭 → Create → Audio → PlayerAttackSoundData
/// </summary>
[CreateAssetMenu(menuName = "Audio/PlayerAttackSoundData", fileName = "PlayerAttackSoundData")]
public class PlayerAttackSoundData : ScriptableObject
{
    [Header("공격 사운드")]
    [Tooltip("무작위, 직전과 다른 파일")]
    public AudioClip[] attackClips;

    [Header("플레이어 피격 사운드")]
    public AudioClip[] playerHurtClips;

    [Header("콤보 설정")]
    [Range(0f, 0.05f)]
    [Tooltip("콤보마다 pitch 상승량")]
    public float pitchIncreasePerCombo = 0.02f;

    [Range(1f, 1.5f)]
    public float maxPitch = 1.2f;

    [Header("구르기 사운드")]
    public AudioClip[] dodgeClips;
    [Range(0f, 1f)] public float dodgeVolume = 0.85f;

    [Header("볼륨")]
    [Range(0f, 1f)] public float attackVolume     = 0.8f;
    [Range(0f, 1f)] public float playerHurtVolume = 0.9f;

    // 소리 고르기는 자기 난수를 쓴다. Unity Random을 쓰면 시험 시드(WorkshopTrial)·보상 추첨의 순서가 소리마다 밀린다.
    private static readonly System.Random pick = new System.Random();

    private static AudioClip PickRandom(AudioClip[] arr)
    {
        if (arr == null || arr.Length == 0) return null;
        return arr.Length == 1 ? arr[0] : arr[pick.Next(arr.Length)];
    }

    // 공격 사운드: attackClips 중 무작위 (직전과 같은 클립 연속 방지)
    [System.NonSerialized] private int _lastAttackIndex = -1;

    public AudioClip GetDodgeClip()      => PickRandom(dodgeClips);
    public AudioClip GetPlayerHurtClip() => PickRandom(playerHurtClips);

    public AudioClip GetAttackClip()
    {
        if (attackClips == null || attackClips.Length == 0) return null;
        if (attackClips.Length == 1) return attackClips[0];

        int i = pick.Next(attackClips.Length - 1);
        if (i >= _lastAttackIndex && _lastAttackIndex >= 0) i++;
        _lastAttackIndex = i;
        return attackClips[i];
    }

    // pitch = 1 + (increase * combo), 상한 maxPitch
    public float GetPitch(int comboIndex)
    {
        float p = 1f + pitchIncreasePerCombo * comboIndex;
        return p < maxPitch ? p : maxPitch;
    }
}
