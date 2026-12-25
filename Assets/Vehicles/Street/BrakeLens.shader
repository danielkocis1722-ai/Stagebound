Shader "Stagebound/BrakeLens"
{
    Properties
    {
        _BaseColor("Lens", Color) = (.62, .04, .06, 1)
        [HDR] _EmissionColor("Brake", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_local_fragment _ _EMISSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _EmissionColor;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.world = TransformObjectToWorld(position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                half3 normal = normalize(i.normal);
                half facing = saturate(abs(dot(normal, view)));
                half rim = pow(1 - facing, 3);
                half3 color = _BaseColor.rgb * (.35h + .28h * facing) + .09h * rim;
                #if defined(_EMISSION)
                    color += _EmissionColor.rgb * (.55h + .45h * facing);
                #endif
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
