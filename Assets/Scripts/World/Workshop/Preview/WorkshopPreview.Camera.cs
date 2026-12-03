#if UNITY_EDITOR || LEVEL_WORKSHOP
using System.Collections.Generic;
using UnityEngine;

// Camera bounds on the map (CameraRoomBounds): the room's own box or the default range it falls back to,
// and a screen-sized frame at its centre so the author sees how much of the range one screen covers.
internal sealed partial class WorkshopPreview
{
    internal static readonly Color32 CameraBoxColor = new(110, 190, 255, 240);
    internal static readonly Color32 CameraDefaultColor = new(110, 190, 255, 110);
    internal static readonly Color32 CameraScreenColor = new(255, 255, 255, 80);
    // Room-local rectangles. CameraBox: the box the room uses (null = it uses the default). CameraDefault: the default range.
    public Rect? CameraBox, CameraDefault;
    public bool CameraShown;
    private readonly List<Transform> cameraLines = new();

    // The default range for this drawing's tiles (camera settings basis + margins), room-local.
    public Rect? DefaultCameraRect()
    {
        var settings = CameraSettingsSO.Instance;
        if (settings == null || !CameraRoomBounds.TryDefaultRect(maps[0], maps[1], settings, true, out var world)) return null;
        Vector3 a = Local(world.min), b = Local(world.max);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    // One game screen (the 640×360 frame at the camera settings lens) in room-local units.
    public Vector2 CameraScreenLocal
    {
        get
        {
            float height = 2f * (CameraSettingsSO.Instance != null ? CameraSettingsSO.Instance.orthographicSize : 5.625f);
            float width = height * PixelViewport.Width / PixelViewport.Height;
            float scale = Mathf.Max(.0001f, Mathf.Abs(art.lossyScale.x));
            return new Vector2(width / scale, height / scale);
        }
    }

    // Called with the other outlines on every zoom and pan (PositionGuide).
    private void PositionCamera(float pixel)
    {
        int used = 0;
        if (CameraShown)
        {
            var active = CameraBox ?? CameraDefault;
            if (CameraBox.HasValue && CameraDefault.HasValue) Frame(CameraDefault.Value, CameraDefaultColor, 1, 14970);
            if (active.HasValue)
            {
                var screen = CameraScreenLocal;
                Frame(new Rect(active.Value.center - screen * .5f, screen), CameraScreenColor, 1, 14975);
                Frame(active.Value, CameraBox.HasValue ? CameraBoxColor : CameraDefaultColor, 2, 14988);
                if (CameraBox.HasValue)
                {
                    var r = active.Value;
                    foreach (var corner in new[] { r.min, r.max, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMin) })
                        Block(World(corner), pixel * 5, pixel * 5, CameraBoxColor, 14989);
                }
            }
        }
        for (int i = used; i < cameraLines.Count; i++) cameraLines[i].gameObject.SetActive(false);

        // Lines drawn inside the rectangle, thick screen pixels wide.
        void Frame(Rect local, Color32 color, int thick, int order)
        {
            Vector3 a = World(local.min), b = World(local.max);
            float w = b.x - a.x, h = b.y - a.y, t = pixel * thick;
            Block(new Vector3((a.x + b.x) * .5f, a.y + t * .5f), w, t, color, order);
            Block(new Vector3((a.x + b.x) * .5f, b.y - t * .5f), w, t, color, order);
            Block(new Vector3(a.x + t * .5f, (a.y + b.y) * .5f), t, h, color, order);
            Block(new Vector3(b.x - t * .5f, (a.y + b.y) * .5f), t, h, color, order);
        }
        void Block(Vector3 center, float width, float height, Color32 color, int order)
        {
            if (used == cameraLines.Count)
            {
                var node = AddMarker(stage.transform, Color.white, 1);
                node.name = "Camera bounds";
                cameraLines.Add(node);
            }
            var line = cameraLines[used++];
            line.gameObject.SetActive(true);
            line.position = center;
            line.localScale = new Vector3(Mathf.Abs(width), Mathf.Abs(height), 1);
            var r = line.GetComponent<SpriteRenderer>();
            r.color = color; r.sortingOrder = order;
        }
    }
}
#endif
