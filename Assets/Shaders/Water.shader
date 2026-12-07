// Ponds, rivers and sea (roadmap step 120). The mesh covers the open-water cells; its vertex colour says how deep the
// water is (R, 0 = a wadeable edge, 1 = deep), how close the shore is (G, for foam) and whether it is frozen (B, ice).
// Waves are moving noise turned into normals; the water is see-through where shallow, darker where deep, and reflects
// more at a glancing angle.
Shader "Evolution/Water"
{
    Properties
    {
        _Shallow ("Shallow", Color) = (0.22,0.50,0.58,0.45)
        _Deep ("Deep", Color) = (0.04,0.17,0.30,0.88)
        _Foam ("Foam", Color) = (0.92,0.96,1,1)
        _Ice ("Ice", Color) = (0.80,0.88,0.96,1)
        _WaveScale ("Wave scale (per metre)", Float) = 0.45
        _WaveSpeed ("Wave speed", Float) = 0.5
        _WaveStrength ("Wave strength", Range(0,2)) = 0.35
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard alpha:fade
        #pragma target 3.0

        fixed4 _Shallow, _Deep, _Foam, _Ice;
        float _WaveScale, _WaveSpeed, _WaveStrength;

        struct Input
        {
            float4 color : COLOR;
            float3 worldPos;
            float3 viewDir;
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

        float Waves(float2 p, float t)
        {
            return Noise(p + float2(t, t * 0.6)) * 0.6 + Noise(p * 2.3 - float2(t * 0.8, -t * 1.1)) * 0.3
                 + 0.15 * sin(p.x * 1.7 + t * 2.0) * sin(p.y * 1.3 - t * 1.6);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float deep = IN.color.r, shore = IN.color.g, frozen = IN.color.b;
            float t = _Time.y * _WaveSpeed;
            float2 p = IN.worldPos.xz * _WaveScale;
            const float e = 0.08;
            float h = Waves(p, t);
            float dx = (Waves(p + float2(e, 0), t) - h) / e, dz = (Waves(p + float2(0, e), t) - h) / e;
            float k = _WaveStrength * (1 - frozen) * lerp(0.5, 1.0, deep);
            o.Normal = normalize(float3(-dx * k, dz * k, 1));

            fixed4 col = lerp(_Shallow, _Deep, deep);
            // Foam where the water meets the shore, in drifting streaks.
            float foam = shore * smoothstep(0.55, 0.85, Noise(p * 2.0 + float2(t * 0.3, -t * 0.2))) * (1 - frozen);
            col = lerp(col, _Foam, foam * 0.7);
            float facing = saturate(normalize(IN.viewDir).z);
            float fresnel = pow(1 - facing, 4);
            col.a *= lerp(1, 0.35, shore);   // fade towards the shore, so the edge of the water is soft
            col.a = saturate(col.a + fresnel * 0.4 + foam * 0.4);
            col = lerp(col, _Ice, frozen);
            o.Albedo = col.rgb;
            o.Metallic = 0;
            o.Smoothness = lerp(0.82, 0.6, frozen);
            o.Alpha = col.a;
        }
        ENDCG
    }
    FallBack "Transparent/Diffuse"
}
