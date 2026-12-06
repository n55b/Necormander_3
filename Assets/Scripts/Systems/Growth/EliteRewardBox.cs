using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어가 상호작용하여 엘리트 등급의 보상을 얻을 수 있는 상자입니다.
/// </summary>
public class EliteRewardBox : MonoBehaviour, IInteractable
{
    [Header("보상 설정")]
    [Tooltip("체크 시 던지기 능력/환골탈태/보석이 모두 나옵니다.")]
    [SerializeField] private bool isSuperEliteBox = false;

    [Header("소환수 강화 (보상방)")]
    [Tooltip("메인 소환수가 최대 강화이고 더 진화할 갈래도 없어 카드를 못 줄 때 대신 지급할 골드.")]
    [SerializeField] private int maxedEnhanceGoldReward = 300;

    // 아이템 드랍은 여기가 아니다 — 이 상자는 이름과 달리 '보상방'(RewardRoomEvent)의
    // 메인 소환수 상자다. 엘리트 방 아이템 드랍은 RewardManager.RequestClearReward(RoomType.Elite) 가 한다.

    // 여는 애니메이션 재생 중 중복 상호작용/파괴 방지
    private bool _isOpening = false;

    private Animator _animator;

    private void OnEnable() => SpriteVisibility.Reveal(gameObject, .2f);

    public string InteractionPrompt => "Open Elite Reward";

    private void Awake()
    {
        _animator = GetComponent<Animator>();
    }

    internal RoomInstance OwnerRoom { get; set; }

    public bool Interact(GameObject interactor)
    {
        if (_isOpening) return false;

        var inven = InventoryManager.Instance;
        var data = GameManager.Instance.dataManager;

        // 보상방 = 메인 소환수 '강화'. 소환수는 마을 NPC 에서 고르고 가져온다.
        //  · [26/10/03] 진화 조건(요구 강화 단계 + 진화 갈래)을 채웠으면 → 진화 갈래 카드(보통 2장). 강화보다 우선.
        //    요구 강화 단계 기본값이 0 이라, 갈래가 있으면 강화 없이 바로 진화 카드가 뜬다.
        //  · 소환수가 있고 강화 여지가 있으면 → 강화 카드 1장(+스킵).
        //  · 이미 최대 강화면 → 골드로 대체.
        //  · 소환수가 아예 없으면(마을에서 안 고르고 들어옴) → 예전처럼 메인 소환수 카드를 준다.
        List<RewardCandidate> rewards;
        if (inven != null && inven.MainSummon != null)
        {
            rewards = RewardProcessor.GenerateMinionEvolveRewards(inven);
            if (rewards.Count == 0) rewards = RewardProcessor.GenerateMinionEnhanceReward(inven);
            if (rewards.Count == 0)
            {
                _isOpening = true;
                StartCoroutine(PlayOpenThenGrantGold(maxedEnhanceGoldReward));
                return true;
            }
        }
        else
        {
            int cardCount = isSuperEliteBox ? 2 : 1;
            rewards = RewardProcessor.GenerateSummonRewards(inven, data, typeof(MainMinionDataSO), cardCount);
        }

        if (rewards.Count > 0)
        {
            _isOpening = true;
            StartCoroutine(PlayOpenThenShowRewards(rewards));
            return true;
        }

        Debug.LogWarning("[EliteRewardBox] No valid rewards to offer.");
        return false;
    }

    /// <summary>상자를 연 뒤 보상 선택 창을 띄우고 사라진다.</summary>
    private IEnumerator PlayOpenThenShowRewards(List<RewardCandidate> rewards)
    {
        yield return RoomRewardBox.PlayOpen(this, _animator);
        RewardManager.Instance.ShowRewardSelection(rewards, OwnerRoom != null ? OwnerRoom : GetComponentInParent<RoomInstance>());
        SpriteVisibility.RetireInteractable(gameObject, .16f);
    }

    /// <summary>강화가 이미 최대일 때: 상자를 열고 골드를 주고 사라진다(카드 없음).</summary>
    private IEnumerator PlayOpenThenGrantGold(int amount)
    {
        yield return RoomRewardBox.PlayOpen(this, _animator);

        if (InventoryManager.Instance != null) InventoryManager.Instance.GainGold(amount);
        // OwnerRoom은 코드가 넣는 방이라 파괴될 수 있다. ??는 파괴된 Unity 객체를 null로 보지 않는다.
        var room = OwnerRoom != null ? OwnerRoom : GetComponentInParent<RoomInstance>();
        if (room != null && room.roomType == RoomType.Reward && !room.isCleared) room.MarkCleared(notify: false);
        Debug.Log($"<color=magenta>[EliteRewardBox]</color> 소환수가 최대 강화라 {amount}G 로 대체 지급.");
        SpriteVisibility.RetireInteractable(gameObject, .16f);
    }

    public void OnFocused(GameObject interactor){}
    public void OnLostFocus(GameObject interactor){}
}
