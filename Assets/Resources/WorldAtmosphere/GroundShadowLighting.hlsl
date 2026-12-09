#ifndef NECROMANCER_GROUND_SHADOW_LIGHTING
#define NECROMANCER_GROUND_SHADOW_LIGHTING
#include "CloudLight.hlsl"
float4 _GroundKey; // XY projected distance per unit of height, Z artist strength, W ambient brightness.
float _GroundSunWeight;
int _GroundLightCount;
float4 _GroundLights[8]; // XY origin, Z inverse radius, W luminance.
float4 _GroundCones[8]; // XY forward, Z outer cosine, W inverse feather width.
float4 _GroundLightFloors[8]; // XY point on the floor below the light (torch foot, not the flame).

float3 GroundShadowLighting(float2 contact)
{
    float sun = _GroundSunWeight * (1-.65*GroundCloud(contact));
    float sunLength = length(_GroundKey.xy);
    float2 sunHeading = sunLength > .0001 ? _GroundKey.xy / sunLength : float2(0,-1);
    // Headings and lengths are blended separately, so a lamp facing the sun never cancels it into a sliver.
    float2 lampHeading = 0;
    float lampReach = 0, lampWeight = 0, total = sun;
    for (int n = 0; n < _GroundLightCount; ++n)
    {
        // Brightness follows the visible glow around the flame.
        float2 delta = contact - _GroundLights[n].xy;
        float d2 = dot(delta, delta);
        float2 away = delta * rsqrt(max(.0001, d2));
        float reach = saturate(1 - sqrt(d2) * _GroundLights[n].z);
        float4 cone = _GroundCones[n];
        float angular = cone.w == 0 ? 1 : saturate((dot(away, cone.xy) - cone.z) * cone.w);
        float weight = reach * reach * angular * _GroundLights[n].w * 5;
        total += weight;
        // Direction is measured on the floor from the light's own foot.
        float2 floorDelta = contact - _GroundLightFloors[n].xy;
        float floorDistance = length(floorDelta);
        // A lamp standing on the caster's own contact (a torch and its pole) casts nothing from it.
        float cast = weight * saturate(floorDistance * 4);
        lampHeading += floorDelta / max(.0001, floorDistance) * cast;
        lampReach += lerp(.30, .95, 1 - reach) * cast;
        lampWeight += cast;
    }
    // In daylight a torch bends the sun's shadow by at most ~30 degrees but never turns it round; otherwise objects
    // beside a torch threw shadows opposite to their neighbours (or behind themselves, out of sight).
    // With no sun (night, interiors) the lamps own the direction.
    float limit = .6 * sun + 4 * (1 - saturate(sun * 4));
    float lampLength = length(lampHeading);
    float share = lampLength > limit ? limit / lampLength : 1;
    float2 heading = sunHeading * sun + lampHeading * share;
    float headingLength = length(heading);
    float reachLength = (sunLength * sun + lampReach * share) / max(.0001, sun + lampWeight * share);
    float2 direction = (headingLength > .00001 ? heading / headingLength : sunHeading) * reachLength;
    // Casters are upright cut-outs, so a shadow with no downward part collapses into a horizontal line.
    // In daylight keep at least a 24 degree drop toward the viewer (the sun itself is at 32).
    direction.y = min(direction.y, -.45 * length(direction) * saturate(sun * 4));
    return float3(direction, _GroundKey.z * saturate(total) * saturate(.44 + .31 * _GroundKey.w + .15 * (total - 1)));
}
#endif
