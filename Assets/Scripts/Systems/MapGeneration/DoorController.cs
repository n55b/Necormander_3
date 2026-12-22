using UnityEngine;

/// <summary>
/// 룸 앵커에 부착되어 아이작 스타일의 순간이동 트리거 및 카메라 워프를 처리하는 컨트롤러입니다.
/// </summary>
public class DoorController : MonoBehaviour
{
    private BoxCollider2D _teleportTrigger;
    private DoorController _destinationDoor;
    private Vector3? _arrivalPoint;
    private Vector3? _openingCenter;
    private float _openingWidth;
    private Vector2Int _roomEntranceDirection; // 순간이동 후 플레이어가 안착할 방 내부 방향
    private static bool _isTeleporting = false;
    private bool _isEnabled = false;
    private bool _waitForExit; // 켜지는 순간 이미 문 자리에 서 있던 플레이어는 한 번 벗어나야 이동한다

    private void EnsureTriggerCollider()
    {
        if (_teleportTrigger == null)
        {
            _teleportTrigger = gameObject.AddComponent<BoxCollider2D>();
            _teleportTrigger.isTrigger = true;
            _teleportTrigger.enabled = _isEnabled;
        }
        // 벽에 뚫린 통로 전체를 덮어 공허로 나가지 못하게 하되, 통로 옆 벽까지는 덮지 않는다.
        // 예전 고정 너비 4.5는 통로(3칸=1.5유닛)보다 양옆으로 1.5유닛씩 넓어서, 문 옆 벽에 붙어 걷거나 대시해도 옆 방으로 넘어갔다.
        float width = _openingWidth > 0f ? _openingWidth : 4.5f;
        if (_roomEntranceDirection.y != 0) _teleportTrigger.size = new Vector2(width, 1.5f);      // Up/Down 문: 가로로 긴 트리거
        else if (_roomEntranceDirection.x != 0) _teleportTrigger.size = new Vector2(1.5f, width); // Left/Right 문: 세로로 긴 트리거
        else _teleportTrigger.size = new Vector2(1.5f, 1.5f);
        // 앵커는 칸 중앙에서 조금 어긋날 수 있다. 판정은 뚫린 통로의 중앙에 맞춘다.
        if (_openingCenter.HasValue) _teleportTrigger.offset = transform.InverseTransformPoint(_openingCenter.Value);
    }

    public void SetTriggerEnabled(bool enabled)
    {
        bool turnedOn = enabled && !_isEnabled;
        _isEnabled = enabled;
        EnsureTriggerCollider();
        // 전투 중에는 문 자리에 장벽이 없어 그 위에 서 있을 수 있다. 클리어 순간 갑자기 옆 방으로 넘어가지 않게 한다.
        if (!enabled) _waitForExit = false;
        else if (turnedOn) _waitForExit = IsPlayerStandingHere();
        if (_teleportTrigger != null)
        {
            _teleportTrigger.enabled = enabled;
        }
    }

    /// <param name="openingCenter">벽에 뚫린 통로 입구 칸의 중앙(월드)</param>
    /// <param name="openingWidth">통로 폭(월드). 0이면 예전 고정 너비를 쓴다.</param>
    public void SetupTeleport(DoorController destination, Vector2Int entranceDir, Vector3? arrivalPoint = null,
        Vector3? openingCenter = null, float openingWidth = 0f)
    {
        _destinationDoor = destination;
        _arrivalPoint = arrivalPoint;
        _roomEntranceDirection = entranceDir;
        _openingCenter = openingCenter;
        _openingWidth = openingWidth;
        EnsureTriggerCollider();
    }

    private bool IsPlayerStandingHere()
    {
        Vector2 size = Vector2.Scale(_teleportTrigger.size, transform.lossyScale);
        return Physics2D.OverlapBox(transform.TransformPoint(_teleportTrigger.offset), new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)),
            transform.eulerAngles.z, Layers.PlayerAndDashMask) != null;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (_waitForExit && other.CompareTag("Player") && !IsPlayerStandingHere()) _waitForExit = false;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!_isEnabled || _isTeleporting || _waitForExit) return;
        if (!other.CompareTag("Player")) return;
        // 씬 준비 중(GameManager.Start가 IsPlayerReady를 켜기 전)에는 문을 열지 않는다. 제작실 시험장(원점 = Spawn 원본의 서쪽 문 트리거)에서
        // 첫 물리 단계에 플레이어가 이 문에 닿아 로딩 아래에서 옆 방으로 순간이동했다.
        // ponytail: 증상 막기. 몸을 배치 위치로 옮겨도(body.position) 문이 열렸으므로 왜 겹치는지는 아직 모른다. 경고의 좌표로 원인을 찾으면
        // 그 자리(예: 플레이어를 원점 대신 배치 위치에 생성)에서 고치고 이 줄을 뺀다. 준비가 켜질 때 이미 문 안에 서 있으면 Enter가 다시 오지 않아
        // 나갔다 들어와야 문이 열린다.
        if (GameManager.Instance != null && !GameManager.Instance.IsPlayerReady)
        {
            Debug.LogWarning($"[Door] 준비 전 문 진입을 무시했다 · 문 {name} 판정 {_teleportTrigger.bounds.center} · {other.name} 판정 {other.bounds.center}" +
                $" 몸 {(other.attachedRigidbody != null ? other.attachedRigidbody.position.ToString() : "-")} transform {other.transform.position}");
            return;
        }

        // GetComponentInParent는 자기 자신부터 본다. 예전 ?? GetComponent 폴백은 같은 대상을 다시 찾았고 UnityEngine.Object에 ??를 썼다.
        PlayerController player = other.GetComponentInParent<PlayerController>();
        if (player == null || _destinationDoor == null) return;

        _isTeleporting = true;
        player.SetInputBlocked(true, PlayerController.InputBlockOwner.Door);
        if (player.TryGetComponent(out VisualSquashStretch squash)) squash.Dematerialize();
        PolishFeedback.PlaySound(FeedbackCue.PortalArrive, player.transform.position);

        // 문은 양(시간/색)을 안 들고 있다. '방이동' 이라는 신호 이름만 넘기면
        // 실제 수치는 ScreenFadeCanvas의 Fader 반응 목록에서 '방이동' 줄을 찾아 쓴다 → 기획자가 거기서 조절.
        //
        // 텔레포트는 '완전히 깜깜해진 순간'에 끼워넣는다 = 화면이 가려진 동안 순간이동해서 뚝 끊기는 게 안 보인다.
        // 이 페이드는 커튼(DontDestroyOnLoad) 위에서 돌기 때문에, 이 문/방이 도중에 파괴돼도
        // 화면이 검은 채로 굳지 않는다. (예전엔 이 코루틴이 문과 함께 죽으면 암전인 채 멈췄다.)
        Fader fader = Fader.FullScreenFader;
        if (fader == null)
        {
            // 페이더를 못 구하면 연출만 생략하고 이동은 정상 수행 (검은 화면에 갇히는 것보다 낫다)
            FinishTeleport(player, DoTeleport(player));
            return;
        }

        bool arrived = false;
        void ReleasePlayer() => FinishTeleport(player, arrived);
        fader.FadeOutIn(FadeSignal.방이동, () => arrived = DoTeleport(player), ReleasePlayer, onInterrupted: ReleasePlayer);
    }

    /// <summary>암전된 동안 실행: 플레이어 순간이동 + 카메라 워프 + 미니맵 초점 이동.</summary>
    private bool DoTeleport(PlayerController player)
    {
        if (player == null || _destinationDoor == null) return false;

        Vector3 prevPos = player.transform.position;

        Vector3 targetWorldPos = _arrivalPoint ?? (_destinationDoor.transform.position +
            (Vector3)(Vector2)_roomEntranceDirection * RoomAnchor.ArrivalDistance);

        // 몸(rb)·표시·속도를 함께 옮긴다. transform만 쓰면 충돌체가 다음 물리 단계까지 옛 방에 남는다(X19-8).
        player.TeleportTo(targetWorldPos);

        // 카메라 즉시 이동 (Warp). 플레이어 z는 그대로라 실제로 옮긴 양을 쓴다.
        if (CameraManager.Instance != null)
        {
            CameraManager.Instance.WarpCamera(player.transform, player.transform.position - prevPos);
        }

        // 목적지 방의 촘촘한 미니맵 좌표로 카메라 초점 실시간 정렬
        RoomInstance targetRoom = _destinationDoor.GetComponentInParent<RoomInstance>();
        if (targetRoom != null && MapGenerator.Instance != null)
        {
            MapGenerator.Instance.UpdateMiniMapCameraFocus(targetRoom);
        }
        return true;
    }

    /// <summary>페이드 인까지 끝난 뒤: 조작 복구.</summary>
    private void FinishTeleport(PlayerController player, bool arrived)
    {
        if (player != null && player.TryGetComponent(out VisualSquashStretch squash)) squash.Materialize();
        if (player != null && arrived) PolishFeedback.PlaySound(FeedbackCue.DoorEmerge, player.transform.position);
        if (player != null) player.SetInputBlocked(false, PlayerController.InputBlockOwner.Door);
        _isTeleporting = false;
    }
}
