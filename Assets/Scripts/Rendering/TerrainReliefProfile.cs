using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(menuName = "Rendering/Terrain Relief")]
public sealed class TerrainReliefProfile : ScriptableObject
{
    [Tooltip("앞면이 반복되는 바위 타일")] public TileBase cliffFace;
    [Tooltip("바위와 잔디가 만나는 반투명 밑단 타일")] public TileBase cliffFoot;
    [Tooltip("cliffFoot와 같은 높이의 밑단을 가진 변형 타일(색·모서리 변형). 같은 footInset을 쓴다.")]
    public TileBase[] footVariants = System.Array.Empty<TileBase>();
    [Range(0, 1)] public float footInset = .6875f;
    [Range(.25f, 4)] public float wallHeight = 1f;

    // A foot covers only the top of its cell; the art below footInset shows floor.
    public bool IsFoot(TileBase tile)
    {
        if (tile == null) return false;
        if (tile == cliffFoot) return true;
        if (footVariants == null) return false;
        foreach (var variant in footVariants)
            if (variant == tile) return true;
        return false;
    }
}
