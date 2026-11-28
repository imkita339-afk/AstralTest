Shader "Astral/Nebula Cloud"
{
    Properties
    {
        _RimColor("Color",Color)=(.5,.2,1,1)
        _Phase("Animation",Float)=0
        _Opacity("Opacity",Float)=.4
        _InventoryOpening("Opening into the field",Range(0,1))=0
    }
    SubShader
    {
        Tags {"RenderType"="Transparent" "Queue"="Transparent+10"}
        Blend SrcAlpha One, One OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "NebulaNoise.cginc"
            float4 _RimColor;float _Phase,_Opacity,_InventoryOpening;
            struct v2f{float4 pos:SV_POSITION;float3 local:TEXCOORD0;float3 normal:TEXCOORD1;float3 view:TEXCOORD2;float2 plane:TEXCOORD3;};
            v2f vert(appdata_base v)
            {
                v2f o;v.vertex.xyz+=v.normal*(nebulaNoise(v.vertex.xyz*6+_Phase*.13)-.5)*.085;
                o.pos=UnityObjectToClipPos(v.vertex);o.local=v.vertex.xyz;
                o.plane=nebulaShellPlane(v.vertex.xyz);
                o.normal=UnityObjectToWorldNormal(v.normal);o.view=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float edge=1-saturate(dot(normalize(i.normal),normalize(i.view)));
                float band=smoothstep(.08,.83,edge)*(1-smoothstep(.78,1,edge));
                float3 p=i.local;
                float warp=nebulaNoise(p*4-float3(0,_Phase*.09,0));
                float gas=nebulaFbm(float3(p.x*6,p.y*12+p.x*3+warp*2,p.z*7+_Phase*.11));
                float fibers=1-smoothstep(.016,.11,abs(gas-.54));
                float bank=smoothstep(.32,.70,gas)*(.25+warp*.75);
                float shoulder=.5+.5*dot(normalize(p),normalize(float3(-.66,.64,-.30)));
                float alpha=band*bank*(.18+fibers*.65)*(.32+.88*shoulder)*_Opacity;
                float3 pearl=lerp(_RimColor.rgb,float3(.85,.73,1),.42);
                if(_InventoryOpening>0)
                {
                    float seam=nebulaSeam(i.plane,_InventoryOpening,gas);
                    float strength=smoothstep(0,.22,_InventoryOpening);
                    alpha*=lerp(1,smoothstep(-.08,.06,seam),strength);
                    alpha+=strength*exp2(-abs(seam-.09)*12)*bank*(.24+fibers*.72)*_Opacity;
                }
                return float4(lerp(_RimColor.rgb,pearl,fibers),alpha);
            }
            ENDCG
        }
    }
}
