Shader "Necromancer/Ground Sprite Projection"
{
    Properties { _MainTex("Sprite atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Blend DstColor OneMinusSrcAlpha, Zero One
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GroundShadowLighting.hlsl"
            TEXTURE2D(_MainTex);
            float4 _MainTex_TexelSize;
            #include "Assets/Shaders/PixelArt/CanopyWind.hlsl"
            TEXTURE2D(_FloorMask);
            float4x4 _FloorUV;
            float _HasFloorMask;
            struct A { float3 world:POSITION; float2 uv:TEXCOORD0; float4 floor:TEXCOORD1; float4 wind:TEXCOORD2; float4 edges:TEXCOORD3; };
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 shade:TEXCOORD1; float4 wind:TEXCOORD2; float4 edges:TEXCOORD3;
                float4 reach:TEXCOORD4; }; // xy where the shadow lands, zw the caster's contact on the floor
            // Open floor (1) or wall/outside (0) under a world point. Off the mask counts as the caster's own side.
            half Region(float2 world, half home)
            {
                float2 cell = mul(_FloorUV, float4(world,0,1)).xy;
                return all(cell >= 0) && all(cell < 1) ? step(.5, SAMPLE_TEXTURE2D_LOD(_FloorMask,sampler_PointClamp,cell,0).r) : home;
            }
            // A shadow stays in the region its caster stands on: it stops at the wall line instead of climbing over it
            // and carrying on across the other side.
            bool CrossesWall(float2 contact, float2 world)
            {
                half home = Region(contact, 1);
                float2 span = world - contact;
                int steps = (int)clamp(ceil(length(span) * 4), 1, 24); // floor cells are half a unit
                [loop] for (int n = 1; n <= steps; ++n)
                    if (Region(contact + span * (n / (float)steps), home) != home) return true;
                return false;
            }
            half Silhouette(float2 uv,float4 rect)
            {
                // Same cut as the ground-contact baker: translucent texels (painted drop shadows) are not silhouette.
                return all(uv>=rect.xy) && all(uv<rect.zw) ? step(.5,SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_PointClamp,uv,0).a) : 0;
            }
            V Vert(A a)
            {
                V o;
                float3 light = GroundShadowLighting(a.floor.xy);
                bool contact = a.floor.z < 0;
                // Keep the projection affine through transparent padding below the sole.
                float height = a.world.y - a.floor.y;
                float2 projected = contact ? a.world.xy : float2(a.world.x, a.floor.y) + light.xy * height;
                // The contact lobe sits under the foot but leans to the shadow side; centred, it darkened the lit
                // side too and read as a second shadow next to the cast one (wind.xy carries the lobe half-size).
                float lightLength = length(light.xy);
                if (contact && lightLength > .0001)
                    projected += light.xy / lightLength * a.wind.xy * .5 * saturate(lightLength / .3);
                // floor.z > 0 seats a grounded silhouette under its own sole; the sprite drawn above hides the overlap.
                if (!contact) projected.y += a.floor.z;
                o.pos = TransformWorldToHClip(float3(projected, a.world.z));
                o.reach = float4(projected, a.floor.xy);
                o.uv = a.uv;
                float penumbra = smoothstep(.10,1.9,height);
                o.shade = half3(light.z * a.floor.w * (contact ? 1 : lerp(1,.66,penumbra)), contact,penumbra);
                o.wind = a.wind;
                o.edges = a.edges;
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                if (_HasFloorMask > .5 && i.shade.y < .5 && CrossesWall(i.reach.zw, i.reach.xy)) discard;
                float2 uv = i.uv;
                half coverage;
                if (i.shade.y > .5)
                {
                    float2 p = uv * 2 - 1;
                    float r = dot(p,p);
                    clip(1 - r);
                    coverage = 1-smoothstep(.09,1,r);
                }
                else
                {
                    if (i.wind.w > 0)
                    {
                        float h = saturate((uv.y - i.wind.x) * i.wind.y);
                        uv.x -= CanopyOffsetPixels(h,i.wind.z) * i.wind.w;
                    }
                    coverage = Silhouette(uv,i.edges);
                    if (i.shade.z > .03)
                    {
                        float2 step = _MainTex_TexelSize.xy*(1+i.shade.z);
                        half neighbours = (Silhouette(uv+float2(step.x,0),i.edges)+Silhouette(uv-float2(step.x,0),i.edges)+
                            Silhouette(uv+float2(0,step.y),i.edges)+Silhouette(uv-float2(0,step.y),i.edges))*.25;
                        coverage = lerp(coverage,neighbours,.76*i.shade.z);
                    }
                    clip(coverage - .02);
                }
                half opacity = coverage * i.shade.x;
                return half4(IndirectShadowColor()*opacity,opacity);
            }
            ENDHLSL
        }
    }
}
