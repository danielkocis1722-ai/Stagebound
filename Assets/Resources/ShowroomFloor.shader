Shader "Stagebound/ShowroomFloor"
{
    Properties { _Footprint ("Vehicle half size", Vector) = (.17,.39,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Footprint;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 floorXZ : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.floorXZ = position.xz;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float radius = length(i.floorXZ) * 2;
                float2 d = abs(i.floorXZ) / max(_Footprint.xy, .01);
                // A soft, rounded contact shadow follows the car as it turns.
                float shadow = 1 - smoothstep(.70, 1.24, length(d*d));
                float ringMask = 1 - smoothstep(.002, .003 + fwidth(radius), abs(radius - .923));
                half3 color = lerp(half3(.24,.31,.36), half3(.055,.105,.14), smoothstep(.45,1,radius));
                color += half3(.09,.34,.28) * ringMask;
                color *= 1 - .88 * shadow;
                #ifndef UNITY_COLORSPACE_GAMMA
                color = SRGBToLinear(color);
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
