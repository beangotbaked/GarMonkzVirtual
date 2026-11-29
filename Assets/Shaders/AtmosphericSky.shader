// Atmospheric day / night skybox for GarMonkz (URP, unlit, stereo safe, Quest friendly).
// - Multi-stop horizon -> mid -> zenith gradient with sun-side scattering glow (sunrise / sunset band) + Mie halo.
// - HDR sun disc with soft limb, phased moon with faint maria, hashed twinkling stars that fade in at night.
// - Two drifting cloud layers from a small tileable noise texture, self-shadowed toward the sun, with silver linings.
// Everything that changes over the day (sun / moon direction, palette colors, star / cloud amounts, cloud drift) is
// pushed as _GMSky_* globals by DayNightCycle.cs, so the material asset itself never changes at runtime.
Shader "GarMonkz/AtmosphericSky"
{
    Properties
    {
        [NoScaleOffset] _CloudNoise ("Cloud Noise (tileable, R/G = two octaves)", 2D) = "gray" {}
        _CloudScale ("Cloud Scale", Float) = 0.35
        _CloudSoftness ("Cloud Softness", Range(0.02, 0.6)) = 0.22
        _CloudOpacity ("Cloud Opacity", Range(0, 1)) = 0.92
        _SunSize ("Sun Angular Radius (deg)", Range(0.2, 6)) = 1.6
        _MoonSize ("Moon Angular Radius (deg)", Range(0.2, 6)) = 2.2
        _SunIntensity ("Sun Disc Intensity (HDR)", Float) = 6
        _HaloIntensity ("Sun Halo Intensity", Float) = 1.1
        _HorizonGlow ("Sunrise / Sunset Glow", Float) = 1.25
        _StarDensity ("Star Density", Float) = 140
        _StarAmount ("Star Amount", Range(0, 0.5)) = 0.18
        _Exposure ("Exposure", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "AtmosphericSky"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CloudNoise); SAMPLER(sampler_CloudNoise);

            CBUFFER_START(UnityPerMaterial)
                float _CloudScale, _CloudSoftness, _CloudOpacity;
                float _SunSize, _MoonSize, _SunIntensity, _HaloIntensity, _HorizonGlow;
                float _StarDensity, _StarAmount, _Exposure;
            CBUFFER_END

            // ---- driven by DayNightCycle (globals)
            float3 _GMSky_SunDir;        // unit vector toward the sun
            float3 _GMSky_MoonDir;       // unit vector toward the moon
            float4 _GMSky_Zenith, _GMSky_Horizon, _GMSky_Ground;
            float4 _GMSky_SunColor;      // disc / silver-lining color
            float4 _GMSky_HaloColor;     // scattering glow around the sun + horizon band
            float4 _GMSky_CloudLit, _GMSky_CloudShadow;
            float4 _GMSky_Params;        // x = star visibility, y = cloud coverage, z = moon phase (0..1), w = moon visibility
            float4 _GMSky_CloudOffsets;  // xy = layer A drift, zw = layer B drift (wrapped 0..1)
            float  _GMSky_Time;          // seconds, wrapped (twinkle)

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir        : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz; // skybox mesh: object position == view direction
                return o;
            }

            float3 Hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            float3 Stars(float3 dir)
            {
                float3 p = dir * _StarDensity;
                float3 cell = floor(p);
                float3 h = Hash33(cell);
                if (h.x < 1.0 - _StarAmount) return 0;
                float3 starPos = cell + 0.2 + 0.6 * Hash33(cell + 17.0);
                float d = length(p - starPos);
                float size = lerp(0.07, 0.2, h.y * h.y);
                float core = saturate(1.0 - d / size);
                core *= core;
                float twinkle = 0.55 + 0.45 * sin(_GMSky_Time * (1.5 + h.z * 4.0) + h.y * 60.0);
                float3 tint = lerp(float3(0.75, 0.85, 1.0), float3(1.0, 0.9, 0.75), h.z);
                return tint * core * twinkle * (0.6 + 2.4 * h.y);
            }

            // moon disc (rgb) + coverage (a), lit by its phase
            float4 Moon(float3 dir, float3 moonDir)
            {
                float r = radians(_MoonSize);
                float mu = dot(dir, moonDir);
                if (mu < cos(r * 1.15)) return 0;
                float3 right = normalize(cross(abs(moonDir.y) > 0.99 ? float3(1, 0, 0) : float3(0, 1, 0), moonDir));
                float3 up = cross(moonDir, right);
                float3 o = dir - moonDir * mu;
                float2 q = float2(dot(o, right), dot(o, up)) / sin(r);
                float rr = dot(q, q);
                float edge = 1.0 - smoothstep(0.85, 1.0, rr);
                float3 n = float3(q, sqrt(saturate(1.0 - rr)));
                float ph = _GMSky_Params.z * 6.2831853;
                float3 L = float3(sin(ph), 0.0, -cos(ph));
                float lit = smoothstep(-0.05, 0.25, dot(n, L));
                float maria = SAMPLE_TEXTURE2D(_CloudNoise, sampler_CloudNoise, q * 0.35 + 0.5).g;
                float3 col = float3(0.92, 0.94, 1.0) * (0.72 + 0.35 * maria) * lit * 1.6 + float3(0.02, 0.025, 0.05); // earthshine
                return float4(col, edge);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float3 sunDir = _GMSky_SunDir;
                float y = dir.y;

                // ---- multi-stop gradient: ground | horizon -> mid -> zenith
                float up = saturate(y);
                float3 mid = lerp(_GMSky_Horizon.rgb, _GMSky_Zenith.rgb, 0.55);
                float3 sky = lerp(_GMSky_Horizon.rgb, mid, smoothstep(0.0, 0.22, up));
                sky = lerp(sky, _GMSky_Zenith.rgb, smoothstep(0.15, 0.95, up));
                float3 below = lerp(_GMSky_Horizon.rgb, _GMSky_Ground.rgb, smoothstep(0.0, 0.35, -y));
                sky = y >= 0.0 ? sky : below;

                // ---- scattering: sun-side horizon band (strong while the sun is low) + Mie halo
                float mu = dot(dir, sunDir);
                float2 dxz = normalize(dir.xz + 1e-5), sxz = normalize(sunDir.xz + 1e-5);
                float sideways = pow(saturate(dot(dxz, sxz) * 0.5 + 0.5), 3.0);
                float low = 1.0 - saturate(abs(sunDir.y) * 3.0);
                float band = exp(-abs(y) * 7.0) * sideways * low * _HorizonGlow;
                float sunUp = smoothstep(-0.12, 0.02, sunDir.y);
                float halo = (pow(saturate(mu), 8.0) * 0.35 + pow(saturate(mu), 64.0) * 1.2) * _HaloIntensity * sunUp;
                sky += _GMSky_HaloColor.rgb * (band + halo);

                // ---- night: stars + moon (hidden below the horizon)
                float aboveHorizon = smoothstep(-0.02, 0.08, y);
                float3 stars = Stars(dir) * _GMSky_Params.x * smoothstep(0.0, 0.2, y);
                float4 moon = Moon(dir, _GMSky_MoonDir) * _GMSky_Params.w * aboveHorizon;
                float moonMu = saturate(dot(dir, _GMSky_MoonDir));
                sky += float3(0.35, 0.42, 0.65) * pow(moonMu, 48.0) * 0.5 * _GMSky_Params.w * aboveHorizon; // moon glow
                sky = lerp(sky + stars * (1.0 - moon.a), moon.rgb, moon.a);

                // ---- sun disc
                float rS = radians(_SunSize);
                float disc = smoothstep(cos(rS * 1.25), cos(rS * 0.85), mu) * smoothstep(-0.03, 0.01, y);
                sky += _GMSky_SunColor.rgb * disc * _SunIntensity;

                // ---- clouds: planar projection onto a sky dome, two drifting layers, sunward self-shadow
                float cover = _GMSky_Params.y;
                if (y > 0.0 && cover > 0.001)
                {
                    float2 uv = dir.xz / (y * 0.85 + 0.12) * _CloudScale;
                    float a = SAMPLE_TEXTURE2D(_CloudNoise, sampler_CloudNoise, uv + _GMSky_CloudOffsets.xy).r;
                    float b = SAMPLE_TEXTURE2D(_CloudNoise, sampler_CloudNoise, uv * 2.3 + _GMSky_CloudOffsets.zw).g;
                    float n = a * 0.68 + b * 0.32;
                    float threshold = 1.0 - cover;
                    float density = smoothstep(threshold, threshold + _CloudSoftness, n);
                    // one sample nudged toward the sun: thicker there = this side is in shadow
                    float2 toSun = normalize(sunDir.xz + 1e-5) * 0.05;
                    float aS = SAMPLE_TEXTURE2D(_CloudNoise, sampler_CloudNoise, uv + _GMSky_CloudOffsets.xy + toSun).r;
                    float lit = saturate(0.6 + (a - aS) * 4.0);
                    float3 cloud = lerp(_GMSky_CloudShadow.rgb, _GMSky_CloudLit.rgb, lit);
                    // silver lining on thin edges near the sun, warm rim toward a low sun
                    float rim = (1.0 - density) * density * 4.0;
                    cloud += _GMSky_SunColor.rgb * (pow(saturate(mu), 10.0) * (0.6 + rim * 1.6) * sunUp);
                    cloud += _GMSky_HaloColor.rgb * band * 0.6;
                    density *= smoothstep(0.0, 0.22, y) * _CloudOpacity;
                    sky = lerp(sky, cloud, density);
                }

                return half4(sky * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
