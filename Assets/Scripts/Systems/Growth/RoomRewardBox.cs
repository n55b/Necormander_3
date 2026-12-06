using System.Collections;
using UnityEngine;

/// <summary>
/// 방 클리어 후 방 한가운데에 스폰되어, 플레이어 상호작용 시 방 클리어 보상을 지급하는 상자입니다.
/// </summary>
public class RoomRewardBox : MonoBehaviour, IInteractable
{
    private const string OpenAnimName = "Chest_Open";

    private RoomType _roomType = RoomType.Normal;
    private bool _isInitialized = false;
    // 여는 애니메이션 재생 중 중복 상호작용/파괴 방지
    private bool _isOpening = false;

    private Animator _animator;

    /// <summary>이 상자가 들고 있는 증강 방 보상. 증강 방 상자마다 자기 카드의 보상을 들고 있어야
    /// 증강 방이 둘 이상일 때 서로의 보상을 가져가지 않는다.</summary>
    internal AugmentReward Augment { get; private set; }

    private void OnEnable() => SpriteVisibility.Reveal(gameObject, .2f);

    public string InteractionPrompt => "Open Reward Box";

    private void Awake()
    {
        _animator = GetComponent<Animator>();
    }

    public void Initialize(RoomType roomType, AugmentReward augment = null)
    {
        _roomType = roomType;
        Augment = augment;
        _isInitialized = true;
    }

    /// <summary>
    /// 방 클리어 보상 상자를 놓는다(일반·증강·엘리트·보스 공용). 자리를 안 잡아뒀으면 방 중앙 + fallbackOffset.
    /// 프리팹이 없거나 상자 컴포넌트가 없으면 상자 없이 보상을 바로 지급한다.
    /// </summary>
    internal static RoomRewardBox SpawnFor(RoomInstance room, GameObject prefab, Transform point, Vector3 fallbackOffset,
        AugmentReward augment = null)
    {
        if (prefab == null)
        {
            GrantNow(room.roomType, augment);
            return null;
        }

        Vector3 spawnPos = point != null
            ? point.position
            : room.transform.position + (Vector3)room.centerOffset + fallbackOffset;
        GameObject boxObj = Instantiate(prefab, spawnPos, Quaternion.identity);
        boxObj.name = $"RoomRewardBox_{room.roomType}_{room.name}";
        if (boxObj.TryGetComponent(out RoomRewardBox box))
        {
            box.Initialize(room.roomType, augment);
            return box;
        }

        Debug.LogWarning($"[RoomRewardBox] '{prefab.name}' 에 RoomRewardBox 가 없어 보상을 바로 지급합니다.", boxObj);
        GrantNow(room.roomType, augment);
        return null;
    }

    private static void GrantNow(RoomType type, AugmentReward augment)
    {
        if (RewardManager.Instance != null) RewardManager.Instance.RequestClearReward(type, augment);
    }

    public bool Interact(GameObject interactor)
    {
        if (!_isInitialized || _isOpening) return false;

        if (RewardManager.Instance != null)
        {
            _isOpening = true;
            StartCoroutine(PlayOpenThenGrantReward());
            return true;
        }

        Debug.LogWarning("[RoomRewardBox] RewardManager Instance not found.");
        return false;
    }

    private IEnumerator PlayOpenThenGrantReward()
    {
        yield return PlayOpen(this, _animator);
        RewardManager.Instance.RequestClearReward(_roomType, Augment);
        SpriteVisibility.RetireInteractable(gameObject, .16f);
    }

    /// <summary>
    /// 상자 여는 연출(모든 보상 상자 공용). Chest.aseprite의 Chest_Open을 재생하고 클립 길이만큼 기다린다.
    /// 열기 전까지 인스펙터의 정적 스프라이트를 유지하려고 Animator는 평소 꺼 둔다(m_Enabled: 0). 열 때만 켠다.
    /// </summary>
    internal static IEnumerator PlayOpen(MonoBehaviour host, Animator animator)
    {
        float wait = 0f;
        if (animator != null)
        {
            animator.enabled = true;
            animator.Play(OpenAnimName, 0, 0f);
            wait = GetClipLength(animator, OpenAnimName);
        }

        host.StartCoroutine(PolishFeedback.ChestOpening(host.transform, animator));

        if (wait > 0f) yield return new WaitForSeconds(wait);
    }

    private static float GetClipLength(Animator animator, string clipName)
    {
        var controller = animator.runtimeAnimatorController;
        if (controller == null) return 0f;

        foreach (var clip in controller.animationClips)
        {
            if (clip != null && clip.name == clipName) return clip.length;
        }

        return 0f;
    }

    public void OnFocused(GameObject interactor) {}
    public void OnLostFocus(GameObject interactor) {}
}
