// Exact creature bodies in the game (designer tool 3): each vertex carries its outer tissue's colour, tinted per creature
// by _Color (its skin colour, paler when starving, darker in a cave). Lit like everything else outdoors.
Shader "Evolution/Body"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma multi_compile_instancing

        half _Glossiness;
        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input { float4 color : COLOR; };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
            // The skin colour over the tissue colour, darkened by tint.a (the light that reaches it: 1 outdoors, less in a cave).
            o.Albedo = lerp(IN.color.rgb, tint.rgb, 0.6) * tint.a;
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
