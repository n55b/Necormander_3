using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 피격 시 도화선이 타들어가는 연출(Jar_Active) 후 폭발 애니메이션(Jar_Explode)을 재생하여
/// 주변 영역에 큰 데미지를 주는 폭탄 항아리(통) 함정입니다.
/// 스프라이트 프레임은 Animator(BombBarrel.controller)가 구동합니다.
/// </summary>
public class TrapBombBarrel : MonoBehaviour, IDamageable
{
    [Header("설정")]
    [SerializeField] private float hp = 1f;
    [SerializeField] private float fuseTime = 1.5f;
    [SerializeField] private float explosionRadius = 2.5f;
    [SerializeField] private float explosionDamage = 15f;
    [SerializeField] private LayerMask targetLayer;

    [Header("외형과 효과")]
    [SerializeField] private GameObject explosionEffectPrefab; // Center Skill Hitbox Circle Prefab 연결 권장
    [SerializeField] private SpriteRenderer spriteRenderer;
    [Tooltip("Visual의 Animator (미지정 시 자식에서 자동 탐색)")]
    [SerializeField] private Animator animator;

    [Tooltip("폭발 시 카메라 흔들림 강도")]
    [SerializeField] private float explosionShakeForce;

    // 소리 프로필(Assets/SOData/Sound/Entities/TrapBombBarrel)의 소리 이름. 이름이 다르면 그 소리가 나지 않는다: 제작실 사운드 화면은 함정 프로필의 이름·소리 삭제를 막고, 원본 .asset은 FeedbackSetup.Validate가 본다.
    internal const string ExplosionSound = "폭발";

    // Traps.aseprite 태그 기반 Animator 상태 (BombBarrel.controller)
    private const string StateIdle = "Jar_Idle";       // 점화 전 대기
    private const string StateFuse = "Jar_Active";     // 도화선 타들어감 (루프)
    private const string StateExplode = "Jar_Explode"; // 폭발
    private const float FallbackExplodeLength = 0.525f;
    private const string HitEventName = "OnHitEvent";
    private const float FallbackExplodeHitTime = 0.2f; // Jar_Active_0 클립의 OnHitEvent 시점

    private TrapAnimationEventRelay _relay;
    private EntitySoundSet _sounds; // 같은 오브젝트의 사운드 세트(소리는 제작실 > 사운드 > 오브젝트)
    private bool _hitEventFired = false;

    private bool _isDead = false;
    private bool _isTriggered = false;
    private RuntimeAnimatorController timingController;
    private float explodeHitTime = FallbackExplodeHitTime;
    private float explodeLength = FallbackExplodeLength;

    public bool IsDead => _isDead;

    // 항아리는 Enemy 레이어라 적을 노리는 공격만 맞혔다. 적 공격(대상 Player·Army)도 터뜨리도록
    // 피해 판정(BaseHitBox·Projectile·BossCombat·돌진)이 대상 레이어와 별도로 이 충돌체들을 받는다. 적 AI의 대상 탐색은 그대로다.
    private static readonly Dictionary<Collider2D, TrapBombBarrel> PotColliders = new Dictionary<Collider2D, TrapBombBarrel>();
    private Collider2D[] _colliders;

    /// <summary>어느 편의 공격이든 맞힐 수 있는 폭탄 항아리 충돌체인가.</summary>
    public static bool IsPot(Collider2D collider) => collider != null && PotColliders.ContainsKey(collider);

    /// <summary>아직 맞지 않은 항아리인가. 투사체는 이런 항아리에 맞으면 사라지고, 터지는 중인 항아리는 지나간다.</summary>
    public static bool IsLivePot(Collider2D collider) => collider != null && PotColliders.TryGetValue(collider, out var pot) && !pot.IsDead;

    /// <summary>아직 맞지 않은 항아리면 피해를 주고 true. 대상 레이어 밖에서 항아리를 맞히는 판정(보스 범위·돌진)이 쓴다.</summary>
    public static bool TryHit(Collider2D collider, DamageInfo info)
    {
        if (collider == null || !PotColliders.TryGetValue(collider, out var pot) || pot.IsDead) return false;
        return pot.TakeDamage(info);
    }

    private void Awake()
    {
        _colliders = GetComponentsInChildren<Collider2D>(true);
        _sounds = GetComponent<EntitySoundSet>();
        foreach (var col in _colliders) PotColliders[col] = this;
    }

    private void Start()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        }
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        // 폭발 클립의 OnHitEvent(폭발 타격 프레임) 수신
        if (animator != null)
        {
            _relay = animator.GetComponent<TrapAnimationEventRelay>();
            if (_relay != null) _relay.HitEvent += OnRelayHit;
        }


        // 평소(점화 전)에는 Idle 상태로 대기
        PlayState(StateIdle);
        PrepareClipTiming();

        if (targetLayer == 0)
        {
            targetLayer = Layers.TrapTargets;
        }
    }

    /// <summary>이미 터진 항아리는 false(맞지 않음). 무적·회피는 없다.</summary>
    public bool TakeDamage(DamageInfo info)
    {
        if (_isDead) return false;

        hp -= info.amount;
        if (hp <= 0)
        {
            _isDead = true;
            if (!_isTriggered)
            {
                StartCoroutine(ExplodeSequence());
            }
        }
        return true;
    }

    private IEnumerator ExplodeSequence()
    {
        _isTriggered = true;

        // 타격을 받는 순간 바닥에 시각 장판(Telegraph) 생성 및 fuseTime 후 예약 작동
        SpawnExplosionTelegraph();

        // 점화: 도화선이 타들어가는 애니메이션을 fuseTime 동안 루프 재생
        PlayState(StateFuse);
        yield return new WaitForSeconds(fuseTime);

        // 최종 폭발 연출 및 파괴
        yield return StartCoroutine(PlayBoomAndDestroy());
    }

    private void SpawnExplosionTelegraph()
    {
        if (explosionEffectPrefab == null) return;

        // 타격을 받는 즉시 장판 생성
        GameObject explosionObj = Instantiate(explosionEffectPrefab, transform.position, Quaternion.identity);

        // 프리팹의 원형 충돌체 크기를 explosionRadius에 맞추기 위해 스케일 변경
        explosionObj.transform.localScale = new Vector3(explosionRadius * 2f, explosionRadius * 2f, 1f);

        BaseHitBox hitbox = explosionObj.GetComponent<BaseHitBox>();
        if (hitbox != null)
        {
            DamageInfo dmgInfo = new DamageInfo(explosionDamage, DamageType.Physical, gameObject, category: DamageCategory.Trap);
            // fuseTime(도화선) + 폭발 클립의 OnHitEvent 시점까지 원형 장판이 차오르고, 그 프레임에 0.2초 동안 타격 판정 적용
            hitbox.Init(dmgInfo, targetLayer, 0.2f, startDelay: fuseTime + GetExplodeHitTime(), isAlly: false);
        }
    }

    private IEnumerator PlayBoomAndDestroy()
    {
        // 폭발 애니메이션 재생
        _hitEventFired = false;
        PlayState(StateExplode);

        // 폭발 타격 프레임(OnHitEvent)까지 대기 (이벤트가 없으면 클립 기준 시간으로 대체)
        float hitTime = GetExplodeHitTime();
        float waited = 0f;
        while (!_hitEventFired && waited < hitTime + 0.1f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        PolishFeedback.Play(FeedbackCue.PropBreak, transform.position, Vector2.up);
        if (_sounds != null) _sounds.PlayNamed(ExplosionSound);

        // 폭발 시 카메라 흔들림
        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.HitShakeCamera(explosionShakeForce);
        }

        // 남은 폭발 애니메이션 재생 후 파괴
        // (피해 판정은 장판 프리팹의 BaseHitBox가 같은 타이밍에 자체 처리)
        float remain = GetExplodeLength() - waited;
        if (remain > 0f) yield return new WaitForSeconds(remain);
        Destroy(gameObject);
    }

    private void OnRelayHit()
    {
        _hitEventFired = true;
    }

    private void OnDestroy()
    {
        if (_colliders != null) foreach (var col in _colliders) PotColliders.Remove(col);
        if (_relay != null) _relay.HitEvent -= OnRelayHit;
    }

    private float GetExplodeHitTime()
    {
        PrepareClipTiming();
        return explodeHitTime;
    }

    private void PrepareClipTiming()
    {
        var controller = animator != null ? animator.runtimeAnimatorController : null;
        if (controller == timingController) return;
        timingController = controller;
        explodeHitTime = ReadExplodeHitTime();
        explodeLength = ReadExplodeLength();
    }

    private float ReadExplodeHitTime()
    {
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null || (clip.name != StateExplode && clip.name != "Jar_Active_0")) continue;
                foreach (var e in clip.events)
                {
                    if (e.functionName == HitEventName) return e.time;
                }
            }
        }
        return FallbackExplodeHitTime;
    }


    private void PlayState(string stateName)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.Play(stateName, 0, 0f);
    }

    private float GetExplodeLength()
    {
        PrepareClipTiming();
        return explodeLength;
    }

    private float ReadExplodeLength()
    {
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                // 폭발 상태에 연결된 클립 (Aseprite 태그명 Jar_Active_0)
                if (clip != null && (clip.name == StateExplode || clip.name == "Jar_Active_0"))
                {
                    return clip.length;
                }
            }
        }
        return FallbackExplodeLength;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, explosionRadius);
    }
}
