// Project-owned derivative of MonumentRender/Surface. Only final hue is aligned.
Shader "CityBuilder/BuildingHueSurface"
{
    Properties
    {
        _Color ("Base Color", Color) = (1,0.85,0.75,1)
        _MainHue ("Selected main hue", Range(0,1)) = 0
        _Opacity ("Opacity", Range(0,1)) = 1
        [HideInInspector] _Transparent ("Transparent", Float) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth Write", Float) = 1
        _MainTex ("Base Texture (optional)", 2D) = "white" {}
        _TopTint ("Top Tint", Color) = (1,1,1,1)
        _SideXTint ("X Face Tint", Color) = (0.91,0.83,0.91,1)
        _SideZTint ("Z Face Tint", Color) = (0.66,0.72,0.84,1)
        _BottomTint ("Bottom Tint", Color) = (0.46,0.5,0.65,1)
        _FaceStrength ("Face Tint Strength", Range(0,1)) = 0.8
        _HeightTint ("Lower Height Tint", Color) = (0.65,0.72,0.83,1)
        _HeightBottom ("Height Bottom (World Y)", Float) = 0
        _HeightTop ("Height Top (World Y)", Float) = 7
        _HeightStrength ("Height Tint Strength", Range(0,1)) = 0.18
        _FaceGradientTint ("Face Gradient Tint", Color) = (0.8,0.85,0.95,1)
        _FaceGradientStrength ("Face Gradient Strength", Range(0,1)) = 0
        _FaceGradientAngle ("Face Gradient Angle (degrees)", Range(0,360)) = 90
        _AOMap ("AO (R, white = open)", 2D) = "white" {}
        [Enum(UV0,0,UV1,1)] _AOUV ("AO UV Channel", Float) = 0
        [Toggle] _VertexAO ("Use Vertex Color Alpha AO", Float) = 0
        _AOStrength ("AO Strength", Range(0,1)) = 0.7
        _OcclusionTint ("Occlusion Tint", Color) = (0.32,0.36,0.53,1)
        _ShadowStrength ("Realtime Shadow Strength", Range(0,1)) = 0.15
        _LightmapStrength ("Baked Lightmap Strength (optional)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex, _AOMap;
            float4 _MainTex_ST, _AOMap_ST;
            #include "BuildingHue.cginc"
            float _MainHue;
            fixed4 _Color, _TopTint, _SideXTint, _SideZTint, _BottomTint;
            fixed4 _HeightTint, _OcclusionTint;
            fixed4 _FaceGradientTint;
            float _FaceGradientStrength, _FaceGradientAngle;
            float _Opacity;
            float _FaceStrength, _HeightBottom, _HeightTop, _HeightStrength;
            float _AOUV, _VertexAO, _AOStrength, _ShadowStrength, _LightmapStrength;
            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 texcoord : TEXCOORD0;
                float2 texcoord1 : TEXCOORD1;
                fixed4 color : COLOR;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float2 aoUV : TEXCOORD3;
                float2 lightmapUV : TEXCOORD4;
                SHADOW_COORDS(5)
                UNITY_FOG_COORDS(6)
                fixed vertexAO : TEXCOORD7;
            };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv.xy = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.uv.zw = v.texcoord;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.aoUV = lerp(v.texcoord, v.texcoord1, _AOUV) * _AOMap_ST.xy + _AOMap_ST.zw;
                o.lightmapUV = v.texcoord1 * unity_LightmapST.xy + unity_LightmapST.zw;
                o.vertexAO = lerp(1, v.color.a, _VertexAO);
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);
                float3 weights = abs(n);
                weights /= max(weights.x + weights.y + weights.z, 0.0001);
                float3 verticalTint = lerp(_BottomTint.rgb, _TopTint.rgb, step(0,n.y));
                float3 face = weights.x * _SideXTint.rgb + weights.y * verticalTint + weights.z * _SideZTint.rgb;
                float3 color = tex2D(_MainTex,i.uv.xy).rgb * _Color.rgb;
                color *= lerp(1.0,face,_FaceStrength);
                float angle = radians(_FaceGradientAngle);
                float ramp = saturate(dot(i.uv.zw - 0.5, float2(cos(angle),sin(angle))) + 0.5);
                ramp = ramp * ramp * (3.0 - 2.0 * ramp);
                color *= lerp(float3(1,1,1), _FaceGradientTint.rgb, (1.0-ramp)*_FaceGradientStrength);
                float height = saturate((i.worldPos.y-_HeightBottom)/max(_HeightTop-_HeightBottom,0.001));
                color *= lerp(_HeightTint.rgb,1.0,1.0-_HeightStrength*(1.0-height));
                float ao = saturate(tex2D(_AOMap,i.aoUV).r * i.vertexAO);
                color *= lerp(_OcclusionTint.rgb,1.0,1.0-(1.0-ao)*_AOStrength);
                // Deliberately art-directed: lights control cast shadows, not the face palette.
                float shadow = SHADOW_ATTENUATION(i);
                color *= lerp(_OcclusionTint.rgb,1.0,1.0-(1.0-shadow)*_ShadowStrength);
                #ifdef LIGHTMAP_ON
                    float3 baked = DecodeLightmap(UNITY_SAMPLE_TEX2D(unity_Lightmap,i.lightmapUV));
                    color *= lerp(float3(1,1,1),baked,_LightmapStrength);
                #endif
                fixed4 result = fixed4(color,_Opacity);
                UNITY_APPLY_FOG(i.fogCoord,result);
                result.rgb = CityAlignMainHue(result.rgb, _MainHue);
                return result;
            }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            float _Transparent;
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 frag(v2f i) : SV_Target { clip(0.5-_Transparent); SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
        Pass
        {
            Name "META"
            Tags { "LightMode"="Meta" }
            Cull Off
            CGPROGRAM
            #pragma vertex vertMeta
            #pragma fragment fragMeta
            #include "UnityCG.cginc"
            #include "UnityMetaPass.cginc"
            float _Transparent;
            sampler2D _MainTex;
            float4 _MainTex_ST, _Color;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vertMeta(appdata_full v)
            {
                v2f o;
                o.pos = UnityMetaVertexPosition(v.vertex,v.texcoord1.xy,v.texcoord2.xy,unity_LightmapST,unity_DynamicLightmapST);
                o.uv = TRANSFORM_TEX(v.texcoord,_MainTex);
                return o;
            }
            half4 fragMeta(v2f i) : SV_Target
            {
                clip(0.5-_Transparent);
                UnityMetaInput meta;
                UNITY_INITIALIZE_OUTPUT(UnityMetaInput,meta);
                meta.Albedo = tex2D(_MainTex,i.uv).rgb * _Color.rgb;
                return UnityMetaFragment(meta);
            }
            ENDCG
        }
    }
    FallBack Off
}
