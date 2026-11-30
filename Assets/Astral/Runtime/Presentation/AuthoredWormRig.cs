using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Authored skinned worm bodies (Resources/<id>, built by Tools/Blender/rig_mycelium_wyrm.py and
    // rig_drill_worm.py). The mesh rides the same path-following joints as the earlier segmented
    // bodies, so movement, weapon regions and the tail-first death keep working. One joint per
    // deform bone, placed at the middle of the stretch of body that bone owns; each bone keeps its
    // rest offset from the path, so a straight path shows the authored pose. An optional spinner
    // bone (the drill) turns around the head's axis.
    public sealed class AuthoredWormRig
    {
        [Serializable] sealed class JointData { public string bone; public float s,forward,up,tangentForward,tangentUp,radius; }
        [Serializable] sealed class RigData { public int version; public float length,front,bottom; public string spinner; public JointData[] joints; }

        // How each authored body is fitted into the game.
        public readonly struct Kind
        {
            public readonly string Id;
            public readonly float Scale;    // model units per authored metre
            public readonly float Padding;  // weapon regions reach this much past the body's half thickness
            public Kind(string id,float scale,float padding) { Id=id;Scale=scale;Padding=padding; }
        }
        // ~3.5 body sizes long, the length of the segmented wyrm it replaces.
        public static readonly Kind MyceliumWyrm=new Kind("MyceliumWyrm",3f,1.1f);
        // ~2.4 body sizes long; the plates are slimmer than the old sleeves, so hits reach further.
        public static readonly Kind DrillWorm=new Kind("DrillWorm",2f,1.35f);

        // BiomeEnemyVisual keeps the lead joint this high, in model units.
        public const float LeadHeight=.35f;

        sealed class Shared
        {
            public Mesh Skin;
            public Material Material;
            public float[] Arcs,Radii;
            public Vector3[] RestOffsets;
            public Quaternion[] RestRotations;
            public Matrix4x4[] JointBinds;
            public int[] BoneSlots;     // per mesh bone: joint index, or Arcs.Length for the spinner
            public Mesh[] Chunks;
            public float Padding;
            public bool DrillMeasured,HasDrill;
            public Vector3 DrillTip,DrillBase;
            public float DrillRadius;
        }
        static readonly Dictionary<string,Shared> loaded=new Dictionary<string,Shared>();

        public readonly Transform Head,Spinner;
        public readonly Transform[] Segments;
        readonly Transform[] bones;
        readonly SkinnedMeshRenderer renderer;
        readonly Shared shared;

        // Distance of each joint behind the lead joint along the path, in model units (index 0 is the head).
        public static IReadOnlyList<float> JointArcs(Kind kind) => Load(kind)?.Arcs ?? Array.Empty<float>();
        // Weapon region radius of a joint, in model units.
        public static float RegionRadius(Kind kind,int joint) { var s=Load(kind);return s==null ? 0 : s.Radii[joint]*s.Padding; }
        public float Arc(int joint) => shared.Arcs[joint];
        public Vector3 RegionCenter(int joint) => bones[joint].position;
        public float RegionRadius(int joint) => shared.Radii[joint]*shared.Padding;

        // The spinner's parent: the head bone, whose local Z is the drill's axis.
        public Transform DrillFrame => Spinner ? bones[0] : null;
        // The drill cone in the head bone's frame (model units): its tip, the centre of its base, the base radius.
        public bool DrillShape(out Vector3 tip,out Vector3 basis,out float radius)
        {
            MeasureDrill(shared);
            tip=shared.DrillTip;basis=shared.DrillBase;radius=shared.DrillRadius;
            return shared.HasDrill && Spinner;
        }
        static void MeasureDrill(Shared s)
        {
            if(s.DrillMeasured) return;
            s.DrillMeasured=true;
            int count=s.Arcs.Length;
            var vertices=s.Skin.vertices;var weights=s.Skin.boneWeights;
            var bind=s.JointBinds[0];
            var points=new List<Vector3>();
            for(int v=0;v<vertices.Length && v<weights.Length;v++)
                if(s.BoneSlots[weights[v].boneIndex0]==count) points.Add(bind.MultiplyPoint3x4(vertices[v]));
            if(points.Count<8) return;
            float minZ=float.PositiveInfinity,maxZ=float.NegativeInfinity;
            foreach(var p in points) { minZ=Mathf.Min(minZ,p.z);maxZ=Mathf.Max(maxZ,p.z); }
            Vector3 tip=Vector3.zero,basis=Vector3.zero;int tips=0,bases=0;
            foreach(var p in points)
            {
                float u=(p.z-minZ)/Mathf.Max(1e-5f,maxZ-minZ);
                if(u>.93f) { tip+=p;tips++; }
                if(u<.15f) { basis+=p;bases++; }
            }
            tip/=Mathf.Max(1,tips);basis/=Mathf.Max(1,bases);tip.z=maxZ;
            float radius=0;
            foreach(var p in points) radius=Mathf.Max(radius,new Vector2(p.x-basis.x,p.y-basis.y).magnitude);
            s.DrillTip=tip;s.DrillBase=basis;s.DrillRadius=radius;s.HasDrill=radius>1e-4f;
        }

        public static AuthoredWormRig Create(Transform model,Kind kind)
        {
            var s=Load(kind);
            return s==null ? null : new AuthoredWormRig(model,s);
        }

        AuthoredWormRig(Transform model,Shared s)
        {
            shared=s;
            int count=s.Arcs.Length;
            Segments=new Transform[count-1];
            bones=new Transform[count];
            for(int i=0;i<count;i++)
            {
                var joint=new GameObject(i==0 ? "Head" : "Joint "+i){layer=2}.transform;
                joint.SetParent(model,false);
                joint.localPosition=new Vector3(0,LeadHeight,-s.Arcs[i]);
                var bone=new GameObject("Bone"){layer=2}.transform;
                bone.SetParent(joint,false);
                bone.localPosition=s.RestOffsets[i];bone.localRotation=s.RestRotations[i];
                bones[i]=bone;
                if(i==0) Head=joint;
                else Segments[i-1]=joint;
            }
            // The spinner shares the head bone's frame; its local Z is the head's axis.
            if(Array.IndexOf(s.BoneSlots,count)>=0)
            {
                Spinner=new GameObject("Spinner"){layer=2}.transform;
                Spinner.SetParent(bones[0],false);
            }
            renderer=model.gameObject.AddComponent<SkinnedMeshRenderer>();
            var mapped=new Transform[s.BoneSlots.Length];
            for(int b=0;b<mapped.Length;b++) mapped[b]=s.BoneSlots[b]==count ? Spinner : bones[s.BoneSlots[b]];
            renderer.bones=mapped;
            renderer.sharedMesh=s.Skin;
            renderer.sharedMaterial=s.Material;
            renderer.rootBone=model;
            // The body trails up to ~3.2 units behind the head and may dive or coil around it.
            renderer.localBounds=new Bounds(new Vector3(0,0,-1.6f),Vector3.one*8.5f);
        }

        // Death: replace the skin with one rigid piece per joint, so the body comes apart
        // segment by segment instead of stretching between flying joints.
        public void BreakIntoChunks()
        {
            BuildChunks(shared);
            for(int i=0;i<bones.Length;i++)
            {
                if(!shared.Chunks[i]) continue;
                var piece=new GameObject("Chunk"){layer=2};
                piece.transform.SetParent(bones[i],false);
                piece.AddComponent<MeshFilter>().sharedMesh=shared.Chunks[i];
                piece.AddComponent<MeshRenderer>().sharedMaterial=shared.Material;
            }
            renderer.enabled=false;
        }

        static Shared Load(Kind kind)
        {
            if(loaded.TryGetValue(kind.Id,out var cached)) return cached;
            loaded[kind.Id]=null;
            string path=kind.Id+"/"+kind.Id;
            var json=Resources.Load<TextAsset>(path+".rig");
            var asset=Resources.Load<GameObject>(path);
            var material=Resources.Load<Material>(path);
            var source=asset ? asset.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            var data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            if(!source || !source.sharedMesh || !source.sharedMesh.isReadable || !material || data?.joints==null || data.joints.Length<2)
            {
                Debug.LogError("Missing or unreadable worm package Resources/"+kind.Id+"; using the segmented body.");
                return null;
            }
            var mesh=source.sharedMesh;
            var fbxBones=source.bones;
            var joints=data.joints;
            int count=joints.Length;
            var slots=new int[fbxBones.Length];
            int restBone=-1;
            for(int b=0;b<fbxBones.Length;b++)
            {
                var bone=fbxBones[b];
                // Bones without a joint (the non-deforming Root) carry no weight.
                slots[b]=!bone ? 0 : bone.name==data.spinner && !string.IsNullOrEmpty(data.spinner) ? count : Mathf.Max(0,Array.FindIndex(joints,j=>j.bone==bone.name));
                if(restBone<0 && bone) restBone=b;
            }
            Transform Find(string name) => Array.Find(fbxBones,b => b && b.name==name);
            var lead=Find(joints[0].bone);var tip=Find(joints[count-1].bone);
            if(restBone<0 || !lead || !tip)
            {
                Debug.LogError("Worm bones do not match the rig description of "+kind.Id+"; using the segmented body.");
                return null;
            }

            // The imported asset sits in its bind pose. Fold it to authored coordinates
            // (x across, y up, z forward) without trusting any particular FBX axis setting.
            var meshToAsset=fbxBones[restBone].localToWorldMatrix*mesh.bindposes[restBone];
            var forward=Vector3.ProjectOnPlane(lead.position-tip.position,Vector3.up).normalized;
            var toFacing=Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(forward,Vector3.up)))*meshToAsset;
            Vector3 min=Vector3.positiveInfinity,max=Vector3.negativeInfinity;
            foreach(var v in mesh.vertices) { var p=toFacing.MultiplyPoint3x4(v);min=Vector3.Min(min,p);max=Vector3.Max(max,p); }
            float importScale=(max.z-min.z)/data.length;
            var toAuthored=Matrix4x4.Translate(new Vector3(-(min.x+max.x)*.5f/importScale,data.bottom-min.y/importScale,data.front-max.z/importScale))*
                Matrix4x4.Scale(Vector3.one/importScale)*toFacing;
            var leadPoint=new Vector3(0,joints[0].up,joints[0].forward);
            var meshToModel=Matrix4x4.Translate(Vector3.up*LeadHeight)*Matrix4x4.Scale(Vector3.one*kind.Scale)*Matrix4x4.Translate(-leadPoint)*toAuthored;

            var s=new Shared{Material=material,BoneSlots=slots,Padding=kind.Padding,Arcs=new float[count],Radii=new float[count],
                RestOffsets=new Vector3[count],RestRotations=new Quaternion[count],JointBinds=new Matrix4x4[count]};
            for(int i=0;i<count;i++)
            {
                var j=joints[i];
                s.Arcs[i]=(j.s-joints[0].s)*kind.Scale;
                s.Radii[i]=j.radius*kind.Scale;
                var rest=Vector3.up*LeadHeight+kind.Scale*(new Vector3(0,j.up,j.forward)-leadPoint);
                var toHead=new Vector3(0,j.tangentUp,j.tangentForward);
                var rotation=Quaternion.LookRotation(toHead.sqrMagnitude>1e-6f ? toHead.normalized : Vector3.forward,Vector3.up);
                s.RestOffsets[i]=rest-new Vector3(0,LeadHeight,-s.Arcs[i]);
                s.RestRotations[i]=rotation;
                s.JointBinds[i]=Matrix4x4.TRS(rest,rotation,Vector3.one).inverse*meshToModel;
            }
            s.Skin=UnityEngine.Object.Instantiate(mesh);
            s.Skin.name=kind.Id+" skin";
            var binds=new Matrix4x4[fbxBones.Length];
            for(int b=0;b<binds.Length;b++) binds[b]=s.JointBinds[slots[b]==count ? 0 : slots[b]];
            s.Skin.bindposes=binds;
            loaded[kind.Id]=s;
            return s;
        }

        static void BuildChunks(Shared s)
        {
            if(s.Chunks!=null) return;
            var skin=s.Skin;
            int count=s.Arcs.Length;
            s.Chunks=new Mesh[count];
            var vertices=skin.vertices;var normals=skin.normals;var tangents=skin.tangents;var uv=skin.uv;
            var weights=skin.boneWeights;var triangles=skin.triangles;
            bool shaded=normals.Length==vertices.Length && tangents.Length==vertices.Length && uv.Length==vertices.Length;
            var owned=new List<int>[count];
            for(int i=0;i<count;i++) owned[i]=new List<int>();
            // A triangle goes with the bone that dominates its first corner; the spinner rides the head.
            for(int t=0;t<triangles.Length;t+=3)
            {
                int slot=s.BoneSlots[weights[triangles[t]].boneIndex0];
                owned[slot>=count ? 0 : slot].Add(t);
            }
            var remap=new int[vertices.Length];
            for(int i=0;i<count;i++)
            {
                if(owned[i].Count==0) continue;
                Array.Fill(remap,-1);
                var bind=s.JointBinds[i];
                var p=new List<Vector3>();var n=new List<Vector3>();var tg=new List<Vector4>();var u=new List<Vector2>();var index=new List<int>();
                foreach(int t in owned[i])
                    for(int c=0;c<3;c++)
                    {
                        int v=triangles[t+c];
                        if(remap[v]<0)
                        {
                            remap[v]=p.Count;
                            p.Add(bind.MultiplyPoint3x4(vertices[v]));
                            if(shaded)
                            {
                                n.Add(bind.MultiplyVector(normals[v]).normalized);
                                var axis=bind.MultiplyVector(tangents[v]).normalized;
                                tg.Add(new Vector4(axis.x,axis.y,axis.z,tangents[v].w));
                                u.Add(uv[v]);
                            }
                        }
                        index.Add(remap[v]);
                    }
                var chunk=new Mesh{name=skin.name+" chunk "+i,indexFormat=p.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16};
                chunk.SetVertices(p);
                if(shaded) { chunk.SetNormals(n);chunk.SetTangents(tg);chunk.SetUVs(0,u); }
                chunk.SetTriangles(index,0);
                if(!shaded) chunk.RecalculateNormals();
                chunk.RecalculateBounds();
                s.Chunks[i]=chunk;
            }
        }
    }
}
