using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Authored skinned Infected Beetle (Resources/InfectedBeetle, built by Tools/Blender/rig_infected_beetle.py).
    // The model is placed from two marker bones (Body, Nose), so no FBX axis setting is assumed, and its
    // limbs are posed procedurally: a hovering bob and tilt, hind wings spread and beating, legs dangling
    // and tucked back while the attack charges. Rotations are written in the beetle's own frame
    // (x right, y up, z forward) and converted into each bone's local space.
    public sealed class AuthoredBeetleRig
    {
        [Serializable] sealed class RigData { public int version; public string body,nose; public float noseToBody,bodyHeight; public string[] legs,wings; }
        struct Limb { public Transform Bone; public Quaternion Rest,RestInModel; public float Side; public int Row; public Vector3 Tip; }

        const string Id="InfectedBeetle";
        // Model units per authored metre: the body (head to abdomen, ~0.7 m) matches the earlier ~0.95-unit beetle.
        const float Scale=1.35f;

        static bool loaded;
        static GameObject prefab;
        static Material material;
        static RigData data;
        // Each wing's farthest skinned vertex in its bone's bind space: the wing tip, for the beat effects.
        static readonly Dictionary<string,Vector3> wingTips=new Dictionary<string,Vector3>();

        public readonly Transform Root;
        readonly Transform model;
        readonly Limb[] legs,wings;
        readonly Vector3 restPosition,pivot;
        readonly Quaternion restRotation;
        Quaternion tilt=Quaternion.identity;
        float spread=64;
        public readonly Transform Nose;
        // Current wing beat, -1 (down) .. 1 (up); the beat effects sweep the same pose formula.
        public float WingBeat { get; private set; }
        public int WingCount => wings.Length;
        public const float BeatRate=3.6f;   // radians per unit of the walker clock: ~5.7 strokes a second

        public static AuthoredBeetleRig Create(Transform model) => Load() ? new AuthoredBeetleRig(model) : null;

        AuthoredBeetleRig(Transform model)
        {
            this.model=model;
            var instance=Object.Instantiate(prefab,model,false);
            instance.name="Authored beetle";
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            foreach(var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.sharedMaterial=material;
            Root=instance.transform;
            var body=Find(Root,data.body);var nose=Find(Root,data.nose);Nose=nose;
            // Face the nose along +Z at the authored size, then lift the body so the feet touch y=0.
            Vector3 ahead=model.InverseTransformPoint(nose.position)-model.InverseTransformPoint(body.position);
            float measured=Mathf.Max(1e-4f,ahead.magnitude);ahead.y=0;
            Root.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*Root.localRotation;
            Root.localScale*=data.noseToBody*Scale/measured;
            pivot=Vector3.up*(data.bodyHeight*Scale);
            Root.localPosition+=pivot-model.InverseTransformPoint(body.position);
            restPosition=Root.localPosition;restRotation=Root.localRotation;
            legs=Limbs(data.legs);wings=Limbs(data.wings);
        }

        Limb[] Limbs(string[] names)
        {
            var list=new List<Limb>();
            foreach(var name in names ?? Array.Empty<string>())
            {
                var bone=Find(Root,name);
                if(!bone) continue;
                list.Add(new Limb{Bone=bone,Rest=bone.localRotation,RestInModel=Quaternion.Inverse(model.rotation)*bone.rotation,
                    Side=Mathf.Sign(model.InverseTransformPoint(bone.position).x),Row=name.Length>4 ? Mathf.Max(0,"FMR".IndexOf(name[4])) : 0,
                    Tip=wingTips.TryGetValue(name,out var tip) ? tip : Vector3.zero});
            }
            return list.ToArray();
        }

        // flight: the walker clock (Time.time*10); charge: attack windup 0..1.
        public void Present(float flight,float charge)
        {
            tilt=Quaternion.Euler(-charge*18,0,Mathf.Sin(flight*.36f)*5);
            Root.localRotation=tilt*restRotation;
            Root.localPosition=pivot+tilt*(restPosition-pivot)+Vector3.up*(Mathf.Sin(flight*.58f)*.047f-charge*.065f);
            float beat=Mathf.Sin(flight*BeatRate);
            WingBeat=beat;spread=Mathf.Lerp(64,46,charge);
            foreach(var w in wings) Pose(w,WingPose(w,beat));
            foreach(var l in legs)
            {
                float sway=Mathf.Sin(flight*.9f+l.Row*1.3f+(l.Side>0 ? Mathf.PI : 0));
                // Legs hang and sway fore and aft; a charge tucks them back under the body.
                Pose(l,Quaternion.AngleAxis(l.Side*sway*4,Vector3.forward)*Quaternion.AngleAxis(sway*8+charge*24,Vector3.right));
            }
        }

        // Swing the folded wing out to the side, then beat it up and down about the body axis.
        Quaternion WingPose(Limb w,float beat) =>
            Quaternion.AngleAxis(w.Side*(12+beat*36),Vector3.forward)*Quaternion.AngleAxis(-w.Side*spread,Vector3.up);

        // Where a wing's root and tip are at a given beat value (-1..1), with the current tilt and spread.
        // The bone's world rotation is model * tilt * pose * RestInModel, so other beats rotate the same tip offset.
        public bool WingSpan(int index,float beat,out Vector3 root,out Vector3 tip)
        {
            var w=wings[index];
            root=w.Bone.position;tip=root;
            if(w.Tip==Vector3.zero) return false;
            Vector3 offset=Quaternion.Inverse(w.Bone.rotation)*(w.Bone.TransformPoint(w.Tip)-root);
            tip=root+model.rotation*tilt*WingPose(w,beat)*w.RestInModel*offset;
            return true;
        }
        public float WingSide(int index) => wings[index].Side;

        static void Pose(Limb limb,Quaternion inBeetle) =>
            limb.Bone.localRotation=limb.Rest*(Quaternion.Inverse(limb.RestInModel)*inBeetle*limb.RestInModel);

        static Transform Find(Transform root,string name)
        {
            if(root.name==name) return root;
            foreach(Transform child in root) { var found=Find(child,name);if(found) return found; }
            return null;
        }

        static void FindWingTips(SkinnedMeshRenderer skin)
        {
            var mesh=skin.sharedMesh;
            if(!mesh || !mesh.isReadable || data.wings==null) return;
            var vertices=mesh.vertices;var weights=mesh.boneWeights;var binds=mesh.bindposes;var bones=skin.bones;
            if(weights.Length!=vertices.Length) return;
            foreach(var name in data.wings)
            {
                int bone=Array.FindIndex(bones,b=>b && b.name==name);
                if(bone<0 || bone>=binds.Length) continue;
                Vector3 best=Vector3.zero;float far=0;
                for(int v=0;v<vertices.Length;v++)
                {
                    if(weights[v].boneIndex0!=bone || weights[v].weight0<.6f) continue;
                    var p=binds[bone].MultiplyPoint3x4(vertices[v]);
                    if(p.sqrMagnitude>far) { far=p.sqrMagnitude;best=p; }
                }
                if(far>0) wingTips[name]=best;
            }
        }

        static bool Load()
        {
            if(loaded) return prefab;
            loaded=true;
            string path=Id+"/"+Id;
            var json=Resources.Load<TextAsset>(path+".rig");
            var asset=Resources.Load<GameObject>(path);
            material=Resources.Load<Material>(path);
            data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            if(!asset || !material || data==null || !Find(asset.transform,data.body) || !Find(asset.transform,data.nose) ||
               !asset.GetComponentInChildren<SkinnedMeshRenderer>(true))
            {
                Debug.LogError("Missing beetle package Resources/"+Id+"; using the segmented beetle.");
                return false;
            }
            prefab=asset;
            FindWingTips(asset.GetComponentInChildren<SkinnedMeshRenderer>(true));
            return true;
        }
    }
}
