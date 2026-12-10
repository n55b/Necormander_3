using UnityEngine;

// 걷기·대시 연기(Walk_Smog_Effect·DashSmogEffect)처럼 클립 한 번을 재생하고 사라지는 그림 효과.
// Spawn으로 낸 인스턴스는 수명이 끝나면 꺼져 SceneEffectPool로 돌아가고, 다음 Spawn이 다시 켠다(발걸음마다 Instantiate·Destroy를 피한다).
// 재사용은 Animator의 m_KeepAnimatorStateOnDisable = 0에 기댄다: 다시 켜면 기본 상태의 처음부터 재생한다.
public class AutoDestroyEffect : MonoBehaviour
{
    [SerializeField, Tooltip("Catalog에서 켜고 끌 연출 종류. 연결 안 함은 기존 동작을 유지합니다.")]
    private ExistingFeedbackCue catalogEffect;
    [SerializeField, Min(.01f), Tooltip("그림 애니메이션 재생 배속. 1은 기존 속도입니다.")]
    private float playbackSpeed = 1f;

    // 풀 하나(프리팹 하나)에 남겨 둘 꺼진 인스턴스 수. 걷기·대시 연기는 동시에 몇 개만 살아 있다.
    // ponytail: 고정 상한이라 prewarmMovementCount(최대 24)가 8을 넘어도 8개만 채운다. 동시 연기가 8을 넘게 되면 catalog 값으로 올린다.
    private const int PoolCap = 8;

    private AutoDestroyEffect _source;
    private Animator _animator;
    private float _life, _age;

    // 프리팹을 라이브로 고쳐도 다음 재사용부터 반영되도록 원본 프리팹 값을 읽는다(풀 밖 인스턴스는 자기 값).
    private float Speed => Mathf.Max(.01f, (_source != null ? _source : this).playbackSpeed);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPool() => SceneEffectPool<AutoDestroyEffect>.Reset();

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        // animationClips는 호출마다 새 배열을 만든다. 인스턴스마다 한 번만 읽는다(재사용 때는 다시 읽지 않는다).
        _life = _animator.runtimeAnimatorController.animationClips[0].length;
    }

    // 프리팹에 AutoDestroyEffect가 없으면 예전처럼 그냥 생성한다.
    // Awake에서 캐시한 칸에 기대지 않는다: 편집 모드 검사(GameplaySpriteAnimations.CheckDashDirections)는 Awake 없이
    // PlayDashEffect를 불러 호출마다 새 AutoDestroyEffect 하나를 기대한다(편집 모드에서는 반납이 없어 풀이 비어 있다).
    internal static GameObject Spawn(GameObject prefab, Vector3 position)
    {
        if (!prefab.TryGetComponent(out AutoDestroyEffect source))
            return Instantiate(prefab, position, Quaternion.identity);
        var fx = SceneEffectPool<AutoDestroyEffect>.Take(source);
        if (fx == null) fx = Instantiate(source, position, Quaternion.identity);
        fx._source = source;
        fx.transform.position = position;
        fx.gameObject.SetActive(true);
        return fx.gameObject;
    }

    // 로딩 중(소유 컴포넌트의 Start) 꺼진 인스턴스를 풀에 채운다. 반납 상한보다 많이 채우면 반납 때 버려지므로 상한까지만 만든다.
    internal static void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null || count <= 0 || !prefab.TryGetComponent(out AutoDestroyEffect source)) return;
        var queue = SceneEffectPool<AutoDestroyEffect>.For(source);
        int valid = 0;
        foreach (var item in queue) if (item != null) valid++;
        for (int i = valid; i < Mathf.Min(count, PoolCap); i++)
        {
            var fx = Instantiate(source);
            fx._source = source;
            fx.gameObject.SetActive(false);
            queue.Enqueue(fx);
        }
    }

    private void OnEnable()
    {
        _age = 0f;
        // 곱하지 않고 대입한다: 재사용할 때마다 배속이 겹쳐 곱해지지 않게 한다(Animator 기본 배속은 1).
        if (_animator != null) _animator.speed = Speed;
    }

    private void Update()
    {
        if ((catalogEffect != ExistingFeedbackCue.None && !PolishFeedback.ExistingEnabled(catalogEffect))
            || (_age += Time.deltaTime) >= _life / Speed)
            Release();
    }

    private void Release()
    {
        if (_source == null) { Destroy(gameObject); return; }
        gameObject.SetActive(false);
        var queue = SceneEffectPool<AutoDestroyEffect>.For(_source);
        if (queue.Count < PoolCap) queue.Enqueue(this); else Destroy(gameObject);
    }
}
