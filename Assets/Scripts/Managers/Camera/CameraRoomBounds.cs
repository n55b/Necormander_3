using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// 카메라가 지금 방의 범위 밖을 비추지 않게 한다. CameraManager가 vcam에 붙인다.
///
/// 범위 = 방 박스(RoomInstance.useCameraBox, 제작실 방 편집기) 또는
///        카메라 설정의 기본 기준선(벽 끝/바닥 끝) + 기본 여백(칸).
/// 방이 화면보다 작은 축은 범위 가운데에 고정한다.
///
/// Body 단계 뒤에 보정한다. 흔들림·반동(ImpactCameraOffset)은 이 보정에서 빼고 계산해 그 위에 그대로 얹힌다.
/// 흔들림이 범위 밖으로 나가는 양은 ImpactCameraOffset이 roomBoundsShakeOverflowPixels 로 제한한다.
/// 보정은 매 프레임 결과에만 더하므로(상태 없음) Cinemachine 감쇠와 엉키지 않는다.
/// </summary>
public sealed class CameraRoomBounds : CinemachineExtension
{
    private static RoomInstance current;
    private static readonly HashSet<Tilemap> compressed = new();
    private ImpactCameraOffset impact;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        current = null;
        traced = null;
        tracedRoom = null;
        compressed.Clear();
        RoomInstance.OnPlayerEnteredRoom -= Enter;
        RoomInstance.OnPlayerEnteredRoom += Enter;
        SceneManager.sceneUnloaded -= Purge;
        SceneManager.sceneUnloaded += Purge;
    }

    // 떠난 씬의 파괴된 타일맵·방 래퍼만 놓는다. 전부 비우면 던전 위에 Additive로 얹힌 OptionScene이
    // 내려갈 때도 살아 있는 현재 방을 잃어, 다음 Enter·Locate까지 카메라 범위가 풀린다.
    private static void Purge(Scene _)
    {
        compressed.RemoveWhere(m => m == null);
        if (current == null) current = null; // Unity 가짜 null(파괴된 방)을 진짜 null로 바꿔 래퍼를 놓는다.
    }

    private static void Enter(RoomInstance room)
    {
        if (room != null) current = room;
    }

    /// <summary>지금 카메라 범위(월드). 범위를 끄거나 방이 없으면 false.</summary>
    internal static bool TryCurrent(out Rect rect)
    {
        rect = default;
        var settings = CameraSettingsSO.Instance;
        return settings != null && settings.roomBoundsEnabled && current != null && TryRoomRect(current, settings, out rect);
    }

    /// <summary>방 하나의 카메라 범위(월드). 박스를 쓰는 방은 박스, 아니면 기본 기준선 + 기본 여백.</summary>
    internal static bool TryRoomRect(RoomInstance room, CameraSettingsSO settings, out Rect rect)
    {
        rect = default;
        if (room == null || settings == null) return false;
        if (room.useCameraBox && room.cameraBox.width > 0 && room.cameraBox.height > 0)
        {
            Vector2 a = room.transform.TransformPoint(room.cameraBox.min);
            Vector2 b = room.transform.TransformPoint(room.cameraBox.max);
            rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            return true;
        }
        return TryDefaultRect(room, settings, out rect);
    }

    /// <summary>박스를 무시한 기본 범위. 방 편집기가 박스를 처음 채울 때도 쓴다.</summary>
    internal static bool TryDefaultRect(RoomInstance room, CameraSettingsSO settings, out Rect rect)
    {
        rect = default;
        return room != null && TryDefaultRect(room.groundTilemap, room.wallTilemap, settings, false, out rect);
    }

    /// <summary>바닥·벽 타일맵으로 잰 기본 범위(월드). fresh: 칠하는 중인 타일맵(제작실 방 편집기)이라 매번 범위를 다시 잰다.</summary>
    internal static bool TryDefaultRect(Tilemap ground, Tilemap wall, CameraSettingsSO settings, bool fresh, out Rect rect)
    {
        rect = default;
        if (settings == null) return false;
        var map = settings.roomBoundsBasis == CameraBoundsBasis.Ground && ground != null ? ground : wall != null ? wall : ground;
        if (!TryMapRect(map, out var art, out var cell, fresh)) return false;
        float xMin = art.xMin - settings.roomBoundsMarginLeft * cell.x;
        float xMax = art.xMax + settings.roomBoundsMarginRight * cell.x;
        float yMin = art.yMin - settings.roomBoundsMarginBottom * cell.y;
        float yMax = art.yMax + settings.roomBoundsMarginTop * cell.y;
        // 음수 여백이 범위를 뒤집으면 그 축은 한 점(가운데 고정)이 된다.
        if (xMin > xMax) xMin = xMax = (xMin + xMax) * .5f;
        if (yMin > yMax) yMin = yMax = (yMin + yMax) * .5f;
        rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return true;
    }

    /// <summary>타일맵이 칠해진 범위(월드)와 칸 한 개의 월드 크기. 방 타일맵은 글로벌로 찍힌 뒤 꺼져도 데이터가 남는다.</summary>
    internal static bool TryMapRect(Tilemap map, out Rect rect, out Vector2 cell, bool fresh = false)
    {
        rect = default;
        cell = default;
        if (map == null) return false;
        if (fresh || compressed.Add(map)) map.CompressBounds();
        var bounds = map.localBounds;
        if (bounds.size.x <= 0 || bounds.size.y <= 0) return false;
        Vector2 a = map.transform.TransformPoint(bounds.min);
        Vector2 b = map.transform.TransformPoint(bounds.max);
        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        Vector2 step = map.CellToWorld(Vector3Int.one) - map.CellToWorld(Vector3Int.zero);
        cell = new Vector2(Mathf.Abs(step.x), Mathf.Abs(step.y));
        return true;
    }

    // 방 바닥 범위 안에 있는가. 방을 찾는 판정이라 여백·박스와 무관하다.
    // 벽 타일맵은 장식 벽 띠까지 들어 있어(스폰 방 64×64 유닛) 옆방과 겹치므로 바닥을 쓴다.
    private static bool ArtContains(RoomInstance room, Vector2 point)
        => TryMapRect(room.groundTilemap != null ? room.groundTilemap : room.wallTilemap, out var art, out _) && art.Contains(point);

    // 순간이동 등으로 방 진입 이벤트보다 플레이어가 먼저 옮겨졌을 때 위치로 방을 찾는다.
    private static RoomInstance Locate(Vector2 point)
    {
        var generator = MapGenerator.Instance;
        if (generator == null || generator.AllRooms == null) return null;
        foreach (var room in generator.AllRooms)
            if (room != null && ArtContains(room, point)) return room;
        return null;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage,
        ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Body) return;
        var settings = CameraSettingsSO.Instance;
        if (settings == null || !settings.roomBoundsEnabled) { Trace("꺼짐"); return; }
        if (impact == null) TryGetComponent(out impact);

        Vector3 shake = impact != null ? impact.AppliedOffset : Vector3.zero;
        Vector3 center = state.GetCorrectedPosition() - shake;

        // 방 판정은 조준 기울기가 섞인 추적 대상이 아니라 플레이어 위치로 한다.
        var player = GameManager.Instance != null ? GameManager.Instance.PLAYERCONTROLLER : null;
        Vector2 anchor = player != null ? player.transform.position : vcam.Follow != null ? vcam.Follow.position : center;
        if (current == null || !ArtContains(current, anchor))
        {
            var found = Locate(anchor);
            if (found != null) current = found;
        }
        if (current == null) { Trace("방 없음"); return; }
        if (!TryRoomRect(current, settings, out var rect)) { Trace(current.name + " · 범위를 계산할 수 없음"); return; }
        TraceRoom(current, rect);

        float halfHeight = state.Lens.OrthographicSize;
        float halfWidth = halfHeight * PixelViewport.Width / PixelViewport.Height;
        float x = Fit(center.x, rect.xMin + halfWidth, rect.xMax - halfWidth);
        float y = Fit(center.y, rect.yMin + halfHeight, rect.yMax - halfHeight);
        state.PositionCorrection += new Vector3(x - center.x, y - center.y, 0f);
    }

    private static string Describe(RoomInstance room)
    {
        string Of(Tilemap map) => TryMapRect(map, out var r, out _) ? r.ToString("F2") : "없음";
        return " · 바닥 " + Of(room.groundTilemap) + " · 벽 " + Of(room.wallTilemap);
    }

    // 에디터 확인용: 범위 상태가 바뀔 때(방 이동·설정 변경)만 한 줄 남긴다.
    private static string traced;
    private static RoomInstance tracedRoom;
    private static Rect tracedRect;
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void TraceRoom(RoomInstance room, Rect rect)
    {
        if (room == tracedRoom && rect == tracedRect) return;
        Trace(room.name + " · 적용 " + rect.ToString("F2") + Describe(room));
        tracedRoom = room;
        tracedRect = rect;
    }
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void Trace(string state)
    {
        if (state == traced) return;
        traced = state;
        tracedRoom = null;
        Debug.Log("[Camera] 방 범위 · " + state);
    }

    // 범위가 화면보다 좁으면 가운데 고정.
    private static float Fit(float value, float min, float max) => min > max ? (min + max) * .5f : Mathf.Clamp(value, min, max);
}
