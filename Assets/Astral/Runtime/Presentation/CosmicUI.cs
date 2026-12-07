using System;
using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Independent, cached UI layers. No screenshot of the concept is used in the game.
    internal sealed class CosmicUI : IDisposable
    {
        public readonly Texture2D Fragment, ResourceShell, MapShell, Star, Disc, Planet, Shard, ShardOutline,FieldShell,Flow,ResourceCloud,DashedRing,Ring;
        // Item VFX: a ray-free soft halo, thin diffraction spikes and a feathered light ring.
        public readonly Texture2D Halo, Spikes, SoftRing;
        public readonly Texture2D LinkedPlanets,OpenPlanetLink;
        Material livingMaterial,panelMaterial,connectionMaterial;
        readonly Dictionary<(Color,Color),Texture2D> connectionTextures=new Dictionary<(Color,Color),Texture2D>();
        readonly Texture2D artistField,artistAtlas,artistPlanet;
        public readonly Texture2D RoomGlyphs;
        readonly Texture2D[] resourceFull=new Texture2D[2],resourceEmpty=new Texture2D[2],resourceMask=new Texture2D[2];
        readonly RenderTexture[] living=new RenderTexture[6];
        readonly float[,] fillHeights=new float[3,101];
        static readonly Color[] livingTints={Color.white,Color.white,new Color(.08f,.95f,.35f),new Color(.03f,.7f,1),new Color(1,.08f,.16f)};
        int renderedFrame=-1;
        public Texture LivingField => living[0] ? living[0] : FieldShell;
        public Texture LivingMap => living[1] ? living[1] : MapShell;
        // The painted map occupies an off-centre part of its atlas cell, including its soft halo.
        Rect PanelUV => artistAtlas && living[1] ? Rect.MinMaxRect(.06f,.135f,.865f,.91f) : new Rect(0,0,1,1);
        public Texture HealthCloud => living[2] ? living[2] : resourceFull[0] ? resourceFull[0] : ResourceCloud;
        public Texture FlowCloud => living[3] ? living[3] : resourceFull[1] ? resourceFull[1] : ResourceCloud;
        public Texture DashCloud => living[4] ? living[4] : ResourceCloud;
        public Texture PlanetSurface => living[5] ? living[5] : Planet;
        public static readonly Color Violet=new Color(.68f,.42f,1);
        internal static Rect AttributeUv(Core.AttributeKind kind) =>
            kind==Core.AttributeKind.Gravis ? new Rect(0,.5f,.5f,.5f) : kind==Core.AttributeKind.Reson ? new Rect(.5f,.5f,.5f,.5f) :
            kind==Core.AttributeKind.Totum ? new Rect(0,0,.5f,.5f) : new Rect(.5f,0,.5f,.5f);
        public CosmicUI()
        {
            RoomGlyphs=Resources.Load<Texture2D>("Map/RoomGlyphs");
            artistField=Resources.Load<Texture2D>("UI/nebula-field-v2");artistAtlas=Resources.Load<Texture2D>("UI/nebula-atlas-v2");
            artistPlanet=Resources.Load<Texture2D>("UI/nebula-planet-v2");
            for(int i=0;i<2;i++)
            {
                string path="UI/nebula-"+(i==0 ? "hp" : "mp")+"-";
                resourceFull[i]=Resources.Load<Texture2D>(path+"full");
                resourceEmpty[i]=Resources.Load<Texture2D>(path+"empty");
                resourceMask[i]=Resources.Load<Texture2D>(path+"shape-mask");
            }
            Fragment=artistField ? artistField : Cloud(768,640,false); ResourceShell=Cloud(512,192,false); MapShell=Cloud(320,320,true);
            Disc=Make(96,96,(x,y)=>new Color(1,1,1,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.83f,1,Mathf.Sqrt(x*x+y*y)))));
            LinkedPlanets=PlanetLinkMark(true);OpenPlanetLink=PlanetLinkMark(false);
            DashedRing=Make(256,256,(x,y)=>
            {
                float radius=Mathf.Sqrt(x*x+y*y),phase=Mathf.Repeat(Mathf.Atan2(y,x)/(2*Mathf.PI)*24,1);
                return new Color(1,1,1,Mathf.Clamp01((.019f-Mathf.Abs(radius-.96f))*180)*(phase<.52f ? 1 : 0));
            });
            Ring=Make(128,128,(x,y)=>new Color(1,1,1,Mathf.Clamp01((.022f-Mathf.Abs(Mathf.Sqrt(x*x+y*y)-.94f))*100)));
            Halo=Make(96,96,(x,y)=>{ float r2=x*x+y*y;return new Color(1,1,1,r2>=1 ? 0 : Mathf.Exp(-r2*4.2f)*(1-r2)); });
            Spikes=Make(128,128,(x,y)=>
            {
                float r=Mathf.Sqrt(x*x+y*y);if(r>=1) return Color.clear;
                float along=Mathf.Pow(1-r,2.2f),thin=Mathf.Exp(-Mathf.Abs(x)*90)+Mathf.Exp(-Mathf.Abs(y)*90);
                return new Color(1,1,1,Mathf.Clamp01(thin*along*.9f+Mathf.Exp(-r*r*90)*.6f));
            });
            SoftRing=Make(192,192,(x,y)=>{ float d=Mathf.Sqrt(x*x+y*y)-.86f;return new Color(1,1,1,Mathf.Exp(-d*d*260)*(d<.12f ? 1 : 0)); });
            FieldShell=Cloud(512,512,true);
            ResourceCloud=Cloud(256,256,false);
            for(int layer=0;layer<3;layer++)
            {
                var separate=layer<2 ? resourceMask[layer] : null;
                int side=separate ? separate.width : artistAtlas ? artistAtlas.width/2 : 256;
                var pixels=separate ? separate.GetPixels() : artistAtlas ? artistAtlas.GetPixels(layer==1 ? side : 0,layer<2 ? side : 0,side,side) : null;
                float[] rows=new float[side];float total=0;
                for(int y=0;y<side;y++) for(int x=0;x<side;x++)
                    { float weight=pixels!=null ? pixels[y*side+x].a : Mathf.Clamp01(Field(new Vector2(x/(side-1f),y/(side-1f)))*40);rows[y]+=weight;total+=weight; }
                for(int ratio=1;ratio<100;ratio++)
                {
                    float area=0;int row=0;
                    while(row<side-1 && area<total*ratio/100f) area+=rows[row++];
                    fillHeights[layer,ratio]=row/(side-1f);
                }
                fillHeights[layer,100]=1;
            }
            var panelShader=Resources.Load<Shader>("InventoryPanel");
            if(panelShader && panelShader.isSupported) panelMaterial=new Material(panelShader){hideFlags=HideFlags.HideAndDontSave};
            var connectionShader=Resources.Load<Shader>("InventoryConnection");
            if(connectionShader && connectionShader.isSupported) connectionMaterial=new Material(connectionShader){hideFlags=HideFlags.HideAndDontSave};
            var shader=Resources.Load<Shader>("LivingCosmicUI");
            if(shader && shader.isSupported)
            {
                livingMaterial=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                int[] sizes={768,384,384,256,128,384};
                for(int i=0;i<living.Length;i++) { living[i]=new RenderTexture(sizes[i],sizes[i],0,RenderTextureFormat.ARGB32){hideFlags=HideFlags.HideAndDontSave};living[i].Create(); }
            }
            Flow=Make(128,128,(x,y)=> { float n=Mathf.PerlinNoise(9+Mathf.Sin(x*Mathf.PI)*2,17+Mathf.Cos(y*Mathf.PI)*2);return new Color(.24f+n*.3f,.08f+n*.12f,.45f+n*.3f,n*.25f); });Flow.wrapMode=TextureWrapMode.Repeat;
            Star=Make(96,96,(x,y)=>
            {
                float r=Mathf.Sqrt(x*x+y*y), glow=Mathf.Exp(-r*5);
                float core=Mathf.Exp(-r*r*60), rays=Mathf.Exp(-Mathf.Min(Mathf.Abs(x),Mathf.Abs(y))*65)*Mathf.Exp(-r*6);
                return new Color(1,1,1,Mathf.Clamp01(glow*.55f+core+rays*.65f));
            });
            Planet=artistPlanet ? artistPlanet : Make(160,160,(x,y)=>
            {
                float r2=x*x+y*y;
                if(r2>1) return Color.clear;
                float z=Mathf.Sqrt(1-r2), noise=Mathf.PerlinNoise(x*4+12,y*4+8);
                float bands=.5f+.5f*Mathf.Sin(y*15+noise*5+x*3);
                Color c=Color.Lerp(new Color(.66f,.15f,.035f),new Color(1,.65f,.22f),bands);
                float light=.2f+.9f*Mathf.Max(0,Vector3.Dot(new Vector3(x,-y,z),new Vector3(-.5f,.6f,.7f).normalized));
                c*=light; c+=new Color(.8f,.25f,.04f)*Mathf.Pow(1-z,5)*.65f;
                c.a=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,1,r2)); return c;
            });
            Shard=Make(96,64,(x,y)=>
            {
                float d=Mathf.Abs(x*.8f+y*.3f)+Mathf.Abs(y)*.9f;
                float shine=Mathf.Clamp01(.4f-y*.4f-x*.2f);
                return new Color(1,.12f+shine*.24f,.2f+shine*.22f,Mathf.Clamp01((.76f-d)*14));
            });
            ShardOutline=Make(96,64,(x,y)=>
            {
                float d=Mathf.Abs(x*.8f+y*.3f)+Mathf.Abs(y)*.9f;
                return new Color(.9f,.24f,.4f,Mathf.Clamp01(1-Mathf.Abs(d-.71f)*22));
            });
        }
        float FillHeight(int layer,float fraction)
        {
            float ratio=Mathf.Clamp01(fraction)*100;
            int low=Mathf.FloorToInt(ratio);
            return Mathf.Lerp(fillHeights[layer,low],fillHeights[layer,Mathf.Min(100,low+1)],ratio-low);
        }
        public void Animate(float time,bool reduced,bool fieldVisible,float health,float flow,float dash,float healthTrail=0,float hitStrength=0)
        {
            if(!livingMaterial || renderedFrame==Time.frameCount) return;
            renderedFrame=Time.frameCount;
            var old=RenderTexture.active;
            livingMaterial.SetFloat("_Clock",reduced ? 0 : time);livingMaterial.SetFloat("_Motion",reduced ? 0 : 1);
            livingMaterial.SetVector("_HealthHit", new Vector4(hitStrength,FillHeight(0,Mathf.Max(health,healthTrail)),Mathf.InverseLerp(.30f,.12f,health),0));
            for(int i=0;i<living.Length;i++)
            {
                if((i==0 || i==5) && !fieldVisible) continue;
                int layer=i>=2 && i<=4 ? i-2 : 0;
                float level=FillHeight(layer,i==2 ? health : i==3 ? flow : i==4 ? dash : 1);
                Vector4 rect=i==0 || i==5 ? new Vector4(0,0,1,1) : i==1 ? new Vector4(.5f,0,.5f,.5f) : i==2 ? new Vector4(0,.5f,.5f,.5f) : i==3 ? new Vector4(.5f,.5f,.5f,.5f) : new Vector4(0,0,.5f,.5f);
                livingMaterial.SetVector("_UVRect",artistAtlas || i==0 ? rect : new Vector4(0,0,1,1));
                livingMaterial.SetFloat("_Resource",i>=2 && i<=4 ? i-1 : 0);livingMaterial.SetFloat("_KeepAlpha",i==5 ? 1 : 0);
                livingMaterial.SetFloat("_Fill",level);livingMaterial.SetColor("_Tint",i<livingTints.Length ? livingTints[i] : Color.white);
                bool separated=i>=2 && i<=3 && resourceFull[i-2] && resourceEmpty[i-2] && resourceMask[i-2];
                livingMaterial.SetFloat("_Separated",separated ? 1 : 0);
                if(separated)
                {
                    livingMaterial.SetVector("_UVRect",new Vector4(0,0,1,1));
                    livingMaterial.SetTexture("_EmptyTex",resourceEmpty[i-2]);livingMaterial.SetTexture("_ShapeTex",resourceMask[i-2]);
                }
                Graphics.Blit(separated ? resourceFull[i-2] : i==5 ? Planet : i==0 ? artistField ? artistField : FieldShell : artistAtlas ? artistAtlas : i==1 ? MapShell : ResourceCloud,living[i],livingMaterial);
            }
            RenderTexture.active=old;
        }
        static Texture2D PlanetLinkMark(bool linked)
        {
            var shade=new Color(.055f,.04f,.10f);
            var line=linked ? CosmicVisuals.Mint : new Color(.83f,.79f,.91f);
            return Make(112,64,(x,y)=>
            {
                // Mirror one chevron into both halves. Closing its inner stroke joins the diamonds.
                var p=new Vector2(Mathf.Abs(x)*2.8f,Mathf.Abs(y)*1.6f);
                var corner=new Vector2(1,1);
                var outerEdge=new Vector2(1,-1);
                float t=Mathf.Clamp01(Vector2.Dot(p-corner,outerEdge)*.5f);
                float distance=Vector2.Distance(p,corner+t*outerEdge);
                if(linked) distance=Mathf.Min(distance,Vector2.Distance(p,corner*Mathf.Clamp01(Vector2.Dot(p,corner)*.5f)));
                float stroke=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.22f,distance));
                float backing=.83f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,1,x*x+y*y)));
                var color=Color.Lerp(shade,line,stroke);
                color.a=Mathf.Lerp(backing,1,stroke);
                return color;
            });
        }
        static Texture2D Make(int w,int h,Func<float,float,Color> pixel)
        {
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) pixels[y*w+x]=pixel(x/(w-1f)*2-1,y/(h-1f)*2-1);
            texture.SetPixels(pixels); texture.Apply(false,true); return texture;
        }
        // Shared by the visible alpha and the hit test, including the irregular edge.
        public static float Field(Vector2 uv,bool square=false)
        {
            float x=uv.x*2-1,y=uv.y*2-1;
            float power=square ? 10 : 2.8f;
            float shape=Mathf.Pow(Mathf.Pow(Mathf.Abs(x),power)+Mathf.Pow(Mathf.Abs(y),power),1/power);
            float noise=(Mathf.PerlinNoise(x*3.5f+7,y*3.5f+17)-.5f)*.14f+(Mathf.PerlinNoise(x*11+30,y*11+20)-.5f)*.035f;
            return .87f+noise-shape;
        }
        public static bool Contains(Rect rect,Vector2 p) => rect.Contains(p) && Field(new Vector2((p.x-rect.x)/rect.width,1-(p.y-rect.y)/rect.height))>.025f;
        static Texture2D Cloud(int width,int height,bool square)
        {
            return Make(width,height,(x,y)=>
            {
                float f=Field(new Vector2((x+1)*.5f,(y+1)*.5f),square);
                float gas=Mathf.PerlinNoise(x*13+19,y*13+4)*Mathf.PerlinNoise(x*31+9,y*31+28);
                float rim=Mathf.Exp(-Mathf.Abs(f)*110), mist=Mathf.Exp(-Mathf.Abs(f)*23)*gas;
                Color c=Color.Lerp(new Color(.018f,.014f,.047f),new Color(.38f,.14f,.65f),Mathf.Clamp01(mist*1.8f));
                c=Color.Lerp(c,new Color(.8f,.57f,1),rim*(.45f+gas));
                float speck=Mathf.PerlinNoise(x*190+73,y*190+29);
                if(f>.04f && speck>.86f) c=Color.Lerp(c,new Color(.61f,.53f,.86f),(speck-.86f)*5);
                c.a=f>0 ? .97f : Mathf.Clamp01(mist*2+rim*.7f); return c;
            });
        }
        public void DrawPanel(Rect rect,Color tint)
        {
            Rect uv=PanelUV;
            if(panelMaterial)
            {
                panelMaterial.SetVector("_PanelUv",new Vector4(uv.x,uv.y,uv.width,uv.height));
                panelMaterial.SetVector("_Corner",new Vector4(Mathf.Min(.30f,44/rect.width),Mathf.Min(.30f,44/rect.height),0,0));
                panelMaterial.SetColor("_PanelTint",tint);
                Graphics.DrawTexture(rect,LivingMap,panelMaterial);
            }
            else
            {
                var before=GUI.color;GUI.color=tint;
                GUI.DrawTextureWithTexCoords(rect,LivingMap,uv);
                GUI.color=before;
            }
        }
        public void DrawConnection(Vector2 start,Vector2 end,Vector2 viewport,Color from,Color to,float thickness,Color tint)
        {
            if(!connectionMaterial) return;
            Vector2 delta=end-start;
            float length=delta.magnitude;
            if(length<.5f) return;
            Vector2 direction=delta/length;
            Vector2 extent=new Vector2(Mathf.Abs(direction.y),Mathf.Abs(direction.x))*(thickness*.5f);
            Vector2 min=Vector2.Max(Vector2.zero,Vector2.Min(start,end)-extent);
            Vector2 max=Vector2.Min(viewport,Vector2.Max(start,end)+extent);
            if(max.x<=min.x || max.y<=min.y) return;

            // Draw in the field's GUI coordinates and rotate the texture lookup inside the clipped rect.
            Vector2 size=max-min;
            connectionMaterial.SetVector("_StrokeRect",new Vector4(min.x-start.x,max.y-start.y,size.x,-size.y));
            connectionMaterial.SetVector("_StrokeAxes",new Vector4(direction.x,direction.y,1/length,1/thickness));
            connectionMaterial.SetColor("_StrokeTint",tint);
            Graphics.DrawTexture(new Rect(min,size),ConnectionTexture(from,to),connectionMaterial);
        }
        Texture2D ConnectionTexture(Color from,Color to)
        {
            if(connectionTextures.TryGetValue((from,to),out var texture)) return texture;
            // One continuous, filtered stroke even when the gap is only a few screen pixels.
            texture=Make(96,32,(x,y)=>
            {
                float along=(x+1)*.5f;
                float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.88f,along));
                Color tint=Color.Lerp(from,to,blend);
                float arch=1-x*x;
                float distance=Mathf.Abs(y+.34f*arch)/Mathf.Lerp(.56f,1,arch);
                float core=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.40f,distance));
                float halo=Mathf.Exp(-distance*distance*6);
                tint.a=core+.24f*halo*(1-core);
                return tint;
            });
            connectionTextures.Add((from,to),texture);
            return texture;
        }
        public void Dispose()
        {
            foreach(var texture in connectionTextures.Values) UnityEngine.Object.Destroy(texture);
            foreach(var texture in new[]{Fragment,ResourceShell,MapShell,Star,Disc,Planet,Shard,ShardOutline,FieldShell,Flow,ResourceCloud,DashedRing,Ring,Halo,Spikes,SoftRing,LinkedPlanets,OpenPlanetLink}) if(texture && texture!=artistField && texture!=artistAtlas && texture!=artistPlanet) UnityEngine.Object.Destroy(texture);
            foreach(var texture in living) if(texture) { texture.Release();UnityEngine.Object.Destroy(texture); }
            if(livingMaterial) UnityEngine.Object.Destroy(livingMaterial);
            if(panelMaterial) UnityEngine.Object.Destroy(panelMaterial);
            if(connectionMaterial) UnityEngine.Object.Destroy(connectionMaterial);
        }
    }
}
