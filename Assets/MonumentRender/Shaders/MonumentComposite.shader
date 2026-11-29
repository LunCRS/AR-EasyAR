Shader "Hidden/MonumentRender/Composite"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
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
            float4 _Top, _Bottom, _VignetteColor;
            float _Overlay, _Saturation, _Exposure, _Vignette, _Softness;
            float4 frag(v2f_img i) : SV_Target
            {
                float4 src = tex2D(_MainTex,i.uv);
                float3 color = src.rgb * exp2(_Exposure);
                float luminance = dot(color,float3(0.2126,0.7152,0.0722));
                color = lerp(luminance.xxx,color,_Saturation);
                color = lerp(color,lerp(_Bottom.rgb,_Top.rgb,i.uv.y),_Overlay);
                // Normalized elliptical vignette: consistent at portrait and landscape ratios.
                float radius = length((i.uv-0.5)*1.41421356);
                float vignette = smoothstep(1.0-max(_Softness,0.001),1.0,radius);
                color = lerp(color,_VignetteColor.rgb,vignette*_Vignette);
                return float4(max(color,0),src.a);
            }
            ENDCG
        }
    }
    FallBack Off
}
