// World Editor: cells and cave walls coloured per vertex (the overlay being viewed), lit simply, seen from both sides so
// cave walls show from inside and from a cut-away.
Shader "Evolution/Editor Cells"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Ambient ("Ambient", Range(0,1)) = 0.45
        _Grid ("Cell grid", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            half _Ambient;
            half _Grid;
            float4 _LightColor0;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; fixed4 color : COLOR; float3 wpos : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag (v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.n) * (facing > 0 ? 1 : -1);
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                half diff = saturate(dot(n, l));
                // A faint grid on flat tops so single cells can be told apart.
                float2 g = abs(frac(i.wpos.xz) - 0.5);
                half edge = n.y > 0.9 ? smoothstep(0.47, 0.5, max(g.x, g.y)) * 0.18 * _Grid : 0;
                fixed3 c = i.color.rgb * (_Ambient + (1 - _Ambient) * diff * _LightColor0.rgb) * (1 - edge);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
