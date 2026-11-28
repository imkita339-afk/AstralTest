Shader "Astral/Environment/Waste tank suspension"
{
    Properties
    {
        [HideInInspector] _RequiresVesselSpace ("Per-vessel rendering", Float) = 1
        _MainTex ("Cloud, filaments and streaks", 2D) = "gray" {}
        _BumpMap ("Mineral micro-normal", 2D) = "bump" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent-40" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex SuspensionVert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "WasteTankOptics.cginc"

            TankVertex SuspensionVert(appdata_base v)
            {
                float t=TankTime();
                float h=v.vertex.y;
                float a=TankCurrentAngle(h,t);
                v.vertex.xz=TankRotate(v.vertex.xz,a);
                v.normal.xz=TankRotate(v.normal.xz,a);
                float suspended=smoothstep(.43,.72,h)*(1-smoothstep(1.29,1.44,h));
                v.vertex.y+=suspended*.073*sin(t*1.16+h*3.4+v.vertex.x*2);
                return TankVert(v);
            }

            half4 frag(TankVertex i) : SV_Target
            {
                half plume=step(3.5,i.uv.y);
                half bubble=step(1.5,i.uv.y)*(1-plume);
                // Gas at the top dissolves as the wave trough crosses it.
                half submerged = smoothstep(0,.032,TankSurfaceHeight(i.vessel.xz,TankTime())-i.vessel.y);
                half3 view=normalize(_WorldSpaceCameraPos-i.world);
                half3 light=normalize(UnityWorldSpaceLightDir(i.world));
                float2 uv=i.vessel.xy*1.78+i.vessel.z*float2(.68,.23);
                half cloud=tex2D(_MainTex,uv).r;
                half2 bump=UnpackNormal(tex2D(_BumpMap,uv)).xy;
                half3 n=normalize(i.normal+half3(bump.x,0,bump.y)*.2);
                half rim=pow(1-saturate(dot(n,view)),2.1);
                half incidence=saturate(dot(n,light)*.5+.5);
                half sparkle=pow(saturate(dot(reflect(-view,n),light)),68);
                half3 mineral=lerp(half3(.19,.38,.13),half3(.74,.85,.32),cloud*.4+incidence*.6)+rim*.12;
                half3 gas=half3(.39,.66,.36)+rim*half3(.41,.35,.21);
                half alpha=lerp(.73,.10+.67*rim,bubble);
                half softness=saturate(1-abs(i.uv.y-4.5)*2);
                half filaments=tex2D(_MainTex,uv*.76+float2(0,-_Time.y*.012)).g;
                alpha=lerp(alpha,softness*(.10+.34*cloud+.24*filaments),plume);
                mineral=lerp(mineral,half3(.38,.69,.36)+filaments*half3(.31,.27,.06),plume);
                half3 rgb=lerp(mineral,gas,bubble)*alpha+sparkle*.68*bubble;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,rgb,unity_FogColor.rgb*alpha);
                return half4(rgb,alpha)*submerged;
            }
            ENDCG
        }
    }
}
