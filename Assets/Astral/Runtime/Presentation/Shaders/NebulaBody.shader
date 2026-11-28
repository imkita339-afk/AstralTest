Shader "Astral/Nebula Body"
{
    Properties
    {
        _CoreColor("Core",Color)=(.013,.007,.038,1)
        _NebulaColor("Cloud",Color)=(.35,.10,.8,1)
        _RimColor("Edge",Color)=(.55,.3,1,1)
        _Phase("Animation",Float)=0
        _InventoryOpening("Opening into the field",Range(0,1))=0
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "NebulaNoise.cginc"
            float4 _CoreColor,_NebulaColor,_RimColor;
            float _Phase,_InventoryOpening;
            struct v2f {float4 pos:SV_POSITION;float3 local:TEXCOORD0;float3 normal:TEXCOORD1;float3 view:TEXCOORD2;float3 localView:TEXCOORD3;float2 plane:TEXCOORD4;};
            v2f vert(appdata_base v)
            {
                v2f o;
                float wobble=(nebulaNoise(v.vertex.xyz*5+float3(0,_Phase*.4,0))-.5)*.055;
                v.vertex.xyz+=v.normal*wobble;
                o.pos=UnityObjectToClipPos(v.vertex);o.local=v.vertex.xyz;
                float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);o.view=_WorldSpaceCameraPos-world;
                o.localView=ObjSpaceViewDir(v.vertex);
                o.plane=nebulaShellPlane(v.vertex.xyz);
                return o;
            }
            // Object-space projection keeps the pinpoints embedded when the camera orbits.
            float starField(float2 coord, float seed)
            {
                float2 cell=floor(coord);
                float pick=nebulaHash(float3(cell,seed));
                float2 center=.25+.5*float2(nebulaHash(float3(cell,seed+2)),nebulaHash(float3(cell,seed+5)));
                float d=length(frac(coord)-center);
                float footprint=clamp(length(fwidth(coord))*.42,.018,.34);
                float radius=lerp(.048,.103,pick);
                return step(.82,pick)*(1-smoothstep(max(0,radius-footprint),radius+footprint,d))*radius/(radius+footprint);
            }
            half4 frag(v2f i):SV_Target
            {
                float3 p=i.local;
                float3 n=normalize(p);
                float facing=saturate(dot(normalize(i.normal),normalize(i.view)));
                float limb=1-facing;
                // A second bank of gas sits inside the skin. Its parallax is strongest
                // through the middle and vanishes where the line of sight grazes the shell.
                float3 inner=p-normalize(i.localView)*(.14*facing);
                float drift=_Phase*.08;
                float depth=nebulaFbm(inner*5.8+float3(drift,inner.x*2.5,7));
                float warp=nebulaNoise(p*3.8+float3(0,drift,5));
                float3 flow=float3(p.x*4.2+p.z*.8,p.y*8.5+p.x*2.8+p.z*p.z*4+warp*1.3,p.z*5.1-drift);
                float gas=nebulaFbm(flow);
                float filament=1-smoothstep(.025,.16,abs(gas-.54));
                float grains=nebulaNoise(flow*3.6);
                float face=smoothstep(.28,.86,n.z)*(1-smoothstep(.18,.72,abs(n.y)));
                float bank=smoothstep(.36,.70,gas)*(.25+.75*limb)*(1-.70*face);
                float light=.5+.5*dot(n,normalize(float3(-.60,.72,-.34)));
                float3 pearl=lerp(_RimColor.rgb,float3(.86,.76,1),.51);
                float3 indigo=lerp(_NebulaColor.rgb,float3(.21,.095,.44),.55);
                float3 color=_CoreColor.rgb+indigo*(.06+.35*smoothstep(.36,.76,depth))*(1-.66*face);
                float cloudBelt=smoothstep(.08,.59,limb)*(.39+.61*light)*(1-.68*face);
                color+=_NebulaColor.rgb*bank*(.22+filament*.39);
                color+=lerp(indigo,pearl,.45)*cloudBelt*filament*(.30+.65*grains);
                color+=pearl*pow(limb,2.2)*(.12+.60*filament+grains*.24)*(.35+.9*light);
                float3 weights=pow(abs(n),4);
                weights/=max(.001,weights.x+weights.y+weights.z);
                float stars=dot(weights,float3(starField(p.yz*22,1),starField(p.zx*22,4),starField(p.xy*22,9)));
                color+=pearl*stars*(1.05+.60*bank)*(1-.46*face);
                if(_InventoryOpening>0)
                {
                    float edge=nebulaSeam(i.plane,_InventoryOpening,gas);
                    float strength=smoothstep(0,.22,_InventoryOpening);
                    float hollow=(1-smoothstep(-.07,.085,edge))*strength;
                    // Sample the far end of the view ray through the sphere. Gas on
                    // that wall slides behind the lip as the eye crosses the shell.
                    float3 ray=normalize(i.localView);
                    float3 rear=p-ray*(2*max(0,dot(p,ray)));
                    float farGas=nebulaFbm(rear*5.5+float3(1,drift,3));
                    float3 interior=_CoreColor.rgb*.72+indigo*(.055+.33*smoothstep(.39,.73,farGas));
                    color=lerp(color,interior,hollow);
                    float fold=exp2(-abs(edge)*13);
                    float strand=1-smoothstep(.012,.085,abs(edge-.065*(gas-.4)));
                    color+=strength*(indigo*fold*(.30+grains*.70)
                        +lerp(_NebulaColor.rgb,pearl,filament)*strand*(.18+.60*filament));
                }
                return float4(color,1);
            }
            ENDCG
        }
    }
    Fallback "Unlit/Color"
}
