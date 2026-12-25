Shader "Stagebound/GarageRoom"
{
    Properties { _Footprint ("Tyre footprint", Vector) = (.35,.9,0,0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Footprint, _FootprintAngle;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 room : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
            };
            Varyings Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(position);
                o.room = position * float3(11, 1.48, 6) + float3(0, .74, -.6);
                o.normalOS = normal;
                return o;
            }

            float stroke(float d, float width)
            {
                float aa = max(fwidth(d), .0005);
                return 1 - smoothstep(width-aa*.5, width+aa*.5, abs(d));
            }
            float noise2d(float2 p)
            {
                float3 v = frac(float3(p.xyx)*float3(.1031,.103,.0973));
                v += dot(v,v.yzx + 33.33);
                return frac((v.x+v.y)*v.z);
            }
            float3 concrete(float2 p)
            {
                float x = abs(p.x);
                float2 axis = _FootprintAngle.xy;
                float2 local = float2(dot(p,axis), dot(p,float2(-axis.y,axis.x)));
                float2 d = abs(local)/max(.01, _Footprint.xy);
                float shade = 1 - smoothstep(.62, 1.3, length(d*d));
                float3 c = lerp(float3(.105,.146,.18),float3(.32,.384,.42), exp(-.52*dot(p,p)));
                // Expansion joints and painted margins on the polished concrete.
                float2 slab = .5-abs(frac(p*float2(.67,.92)+.5)-.5);
                c *= 1 - .25*stroke(min(slab.x,slab.y),.0025);
                c += .03*(noise2d(floor(p*320))-.5);
                float margin = stroke(x-1.22,.012) + .4*stroke(x-1.26,.004);
                c += float3(.19,.28,.27)*margin;
                c += float3(.12,.23,.21)*stroke(length(p)-1.085,.003);
                // Diffuse reflections of the bay lights.
                float shine = exp(-14*abs(x-1.13)) * smoothstep(-1.6,1.8,p.y);
                c += float3(.12,.42,.36)*shine;
                c += float3(.12,.16,.17)*exp(-9*abs(p.y-2.25));
                return c * (1-.90*shade);
            }

            float3 wall(float2 p)
            {
                float x = abs(frac(p.x/2.5+.5)-.5)*2.5, y = p.y;
                float aperture = step(x,1.04)*step(y,1.195);
                float3 c = float3(.095,.135,.178);
                float pool = exp(-2.2*(x*x + (1.25-y)*(1.25-y)));
                // Shutter slats, steel door tracks and the recessed lintel.
                float rib = frac(y*28);
                float shutter = .12+.12*pool + .028*smoothstep(.04,.88,rib)-.055*stroke(rib-.08,.078);
                c = lerp(c,shutter*float3(.72,.89,1),aperture);
                c *= 1-.7*stroke(x-1.048,.022);
                c *= 1-.6*stroke(y-1.21,.021);
                c *= 1-.43*stroke(x-1.23,.013);
                c += .055*stroke(x-1.192,.004);
                c += .12*pool;
                float sideLamp = max(abs(x-1.135)-.012,abs(y-.72)-.46);
                float topLamp = max(x-.84,abs(y-1.31)-.012);
                float3 mint = float3(.33,1,.84);
                c += mint*(.28*exp(-20*max(0,sideLamp))+.89*(1-smoothstep(0,.006,sideLamp)));
                c += float3(.80,.94,1)*(.26*exp(-16*max(0,topLamp))+.85*(1-smoothstep(0,.006,topLamp)));
                // Low rubber kick plate and caution markings between service bays.
                c *= .25+.75*smoothstep(.02,.23,y);
                c += mint*.34*stroke(y-.105,.006)*aperture;
                c += float3(.75,.49,.14)*step(.5,frac(17*(y-p.x)))*step(1.09,x)*step(y,.21);
                return c;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 p=i.room;
                float3 c;
                if (i.normalOS.y < -.5) c=concrete(p.xz);
                else if (i.normalOS.y > .5)
                {
                    float beam=abs(frac(p.x*.8+.5)-.5);
                    float strip=abs(beam-.163);
                    c=float3(.065,.086,.117)+float3(.7,.9,1)*(.28*exp(-28*strip)+stroke(strip,.013));
                    c *= 1-.64*stroke(frac(p.z*1.7)-.5,.025);
                }
                else c = wall(float2(abs(i.normalOS.z)>.5 ? p.x : p.z,p.y));
                float2 uv=GetNormalizedScreenSpaceUV(i.pos);
                float light = smoothstep(.005,.51,uv.x) * (1-.75*smoothstep(.72,1.04,uv.y));
                c=lerp(float3(.02,.042,.071),c,.08+.92*light);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=SRGBToLinear(saturate(c));
                #endif
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
