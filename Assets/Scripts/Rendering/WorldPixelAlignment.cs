using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

/// <summary>Aligns the output camera to the tile grid after Cinemachine computes follow and shake.</summary>
internal sealed class WorldPixelAlignment
{
    private Camera camera;
    private Tilemap tilemap;
    internal Tilemap Ground { get; private set; }

    public void Bind(Camera output, RenderTexture frame)
    {
        camera = output;
        camera.targetTexture = frame;
        camera.aspect = (float)PixelViewport.Width / PixelViewport.Height;
        camera.allowMSAA = false;
        camera.allowDynamicResolution = false;
        if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
            data.antialiasing = AntialiasingMode.None;

        // 씬 바닥은 방(RoomInstance) 밑이 아닌 첫 'Ground' 타일맵이다. 예전엔 마지막에 찾은 Ground가 이겨, 루트 순서가 바뀌면
        // 켜진 방의 Ground가 WorldFloorMask·벽 접촉 그림자·충격 카메라의 바닥이 됐다(X23-15). 방만 있는 시험 씬은 첫 방 Ground를 쓴다.
        // MapGenerator의 글로벌 타일맵은 sceneLoaded 시점에 아직 비어 있을 수 있고 모든 씬에 있지도 않아 기준으로 삼지 않는다.
        tilemap = null;
        Ground = null;
        Tilemap roomGround = null;
        foreach (var root in camera.gameObject.scene.GetRootGameObjects())
        {
            foreach (var map in root.GetComponentsInChildren<Tilemap>())
            {
                if (tilemap == null) tilemap = map;
                if (Ground != null || map.name != "Ground") continue;
                if (map.GetComponentInParent<RoomInstance>(true) == null) Ground = map;
                else if (roomGround == null) roomGround = map;
            }
        }
        if (Ground == null) Ground = roomGround;
        // 격자 정렬 원점도 같은 바닥이다(같은 Grid 아래라 연속 이동 기본값에서는 차이가 없다).
        if (Ground != null) tilemap = Ground;
        Align();
    }

    public void OnCameraUpdated(CinemachineBrain brain)
    {
        if (brain.OutputCamera == camera) Align();
    }

    private void Align()
    {
        if (camera == null || !camera.orthographic) return;

        var step = CameraSettingsSO.Instance != null ? CameraSettingsSO.Instance.cameraMotion : PixelMotionStep.Continuous;
        if (step == PixelMotionStep.Continuous) return;
        float unitsPerPixel = camera.orthographicSize * 2f / (PixelViewport.Height * (int)step);
        var view = camera.transform;
        var relative = view.position - (tilemap != null ? tilemap.CellToWorld(Vector3Int.zero) : Vector3.zero);
        float horizontal = Vector3.Dot(relative, view.right);
        float vertical = Vector3.Dot(relative, view.up);
        float dx = Mathf.Round(horizontal / unitsPerPixel) * unitsPerPixel - horizontal;
        float dy = Mathf.Round(vertical / unitsPerPixel) * unitsPerPixel - vertical;
        view.position += view.right * dx + view.up * dy;
    }
}
