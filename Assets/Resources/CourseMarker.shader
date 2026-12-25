Shader "Stagebound/CourseMarker"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Varyings { float4 position : SV_POSITION; half3 color : COLOR0; half fog : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, half4 color : COLOR)
            {
                Varyings o;
                o.position = TransformObjectToHClip(position);
                o.color = color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                o.color = SRGBToLinear(o.color);
                #endif
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(i.color, i.fog), 1); }
            ENDHLSL
        }
    }
}