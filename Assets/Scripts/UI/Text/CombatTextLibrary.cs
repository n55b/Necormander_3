using System;
using UnityEngine;

[CreateAssetMenu(menuName = "UI/Combat text library")]
public sealed class CombatTextLibrary : ScriptableObject
{
    public enum Mark { None, Star, TwinSlash, Nova, Guard }
    [Serializable]
    public sealed class Style
    {
        public string id, glyphMotion;
        public Mark mark;
        [Min(8)] public int fontPixels = 10;
        [Min(.1f)] public float lifetime = 1;
        [Range(.1f, .9f)] public float fadeFrom = .68f;
        [Min(0)] public int risePixels = 18, spreadPixels = 8;
        [Range(0, 24)] public int shards = 8;
        [Range(4, 120)] public int burstRadius = 24;
        [Range(0, 32)] public int edgeRays;
        [Range(0, 4)] public int priority;
        public Vector2Int swatch;

        /// <summary>t(0~1)에서 화면 픽셀 오프셋. fall 이면 risePixels × fallScale 만큼 점점 빨라지며 아래로 떨어진다.</summary>
        public Vector2 Offset(float t, int lane, bool animate, bool fall = false, float fallScale = 1.5f)
        {
            float side = (lane & 1) == 0 ? -1 : 1;
            float fan = (lane % 6 / 2 + 1) / 3f;
            float lift = 1 - Mathf.Pow(1 - t, 3);
            float y = !animate ? 0
                : fall ? -risePixels * fallScale * t * (.4f + .6f * t)
                : risePixels * (lift + .17f * Mathf.Sin(t * Mathf.PI * 2) * (1 - t));
            return new Vector2(side * fan * (9 + (animate ? spreadPixels * lift : 0)), y);
        }
    }

    [Tooltip("켜면 피해 숫자가 맞은 대상의 몸 중심에서 나와 아래로 떨어집니다(머리 위 상태이상 아이콘·HUD를 가리지 않게, 26/12/04). 끄면 예전처럼 머리 위에서 떠오릅니다.")]
    public bool fallFromCenter = true;
    [Min(0), Tooltip("떨어질 때 움직이는 거리 = 각 스타일의 '떠오르는 픽셀' × 이 값입니다.")]
    public float fallScale = 1.5f;

    public Style[] styles;
    public Style Find(string id)
    {
        if (styles != null)
            foreach (var style in styles)
                if (style != null && style.id == id) return style;
        return null;
    }
}
