Shader "Astral/Environment/Waste tank glass"
{
    Properties
    {
        [HideInInspector] _RequiresVesselSpace ("Per-vessel rendering", Float) = 1
        _MainTex ("Cloud, filaments and streaks", 2D) = "gray" {}
        _BumpMap ("Glass micro-normal", 2D) = "bump" {}
        _EdgeTint ("Cut glass", Color) = (.37,.67,.62,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "DisableBatching"="True" }
        // A named grab is shared by all visible vessels in this camera.
        GrabPass { "_AstralTankBackground" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex TankVert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #define TANK_REFRACTION
            #include "WasteTankOptics.cginc"
            sampler2D _AstralTankBackground;
            half4 _EdgeTint;

            half4 frag(TankVertex i) : SV_Target
            {
                float3 p = i.vessel;
                float2 cylindrical = float2(i.uv.x, p.y*.64);
                half3 finish = tex2D(_MainTex, cylindrical*float2(2,1)).rgb;
                half2 micro = UnpackNormal(tex2D(_BumpMap, cylindrical*3)).xy;
                half3 n = normalize(i.normal);
                half3 across = normalize(cross(n,float3(0,1,.001)));
                n = normalize(n + across*(micro.x*.12 + (finish.b-.5)*.012));
                half3 view = normalize(_WorldSpaceCameraPos-i.world);
                half3 light = normalize(UnityWorldSpaceLightDir(i.world));
                half3 reflected = reflect(-view,n);
                half facing = saturate(dot(n,view));
                half fresnel = .035+.88*pow(1-facing,3.1);
                half outer = step(0,dot(n,UnityObjectToWorldDir(float3(p.x,0,p.z))));
                half cut = saturate(1-smoothstep(.009,.035,min(abs(p.y-.478),abs(p.y-1.972))));
                half sealFilm = 1-smoothstep(.018,.105,min(abs(p.y-.467),abs(p.y-1.984)));
                half3 environment = TankEnvironment(reflected);

                // Broad skylight and narrow glints move with the reflected
                // direction, including when the level has only its ambient probe.
                half3 horizon = normalize(half3(reflected.x,.001,reflected.z));
                half broad = smoothstep(.86,.997,dot(horizon,half3(-.77,0,.638)));
                half strip = smoothstep(.988,.9997,dot(horizon,half3(.37,0,.929)));
                half visibleSky = (.55+.45*smoothstep(-.60,.18,reflected.y))*(1-.32*smoothstep(.70,1,reflected.y));
                half sun = pow(saturate(dot(reflected,light)),95);
                half secondStrip = smoothstep(.982,.998,dot(horizon,half3(-.133,0,-.991)));
                half3 sky = visibleSky*(broad*half3(.46,.56,.64) + strip*half3(1.22,1.24,1.15)
                                        + secondStrip*half3(.49,.67,.77));

                // Etched level divisions occupy two narrow sectors of the sleeve.
                float sector = abs(frac(i.uv.x*2+.30)-.5);
                float graduation = (p.y-.62)/.112;
                float nearest = floor(graduation+.5);
                float lineWidth = max(fwidth(p.y)*.7,.0018);
                float tick = 1-smoothstep(.003,.003+lineWidth,abs(graduation-nearest)*.112);
                tick *= 1-smoothstep(lerp(.014,.035,1-step(.1,fmod(nearest+12,3))),
                                     lerp(.018,.039,1-step(.1,fmod(nearest+12,3))),sector);
                tick *= step(0,nearest)*step(nearest,10)*outer;

                half soil = sealFilm*(.13+.28*finish.b);
                half alpha = (.055+.53*fresnel+.23*cut+soil)*lerp(.30,1,outer);
                half3 rgb = _EdgeTint.rgb*(alpha*(.26+.42*cut));
                rgb += (environment*.63+sky)*(fresnel+.35)*lerp(.17,1,outer);
                rgb += _LightColor0.rgb*sun*(.61+.28*fresnel)*lerp(.09,1,outer);
                rgb += tick*half3(.54,.58,.51)*.65;
                alpha = saturate(alpha+tick*.38);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,rgb,unity_FogColor.rgb*alpha);
                // The two curved walls displace the transmitted image by a few
                // pixels. Only the outer face transmits this already-fogged scene.
                float2 screenUV = i.screen.xy/i.screen.w;
                float2 slope = mul((float3x3)UNITY_MATRIX_V,n).xy;
                #if UNITY_UV_STARTS_AT_TOP
                    slope.y = -slope.y;
                #endif
                float scale = length(unity_ObjectToWorld._m00_m10_m20);
                float2 projection = float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11);
                float2 bend = slope*projection*(.021*scale/i.screen.w)*smoothstep(.025,.16,facing);
                half3 transmitted = tex2D(_AstralTankBackground,saturate(screenUV-bend)).rgb;
                half refraction = outer*(1-alpha)*(.74+.18*fresnel);
                rgb += transmitted*refraction;
                alpha += refraction;
                return half4(rgb,alpha);
            }
            ENDCG
        }
    }
}
