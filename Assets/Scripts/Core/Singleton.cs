using UnityEngine;

/// <summary>
/// 자가등록형(씬에 배치되어 스스로 Instance 를 잡는) 싱글턴 MonoBehaviour 의 공통 베이스.
///
/// - Awake 에서 중복 인스턴스를 파괴하고 Instance 를 잡는다.
/// - Instance 는 Awake 에서 잡히지만 오브젝트 사이의 Awake 순서는 정해져 있지 않다.
///   다른 싱글턴의 Instance 는 Start/OnEnable 이후에 읽는다.
/// - 하위 클래스는 Awake 대신 <see cref="OnAwake"/> 를 오버라이드해 초기화 로직을 넣는다.
///   (Awake 를 직접 오버라이드할 경우 반드시 base.Awake() 를 먼저 호출할 것.)
///
/// 주의: 이 베이스를 쓰지 않는 수동 싱글턴이 아직 20개 있다. 그중 GameManager.InitializeGame 이
/// Inventory·EquipmentInventory·ItemPouch·Reward·OffscreenEnemyArrow 를 순서대로 초기화하고,
/// Camera·HitStop 은 OnEnable 에서 스스로 초기화한다.
/// </summary>
public abstract class Singleton<T> : MonoBehaviour where T : Singleton<T>
{
    public static T Instance { get; private set; }

    protected virtual void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = (T)this;
        OnAwake();
    }

    /// <summary>하위 클래스의 초기화 로직. Awake 에서 Instance 확정 직후 호출된다.</summary>
    protected virtual void OnAwake() { }

    protected virtual void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
