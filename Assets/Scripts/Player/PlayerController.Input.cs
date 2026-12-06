using UnityEngine;
using UnityEngine.InputSystem;

public partial class PlayerController
{
    /// <summary>owner 의 차단만 켜고 끈다. 다른 소유자가 막고 있으면 해제해도 계속 막힌다.</summary>
    public void SetInputBlocked(bool blocked, InputBlockOwner owner = InputBlockOwner.Spawn)
    {
        _inputBlockOwners = blocked ? _inputBlockOwners | owner : _inputBlockOwners & ~owner;
        moveInput = Vector2.zero;
        if (IsInputBlocked)
        {
            hurtTime = 0;
            roomWalkScale = 1f;
            visualSquash?.ResetVisual();
            StopAttackDash();
            CancelInteractHold();
            if (_melee != null)
            {
                _melee.CancelAttackPreparation();
                _melee.ReleaseAttackInput();
            }
            PopupSystem.HideInteractionIcon();
            // 문 트리거·대화·제작실이 막으면 진행 중인 대쉬도 여기서 끝난다. 그대로 두면 순간이동 뒤에도 옛 방 목적지로 끌려가고
            // 무적과 Player_Dash 레이어가 남는다. 대쉬 잠금이 풀려야 아래 Idle 전환이 바로 이어지므로 잠금 검사보다 앞에 둔다.
            if (_dodgeController != null) _dodgeController.CancelDash();
            // 차단 중에는 Update의 Idle 전환도 멈춘다. 페이드 시작 전에 걷기를 끝낸다.
            // 공격의 애니메이션 잠금이나 사망 모션은 덮어쓰지 않는다.
            if (canChangeState && (stat == null || !stat.IsDead))
            {
                ResetWalkAnimSpeed();
                SetWalkingAnim(false);
            }
        }
        else if (stat != null && !stat.IsDead)
        {
            // 계속 누른 키는 performed가 다시 오지 않는다. 차단 전 값을 복원하지 말고
            // 현재 액션 값을 읽어 암전 중 키 해제/방향 변경까지 반영한다.
            // CC 중이어도 읽어 둔다. CC 중 정지는 Movement 가 IsCCed 로 맡는다.
            moveInput = ReadCurrentMoveInput();
        }

        // 이전 방의 보간값/속도가 남으면 손을 뗀 뒤에도 새 방에서 미끄러진다.
        ResetLocomotion(moveInput);
        Debug.Log($"<color=yellow>[Player]</color> Input Blocked: {blocked} ({owner}) → {_inputBlockOwners}");
    }

    private bool HasLivingInputTarget => !IsInputBlocked && stat != null && stat.Health != null && !stat.Health.IsDead;
    internal bool CanStartGameplayAction => HasLivingInputTarget && !IsGameplayPaused && !IsCCed;
    internal static bool IsCombatPointerBlocked =>
#if UNITY_EDITOR || LEVEL_WORKSHOP
        WorkshopReturn.CapturesPointer ||
#endif
        LightingDebugPanel.CapturesPointer || PouchUI.IsOpen || (SkillExplainUI.Instance != null && SkillExplainUI.Instance.IsPointerOverPanel());
    // 제작실 입력 칸에 글을 치는 중인가. 시험 중 PlayerInput은 WorkshopReturn이 멈추지만 대화 넘기기·상점 F 닫기는
    // Keyboard.current를 직접 읽으므로 이 값을 따로 본다(X04-7). 일반 배포판에는 입력 칸이 없어 항상 false다.
    internal static bool IsTypingInField =>
#if UNITY_EDITOR || LEVEL_WORKSHOP
        RoomWorkshopWindow.InputFocused();
#else
        false;
#endif

    private Vector2 ReadCurrentMoveInput()
    {
        var move = TryGetComponent(out PlayerInput input) && input.actions != null ? input.actions.FindAction("Player/Move") : null;
        return move != null && move.enabled ? move.ReadValue<Vector2>() : Vector2.zero;
    }

    // These signatures are serialized on the PlayerInput component of Player Melee.
    // Move 는 Value 액션이라 키가 바뀔 때만 콜백이 온다. CC 중에도 값을 받아 두어야 CC 가 풀린 순간 누른 방향으로 움직인다.
    public void OnMove(InputAction.CallbackContext context)
    {
        if (!HasLivingInputTarget) { moveInput = Vector2.zero; return; }
        if (context.performed || context.canceled) moveInput = context.ReadValue<Vector2>();
    }

    public void OnDash(InputAction.CallbackContext context)
    {
        if (context.performed && CanStartGameplayAction) TryStartDodge();
    }

    public void OnMinionSkill(InputAction.CallbackContext context)
    {
        if (!context.performed || !CanStartGameplayAction || IsCombatPointerBlocked) return;
        if (TryGetComponent(out PlayerSkillController skills)) skills.ExecuteMinionSkill(transform);
    }

    public void OnMinionSwap(InputAction.CallbackContext context)
    {
        if (!context.performed || !CanStartGameplayAction ||
            (DialogueUI.Instance != null && DialogueUI.Instance.ConsumesAdvanceInput)) return;
        if (TryGetComponent(out PlayerSkillController skills)) skills.TrySwapSummon();
    }

    public void OnInteract(InputAction.CallbackContext context)
    {
        if (InteractionBlocked) { CancelInteractHold(); return; }
        if (context.performed) BeginInteraction();
        else if (context.canceled) EndInteraction();
    }

    // V: 주머니(PouchUI)를 열고 닫는다. 이름은 옛 젬 트리 액션(GemTree)의 것이며 PlayerInput m_MethodName에 직렬화돼 바꾸지 않는다.
    public void OnGemTree(InputAction.CallbackContext context)
    {
        if (!context.performed || !HasLivingInputTarget) return;
        CancelInteractHold();
        PouchUI.Instance?.SetOpen(!PouchUI.IsOpen);
    }

    // C: 장착 정보 창(SkillExplainUI)을 토글한다. 이름은 PlayerInput m_MethodName에 직렬화돼 바꾸지 않는다.
    public void OnHandSlot(InputAction.CallbackContext context)
    {
        if (!HasLivingInputTarget) return;

        if (context.performed)
        {
            CancelInteractHold();
            SkillExplainUI.Instance?.Toggle();
        }
    }

    /// <summary>
    /// ESC = 뒤로 가기.
    ///   1) 옵션이 열려 있으면 옵션을 닫는다(게임 재개).
    ///   2) 맨 위 창이 ESC 로 닫을 수 있는 창(주머니/장착 정보/맵)이면 그 창만 닫는다.
    ///   3) 아니면 옵션을 연다(게임 정지). 보상창·대화처럼 ESC 로 안 닫히는 창은 그대로 둔 채 위에 뜬다.
    /// </summary>
    public void OnOption(InputAction.CallbackContext context)
    {
        if (!context.performed) return;

        if (LightingDebugPanel.Instance != null && LightingDebugPanel.Instance.IsOpen)
        {
            LightingDebugPanel.Instance.SetOpen(false);
            return;
        }
        var som = SceneOptionManager.Instance;
        if (som == null)
        {
            Debug.LogError("<color=red>[PlayerController]</color> SceneOptionManager.Instance is NULL!");
            return;
        }

        if (som.isOptionOpen) { som.CloseOptionScene(); return; }

        var mgr = UIPopUpManager.Instance;
        if (mgr != null && mgr.CloseTopByEscape()) return;

        som.OpenOptionScene();
    }
}
