Shader "Astral/Encounter Shell"
{
    Properties { [HideInInspector] _Finish("Surface family",Float)=0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        #include "CemeteryPolish/Shaders/StellarMatterNoise.cginc"
        float _Finish;
        struct Input {float4 color:COLOR;float3 partPos;float3 partNormal;};
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);o.color=v.color;o.partPos=v.vertex.xyz;o.partNormal=v.normal;
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float3 ink=IN.color.rgb;
            o.Albedo=ink;o.Metallic=IN.color.a*.66;o.Smoothness=.26+IN.color.a*.38;o.Emission=ink*.055;
            if(_Finish>.5)
            {
                float3 p=IN.partPos,n=normalize(IN.partNormal);
                float grain=matterCloud(p*17+float3(3,9,0));
                if(_Finish<1.5)
                {
                    float stria=.5+.5*sin(p.z*65+p.x*22+grain*8);
                    o.Albedo=ink*(.76+.37*grain+.10*stria);o.Metallic=.09;
                    o.Smoothness=.32+grain*.21;
                    o.Emission=ink*(.21+.13*saturate(n.y))+(IN.color.a<.055 ? ink*.62 : 0);
                    if(IN.color.a>.115 && IN.color.a<.135)
                    {
                        float spots=smoothstep(.59,.76,matterNoise(p*44));
                        o.Albedo=lerp(o.Albedo,o.Albedo*float3(.66,.56,.80),spots*saturate(n.y));
                    }
                }
                else
                {
                    float seam=.5+.5*sin(dot(p,float3(105,39,21))+grain*5.5);
                    o.Albedo=ink*(.83+.23*grain+.04*seam);o.Metallic=.27+IN.color.a*.20;
                    o.Smoothness=.31+IN.color.a*.23;
                    bool lens=ink.r>.91 && ink.g>.54 && IN.color.a<.51;
                    o.Emission=ink*(lens ? .98 : .16+.11*saturate(n.y));
                }
            }
        }
        ENDCG
    }
    Fallback "Diffuse"
}
