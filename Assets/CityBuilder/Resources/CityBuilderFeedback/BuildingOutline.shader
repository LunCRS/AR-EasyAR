Shader "CityBuilder/Feedback/BuildingOutline"
{
    Properties
    {
        _Color ("Color", Color) = (0,0.65,1,1)
        _Width ("Width in pixels", Range(1,10)) = 4
    }
    SubShader
    {
        Tags { "Queue"="Geometry+20" "RenderType"="Opaque" }
        Cull Front
        ZWrite Off
        ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 vertex : SV_POSITION; };
            fixed4 _Color;
            float _Width;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                float3 viewNormal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                float2 projected = mul((float2x2)UNITY_MATRIX_P, viewNormal.xy);
                float2 direction = projected / max(length(projected), 0.0001);
                o.vertex.xy += direction * (_Width * 2.0 / _ScreenParams.xy) * o.vertex.w;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return _Color; }
            ENDCG
        }
    }
}
