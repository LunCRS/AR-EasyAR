Shader "MonumentRender/Slime"
{
    Properties
    {
        _Color ("Body Color", Color) = (0.55,0.83,0.76,1)
        _Shade ("Shadow Tint", Color) = (0.5,0.62,0.78,1)
        _Amplitude ("Wriggle Amount", Range(0,0.15)) = 0.035
        _Speed ("Wriggle Speed", Range(0,5)) = 1.2
        _Frequency ("Wriggle Frequency", Range(0.1,12)) = 4
        _Phase ("Animation Phase", Float) = 0
        _Gradient ("Soft Gradient", Range(0,1)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Slime vertex:vert addshadow fullforwardshadows
        #pragma target 3.0
        #include "UnityCG.cginc"
        fixed4 _Color, _Shade;
        float _Amplitude, _Speed, _Frequency, _Phase, _Gradient;
        struct Input { float3 localPosition; };
        float3 Deform(float3 p)
        {
            float t = _Time.y * _Speed + _Phase;
            float wave = sin(p.y*_Frequency+t*1.7)*cos(p.x*_Frequency-t)*sin(p.z*_Frequency+t*1.3);
            float pulse = sin(t)*_Amplitude;
            p *= float3(1+pulse,1-pulse*1.5,1+pulse);
            p += normalize(p+float3(0,0.00001,0))*wave*_Amplitude;
            return p;
        }
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            float3 p=v.vertex.xyz;
            float3 n=normalize(v.normal);
            float3 tangent=normalize(cross(n,abs(n.y)<0.99 ? float3(0,1,0):float3(1,0,0)));
            float3 bitangent=cross(n,tangent);
            float3 deformed=Deform(p);
            float3 dt=Deform(p+tangent*0.002)-deformed;
            float3 db=Deform(p+bitangent*0.002)-deformed;
            v.vertex.xyz=deformed;
            v.normal=normalize(cross(dt,db));
            o.localPosition=deformed;
        }
        half4 LightingSlime(SurfaceOutput s, half3 lightDir, half atten)
        {
            half facing=saturate(dot(s.Normal,normalize(half3(-0.4,0.8,0.5)))*0.5+0.5);
            half3 tint=lerp(_Shade.rgb,half3(1,1,1),facing);
            return half4(s.Albedo*tint*lerp(0.85h,1.0h,atten),1);
        }
        void surf(Input IN,inout SurfaceOutput o)
        {
            float ramp=saturate(IN.localPosition.y+0.5);
            o.Albedo=_Color.rgb*lerp(1-_Gradient,1,ramp);
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack Off
}
