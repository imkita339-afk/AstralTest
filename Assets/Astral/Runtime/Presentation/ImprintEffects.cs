using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // One shared pigment per motif. Transient seals, tracers and target brands reuse the same small pool.
    internal sealed class ImprintEffects : MonoBehaviour
    {
        internal static readonly Color Iris=new Color(.69f,.32f,1), Ice=new Color(.28f,.86f,1), Gold=new Color(1,.58f,.18f);
        enum Motif { Seal, Brand, Bolt }
        static readonly Stack<ImprintEffects> pool=new Stack<ImprintEffects>();
        static readonly Dictionary<(ulong,Transform),ImprintEffects> brands=new Dictionary<(ulong,Transform),ImprintEffects>();
        static Material ribbon,seal,brand;
        static Mesh quad;
        static readonly int Ink=Shader.PropertyToID("_Ink"), Life=Shader.PropertyToID("_Life");
        MaterialPropertyBlock block;
        MeshRenderer face;
        LineRenderer beam;
        Transform follow;
        (ulong,Transform) brandKey;
        Vector3 start,end,offset;
        Color tint;
        float began,lifetime,size;
        Motif motif;
        void Awake() { block=new MaterialPropertyBlock(); }

        static Material Material(ref Material material,int mode)
        {
            if(material) return material;
            material=new Material(Resources.Load<Shader>("PlanetVfxV2/ImprintEnergy")){hideFlags=HideFlags.DontSave};
            material.SetFloat("_Mode",mode); return material;
        }
        internal static LineRenderer Thread(string name,Transform parent,Color color,float width,int samples)
        {
            var line=PlanetVfxStyle.Line(name,parent,color,width);
            line.sharedMaterial=Material(ref ribbon,0); line.positionCount=samples;
            line.numCornerVertices=1; line.numCapVertices=3; line.alignment=LineAlignment.View;
            line.widthCurve=AnimationCurve.EaseInOut(0,1,1,.28f);
            line.widthMultiplier=width;
            return line;
        }
        static Mesh Tile()
        {
            if(quad) return quad;
            quad=new Mesh{name="Imprint seal tile"};
            quad.vertices=new[]{new Vector3(-1,-1),new Vector3(1,-1),new Vector3(1,1),new Vector3(-1,1)};
            quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            quad.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            quad.triangles=new[]{0,2,1,0,3,2}; quad.UploadMeshData(true);
            return quad;
        }
        static ImprintEffects Take(Motif mode,Vector3 at,Color color,float radius,float duration)
        {
            ImprintEffects fx=null;
            while(pool.Count>0 && !fx) fx=pool.Pop();
            if(!fx)
            {
                var go=new GameObject("Imprint effect"){layer=2};
                fx=go.AddComponent<ImprintEffects>();
                go.AddComponent<MeshFilter>().sharedMesh=Tile();
                fx.face=go.AddComponent<MeshRenderer>(); fx.face.shadowCastingMode=ShadowCastingMode.Off; fx.face.receiveShadows=false;
                fx.beam=Thread("Discharge",go.transform,Color.white,.20f,2);
            }
            fx.motif=mode; fx.start=at; fx.tint=color; fx.lifetime=duration; fx.size=radius; fx.began=Time.time;
            fx.transform.position=at; fx.transform.localScale=Vector3.one;
            fx.face.enabled=mode!=Motif.Bolt; fx.beam.enabled=mode==Motif.Bolt;
            if(fx.face.enabled) fx.face.sharedMaterial=mode==Motif.Brand ? Material(ref brand,2) : Material(ref seal,1);
            fx.gameObject.SetActive(true); return fx;
        }
        static Color Pigment(AstralPlayer owner,Color c) { c.a=PlanetVfxStyle.Opacity(owner); return c; }

        internal static void Stamp(AstralPlayer owner,Vector3 ground,float radius,Color color)
        {
            color=Pigment(owner,color); if(color.a<.01f) return;
            Vector3 normal=SectorWorld.Instance ? SectorWorld.Instance.SurfaceNormal(ground) : Vector3.up;
            var fx=Take(Motif.Seal,ground+normal*.065f,color,radius,.52f);
            fx.transform.rotation=Quaternion.FromToRotation(Vector3.forward,normal);
            fx.Paint(0);
        }
        internal static void Brand(AstralPlayer owner,Transform target,Vector3 hit,float seconds)
        {
            if(!owner.IsOwner || !target) return;
            var key=(owner.NetworkObjectId,target);
            if(!brands.TryGetValue(key,out var fx) || !fx)
            {
                fx=Take(Motif.Brand,hit,Ice,.20f,seconds);
                brands[key]=fx; fx.brandKey=key; fx.follow=target;
            }
            float lift=.80f;
            if(target.TryGetComponent<AstralEnemy>(out var quarry) && quarry.NearestBody(hit,out _,out float radius))
                lift=Mathf.Max(lift,radius+.54f);
            fx.began=Time.time; fx.offset=hit-target.position+Vector3.up*lift; fx.Paint(0);
        }
        internal static void ClearBrands(ulong owner)
        {
            foreach(var pair in brands) if(pair.Key.Item1==owner && pair.Value)
                pair.Value.began=Time.time-pair.Value.lifetime;
        }
        internal static void Crack(AstralPlayer owner,Vector3 at,Vector3 dir)
        {
            Color c=Pigment(owner,Ice);
            if(c.a>.02f) AttackImpactVfx.Hit(at,dir,c,owner.IsOwner ? .80f : .52f);
        }
        internal static void Attack(AstralPlayer owner,ImprintKind kind,Vector3 from,Vector3 to,bool burst,bool hit)
        {
            Color c=Pigment(owner,kind==ImprintKind.Bastion ? Gold : kind==ImprintKind.ViseWarden ? Ice : Iris);
            if(c.a<.01f) return;
            if(burst) { AttackImpactVfx.Shock(from,owner.ImprintSpec.ReturnRadius,c); Stamp(owner,from,owner.ImprintSpec.ReturnRadius,c); }
            else if(ImprintForms.Sentry(kind))
            {
                var fx=Take(Motif.Bolt,from,c,kind==ImprintKind.Bastion ? .32f : .21f,.19f);
                fx.end=to; fx.Paint(0);
                if(hit) AttackImpactVfx.Hit(to,to-from,c,.68f);
                GameplayAudio.Play(GameSound.Pulse,owner.NetworkObjectId,from,false,.43f);
            }
            else if(hit)
            {
                AttackImpactVfx.Hit(to,to-from,c,.54f);
                GameplayAudio.Play(GameSound.Hit,owner.NetworkObjectId,to,false,.37f);
            }
        }
        void Update()
        {
            float t=(Time.time-began)/lifetime;
            if(t>=1 || motif==Motif.Brand && (!follow || !follow.gameObject.activeInHierarchy))
            {
                if(motif==Motif.Brand) brands.Remove(brandKey);
                follow=null; brandKey=default;
                if(pool.Count>=64) Destroy(gameObject);
                else { gameObject.SetActive(false); pool.Push(this); }
                return;
            }
            Paint(t);
        }
        void Paint(float t)
        {
            var color=tint; color.a*=1-ImprintMotion.Ease(motif==Motif.Brand ? .88f : .36f,1,t);
            if(motif==Motif.Bolt)
            {
                beam.SetPosition(0,Vector3.Lerp(start,end,ImprintMotion.Ease(.08f,1,t)*.86f)); beam.SetPosition(1,end);
                beam.widthMultiplier=size*(1-.82f*t);
                beam.startColor=beam.endColor=color; return;
            }
            if(motif==Motif.Brand)
            {
                transform.position=follow.position+offset;
                var camera=Camera.main; if(camera) transform.rotation=camera.transform.rotation;
            }
            float growth=motif==Motif.Seal ? Mathf.Lerp(.25f,1.12f,ImprintMotion.Ease(0,.60f,t)) : 1+.17f*Mathf.Exp(-20*t);
            transform.localScale=Vector3.one*(size*growth);
            block.SetColor(Ink,color); block.SetFloat(Life,t); face.SetPropertyBlock(block);
        }
    }
}
