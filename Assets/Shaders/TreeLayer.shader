// Standard (PBR) lighting, tinted by vertex colour so one material can carry the variation baked into the tree meshes.
// _Color can be set per instance (GPU instancing: trees and distant creatures that share a mesh are drawn in one call,
// each with its own tint; roadmap step 105).
Shader "Evolution/Tree Layer"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.15
        _VertexColorStrength ("Vertex Color Strength", Range(0,1)) = 1
        _Translucency ("Back Light (leaves)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma multi_compile_instancing

        struct Input
        {
            float4 color : COLOR;
            float3 viewDir;
        };

        half _Glossiness;
        half _VertexColorStrength;
        half _Translucency;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
        UNITY_INSTANCING_BUFFER_END(Props)

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 vc = lerp(fixed3(1,1,1), IN.color.rgb, _VertexColorStrength);
            fixed3 albedo = UNITY_ACCESS_INSTANCED_PROP(Props, _Color).rgb * vc;
            o.Albedo = albedo;
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            // Cheap sun-through-leaves glow on edges, so the canopy doesn't go flat in shadow.
            half rim = 1 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = albedo * _Translucency * rim * rim * 0.35;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
