using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Placed beside the world lights so streamed rooms register and release their own lights.
[RequireComponent(typeof(Light2D)), DisallowMultipleComponent]
public sealed class GroundShadowLight : MonoBehaviour
{
    internal static readonly List<Light2D> Active = new();
    internal static readonly List<GroundShadowLight> Globals = new();
    // Same order as Active, so the field can read each lamp's floor point without a lookup.
    internal static readonly List<GroundShadowLight> Owners = new();

    [Tooltip("그림자 방향을 계산할 바닥 위치. 비워 두면 부모 YSortableObject의 접지점(횃불 받침 등)을, 없으면 빛 위치를 사용합니다.")]
    [SerializeField] private Transform floorAnchor;
    private YSortableObject host;
    private Light2D lamp;
    private Color original;
    private float originalIntensity;
    internal void Tint(Color tint, float intensity = 1f)
    {
        var result = original * tint;
        if (lamp.color != result) lamp.color = result;
        float desired = originalIntensity * Mathf.Max(0,intensity);
        if (Mathf.Abs(lamp.intensity - desired) > .001f) lamp.intensity = desired;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLights() { Active.Clear(); Globals.Clear(); Owners.Clear(); }

    // A flame sits above its stand; shadows on the floor radiate from the stand, not from the flame's screen position.
    internal Vector2 FloorPosition => floorAnchor != null ? floorAnchor.position
        : host != null ? host.ShadowGroundPosition : transform.position;

    private void OnEnable()
    {
        lamp = GetComponent<Light2D>();
        original = lamp.color;
        originalIntensity = lamp.intensity;
        host = transform.parent != null ? transform.parent.GetComponentInParent<YSortableObject>() : null;
        Active.Add(lamp);
        Owners.Add(this);
        if (lamp.lightType == Light2D.LightType.Global) Globals.Add(this);
    }

    private void OnDisable()
    {
        int index = Active.IndexOf(lamp);
        if (index >= 0) { Active.RemoveAt(index); Owners.RemoveAt(index); }
        Globals.Remove(this);
        if (lamp != null) Tint(Color.white);
    }
}
