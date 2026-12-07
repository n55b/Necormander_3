using UnityEngine;

/// <summary>
/// 카메라가 실제로 추적할 타겟 오브젝트를 제어합니다.
/// 플레이어(부모) 정중앙으로 부드럽게 따라간다. 마우스 쪽으로 기울던 조준 모드는 부르는 곳이 없어 지웠다.
/// </summary>
public class CameraTargetController : Singleton<CameraTargetController>
{

    [Header("따라가기 설정")]
    [SerializeField] private Transform playerTransform;
    [SerializeField] private float smoothTime = 0.2f;

    private Vector3 _currentVelocity;

    private void Start()
    {
        if (playerTransform == null && GameManager.Instance != null)
        {
            // 플레이어 자동 할당 시도
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) playerTransform = player.transform;
        }

        if (playerTransform != null)
        {
            transform.position = playerTransform.position;
        }
    }

    private void LateUpdate()
    {
        if (playerTransform == null) return;

        // 부모(플레이어) 안에서 정중앙(로컬 0)으로 부드럽게 돌아온다.
        transform.localPosition = Vector3.SmoothDamp(transform.localPosition, Vector3.zero, ref _currentVelocity, smoothTime);
    }
}
