#include "ShaderApiReflectionSupport.hlsl"

#ifndef PIXELARTUTILITY_INCLUDED
#define PIXELARTUTILITY_INCLUDED

// Brief:  UI Toolkit port of PixelArtShader's sampling (see PixelArtShader.shader for more detail)
// Note:
//  - Expects a bilinear texture:  snaps to texel centres, blending across the one-screen-pixel band at each texel edge
//  - Texel grid matches the UV ~ since texture size is the bound texture's (incl.'s UITK dynamic atlas page) 
///<funchints>
/// <sg:ProviderKey>PixelArtUV</sg:ProviderKey>
/// <sg:DisplayName>Pixel Art UV</sg:DisplayName>
/// <sg:SearchCategory>LDM/PixelArt/PixelArtUV</sg:SearchCategory>
///</funchints>
UNITY_EXPORT_REFLECTION void PixelArtUV(float2 uv, float textureWidth, float textureHeight,
    out float2 pixelArtUV, out float mipLevel)
{
    float2 textureSize = max(float2(textureWidth, textureHeight), 1.0);

    float2 boxSize = clamp(fwidth(uv) * textureSize, 1e-5, 1); // Box filter in texel units
    float2 texel = uv * textureSize - 0.5 * boxSize;
    float2 texelOffset = smoothstep(1 - boxSize, 1, frac(texel));
    pixelArtUV = (floor(texel) + 0.5 + texelOffset) / textureSize;

    // Mip from the unsnapped UV ~ the snapped UV's derivatives jump at texel edges (PixelArtShader's SAMPLE_TEXTURE2D_GRAD)
    float2 texelsPerPixelX = ddx(uv) * textureSize;
    float2 texelsPerPixelY = ddy(uv) * textureSize;
    mipLevel = max(0.5 * log2(max(dot(texelsPerPixelX, texelsPerPixelX), dot(texelsPerPixelY, texelsPerPixelY))), 0.0);
}

#endif
