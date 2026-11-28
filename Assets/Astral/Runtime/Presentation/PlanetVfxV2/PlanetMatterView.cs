using UnityEngine;

namespace Astral
{
    // Each ability has its own construction and motion, not a recolored common ring.
    internal sealed class PlanetMatterView
    {
        readonly AstralPlanetEffectKind kind;
        readonly VfxMatter.VfxStrip boundary,edge;
        readonly VfxMatter.VfxStrip[] veils;
        readonly VfxMatter.VfxPart[][] solids;
        readonly VfxMatter.VfxPart[] clouds;
        readonly EarthFlightWake path;
        readonly Color tint;
        bool footprintBuilt;
        public PlanetMatterView(AstralPlanetEffectKind kind,Transform parent,Color tint)
        {
            this.kind=kind;this.tint=tint;
            bool cloud=kind==AstralPlanetEffectKind.Cloud,wave=kind==AstralPlanetEffectKind.Wave;
            int bands=cloud ? 0 : wave ? 5 : 3;
            veils=new VfxMatter.VfxStrip[bands];
            for(int i=0;i<bands;i++)
                veils[i]=wave ? VfxMatter.Water(parent,"Neptune / breaking crest "+i,25) : VfxMatter.Strip(parent,kind+" / material ribbon "+i,33,1);
            if(cloud || wave)
            {
                boundary=VfxMatter.Strip(parent,kind+" / exact area",65,0);
                edge=VfxMatter.Strip(parent,kind+" / surface crest",65,2);
            }
            int count=cloud ? 0 : kind==AstralPlanetEffectKind.Fear ? 3 : kind==AstralPlanetEffectKind.Missile ? 5 : 8;
            solids=new VfxMatter.VfxPart[count][];
            for(int i=0;i<count;i++)
            {
                string shape=kind==AstralPlanetEffectKind.Fear ? "fear-talon" : kind==AstralPlanetEffectKind.Missile && i==0 ? "comet-core" :
                    kind==AstralPlanetEffectKind.Wave ? "frost-shard" : "mineral-chip";
                solids[i]=VfxMatter.ShapeParts(shape,parent,kind+" / matter "+i);
            }
            int puffs=cloud ? 6 : 0;
            clouds=new VfxMatter.VfxPart[puffs];
            for(int i=0;i<puffs;i++) clouds[i]=VfxMatter.Vapor(parent,"Pluto / cold vapor "+i);
            if(kind==AstralPlanetEffectKind.Missile) path=new EarthFlightWake();
        }
        public void Draw(Vector3 point,Vector3 direction,float radius,float age,float duration)
        {
            float t=Mathf.Clamp01(age/Mathf.Max(.01f,duration));float fade=Mathf.Clamp01((1-t)*5);
            switch(kind)
            {
                case AstralPlanetEffectKind.Moon:return; // MoonSurfaceLight owns the actual spot and motes.
                case AstralPlanetEffectKind.Cloud:Cloud(point,radius,age,fade);break;
                case AstralPlanetEffectKind.Wave:Wave(point,radius,t);break;
                case AstralPlanetEffectKind.Missile:Missile(point,direction,age);break;
                case AstralPlanetEffectKind.Fear:Fear(point,age,fade);break;
            }
        }
        void Footprint(Vector3 point,float radius,Color shade,float fade,float lift=0)
        {
            // The source and its terrain stay fixed for the lifetime of these two effects.
            if(!footprintBuilt)
            {
                VfxMotion.Area(boundary,point,radius,.18f,shade,fade*.82f,.06f+lift);
                VfxMotion.Area(edge,point,radius,.055f,tint,fade*.58f,.075f+lift);
                footprintBuilt=true;
            }
            else
            {
                boundary.SetTint(shade,fade*.82f);edge.SetTint(tint,fade*.58f);
            }
        }
        void Cloud(Vector3 point,float radius,float age,float fade)
        {
            bool reduced=PlanetVfxStyle.Reduced;
            float phase=reduced ? 0 : age,spread=reduced ? 1 : VfxMotion.EaseOut(age/.48f);
            Footprint(point,radius,new Color(.19f,.085f,.23f,tint.a),fade);
            Quaternion face=VfxMotion.FaceCamera(point);
            for(int i=0;i<clouds.Length;i++)
            {
                if((reduced || tint.a<.99f) && i>3) { clouds[i].Visible(false);continue; }
                float angle=(i-1)*2.399963f+.15f*Mathf.Sin(phase*.72f+i);
                float distance=i==0 ? 0 : radius*(.44f+.065f*(i%3))*spread;
                float lift=i==0 ? .50f+(1-spread)*.40f : .27f+.10f*Mathf.Sin(phase*1.8f+i);
                Vector3 p=PlanetVfxStyle.Surface(point+VfxMotion.Radial(angle)*distance,lift);
                float width=i==0 ? radius*1.22f : 1.85f*(radius-distance);
                float height=i==0 ? 1.18f+(1-spread)*.38f : .92f+.18f*Mathf.Sin(phase+i);
                clouds[i].Pose(p,face,new Vector3(width*(.50f+.50f*spread),height,1));
                clouds[i].Set(tint,fade*(i==0 ? .84f : .72f),0,phase,i*2.72f);
            }
        }
        void Wave(Vector3 point,float radius,float t)
        {
            bool reduced=PlanetVfxStyle.Reduced;
            float r=radius*(reduced ? 1 : Mathf.Lerp(.37f,1,VfxMotion.EaseOut(t/.77f)));
            float height=reduced ? .42f : .32f+.65f*Mathf.Sin(Mathf.PI*Mathf.Pow(t,.7f));
            float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.58f,1,t));
            float altitude=Mathf.Max(0,point.y-PlanetVfxStyle.Surface(point,0).y-.06f);
            Footprint(point,radius,new Color(.06f,.12f,.22f,tint.a),fade,altitude);
            for(int i=0;i<veils.Length;i++)
            {
                var crest=veils[i];
                for(int j=0;j<crest.Count;j++)
                {
                    float s=j/(float)(crest.Count-1);
                    float a=(i+.90f*s)*2*Mathf.PI/veils.Length;
                    float curl=Mathf.Sin(Mathf.PI*s);
                    Vector3 radial=VfxMotion.Radial(a);
                    Vector3 foot=PlanetVfxStyle.Surface(point+radial*(r-.35f),.07f+altitude);
                    Vector3 lip=PlanetVfxStyle.Surface(point+radial*r,.11f+altitude+height*curl*(.80f+.2f*Mathf.Sin(s*9+i)));
                    crest.Point(j,(foot+lip)*.5f,(lip-foot)*.5f,curl);
                }
                crest.Upload(tint,fade,i*1.7f);
            }
            for(int i=0;i<solids.Length;i++)
            {
                if(reduced) { foreach(var part in solids[i]) part.Visible(false);continue; }
                Vector3 radial=VfxMotion.Radial(i*2.399f);Vector3 p=PlanetVfxStyle.Surface(point+radial*r*.85f,.15f+altitude+Mathf.Sin(t*Mathf.PI)*(.4f+i%3*.16f));
                foreach(var part in solids[i])
                {
                    part.Pose(p,Quaternion.FromToRotation(Vector3.up,(radial+Vector3.up*.65f).normalized),new Vector3(.21f,.40f,.2f));
                    part.Set(new Color(.46f,.76f,.93f,tint.a),fade,.18f);
                }
            }
        }
        void Missile(Vector3 point,Vector3 direction,float age)
        {
            bool reduced=PlanetVfxStyle.Reduced;direction=direction.sqrMagnitude>.001f ? direction.normalized : Vector3.forward;
            Quaternion rotation=Quaternion.FromToRotation(Vector3.up,direction);
            path.Sample(point);var camera=Camera.main;
            path.Draw(veils[0],camera,new Color(.065f,.18f,.24f,tint.a),reduced ? .14f : .24f,0,reduced);
            path.Draw(veils[1],camera,tint,reduced ? .076f : .125f,0,reduced);
            if(reduced) veils[2].Visible(false);
            else path.Draw(veils[2],camera,new Color(.84f,.98f,.85f,tint.a),.039f,.068f,false);
            for(int i=0;i<solids.Length;i++)
            {
                float a=(reduced ? 0 : age*5)+i*2.399f;
                Vector3 p=i==0 ? point : point-direction*.12f+rotation*(new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*.23f);
                foreach(var part in solids[i])
                {
                    part.Pose(p,rotation*Quaternion.Euler(0,a*Mathf.Rad2Deg,0),i==0 ? new Vector3(1.03f,1.46f,1.03f) : Vector3.one*.36f);
                    part.Set(i==0 ? new Color(.48f,.88f,.77f,tint.a) : new Color(.10f,.24f,.23f,tint.a),1,i==0 ? .48f : .05f);
                    if(reduced && i>0) part.Visible(false);
                }
            }
        }
        void Fear(Vector3 point,float age,float fade)
        {
            bool reduced=PlanetVfxStyle.Reduced;float enter=reduced ? 1 : VfxMotion.EaseOut(age/.14f);
            Quaternion face=VfxMotion.FaceCamera(point);
            for(int i=0;i<solids.Length;i++)
            {
                Vector3 p=point+face*new Vector3((i-1)*.24f,-.12f-Mathf.Abs(i-1)*.08f,0);
                foreach(var part in solids[i])
                {
                    part.Pose(p,face*Quaternion.Euler(0,0,(i-1)*-38),new Vector3(.7f,.85f,.8f)*enter);
                    part.Set(new Color(.64f,.28f,.41f,tint.a),fade,.20f);
                }
            }
            for(int i=0;i<veils.Length;i++)
            {
                for(int j=0;j<veils[i].Count;j++)
                {
                    float s=j/(float)(veils[i].Count-1);
                    Vector3 p=point+face*new Vector3((i-1)*.28f+Mathf.Sin(s*5+i)*.08f,s*.65f-.08f, .03f);
                    veils[i].Point(j,p,face*Vector3.right*(.055f*Mathf.Sin(s*Mathf.PI)),Mathf.Sin(s*Mathf.PI));
                }
                veils[i].Upload(tint,fade*.8f,i*3);if(reduced) veils[i].Visible(false);
            }
        }
    }
}
