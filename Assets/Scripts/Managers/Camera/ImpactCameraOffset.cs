using Unity.Cinemachine;
using UnityEngine;

// Offset the virtual camera before the Body-stage confiner and final pixel alignment.
public sealed class ImpactCameraOffset : CinemachineExtension
{
    internal Vector2 direction;
    internal float pixels, duration, decay, started;
    internal int priority;
    private Vector3 appliedOffset;
    // 이번 프레임 흔들림·반동으로 더한 이동. CameraRoomBounds가 범위 보정에서 뺀다.
    internal Vector3 AppliedOffset => appliedOffset;
    private float zoomCharge, visibleZoom, zoomVelocity;
    private float pendingZoomWeight;
    private int sampledFrame = -1;

    internal void PushZoom(float weight)
    {
        pendingZoomWeight = Mathf.Max(pendingZoomWeight, weight);
    }

    internal void ClearZoom() => pendingZoomWeight = zoomCharge = visibleZoom = zoomVelocity = 0;

    private void ApplyZoom(ref CameraState state)
    {
        if (pendingZoomWeight <= 0 && zoomCharge <= 0 && visibleZoom <= 0) return;
        var settings = CameraSettingsSO.Instance;
        if (settings == null) return;
        if (sampledFrame != Time.frameCount)
        {
            sampledFrame = Time.frameCount;
            float dt = Time.unscaledDeltaTime;
            float limit = settings.comboZoomMaxPixels;
            if (limit <= 0) { ClearZoom(); return; }
            float headroom = Mathf.Clamp01(1f - zoomCharge / limit);
            zoomCharge = Mathf.Min(limit, zoomCharge + pendingZoomWeight * settings.comboZoomPixelsPerHit * headroom);
            pendingZoomWeight = 0;
            visibleZoom = Mathf.SmoothDamp(visibleZoom, zoomCharge, ref zoomVelocity, .19f, Mathf.Infinity, dt);
            zoomCharge *= Mathf.Exp(-.69314718f * dt / Mathf.Max(.05f, settings.comboZoomHalfLife));
            if (visibleZoom < .05f && zoomCharge < .05f) ClearZoom();
        }
        var lens = state.Lens;
        lens.OrthographicSize *= 1f - 2f * Mathf.Min(visibleZoom, settings.comboZoomMaxPixels) / PixelViewport.Height;
        state.Lens = lens;
    }

    internal Vector2 Sample(float now)
    {
        if (pixels <= 0 || duration <= 0) return Vector2.zero;
        float t = Mathf.Clamp01((now - started) / duration);
        return direction * (pixels * Mathf.Pow(1f - t, decay) * Mathf.Cos(t * Mathf.PI * 2));
    }

    public override void PrePipelineMutateCameraStateCallback(CinemachineVirtualCameraBase vcam, ref CameraState state, float deltaTime)
    {
        ApplyZoom(ref state);
        Vector2 offset = Sample(Time.unscaledTime);
        float units = 2 * state.Lens.OrthographicSize / PixelViewport.Height;
        appliedOffset = state.RawOrientation * (Vector3)(offset * units);
        state.PositionCorrection += appliedOffset;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage,
        ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || appliedOffset == Vector3.zero) return;
        float halfHeight = state.Lens.OrthographicSize;
        float halfWidth = halfHeight * PixelViewport.Width / PixelViewport.Height;
        Vector3 min, max;
        float slack = 0;
        if (CameraRoomBounds.TryCurrent(out var rect))
        {
            // 방 카메라 범위가 있으면 그 범위 + 허용 넘침(픽셀)까지만 흔든다.
            slack = CameraSettingsSO.Instance.roomBoundsShakeOverflowPixels * 2f * halfHeight / PixelViewport.Height;
            min = new Vector3(rect.xMin - slack, rect.yMin - slack);
            max = new Vector3(rect.xMax + slack, rect.yMax + slack);
        }
        else
        {
            var room = MapGenerator.Instance != null ? MapGenerator.Instance.CurrentRoom : null;
            var ground = room != null ? room.groundTilemap : PixelArtUpscaleRig.SceneGround;
            if (ground == null) return;
            var bounds = ground.localBounds;
            min = ground.transform.TransformPoint(bounds.min);
            max = ground.transform.TransformPoint(bounds.max);
        }
        Vector3 center = state.GetCorrectedPosition() - appliedOffset;
        Vector3 allowed = appliedOffset;
        allowed.x = Limit(allowed.x, center.x, min.x + halfWidth, max.x - halfWidth, slack);
        allowed.y = Limit(allowed.y, center.y, min.y + halfHeight, max.y - halfHeight, slack);
        state.PositionCorrection += allowed - appliedOffset;
    }

    // 범위가 화면보다 좁은 축(카메라가 가운데 고정)은 허용 넘침만큼만 흔든다.
    private static float Limit(float offset, float center, float min, float max, float slack)
        => min > max ? Mathf.Clamp(offset, -slack, slack) : LimitTravel(offset, center, min, max);

    // Small rooms can already be visible in their entirety. Only limit added travel.
    internal static float LimitTravel(float offset, float center, float min, float max)
        => Mathf.Clamp(offset, Mathf.Min(0, min - center), Mathf.Max(0, max - center));
}

