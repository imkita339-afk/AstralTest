Shader "Astral/Environment/Waste tank effluent"
{
    Properties
    {
        [HideInInspector] _RequiresVesselSpace ("Per-vessel rendering", Float) = 1
        _MainTex ("Cloud, filaments and streaks", 2D) = "gray" {}
        _BumpMap ("Surface micro-normal", 2D) = "bump" {}
        _Deep ("Deep liquor", Color) = (.072,.325,.235,1)
        _Shallow ("Transmitted green", Color) = (.43,.75,.28,1)
        _Scatter ("Suspended minerals", Color) = (.73,.86,.32,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            // Inclusions and the distant scenery are already in the colour buffer.
            // Writing front depth keeps glass on a farther vessel behind this fill.
            Cull Back ZWrite On Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex LiquidVert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "WasteTankOptics.cginc"
            half4 _Deep, _Shallow, _Scatter;

            TankVertex LiquidVert(appdata_base v)
            {
                float2 phase=TankWavePhase(v.vertex.xz,TankTime());
                float mask=smoothstep(.6,1.4,v.vertex.y);
                v.vertex.y+=mask*dot(sin(phase),float2(.034,.019));
                float2 slope=.034*cos(phase.x)*float2(4.2,2.1)+.019*cos(phase.y)*float2(-2,5.7);
                v.normal.xz-=slope*max(0,v.normal.y)*mask;
                return TankVert(v);
            }

            float opticalPath(float3 p, float3 ray)
            {
                const float radius = .6805;
                float a = max(dot(ray.xz,ray.xz),.00001);
                float b = dot(p.xz,ray.xz);
                float c = dot(p.xz,p.xz)-radius*radius;
                float wall = (-b+sqrt(max(0,b*b-a*c)))/a;
                float bottom = ray.y < 0 ? (p.y-.424)/max(-ray.y,.0001) : 1.78;
                float path = clamp(min(wall,bottom),0,1.78);
                // A nearly horizontal sightline can leave through the moving crest.
                // Intersect the depth at both ends, without dividing by ray.y.
                float3 exitPoint = p + ray*path;
                float endDepth = TankSurfaceHeight(exitPoint.xz,TankTime()) - exitPoint.y;
                if (endDepth < 0)
                {
                    float startDepth = max(.001,TankSurfaceHeight(p.xz,TankTime())-p.y);
                    path *= startDepth/(startDepth-endDepth);
                }
                return path;
            }

            half4 frag(TankVertex i) : SV_Target
            {
                float3 p=i.vessel;
                half3 view=normalize(_WorldSpaceCameraPos-i.world);
                float3 ray=normalize(mul((float3x3)unity_WorldToObject,-view));
                float lengthInFluid=opticalPath(p,ray);
                half transmittance=exp2(-1.52*lengthInFluid);
                float2 seed=frac(unity_ObjectToWorld._m03_m23*float2(.077,.051));
                float3 nearSample=p+ray*lengthInFluid*.27;
                float3 farSample=p+ray*lengthInFluid*.73;
                nearSample.xz=TankRotate(nearSample.xz,-TankCurrentAngle(nearSample.y,TankTime()));
                farSample.xz=TankRotate(farSample.xz,-TankCurrentAngle(farSample.y,TankTime()));
                float time=_Time.y*.052;
                half2 nearFlow=tex2D(_MainTex,nearSample.xy*.57+nearSample.z*float2(.33,-.12)+seed+float2(0,-time)).rg;
                half2 farFlow=tex2D(_MainTex,farSample.zy*.76+farSample.x*float2(.26,.15)+seed*.71+float2(time*.35,-time*.65)).rg;
                half density=nearFlow.x*.58+farFlow.x*.42;
                half bottom=1-smoothstep(.47,1.35,nearSample.y);
                half cloud=smoothstep(.36,.83,density)*(.20+.60*bottom);
                half veins=nearFlow.y*farFlow.y*(.07+.16*bottom);
                half3 volume=lerp(_Deep.rgb,_Shallow.rgb,.13+.53*transmittance);
                volume=lerp(volume,_Scatter.rgb,cloud)+_Scatter.rgb*veins;
                // Gas rising through the volume. Measure each bubble against the view ray
                // so the far side stays behind the meniscus as the camera orbits.
                [unroll] for(int j=0;j<5;j++)
                {
                    float k=j*2.39996+seed.x*6.28;
                    float cycle=frac(_Time.y*(.17+.014*j)+j*.381+seed.y);
                    float3 bubble=float3(cos(k)*.42+.035*sin(cycle*7+k),.49+.92*cycle,sin(k)*.42+.03*cos(cycle*8+k));
                    float along=dot(bubble-p,ray);
                    float r=(.015+.014*cycle)*(1+.16*sin(k));
                    float d=length((p+ray*along-bubble)/r);
                    float aa = clamp(fwidth(d)*.5,.035,.45);
                    float rim=smoothstep(.54-aa,.71+aa,d)*(1-smoothstep(.89-aa,1.03+aa,d));
                    volume+=_Scatter.rgb*rim*.72*saturate(along*45)*saturate((lengthInFluid-along)*45)*sin(cycle*3.14159);
                }

                half3 n=normalize(i.normal);
                half top=smoothstep(.24,.84,n.y);
                half2 ripple=UnpackNormal(tex2D(_BumpMap,p.xz*.7+time*.05)).xy;
                n=normalize(n+float3(ripple.x,0,ripple.y)*top*.22);
                half fresnel=pow(1-saturate(dot(n,view)),3);
                half3 reflected=reflect(-view,n);
                half3 light=normalize(UnityWorldSpaceLightDir(i.world));
                half specular=pow(saturate(dot(reflected,light)),62);
                float edgeWidth=max(fwidth(i.uv.y)*.75,.002);
                half meniscus=1-smoothstep(.009,.018+edgeWidth,i.uv.y);
                half wetBand=1-smoothstep(.018,.060+edgeWidth,i.uv.y);
                volume*=1-.23*(wetBand-meniscus);
                volume+=top*_Scatter.rgb*(.025+.095*nearFlow.y);
                // Bioluminescent core: a slow breathing glow from the bottom of the vessel,
                // strongest where the fill is thick, so tanks read as alive across a room.
                half breath=.5+.5*sin(_Time.y*1.3+seed.x*6.28);
                volume+=_Scatter.rgb*(1-transmittance)*bottom*(.10+.08*breath)+_Shallow.rgb*cloud*.06*breath;
                half alpha=saturate(.21+.70*(1-transmittance)+cloud*.11+top*.06);
                half3 rgb=volume*alpha;
                rgb+=top*(TankEnvironment(reflected)*.17+_LightColor0.rgb*specular*.43+half3(.27,.38,.21)*fresnel);
                rgb+=_Scatter.rgb*meniscus*(.31+.15*nearFlow.x);
                alpha=saturate(alpha+meniscus*.20);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,rgb,unity_FogColor.rgb*alpha);
                return half4(rgb,alpha);
            }
            ENDCG
        }
    }
}
