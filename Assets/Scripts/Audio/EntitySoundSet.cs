using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>사운드가 재생되는 시점.</summary>
public enum SoundTrigger
{
    [InspectorName("직접 호출 (애니메이션 이벤트 PlaySound / 코드)")] Manual,
    [InspectorName("나타날 때 (오브젝트가 켜질 때)")]                  OnSpawn,
    [InspectorName("무기 휘두르는 순간 (애니메이션 OnHitEvent / 빗나가도 재생)")] OnAttackHit,
    [InspectorName("공격 동작 끝 (애니메이션 이벤트 OnAttackEndEvent)")] OnAttackEnd,
    [InspectorName("맞았을 때")]                                        OnHurt,
    [InspectorName("회복했을 때")]                                      OnHeal,
    [InspectorName("죽을 때")]                                          OnDeath,
    [InspectorName("소환수 평타 실제 적중 (빗나가면 재생 안 함)")] OnBasicDamageDealt,
    [InspectorName("소환수 스킬 실제 적중 (빗나가면 재생 안 함)")] OnSkillDamageDealt,
}

/// <summary>오브젝트 소리 하나: 소리 묶음 + 이름 + 재생 조건.</summary>
[Serializable]
public class SoundEntry : SoundClipGroup
{
    [HideInInspector, WorkshopKey] public string id;
    [KoLabel("이름"), Tooltip("애니메이션 이벤트 PlaySound(이름) 이나 코드 PlaySound(\"이름\") 으로 부를 때 쓰는 이름입니다.")]
    public string name = "새 소리";
    [KoLabel("언제 재생")]
    public SoundTrigger trigger = SoundTrigger.Manual;
    [KoLabel("애니메이션 상태 (비우면 공통)"), Tooltip("공격 타격/종료 이벤트를 받을 상태 이름입니다. 예: Attack, Skill. 비우면 모든 상태에서 재생합니다. 직접 호출과 미리 듣기에는 적용하지 않습니다.")]
    public string animationState = "";
    [KoLabel("같은 파일 공통 간격 (초)", 0f, 2f), Tooltip("같은 파일을 사용하는 여러 오브젝트 사이의 공통 간격입니다. 소리 묶음의 최소 간격은 이 항목 자체에 적용됩니다.")]
    public float minInterval = 0.05f;
    [KoLabel("지연 (초)", 0f, 2f), Tooltip("재생 조건이 된 뒤 이만큼 기다렸다가 재생합니다.")]
    public float delay = 0f;
}

/// <summary>
/// 사운드 세트 — 오브젝트 · 캐릭터 · 소환수 · 몬스터 어디에나 붙여서 소리를 넣는다.
///
/// · '맞았을 때 / 회복했을 때 / 죽을 때'는 같은 오브젝트(또는 자식)의 CharacterHealth 에 자동으로 연결된다.
/// · '공격이 맞는 순간 / 공격 동작 끝'은 기존 애니메이션 이벤트(OnHitEvent / OnAttackEndEvent)를 그대로 받는다.
///   Animator 가 자식에 있으면 중계 컴포넌트(SoundAnimEventRelay)를 실행 중에 자동으로 붙인다.
/// · 그 외 원하는 순간: 애니메이션 이벤트 함수 이름 PlaySound, 문자열 인자에 소리 이름.
/// · 재생은 효과음의 문 SoundClipGroup.PlayClip(주인 = 이 세트, 이름 = 소리 이름)을 거친다(옵션 효과음 볼륨·재생 기록).
/// · 소리 목록은 프로필 SO(EntitySoundProfile)에 있다. 같은 그림의 동시 인스턴스가 프로필을 공유하므로
///   소리 묶음의 실행 상태(묶음별 최소 간격·직전 클립 피하기)도 공유된다. 소환수는 데이터의 soundProfile이 덮어쓴다(MinionSkillCaster).
///
/// 소리 고치기: 제작실 > 게임 콘텐츠 > 사운드 > 오브젝트(재생 기록은 그 화면 미리보기 열·시험 중 F7 › 소리)
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("사운드/사운드 세트")]
public class EntitySoundSet : MonoBehaviour
{
    [KoLabel("소리 프로필")]
    public EntitySoundProfile profile;
    private static readonly List<SoundEntry> NoSounds = new List<SoundEntry>();
    private List<SoundEntry> Sounds => profile != null && profile.sounds != null ? profile.sounds : NoSounds;

    [KoLabel("체력 (비우면 자동으로 찾음)"), Tooltip("맞았을 때 / 회복 / 죽을 때 소리에 쓰입니다.")]
    public CharacterHealth health;

    [KoLabel("애니메이션 이벤트 받기"), Tooltip("켜면 자식 Animator 의 OnHitEvent / OnAttackEndEvent / PlaySound 이벤트로도 소리를 냅니다.")]
    public bool listenAnimationEvents = true;

    // 같은 클립이 여러 오브젝트에서 동시에 터지는 것을 막는 전역 간격 기록
    private static readonly Dictionary<int, float> _lastPlayByClip = new Dictionary<int, float>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPlayback() => _lastPlayByClip.Clear();

    private bool _subscribed;

    private void Awake()
    {
        if (health == null) health = GetComponentInChildren<CharacterHealth>(true);
        if (!listenAnimationEvents) return;
        foreach (var animator in GetComponentsInChildren<Animator>(true))
        {
            // 같은 오브젝트의 Animator 는 이 컴포넌트가 직접 이벤트를 받는다.
            if (animator.gameObject == gameObject) continue;
            var relay = animator.GetComponent<SoundAnimEventRelay>();
            if (relay == null) relay = animator.gameObject.AddComponent<SoundAnimEventRelay>();
            relay.owner = this;
        }
    }

    private void OnEnable()
    {
        if (health != null && !_subscribed)
        {
            health.OnDamageTaken += HandleHurt;
            health.OnHeal += HandleHeal;
            health.OnDeath += HandleDeath;
            _subscribed = true;
        }
        Play(SoundTrigger.OnSpawn);
    }

    private void OnDisable()
    {
        if (health != null && _subscribed)
        {
            health.OnDamageTaken -= HandleHurt;
            health.OnHeal -= HandleHeal;
            health.OnDeath -= HandleDeath;
        }
        _subscribed = false;
    }

    private void HandleHurt(float damage) { if (damage > 0f) Play(SoundTrigger.OnHurt); }
    private void HandleHeal() => Play(SoundTrigger.OnHeal);
    private void HandleDeath() => Play(SoundTrigger.OnDeath);

    // ── 애니메이션 이벤트 (같은 오브젝트에 Animator 가 있을 때 직접 받음) ──
    public void OnHitEvent(AnimationEvent evt) { if (listenAnimationEvents) Play(SoundTrigger.OnAttackHit, evt); }
    public void OnAttackEndEvent(AnimationEvent evt) { if (listenAnimationEvents) Play(SoundTrigger.OnAttackEnd, evt); }

    /// <summary>애니메이션 이벤트 PlaySound(이름)의 진입점. 클립에 직렬화된 이름이라 void로 둔다.</summary>
    public void PlaySound(string soundName) => PlayNamed(soundName);

    /// <summary>
    /// 코드에서 이름으로 재생. 그 이름의 소리(파일 있음)가 프로필에 있으면 true —
    /// 간격에 막혀 이번에 안 났어도 true라 부른 쪽이 다른 소리를 겹쳐 대신 내지 않는다.
    /// </summary>
    public bool PlayNamed(string soundName)
    {
        bool owned = false;
        var sounds = Sounds;
        for (int i = 0; i < sounds.Count; i++)
        {
            var e = sounds[i];
            if (e != null && string.Equals(e.name, soundName, StringComparison.OrdinalIgnoreCase)) owned |= PlayEntry(e);
        }
        return owned;
    }

    /// <summary>해당 시점의 소리를 모두 재생. 그 시점의 소리(파일 있음)가 있으면 true(PlaySound와 같은 뜻).</summary>
    public bool Play(SoundTrigger trigger, AnimationEvent evt = null)
    {
        if (!Application.isPlaying) return false;
        bool owned = false;
        var sounds = Sounds;
        for (int i = 0; i < sounds.Count; i++)
        {
            var e = sounds[i];
            if (e == null || e.trigger != trigger) continue;
            if ((trigger == SoundTrigger.OnAttackHit || trigger == SoundTrigger.OnAttackEnd)
                && !string.IsNullOrEmpty(e.animationState)
                && (evt == null || !evt.isFiredByAnimator || !evt.animatorStateInfo.IsName(e.animationState))) continue;
            owned |= PlayEntry(e);
        }
        return owned;
    }

    /// <summary>소리 하나 재생 (지연·간격·무작위 적용). 파일이 있는 소리면 true(실제로 났는지와 무관).</summary>
    public bool PlayEntry(SoundEntry e)
    {
        if (e == null || !Application.isPlaying || !e.HasClip) return false;
        if (e.delay > 0f && isActiveAndEnabled) StartCoroutine(PlayDelayed(e));
        else Emit(e);
        return true;
    }

    private IEnumerator PlayDelayed(SoundEntry e)
    {
        yield return new WaitForSeconds(e.delay);
        Emit(e);
    }

    private void Emit(SoundEntry e)
    {
        var clip = e.PickClip();
        if (clip == null) return;
        int key = clip.GetInstanceID();
        float now = Time.unscaledTime;
        if (_lastPlayByClip.TryGetValue(key, out float last) && now - last < e.minInterval) return;
        if (e.PlayChosenClip(clip, transform.position, this, e.name)) _lastPlayByClip[key] = now;
    }
}
