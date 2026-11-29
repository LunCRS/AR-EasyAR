Shader "ARPlacement/HorizontalSquare"
{
    Properties
    {
        _Color ("Fill", Color) = (0.1, 0.87, 0.75, 0.28)
        _Border ("Border width", Range(0.002, 0.1)) = 0.018
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            fixed4 _Color;
            float _Border;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 edge = min(i.uv, 1.0 - i.uv);
                float border = 1.0 - step(_Border, min(edge.x, edge.y));
                float2 centre = abs(i.uv - 0.5);
                float cross = (1.0 - step(0.004, min(centre.x, centre.y))) * (1.0 - step(0.06, max(centre.x, centre.y)));
                fixed4 colour = _Color;
                colour.a = lerp(colour.a, 1.0, max(border, cross));
                return colour;
            }
            ENDCG
        }
    }
}
