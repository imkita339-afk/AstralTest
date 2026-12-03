Shader "Astral/Anomaly/Deck"
{
    // The sorting platform of the Waste Chute, laid over the terrain: three lanes of worn plates with a raised grating
    // walkway between them. uv is metres along and across the lanes; _Gap is the distance between lanes.
    Properties
    {
        [HideInInspector]_Deck("uv carrier",2D)="white" {}
        _Gap("Lane gap",Float)=7.5
        _Walk("Walkway half width",Float)=1
        _Radius("Radius",Float)=20
        _Plate("Plates",Color)=(.2,.23,.25,1)
        _Grate("Grating",Color)=(.42,.45,.44,1)
        _Edge("Walkway edge",Color)=(.78,.62,.25,1)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry+20"}
        Offset -2,-2
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        float _Gap,_Walk,_Radius;fixed4 _Plate,_Grate,_Edge;
        struct Input { float2 uv_Deck;float3 worldPos; };
        sampler2D _Deck;
        float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
        float noise(float2 p)
        {
            float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
        }
        // A thin line that keeps its weight at a distance instead of shimmering.
        float stripe(float x,float width) { float w=fwidth(x)+1e-4,d=abs(frac(x)-.5);float s=smoothstep(.5-width-w,.5-width+w,d);return lerp(s,width*2,saturate(w*1.6)); }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 p=IN.uv_Deck;
            float r=length(p);
            float ragged=noise(p*.9)*2.2+noise(p*3.1)*.6;
            clip(_Radius-ragged-r);
            float across=abs(p.y);
            float walk=abs(across-_Gap*.5);
            float on=1-smoothstep(_Walk-.03,_Walk+.03,walk);
            // Plates two metres long, staggered, each its own shade.
            float2 cell=float2(p.x/2.4,(p.y+_Gap*.5)/(_Gap*.25));cell.x+=floor(cell.y)*.37;
            float joint=max(stripe(cell.x+.5,.012),stripe(cell.y+.5,.016));
            float shade=.82+.36*hash(floor(cell)+3);
            float wear=noise(p*1.7)*.6+noise(p*7)*.4;
            float3 plate=_Plate.rgb*shade*(.8+.4*wear);
            plate=lerp(plate,float3(.3,.17,.09),smoothstep(.62,.8,noise(p*.8+7)*.7+noise(p*4)*.3)*.6);
            plate*=1-joint*.65;
            // Grating: bars both ways over the dark.
            float bars=max(stripe(p.x*2.6,.17),stripe(p.y*5.2,.15));
            float3 grate=lerp(float3(.03,.04,.04),_Grate.rgb*(.75+.4*wear),bars);
            float edge=smoothstep(.13,.07,abs(walk-_Walk+.07));
            float dashes=step(.28,frac(p.x*.55));
            grate=lerp(grate,_Edge.rgb*(.55+.5*wear),edge*dashes*.9);
            o.Albedo=lerp(plate,grate,on);
            o.Metallic=.35;o.Smoothness=lerp(.32+.22*wear,.4*bars,on);
            // A faint light rises through the grating.
            o.Emission=on*(1-bars)*float3(.05,.14,.07)*(.6+.4*sin(p.x*.5-_Time.y*.8));
            // Dark rim where the platform ends.
            float rim=smoothstep(1.2,.1,_Radius-ragged-r);
            o.Albedo*=1-rim*.6;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
