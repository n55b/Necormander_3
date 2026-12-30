using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 해태의 분노 전용 카메라. 도약할 때 전투 공간 전체가 보이게 물러났다가, 내려찍는 순간부터 원래 화면으로 돌아온다.
///
/// 공용 카메라(CameraManager의 rig)의 값은 읽기만 하고 바꾸지 않는다. 연출하는 동안만 브레인에 덮어쓰기를 걸어
/// 원래 화면과 넓은 화면 사이를 오가고, 원래 화면과 똑같아졌을 때 덮어쓰기를 걷어 낸다.
/// CinemachineCamera를 새로 만들지 않으므로 씬의 카메라를 찾는 코드나 카메라 설정과도 엮이지 않는다.
/// </summary>
public sealed class HaetaeFuryCamera : MonoBehaviour, ICinemachineCamera
{
    private const int OverridePriority = 100;
    // 1이 되면 시네머신이 원래 카메라를 화면에서 뺐다가 다시 켠 것으로 친다. 항상 섞이는 중으로 둔다.
    private const float FullWeight = 0.9999f;
    private const float LeaveMargin = 3f; // 플레이어가 바닥에서 이만큼 벗어나면 방을 떠난 것으로 본다

    private CinemachineBrain _brain;
    private CinemachineCamera _rig;
    private ImpactCameraOffset _impact;
    private Bounds _floor;
    private float _size, _outTime, _returnTime, _timeLimit;
    private float _elapsed, _blend, _returnFrom, _returned;
    private bool _returning;
    private int _overrideId = -1;

    /// <summary>게임 화면에 연출을 시작한다. 평소 카메라가 이 방에서 비추는 범위 전체를 한 화면에 담는다. 카메라나 방 범위가 없으면 null.</summary>
    public static HaetaeFuryCamera Play(float maxSize, float outTime, float returnTime, float timeLimit)
    {
        var view = PixelViewport.WorldCamera;
        var manager = CameraManager.Instance;
        if (view == null || manager == null || !CameraRoomBounds.TryCurrent(out var range)) return null;
        var floor = new Bounds(range.center, range.size);
        return Play(view.GetComponent<CinemachineBrain>(), manager.GetComponent<CinemachineCamera>(), floor, maxSize, outTime, returnTime, timeLimit);
    }

    /// <param name="floor">다 보여야 하는 바닥</param>
    /// <param name="maxSize">카메라 크기의 상한. 바닥이 더 크면 여기까지만 물러난다</param>
    /// <param name="timeLimit">돌아오라는 말을 듣지 못해도 이 시간(초)이 지나면 스스로 돌아온다</param>
    internal static HaetaeFuryCamera Play(CinemachineBrain brain, CinemachineCamera rig, Bounds floor, float maxSize,
        float outTime, float returnTime, float timeLimit)
    {
        if (brain == null || !brain.isActiveAndEnabled || rig == null) return null;
        float size = Mathf.Max(floor.extents.y, floor.extents.x * PixelViewport.Height / PixelViewport.Width);
        size = Mathf.Min(size, maxSize);
        if (size <= rig.State.Lens.OrthographicSize) return null; // 이미 다 보인다

        var shot = new GameObject("HaetaeFuryCamera").AddComponent<HaetaeFuryCamera>();
        shot._brain = brain;
        shot._rig = rig;
        shot._impact = rig.GetComponent<ImpactCameraOffset>();
        shot._floor = floor;
        shot._size = size;
        shot._outTime = Mathf.Max(0.01f, outTime);
        shot._returnTime = Mathf.Max(0.01f, returnTime);
        shot._timeLimit = timeLimit;
        shot.Tick(0f);
        return shot;
    }

    /// <summary>원래 화면으로 돌아가기 시작한다. 다 돌아가면 스스로 사라진다. 여러 번 불러도 된다.</summary>
    public void Return()
    {
        if (_returning) return;
        _returning = true;
        _returnFrom = _blend;
    }

    private void Update()
    {
        if (!_returning && PlayerIsGone()) Return();
        Tick(Time.deltaTime); // 일시정지와 역경직 동안에는 같이 멈춘다
    }

    private bool PlayerIsGone()
    {
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        if (player == null || player.Stat == null || player.Stat.IsDead) return true;
        Vector2 away = player.transform.position - _floor.center;
        return Mathf.Abs(away.x) > _floor.extents.x + LeaveMargin || Mathf.Abs(away.y) > _floor.extents.y + LeaveMargin;
    }

    private void Tick(float deltaTime)
    {
        if (_brain == null || _rig == null) { Finish(); return; }
        _elapsed += deltaTime;
        if (!_returning && _elapsed >= _timeLimit) Return();
        if (_returning)
        {
            _returned += deltaTime;
            _blend = _returnFrom * (1f - Mathf.SmoothStep(0f, 1f, _returned / _returnTime));
            if (_returned >= _returnTime) { Finish(); return; }
        }
        else _blend = Mathf.SmoothStep(0f, 1f, _elapsed / _outTime);
        _overrideId = _brain.SetCameraOverride(_overrideId, OverridePriority, _rig, this, Mathf.Min(_blend, FullWeight), -1f);
    }

    private void Finish()
    {
        Release();
        Destroy(gameObject);
    }

    private void Release()
    {
        if (_overrideId >= 0 && _brain != null) _brain.ReleaseCameraOverride(_overrideId);
        _overrideId = -1;
    }

    private void OnDisable() => Release();

    // --- 넓은 화면(ICinemachineCamera). 원래 카메라의 지금 상태에서 위치와 크기만 바꿔 내놓는다. ---
    public string Name => name;
    public string Description => "해태의 분노";
    public bool IsValid => this != null;
    public ICinemachineMixer ParentCamera => null;

    public CameraState State
    {
        get
        {
            var state = _rig != null ? _rig.State : CameraState.Default;
            float zoom = _size / Mathf.Max(0.01f, state.Lens.OrthographicSize);
            // 흔들림은 공용 카메라가 계산한 것을 빌려, 물러난 만큼 키운다(화면에서 같은 크기로 보인다).
            var shake = _impact != null ? _impact.AppliedOffset * zoom : Vector3.zero;
            state.RawPosition = new Vector3(_floor.center.x, _floor.center.y, state.GetCorrectedPosition().z);
            state.PositionCorrection = shake;
            state.Lens.OrthographicSize = _size;
            return state;
        }
    }

    public void UpdateCameraState(Vector3 worldUp, float deltaTime) { }
    public void OnCameraActivated(ICinemachineCamera.ActivationEventParams evt) { }
}
