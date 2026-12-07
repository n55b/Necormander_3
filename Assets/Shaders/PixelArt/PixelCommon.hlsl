#ifndef NECRO_PIXEL_COMMON
#define NECRO_PIXEL_COMMON
// 월드 분위기·안개·HUD·입자 셰이더가 함께 쓰는 수식. 일반 float 연산만 써서 CG(UnityCG)와 HLSL(URP) 어디서든 포함된다.
// FloorTravelBackdrop은 상수가 다른 자기 잡음을 그대로 쓴다(합치면 층 전환 무늬가 바뀐다).

// 격자 칸 하나의 0~1 난수.
float Hash(float2 p)
{
    float3 q = frac(p.xyx * .1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// 칸 모서리 난수를 부드럽게 잇는 값 잡음.
float Noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
}

// ARTIST/PALETTE 16열×9행 견본 텍스처에서 (열, 행) 칸 가운데의 UV. 행 0이 맨 위다.
float2 PaletteUV(float col, float row)
{
    return float2((col + .5) / 16, 1 - (row + .5) / 9);
}
#endif
