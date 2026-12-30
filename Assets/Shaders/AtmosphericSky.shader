Shader "Overdrive/AtmosphericSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.14, 0.34, 0.68, 1)
        _HorizonColor ("Horizon Color", Color) = (0.86, 0.66, 0.46, 1)
        _GroundColor ("Ground Color", Color) = (0.20, 0.21, 0.24, 1)
        _SunColor ("Sun Glow Color", Color) = (1.0, 0.72, 0.40, 1)
        _SunDirection ("Sun Direction (to sun)", Vector) = (0.4, 0.22, 0.88, 0)
        _SunSize ("Sun Disc Size", Range(0.005, 0.08)) = 0.024
        _SunGlowIntensity ("Sun Glow Intensity", Range(0, 4)) = 1.35
        _HorizonPower ("Horizon Falloff", Range(0.5, 8)) = 2.6
        _Exposure ("Exposure", Range(0.2, 3)) = 1.05
        _CloudOpacity ("Cloud Opacity", Range(0, 1)) = 0.28
        _CloudColor ("Cloud Color", Color) = (1.0, 0.90, 0.78, 1)
        _NightFactor ("Night Factor", Range(0, 1)) = 0.0
        _MoonDirection ("Moon Direction (to moon)", Vector) = (-0.4, 0.35, -0.85, 0)
        _MoonColor ("Moon Color", Color) = (0.78, 0.86, 1.0, 1)
        _MoonSize ("Moon Size", Range(0.01, 0.08)) = 0.028
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "AtmosphericSky"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                float4 _SunDirection;
                half _SunSize;
                half _SunGlowIntensity;
                half _HorizonPower;
                half _Exposure;
                half _CloudOpacity;
                half4 _CloudColor;
                half _NightFactor;
                float4 _MoonDirection;
                half4 _MoonColor;
                half _MoonSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float CloudFbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * Noise2D(p); p *= 2.07; a *= 0.5;
                v += a * Noise2D(p); p *= 2.03; a *= 0.5;
                v += a * Noise2D(p);
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dir = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 dir = normalize(IN.dir);
                float3 sunDir = normalize(_SunDirection.xyz);
                float3 moonDir = normalize(_MoonDirection.xyz);

                float up = dir.y;
                float skyT = saturate(pow(max(up, 0.0), 1.0 / max(_HorizonPower, 0.1)));
                half3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, skyT);

                // Warm horizon atmospheric band
                float horizonBand = exp(-abs(up) * 7.5);
                sky = lerp(sky, _HorizonColor.rgb, horizonBand * 0.65);

                // Below horizon smooth ground blend
                float groundBlend = smoothstep(0.02, -0.18, up);
                half3 col = lerp(sky, _GroundColor.rgb, groundBlend);

                // Sun Mie scattering glow & crisp disc (faded smoothly below horizon / at night)
                float sunVis = smoothstep(-0.12, 0.08, sunDir.y) * (1.0 - _NightFactor * 0.95);
                if (sunVis > 0.001)
                {
                    float sunDot = saturate(dot(dir, sunDir));
                    float broadGlow = pow(sunDot, 5.0) * 0.35;
                    float midGlow = pow(sunDot, 42.0) * 0.85;
                    float disc = smoothstep(cos(_SunSize * 1.18), cos(_SunSize * 0.72), sunDot);
                    half3 sunContribution = _SunColor.rgb * ((broadGlow + midGlow) * _SunGlowIntensity + disc * 6.5);
                    col += sunContribution * sunVis * (1.0 - groundBlend * 0.85);
                }

                // Soft high-altitude cloud wisps catching sunlight
                if (up > 0.02 && _CloudOpacity > 0.001)
                {
                    float2 cloudUv = dir.xz / (up + 0.22) * 1.45;
                    cloudUv += float2(_Time.y * 0.004, _Time.y * 0.002);
                    float c = CloudFbm(cloudUv);
                    float mask = smoothstep(0.46, 0.82, c) * smoothstep(0.02, 0.24, up);
                    float sunLit = 0.55 + 0.45 * pow(saturate(dot(dir, sunDir)), 3.0);
                    half3 cloudCol = _CloudColor.rgb * sunLit;
                    col = lerp(col, cloudCol, mask * _CloudOpacity);
                }

                // Stars + Moon at Dusk/Night
                if (_NightFactor > 0.02 && up > 0.0)
                {
                    float moonDot = saturate(dot(dir, moonDir));
                    float moonGlow = pow(moonDot, 36.0) * 0.28 + pow(moonDot, 6.0) * 0.08;
                    float moonDisc = smoothstep(cos(_MoonSize * 1.15), cos(_MoonSize * 0.80), moonDot);
                    col += _MoonColor.rgb * (moonGlow + moonDisc * 2.2) * _NightFactor * smoothstep(-0.04, 0.08, moonDir.y);

                    // Lightweight procedural starfield
                    float2 starGrid = floor(dir.xz / max(up + 0.15, 0.15) * 95.0);
                    float h = Hash21(starGrid);
                    if (h > 0.9965)
                    {
                        float starFade = smoothstep(0.05, 0.35, up) * _NightFactor;
                        float brightness = (h - 0.9965) / 0.0035;
                        col += half3(0.85, 0.90, 1.0) * brightness * starFade * 1.4;
                    }
                }

                return half4(max(col * _Exposure, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
