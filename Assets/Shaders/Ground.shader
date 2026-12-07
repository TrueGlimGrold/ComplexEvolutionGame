// The simulation's ground (roadmap steps 119 and 121). _MainTex holds one texel per cell: the ground's colour in RGB
// (soil type, grass, dry gold, salt, worked out on the CPU) and today's snow in A. Here it gets texture detail from
// world-space noise (so it doesn't look like big blurry squares close up), grass speckle where it is green, and snow
// laid on in irregular patches that grow as A rises.
Shader "Evolution/Ground"
{
    Properties
    {
        _MainTex ("Cells (RGB colour, A snow)", 2D) = "white" {}
        _Detail ("Detail strength", Range(0,1)) = 0.35
        _DetailScale ("Detail scale (per metre)", Float) = 0.6
        _SnowColor ("Snow", Color) = (0.93,0.95,0.99,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        half _Detail;
        float _DetailScale;
        fixed4 _SnowColor;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
        };

        float Hash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float2 u = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), u.x), u.y);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float4 c = tex2D(_MainTex, IN.uv_MainTex);
            float2 p = IN.worldPos.xz * _DetailScale;
            float n1 = Noise(p), n2 = Noise(p * 4.1 + 17.0), n3 = Noise(p * 0.23 + 3.0);
            float detail = n1 * 0.5 + n2 * 0.35 + n3 * 0.6 - 0.72;
            float3 col = c.rgb * (1 + detail * _Detail);
            // Grass speckle where the ground is green.
            float green = saturate((c.g - max(c.r, c.b)) * 6);
            col *= 1 + (Noise(p * 11.0) - 0.5) * 0.4 * green;
            // Snow in patches: the more snow, the more of the noise field it covers.
            float nz = n1 * 0.6 + n2 * 0.4;
            float snow = smoothstep(nz * 0.8, nz * 0.8 + 0.15, c.a - 0.05);
            col = lerp(col, _SnowColor.rgb * (0.94 + 0.06 * n2), snow);
            o.Albedo = col;
            o.Metallic = 0;
            o.Smoothness = lerp(0.04, 0.3, snow);
            o.Alpha = 1;
        }
        ENDCG

        // The underside of the ground: seen only from inside a cave, where the ground is the cave's roof. It is drawn as
        // rock lit like the cave walls (Evolution/Cave): no sun, only the explorer's lamp and a trace of daylight.
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _CaveDaylight;
            float4 _LampPos;
            float _LampRange;
            float _LampOn;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 wpos : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = -UnityObjectToWorldNormal(v.normal);   // the underside faces down
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 toLamp = _LampPos.xyz - i.wpos;
                float d = length(toLamp);
                float face = saturate(dot(normalize(i.n), toLamp / max(d, 1e-4)));
                float r = d / max(_LampRange, 0.1);
                float lamp = _LampOn * face / (1 + r * r);
                float3 rock = float3(0.30, 0.27, 0.24);
                return fixed4(rock * (lamp * float3(1.0, 0.86, 0.66) + 0.002), 1);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
