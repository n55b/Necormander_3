using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent, RequireComponent(typeof(Camera)), DefaultExecutionOrder(8500)]
public sealed class GroundShadowField : MonoBehaviour
{
    private const int MaxLights = 8;
    [Tooltip("지면에 붙은 오브젝트의 그림자를 밑동 쪽으로 끌어올리는 픽셀 수. 밑동과 그림자 사이 틈(선)을 덮습니다.")]
    [SerializeField, Range(0, 4)] private float contactSeatPixels = 1.5f;
    private readonly Vector4[] lights = new Vector4[MaxLights], cones = new Vector4[MaxLights], lampColors = new Vector4[MaxLights],
        floors = new Vector4[MaxLights];
    private readonly float[] priorities = new float[MaxLights];
    private readonly Dictionary<Sprite, Pose> poses = new();
    private readonly Dictionary<Texture, Batch> batches = new();
    private Camera worldCamera;
    private WorldAtmosphere atmosphere;
    private Shader shader;
    // 그림 밑단 접점(ShadowGroundPosition)과 정렬 기준점(GroundPosition)의 최대 거리(월드 단위). GroundShadowRenderCheck가 실제 씬에서 이 값을 넘지 않는지 본다.
    internal const float ContactReach = 6.5f;   // 2026-12-09 관측 최대 3.17(마을 Tent_Center)의 약 2배
    private Rect visible, reach;
    private Bounds batchBounds;

    private sealed class Pose
    {
        internal Vector2[] points, uv;
        internal ushort[] triangles;
        internal Vector4 rect;
        internal Vector2[] footprint;
        internal float[] columns;

        // Strip edges at every hull corner plus a few texels apart, so the floor is exact between neighbours.
        internal float[] Columns(Sprite sprite)
        {
            if (columns != null) return columns;
            float texel = 1 / sprite.pixelsPerUnit, left = -sprite.pivot.x * texel, right = left + sprite.rect.width * texel;
            var edges = new List<float> { left, right };
            for (float x = left + 4 * texel; x < right; x += 4 * texel) edges.Add(x);
            foreach (var corner in footprint) if (corner.x > left && corner.x < right) edges.Add(corner.x);
            edges.Sort();
            var unique = new List<float>();
            foreach (float x in edges) if (unique.Count == 0 || x - unique[unique.Count - 1] > texel * .25f) unique.Add(x);
            return columns = unique.ToArray();
        }

        // Sprite-local floor height under x, following the baked base outline.
        internal float FloorAt(float x)
        {
            var hull = footprint;
            if (x <= hull[0].x) return hull[0].y;
            for (int i = 1; i < hull.Length; ++i)
                if (x <= hull[i].x) return Mathf.Lerp(hull[i-1].y, hull[i].y, (x - hull[i-1].x) / Mathf.Max(.0001f, hull[i].x - hull[i-1].x));
            return hull[hull.Length-1].y;
        }
    }

    private sealed class Batch
    {
        internal Mesh mesh;
        internal MeshRenderer renderer;
        internal Material material;
        internal readonly List<Vector3> points = new();
        internal readonly List<Vector2> uv = new();
        internal readonly List<Vector4> floor = new(), wind = new(), edges = new();
        internal readonly List<int> indices = new();

        internal void Vertex(Vector3 point, Vector2 texcoord, Vector4 contact, Vector4 gust, Vector4 limits)
        {
            points.Add(point); uv.Add(texcoord); floor.Add(contact); wind.Add(gust); edges.Add(limits);
        }

        internal void Flush(Bounds bounds)
        {
            renderer.enabled = indices.Count != 0;
            if (!renderer.enabled) return;
            mesh.Clear();
            mesh.SetVertices(points); mesh.SetUVs(0, uv); mesh.SetUVs(1, floor);
            mesh.SetUVs(2, wind); mesh.SetUVs(3, edges);
            mesh.SetTriangles(indices, 0, false); mesh.bounds = bounds;
            points.Clear(); uv.Clear(); floor.Clear(); wind.Clear(); edges.Clear(); indices.Clear();
        }
    }

    private void Awake()
    {
        worldCamera = GetComponent<Camera>();
        atmosphere = GetComponent<WorldAtmosphere>();
        WallContactShadows.BindScene(PixelArtUpscaleRig.SceneGround);
        shader = Resources.Load<Shader>("WorldAtmosphere/GroundProjection");
    }

    private void LateUpdate()
    {
        if (UnityNote.SceneLoader.FloorIsCovered) return;
        var settings = CameraSettingsSO.Instance;
        if (shader == null || settings == null) return;
        Vector2 center = worldCamera.transform.position;
        float halfHeight = worldCamera.orthographicSize;
        Vector2 halfSize = new Vector2(halfHeight * worldCamera.aspect, halfHeight);
        // Include sources whose projected tips can enter before their feet.
        visible = new Rect(center - halfSize - Vector2.one * 4, 2 * halfSize + Vector2.one * 8);
        batchBounds = new Bounds((Vector3)center, new Vector3(visible.width + 12, visible.height + 12, 20));
        reach = new Rect(visible.position - Vector2.one * ContactReach, visible.size + Vector2.one * (2 * ContactReach));
        BindLights(center, settings);
        if ((LightingPreview.Current?.shadows ?? settings.groundShadowStrength) > 0)
        {
            var actors = WorldDepthOrder.Entries;
            for (int i = 0; i < actors.Count; ++i)
            {
                var actor = actors[i];
                if (!actor.CastsGroundShadow || actor.Renderer == null) continue;
                // Baked contacts lie inside the art, absent contacts fall back to the sorting pivot. Contacts stay within
                // ContactReach of the pivot (GroundShadowRenderCheck), so actors beyond it skip the Renderer.bounds read.
                if (!actor.HasManualShadowContact && !visible.Contains(actor.SampledGround))
                {
                    if (!reach.Contains(actor.SampledGround)) continue;
                    var bounds = actor.Renderer.bounds;
                    if (bounds.max.x < visible.xMin || bounds.min.x > visible.xMax ||
                        bounds.max.y < visible.yMin || bounds.min.y > visible.yMax) continue;
                }
                Append(actor.Renderer, actor.ShadowGroundPosition, false, actor.Canopy, false, actor.ShadowFollowsFootprint);
            }
            var pieces = AirborneShadow.Active;
            for (int i = 0; i < pieces.Count; ++i)
            {
                var part = pieces[i];
                Append(part.Picture, part.Floor, part.IsHand, null, true);
            }
        }
        // Shadows read the floor/wall mask so they stop at wall lines.
        var floor = atmosphere != null ? atmosphere.Floor : null;
        foreach (var batch in batches.Values)
        {
            if (floor != null && floor.Texture != null) floor.Bind(batch.material);
            else batch.material.SetFloat("_HasFloorMask", 0);
            batch.Flush(batchBounds);
        }
    }

    private void BindLights(Vector2 center, CameraSettingsSO settings)
    {
        int count = 0;
        float ambient = 1;
        var active = GroundShadowLight.Active;
        var owners = GroundShadowLight.Owners;
        for (int i = 0; i < active.Count; ++i)
        {
            var lamp = active[i];
            if (!lamp.isActiveAndEnabled) continue;
            float luminance = lamp.intensity * lamp.color.grayscale;
            if (lamp.lightType == Light2D.LightType.Global)
            {
                ambient = luminance;
                continue;
            }
            if (luminance <= 0) continue;
            float radius = lamp.pointLightOuterRadius;
            Vector2 position = lamp.transform.position;
            var nearest = new Vector2(Mathf.Clamp(position.x, visible.xMin, visible.xMax),
                Mathf.Clamp(position.y, visible.yMin, visible.yMax));
            if (radius <= 0 || (position - nearest).sqrMagnitude > radius * radius) continue;
            float priority = luminance / (1 + (position - center).sqrMagnitude / (radius * radius));
            int slot = count;
            while (slot > 0 && priority > priorities[slot - 1]) --slot;
            if (slot >= MaxLights) continue;
            for (int j = Mathf.Min(count, MaxLights - 1); j > slot; --j)
            {
                lights[j] = lights[j-1]; cones[j] = cones[j-1]; lampColors[j] = lampColors[j-1]; priorities[j] = priorities[j-1];
                floors[j] = floors[j-1];
            }
            count = Mathf.Min(count + 1, MaxLights);
            priorities[slot] = priority;
            lights[slot] = new Vector4(position.x, position.y, 1/radius, luminance);
            lampColors[slot] = lamp.color.linear;
            floors[slot] = i < owners.Count ? (Vector4)owners[i].FloorPosition : (Vector4)position;
            float outer = Mathf.Cos(Mathf.Deg2Rad * .5f * lamp.pointLightOuterAngle);
            float inner = Mathf.Cos(Mathf.Deg2Rad * .5f * lamp.pointLightInnerAngle);
            var forward = lamp.transform.up;
            cones[slot] = new Vector4(forward.x, forward.y, outer,
                lamp.pointLightOuterAngle >= 359.99f ? 0 : 1 / Mathf.Max(.001f, inner - outer));
        }
        var preview = LightingPreview.Current;
        float angle = (preview != null ? preview.azimuth + 180 : settings.groundShadowAngle) * Mathf.Deg2Rad;
        float length = preview != null ? 1f / Mathf.Tan(preview.elevation * Mathf.Deg2Rad) : settings.groundShadowLength;
        Shader.SetGlobalFloat("_GroundSunWeight",preview?.intensity ?? settings.sunIntensity);
        Shader.SetGlobalVector("_GroundKey", new Vector4(Mathf.Cos(angle) * length, Mathf.Sin(angle) * length,
            preview?.shadows ?? settings.groundShadowStrength, ambient));
        Shader.SetGlobalInt("_GroundLightCount", count);
        Shader.SetGlobalVectorArray("_GroundLights", lights);
        Shader.SetGlobalVectorArray("_GroundCones", cones);
        Shader.SetGlobalVectorArray("_GroundLampColors", lampColors);
        Shader.SetGlobalVectorArray("_GroundLightFloors", floors);
    }

    private void Append(SpriteRenderer picture, Vector2 ground, bool hand, TreeCanopyWind canopy, bool airborne = false, bool footprint = false)
    {
        if (picture == null || !picture.enabled || picture.forceRenderingOff || !picture.gameObject.activeInHierarchy ||
            !visible.Contains(ground) || picture.sprite == null || picture.color.a <= .01f) return;
        var sprite = picture.sprite;
        if (!poses.TryGetValue(sprite, out var pose))
        {
            pose = new Pose { points = sprite.vertices, uv = sprite.uv, triangles = sprite.triangles,
                rect = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite), footprint = SpriteGroundContacts.Footprint(sprite) };
            poses.Add(sprite, pose);
        }
        var bounds = picture.bounds;
        if (hand)
        {
            // Part of the vertical hand motion is reach along the floor; the rest is lift.
            ground.x = bounds.center.x;
            ground.y += (bounds.center.y - ground.y - .65f) * .46f;
        }
        float clearance = airborne ? Mathf.Max(0, bounds.center.y - ground.y) : 0;
        float opacity = picture.color.a / (1 + clearance * .42f);
        // Grounded casters tuck the cast silhouette under the sole so sub-pixel camera motion never opens a lit seam.
        float seat = airborne ? 0 : contactSeatPixels * PixelViewport.WorldUnitsPerPixel;
        var floor = new Vector4(ground.x, ground.y, seat, opacity);
        var gust = Vector4.zero;
        if (canopy != null) gust = new Vector4(pose.rect.y, 1 / Mathf.Max(.0001f, pose.rect.w - pose.rect.y),
            canopy.Phase, 1f / sprite.texture.width);
        var batch = GetBatch(sprite.texture);
        int start = batch.points.Count;
        var matrix = picture.localToWorldMatrix;
        // A sloped base (a tent seen at an angle) rests on its outline, not on one level line through its lowest peg;
        // otherwise the far side of the base counts as height and its shadow slides away from the cloth.
        if (footprint && !airborne && !picture.flipY && pose.footprint != null)
            AppendFootprint(batch, picture, pose, matrix, ground, floor, gust);
        else
        {
            for (int i = 0; i < pose.points.Length; ++i)
            {
                Vector2 p = pose.points[i];
                if (picture.flipX) p.x = -p.x;
                if (picture.flipY) p.y = -p.y;
                batch.Vertex(matrix.MultiplyPoint3x4(p), pose.uv[i], floor, gust, pose.rect);
            }
            for (int i = 0; i < pose.triangles.Length; ++i) batch.indices.Add(start + pose.triangles[i]);
        }

        // The dense contact lobe remains visible when a side light makes the cast silhouette edge-on.
        float width = Mathf.Clamp(bounds.extents.x * (hand ? .64f : .36f), .075f, .56f);
        width /= 1 + clearance * .32f;
        floor.z = -1;
        floor.w = opacity * (airborne ? .45f : .83f);
        AppendContact(batch, ground, width, floor);
    }

    // Vertical strips over the sprite rectangle. Each strip edge carries the floor under it, so the floor varies only with x
    // and stays exact; the coarse tight mesh would interpolate it across hull corners and smear the base into streaks.
    private static void AppendFootprint(Batch batch, SpriteRenderer picture, Pose pose, Matrix4x4 matrix, Vector2 ground,
        Vector4 floor, Vector4 gust)
    {
        var sprite = picture.sprite;
        float texel = 1 / sprite.pixelsPerUnit;
        float left = -sprite.pivot.x * texel, width = sprite.rect.width * texel;
        float bottom = -sprite.pivot.y * texel, top = bottom + sprite.rect.height * texel;
        float groundLocal = matrix.inverse.MultiplyPoint3x4(ground).y;
        var columns = pose.Columns(sprite);
        int start = batch.points.Count;
        for (int c = 0; c < columns.Length; ++c)
        {
            float x = columns[c];
            float u = Mathf.Lerp(pose.rect.x, pose.rect.z, (x - left) / width);
            float side = picture.flipX ? -x : x;
            var contact = floor;
            contact.y = matrix.MultiplyPoint3x4(new Vector2(side, Mathf.Max(groundLocal, pose.FloorAt(x)))).y;
            batch.Vertex(matrix.MultiplyPoint3x4(new Vector2(side, bottom)), new Vector2(u, pose.rect.y), contact, gust, pose.rect);
            batch.Vertex(matrix.MultiplyPoint3x4(new Vector2(side, top)), new Vector2(u, pose.rect.w), contact, gust, pose.rect);
            if (c == 0) continue;
            int a = start + 2 * (c - 1);
            batch.indices.Add(a); batch.indices.Add(a + 1); batch.indices.Add(a + 3);
            batch.indices.Add(a); batch.indices.Add(a + 3); batch.indices.Add(a + 2);
        }
    }

    private static void AppendContact(Batch batch, Vector2 ground, float width, Vector4 floor)
    {
        int i = batch.points.Count;
        Vector2 size = new Vector2(width, Mathf.Max(.038f, width * .37f));
        // The projection shader leans the lobe toward the cast shadow by part of this half-width.
        var lean = new Vector4(size.x, size.y, 0, 0);
        batch.Vertex(ground - size, Vector2.zero, floor, lean, default);
        batch.Vertex(ground + new Vector2(-size.x,size.y), Vector2.up, floor, lean, default);
        batch.Vertex(ground + size, Vector2.one, floor, lean, default);
        batch.Vertex(ground + new Vector2(size.x,-size.y), Vector2.right, floor, lean, default);
        batch.indices.Add(i); batch.indices.Add(i+1); batch.indices.Add(i+2);
        batch.indices.Add(i); batch.indices.Add(i+2); batch.indices.Add(i+3);
    }

    private Batch GetBatch(Texture atlas)
    {
        if (batches.TryGetValue(atlas, out var batch)) return batch;
        var surface = new GameObject("Ground shadows - " + atlas.name, typeof(MeshFilter), typeof(MeshRenderer));
        SceneManager.MoveGameObjectToScene(surface, gameObject.scene);
        batch = new Batch { renderer = surface.GetComponent<MeshRenderer>(), mesh = new Mesh { name = "Ground shadows" },
            material = new Material(shader) { mainTexture = atlas } };
        batch.mesh.indexFormat = IndexFormat.UInt32;
        batch.mesh.MarkDynamic();
        surface.GetComponent<MeshFilter>().sharedMesh = batch.mesh;
        batch.renderer.sharedMaterial = batch.material;
        batch.renderer.sortingLayerName = "Shadow";
        batch.renderer.sortingOrder = 2;
        batch.renderer.shadowCastingMode = ShadowCastingMode.Off;
        batch.renderer.receiveShadows = false;
        batches.Add(atlas, batch);
        return batch;
    }

    private void OnDisable()
    {
        foreach (var batch in batches.Values)
            if (batch.renderer != null) batch.renderer.enabled = false;
    }

    private void OnDestroy()
    {
        foreach (var batch in batches.Values)
        {
            if (batch.renderer != null) Destroy(batch.renderer.gameObject);
            Destroy(batch.material);
            Destroy(batch.mesh);
        }
    }
}
