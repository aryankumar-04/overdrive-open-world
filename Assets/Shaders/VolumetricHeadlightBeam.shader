Shader "Overdrive/VolumetricHeadlightBeam"
{
    Properties
    {
        _BeamColor ("Beam Color", Color) = (1.0, 0.96, 0.86, 1.0)
        _Intensity ("Intensity", Range(0, 3)) = 0.35
        _FadePower ("Distance Fade Power", Range(0.5, 5)) = 2.0
        _FresnelPower ("Edge Softness (Fresnel)", Range(0.5, 6)) = 2.2
        _NearFade ("Near Lens Fade", Range(0.01, 0.5)) = 0.08
    }

    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Back

        Pass
        {
            Name "HeadlightBeam"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                half _Intensity;
                half _FadePower;
                half _FresnelPower;
                half _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs vpi = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs vni = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = vpi.positionCS;
                OUT.positionWS = vpi.positionWS;
                OUT.normalWS = vni.normalWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // uv.y: 0 at headlight tip, 1 at far cone end
                float t = saturate(IN.uv.y);
                float nearFade = smoothstep(0.0, _NearFade, t);
                float farFade = pow(saturate(1.0 - t), _FadePower);

                float3 viewDir = normalize(GetCameraPositionWS() - IN.positionWS);
                float ndv = saturate(abs(dot(normalize(IN.normalWS), viewDir)));
                float edgeSoft = pow(ndv, _FresnelPower);

                half alpha = nearFade * farFade * edgeSoft * _Intensity;
                return half4(_BeamColor.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
