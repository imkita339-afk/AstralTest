using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    public sealed class WorldVegetationPatch : MonoBehaviour
    {
        Mesh nearMesh,farMesh;
        Renderer nearRenderer,farRenderer;
        Material material;
        MaterialPropertyBlock properties;
        Transform view;
        Vector3 center;
        float nextCheck;
        Vector3[] anchors;
        public BiomeId Biome { get; private set; }
        public int CurrentLod { get; private set; }
        public int TuftCount => anchors == null ? 0 : anchors.Length;
        public int ShrubCount { get; private set; }
        public IReadOnlyList<Vector3> Anchors => anchors;
        public const float NearDistance=28, FarDistance=68;
        public static WorldVegetationPatch Create(Transform parent, Vector3 center, Vector3[] points, Vector3[] normals, BiomeId biome, int seed)
        {
            var go=new GameObject("Biome foliage / "+biome){layer=2};go.transform.SetParent(parent,false);
            var patch=go.AddComponent<WorldVegetationPatch>();patch.center=center;patch.anchors=points;patch.Biome=biome;patch.Build(points,normals,seed);return patch;
        }
        void Build(Vector3[] points,Vector3[] ups,int seed)
        {
            var near=new WorldMeshDraft();var far=new WorldMeshDraft();var rng=new System.Random(seed);
            Color root=Biome==BiomeId.StarCemetery ? new Color(.36f,.31f,.43f,0) : Biome==BiomeId.Mycelium ? new Color(.30f,.36f,.22f,0) : new Color(.26f,.29f,.16f,0);
            Color tip=Biome==BiomeId.StarCemetery ? new Color(.79f,.72f,.88f,1) : Biome==BiomeId.Mycelium ? new Color(.67f,.50f,.72f,1) : new Color(.47f,.49f,.28f,1);
            for(int i=0;i<points.Length;i++)
            {
                float density = Mathf.InverseLerp(.43f, .64f, SectorWorld.ShrubDensity(points[i]));
                if (rng.NextDouble() < Mathf.Lerp(.06f, .46f, density))
                {
                    AddShrub(near, far, points[i], ups[i], root, rng);
                    ShrubCount++;
                    continue;
                }
                int blades=Biome==BiomeId.Mycelium ? 7 : Biome==BiomeId.StarCemetery ? 6 : 4;
                for(int j=0;j<blades;j++)
                {
                    float yaw=(float)rng.NextDouble()*360;
                    Vector3 side=Quaternion.AngleAxis(yaw,ups[i])*Vector3.Cross(ups[i],Vector3.forward).normalized;
                    if(side.sqrMagnitude<.1f)side=Vector3.right;
                    float h=(.16f+(float)rng.NextDouble()*.26f)*(Biome==BiomeId.WasteChute ? .68f : 1);
                    float w=Biome==BiomeId.StarCemetery ? .012f : .017f;
                    Vector3 p=points[i]+side*((float)rng.NextDouble()-.5f)*.15f;
                    Vector3 bend=Vector3.Cross(ups[i],side)*h*(.36f+(float)rng.NextDouble()*.46f);
                    bool shoot=Biome==BiomeId.Mycelium && j%4==0;
                    Color bladeTip=Biome==BiomeId.Mycelium && !shoot ? new Color(.41f,.51f,.28f) : tip;
                    AddBlade(near,p,ups[i],side,bend,h,w,root,bladeTip,shoot);
                    if(i%3==0 && j==0)AddBlade(far,p,ups[i],side,bend,h,w,root,bladeTip,shoot);
                }
            }
            nearMesh=near.Build("Biome foliage near / "+Biome);farMesh=far.Build("Biome foliage far / "+Biome);
            material=new Material(Resources.Load<Shader>("WorldPolish/Foliage")){name="env_polish_Foliage_"+Biome};
            material.SetFloat("_Wind",Biome==BiomeId.WasteChute ? .022f : .055f);
            material.SetFloat("_Glow",Biome==BiomeId.Mycelium ? .045f : .015f);
            properties=new MaterialPropertyBlock();nearRenderer=Render("Foliage near",nearMesh);farRenderer=Render("Foliage far",farMesh);
            nearRenderer.enabled=farRenderer.enabled=false;
        }
        Renderer Render(string name,Mesh mesh)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;return r;
        }
        static void AddBlade(WorldMeshDraft d,Vector3 p,Vector3 up,Vector3 side,Vector3 bend,float h,float w,Color root,Color tip,bool shoot)
        {
            Vector3 a=p-side*w,b=p+side*w,c=p+up*h*.58f+side*w*.55f+bend*.4f,e=p+up*h*.58f-side*w*.55f+bend*.4f,t=p+up*h+bend;
            Vector3 n=Vector3.Cross(side,up).normalized;var middle=Color.Lerp(root,tip,.58f);
            d.Leaf(a,b,c,n,root,root,middle);d.Leaf(a,c,e,n,root,middle,middle);d.Leaf(e,c,t,n,middle,middle,tip);
            if(shoot)
            {
                Vector3 leaf=p+up*h*.68f+bend*.55f;Vector3 across=side*h*.22f;
                d.Leaf(leaf,leaf+across+up*.025f,leaf+up*.06f,n,middle,tip,tip);
                d.Leaf(leaf,leaf+up*.06f,leaf-across+up*.025f,n,middle,tip,tip);
            }
        }

        void AddShrub(WorldMeshDraft near, WorldMeshDraft far, Vector3 root, Vector3 up, Color bark, System.Random rng)
        {
            float scale = .8f + .45f * (float)rng.NextDouble();
            float yaw = 360f * (float)rng.NextDouble();
            Vector3 tangent = Vector3.Cross(up, Vector3.forward).normalized;
            if (Biome == BiomeId.Mycelium)
            {
                // A low whorl of fleshy leaves, with the youngest leaves folded up in the centre.
                Color crown = new Color(.15f, .21f, .14f, 0);
                for (int j = 0; j < 10; j++)
                {
                    Vector3 outward = Quaternion.AngleAxis(yaw + j * 137.5f, up) * tangent;
                    bool inner = j >= 6;
                    float size = scale * (.8f + .36f * (float)rng.NextDouble());
                    Vector3 axis = (outward * (inner ? .15f : .29f) + up * (inner ? .24f : .13f)) * size;
                    Color leaf = Color.Lerp(new Color(.28f, .37f, .24f), new Color(.46f, .52f, .36f), (float)rng.NextDouble());
                    float width = (inner ? .06f : .086f) * size;
                    AddLeaf(near, root, axis, up, width, crown, leaf, true);
                    if (j % 2 == 0) AddLeaf(far, root, axis, up, width, crown, leaf, false);
                }
                return;
            }

            bool dry = Biome == BiomeId.WasteChute;
            float height = (dry ? .32f : .44f) * scale;
            float radius = (dry ? .30f : .24f) * scale;
            float leafWidth = (dry ? .021f : .032f) * scale;
            Color leaves = dry ? new Color(.55f, .39f, .23f) : new Color(.61f, .55f, .67f);
            Color twig = dry ? new Color(.39f, .26f, .18f, .85f) : new Color(.46f, .40f, .47f, .85f);
            Color forkColor = Color.Lerp(bark, twig, .55f);
            for (int j = 0; j < 5; j++)
            {
                Vector3 side = Quaternion.AngleAxis(yaw + j * 137.5f, up) * tangent;
                Vector3 outward = Vector3.Cross(side, up);
                float rise = height * (.55f + .45f * (float)rng.NextDouble());
                Vector3 spread = outward * radius * (.70f + .30f * (float)rng.NextDouble());
                Vector3 fork = root + up * (rise * .52f) + spread * .38f;
                Vector3 end = root + up * rise + spread;
                Vector3 lateral = fork + spread * .35f + side * radius * .48f + up * rise * .28f;
                Vector3 leafAxis = spread * .42f + up * .032f * scale;
                Color tip = Color.Lerp(twig, leaves, .65f + .35f * (float)rng.NextDouble());
                AddTwig(near, root, fork, up, .014f * scale, .009f * scale, bark, forkColor);
                AddTwig(near, fork, end, up, .009f * scale, .003f * scale, forkColor, twig);
                AddTwig(near, fork, lateral, up, .007f * scale, .003f * scale, forkColor, twig);
                AddLeaf(near, lateral, leafAxis + side * .06f * scale, up, leafWidth, twig, tip, true);
                AddLeaf(near, (fork + end) * .5f, leafAxis - side * .07f * scale, up, leafWidth, Color.Lerp(forkColor, twig, .5f), tip, true);
                AddLeaf(near, end, leafAxis, up, leafWidth * .78f, twig, tip, true);
                if (j % 2 == 0)
                {
                    AddTwig(far, root, end, up, .014f * scale, .004f * scale, bark, twig);
                    AddLeaf(far, end, leafAxis, up, leafWidth, twig, tip, false);
                }
            }
        }

        static void AddTwig(WorldMeshDraft mesh, Vector3 start, Vector3 end, Vector3 up, float baseRadius, float tipRadius, Color bark, Color tipColor)
        {
            Vector3 axis = (end - start).normalized;
            Vector3 radial = Vector3.Cross(up, axis).normalized;
            for (int face = 0; face < 3; face++)
            {
                Vector3 next = -.5f * radial + .8660254f * Vector3.Cross(axis, radial);
                Vector3 a = start + radial * baseRadius, b = start + next * baseRadius;
                Vector3 c = end + next * tipRadius, d = end + radial * tipRadius;
                mesh.Triangle(a, b, c, radial + next, bark, bark, tipColor);
                mesh.Triangle(a, c, d, radial + next, bark, tipColor, tipColor);
                radial = next;
            }
        }

        static void AddLeaf(WorldMeshDraft mesh, Vector3 basePoint, Vector3 axis, Vector3 up, float width, Color baseColor, Color tipColor, bool detailed)
        {
            Vector3 side = Vector3.Cross(up, axis).normalized * width;
            Vector3 tip = basePoint + axis;
            Vector3 rib = basePoint + axis * .49f + up * width * .83f;
            Color middle = Color.Lerp(baseColor, tipColor, .48f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector3 edge = side * sign;
                if (!detailed)
                {
                    Face(basePoint, rib + edge, tip, baseColor, middle, tipColor);
                    continue;
                }
                Vector3 lower = basePoint + axis * .29f + edge * .72f + up * width * .39f;
                Vector3 upper = basePoint + axis * .69f + edge * .92f + up * width * .47f;
                Color lowerColor = Color.Lerp(baseColor, tipColor, .29f), upperColor = Color.Lerp(baseColor, tipColor, .69f);
                Face(basePoint, lower, rib, baseColor, lowerColor, middle);
                Face(lower, upper, rib, lowerColor, upperColor, middle);
                Face(upper, tip, rib, upperColor, tipColor, middle);
            }
            void Face(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc) =>
                mesh.Leaf(a, b, c, Vector3.Cross(b - a, c - a), ca, cb, cc);
        }
        void LateUpdate()
        {
            if(Time.unscaledTime<nextCheck)return;nextCheck=Time.unscaledTime+.15f;
            if(!view && Camera.main)view=Camera.main.transform;
            float distance=view ? Vector3.Distance(view.position,transform.TransformPoint(center)) : float.MaxValue;
            CurrentLod=distance<NearDistance ? 0 : distance<FarDistance ? 1 : 2;
            nearRenderer.enabled=CurrentLod==0;farRenderer.enabled=CurrentLod==1;
            properties.SetFloat("_DetailFade",1-Mathf.InverseLerp(54,FarDistance,distance));
            properties.SetFloat("_Reduced",AstralSession.Instance && AstralSession.Instance.ReducedEffects ? 1 : 0);
            nearRenderer.SetPropertyBlock(properties);farRenderer.SetPropertyBlock(properties);
        }
        void OnDestroy() { WorldPolishLifetime.Release(nearMesh);WorldPolishLifetime.Release(farMesh);WorldPolishLifetime.Release(material); }
    }
}
