// Additive glowing shell for highlights and the resonance sonar wave.
// - Inflates the mesh slightly along its normals so it hugs the object like an outline.
// - Fresnel rim glow; optional lat/long grid lines (sphere UVs) for a wireframe-style sonar sphere.
// - ZTest is a property: Always = visible through walls / darkness (hazard scanner, crystal echoes).
// URP, unlit, single-pass-instanced stereo safe.
Shader "GarMonkz/GlowShell"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.6, 0.3, 1, 1)
        _Inflate ("Inflate (m)", Float) = 0.01
        _FresnelPower ("Fresnel Power", Float) = 2.0
        _Fill ("Base Fill", Range(0, 1)) = 0.12
        _GridDensity ("Grid Density (0 = off)", Float) = 0
        _GridWidth ("Grid Line Width", Range(0.005, 0.5)) = 0.05
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GlowShell"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            ZTest [_ZTest]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Inflate;
                float _FresnelPower;
                float _Fill;
                float _GridDensity;
                float _GridWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float3 viewDirWS  : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                posWS += nWS * _Inflate;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nWS;
                o.viewDirWS = GetWorldSpaceViewDir(posWS);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewDirWS);
                float rim = pow(1.0 - saturate(abs(dot(n, v))), _FresnelPower);
                float intensity = _Fill + rim;
                if (_GridDensity > 0.0)
                {
                    float2 g = frac(float2(i.uv.x * _GridDensity * 2.0, i.uv.y * _GridDensity));
                    float2 d = min(g, 1.0 - g);
                    float gridLine = 1.0 - smoothstep(0.0, _GridWidth, min(d.x, d.y));
                    intensity = gridLine * (0.55 + rim) + rim * 0.25;
                }
                return half4(_Color.rgb * intensity * _Color.a, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
