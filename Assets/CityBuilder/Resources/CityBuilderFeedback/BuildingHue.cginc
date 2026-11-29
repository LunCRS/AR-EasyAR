// Hue alignment after the original MonumentRender shading. Keep the shaded
// display color's saturation/value, including face, height, AO and shadows.
float3 CityAlignMainHue(float3 color, float hue)
{
    #ifndef UNITY_COLORSPACE_GAMMA
        color = LinearToGammaSpace(max(color, 0));
    #endif
    float value = max(color.r, max(color.g, color.b));
    float minimum = min(color.r, min(color.g, color.b));
    float saturation = (value - minimum) / max(value, 0.00001);
    float3 hueColor = saturate(abs(frac(hue + float3(0, 2.0/3.0, 1.0/3.0)) * 6.0 - 3.0) - 1.0);
    color = value * lerp(float3(1,1,1), hueColor, saturation);
    #ifndef UNITY_COLORSPACE_GAMMA
        color = GammaToLinearSpace(color);
    #endif
    return color;
}
