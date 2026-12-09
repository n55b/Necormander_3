using System;
using UnityEditor;
using UnityEngine;

// Prop sheets were painted with a fixed drop shadow (alpha 77) under every object. GroundShadowField now projects a
// lit shadow from each silhouette, so the painted one showed as a second shadow pointing the other way.
// The source PNG is untouched: delete this file and reimport the sheet to bring the painted shadows back.
internal sealed class PaintedShadowStripper : AssetPostprocessor
{
    private static readonly string[] Sheets = { "Assets/Resources/Sprites/Tile/Field_Object.png" };

    // Bump when the rule changes so Unity reimports the sheets.
    public override uint GetVersion() => 1;

    private void OnPostprocessTexture(Texture2D texture)
    {
        if (Array.IndexOf(Sheets, assetPath) < 0) return;
        var pixels = texture.GetPixels32();
        int cleared = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            // Pixel art has no partial coverage; anything translucent here is painted shadow.
            if (pixels[i].a == 0 || pixels[i].a >= 128) continue;
            pixels[i] = default;
            cleared++;
        }
        if (cleared == 0) return;
        texture.SetPixels32(pixels);
        texture.Apply(texture.mipmapCount > 1);
    }
}
