// Level workshop: scales the room drawn at its own resolution onto the screen-sized map frame.
// Zoomed out, mipmaps average the texels under each screen pixel; zoomed in, texels stay sharp squares and
// only their edges blend across one screen pixel (sharp bilinear), so a view moved by part of a texel stays even.
// _View maps the frame's uv into the source: source uv = uv * _View.xy + _View.zw.
Shader "Hidden/Workshop/SmoothMap"
{
    Properties { _MainTex ("Room", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _View;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv * _View.xy + _View.zw;
                float2 texel = uv * _MainTex_TexelSize.zw;
                float2 span = fwidth(texel);
                if (max(span.x, span.y) < 1.0)
                {
                    float2 seam = floor(texel + 0.5);
                    texel = seam + clamp((texel - seam) / max(span, 1e-5), -0.5, 0.5);
                    return tex2Dlod(_MainTex, float4(texel * _MainTex_TexelSize.xy, 0, 0));
                }
                return tex2Dgrad(_MainTex, uv, ddx(uv), ddy(uv));
            }
            ENDCG
        }
        // Pass 1: the overlay frame (grid, frames, cursor) laid over the room. Sprites drawn on a cleared
        // transparent target leave colour already multiplied by coverage, so it blends as premultiplied.
        Pass
        {
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
}
