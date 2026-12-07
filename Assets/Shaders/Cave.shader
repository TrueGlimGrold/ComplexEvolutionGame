// Cave walls (step 167, Phase 17 follow-up): no sun or sky light reaches inside a cave. A wall is lit only by
// - daylight from the mouths: the vertex alpha (1 at a mouth, 0 deep inside) times _CaveDaylight (the time of day), and
// - the explorer's lamp: a warm light around the camera (_LampPos, _LampRange, _LampOn) so people can look around;
//   creatures get no help from it.
// _CaveAmbient is a tiny floor so pitch black still shows the shape of a wall against the lamp's edge.
Shader "Evolution/Cave"
{
    Properties
    {
        _CaveAmbient ("Ambient (almost none; the project is in linear colour)", Range(0, 0.05)) = 0.002
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half _CaveAmbient;
            float _CaveDaylight;
            float4 _LampPos;     // xyz = position, w unused
            float _LampRange;
            float _LampOn;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 wpos : TEXCOORD1; fixed4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                return o;
            }

            float Hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float Noise3(float3 x)
            {
                float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1,0,0)), f.x), lerp(Hash3(i + float3(0,1,0)), Hash3(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(Hash3(i + float3(0,0,1)), Hash3(i + float3(1,0,1)), f.x), lerp(Hash3(i + float3(0,1,1)), Hash3(i + 1), f.x), f.y), f.z);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                // Grain in the rock: a few scales of noise, so walls read as stone close up.
                float grain = 0.55 * Noise3(i.wpos * 2.7) + 0.3 * Noise3(i.wpos * 9.1) + 0.15 * Noise3(i.wpos * 31.0);
                float3 albedo = i.color.rgb * (0.72 + 0.5 * grain);
                // Daylight from the mouth: soft, mostly from above and around (it has bounced in).
                float day = i.color.a * _CaveDaylight * (0.65 + 0.35 * saturate(n.y * 0.5 + 0.5));
                // The lamp: falls off with distance, brightest on walls facing it.
                float3 toLamp = _LampPos.xyz - i.wpos;
                float d = length(toLamp);
                float face = saturate(dot(n, toLamp / max(d, 1e-4)));
                float r = d / max(_LampRange, 0.1);
                float lamp = _LampOn * (0.25 + 0.75 * face) / (1 + r * r * r);   // falls off fast: the tunnel fades into the dark
                float3 light = day + lamp * float3(1.0, 0.86, 0.66) + _CaveAmbient;
                return fixed4(albedo * light, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
