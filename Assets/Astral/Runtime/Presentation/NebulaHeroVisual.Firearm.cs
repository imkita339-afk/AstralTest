using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // The carbine family in the hero's floating hands. Package: Resources/Firearms
    // (Tools/Blender/package_firearms.py): one mesh per gun, origin at the grip, barrel toward +Z.
    public sealed partial class NebulaHeroVisual
    {
        [Serializable] sealed class FirearmGun { public string name; public float[] muzzle,support; }
        [Serializable] sealed class FirearmPackage { public int version; public FirearmGun[] guns; }

        static readonly string[] GunNames={"Carbine","Singularity","Squall","Buckshot"};
        // Sheet units to world: the carbine is a bit under a metre in the hands.
        static readonly float[] GunScales={2.4f,2.3f,2.6f,2.1f};
        static GameObject gunPrefab;static Material gunMaterial;static FirearmPackage gunData;static bool gunLoaded;
        Transform gunHolder;
        readonly Transform[] gunModels=new Transform[4];
        readonly Vector3[] gunMuzzles=new Vector3[4];
        readonly Vector3[] gunSupports=new Vector3[4];
        float gunRecoil,gunRaise;
        int gunShown=-1;

        static bool LoadFirearms()
        {
            if(gunLoaded) return gunPrefab;
            gunLoaded=true;
            var prefab=Resources.Load<GameObject>("Firearms/Firearms");
            gunMaterial=Resources.Load<Material>("Firearms/Firearms");
            var json=Resources.Load<TextAsset>("Firearms/Firearms.rig");
            gunData=json ? JsonUtility.FromJson<FirearmPackage>(json.text) : null;
            if(!prefab || !gunMaterial || gunData?.guns==null || gunData.guns.Length<4)
            { Debug.LogError("Astral: missing firearm package Resources/Firearms.");return false; }
            foreach(var name in GunNames)
                if(!prefab.transform.Find(name) || !Array.Exists(gunData.guns,g=>g.name==name && g.muzzle?.Length==3 && g.support?.Length==3))
                { Debug.LogError("Astral: missing mesh or grip data for "+name);return false; }
            gunPrefab=prefab;return true;
        }

        void BuildFirearms()
        {
            gunHolder=new GameObject("Equipped firearm"){layer=2}.transform;
            gunHolder.SetParent(bodyRoot,false);
            for(int i=0;i<4;i++)
            {
                var model=Instantiate(gunPrefab.transform.Find(GunNames[i]).gameObject,gunHolder).transform;
                model.name=GunNames[i];model.localPosition=Vector3.zero;model.localRotation=Quaternion.identity;model.localScale=Vector3.one*GunScales[i];
                foreach(var part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=2;
                foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    var materials=renderer.sharedMaterials;
                    for(int m=0;m<materials.Length;m++) materials[m]=gunMaterial;
                    renderer.sharedMaterials=materials;renderer.shadowCastingMode=ShadowCastingMode.On;
                }
                var gun=Array.Find(gunData.guns,g=>g.name==GunNames[i]);
                gunModels[i]=model;
                gunMuzzles[i]=V(gun.muzzle)*GunScales[i];
                gunSupports[i]=V(gun.support)*GunScales[i];
                model.gameObject.SetActive(false);
            }
        }

        void TickFirearmPresentation()
        {
            if(!Owner || Preview || !Owner.IsSpawned) return;
            bool show=Owner.HasFirearm && Owner.Health.Value>0 && LoadFirearms();
            if(!show) { if(gunHolder && gunHolder.gameObject.activeSelf) gunHolder.gameObject.SetActive(false);return; }
            if(!gunHolder) BuildFirearms();
            if(!gunHolder.gameObject.activeSelf) gunHolder.gameObject.SetActive(true);
            int index=(int)Owner.GunModel;
            if(gunShown!=index)
            {
                for(int i=0;i<4;i++) gunModels[i].gameObject.SetActive(i==index);
                gunShown=index;
            }
            float dt=Time.deltaTime;
            bool aiming=Owner.FirearmAiming || Owner.FirearmCharging;
            bool ready=aiming || Owner.IsOwner && Owner.FirearmRecentShot<.9f || Time.time-Owner.LastActionTime<.9f;
            gunRaise=Mathf.MoveTowards(gunRaise,ready ? 1 : 0,dt*(ready ? 9 : 3));
            Vector3 aim=Owner.transform.forward;
            var camera=Camera.main;
            if(Owner.IsOwner && camera && ready) aim=Vector3.Slerp(aim,camera.transform.forward,gunRaise);
            aim.y=Mathf.Clamp(aim.y,-.6f,.75f);
            Quaternion facing=Quaternion.LookRotation(aim.sqrMagnitude>.001f ? aim : Vector3.forward,Vector3.up);
            Quaternion yaw=Quaternion.LookRotation(Vector3.ProjectOnPlane(aim,Vector3.up).sqrMagnitude>.001f ? Vector3.ProjectOnPlane(aim,Vector3.up) : Vector3.forward);
            float scale=Appearance.Scale;
            Vector3 center=bodyRoot.position;
            // Low ready at the hip, raised to the eye line when aiming or firing.
            Vector3 low=new Vector3(.5f,-.2f,.32f),high=new Vector3(.36f,.12f,.48f);
            Vector3 grip=Vector3.Lerp(bodyRoot.TransformPoint(low),center+yaw*high*scale,gunRaise);
            Quaternion carry=Quaternion.Slerp(bodyRoot.rotation*Quaternion.Euler(14,-8,0),facing,gunRaise);
            gunRecoil=Mathf.MoveTowards(gunRecoil,0,dt*7);
            float kick=gunRecoil*gunRecoil;
            grip-=carry*Vector3.forward*(.16f*kick);
            gunHolder.SetPositionAndRotation(grip,carry*Quaternion.Euler(-11*kick,0,0));
            GripHand(1,grip,gunHolder.up,gunHolder.right,Grip.Trigger);
            GripHand(0,gunHolder.TransformPoint(gunSupports[index]),gunHolder.forward,-gunHolder.up,Grip.Support);
        }
        internal void FirearmRecoil(float amount) => gunRecoil=Mathf.Max(gunRecoil,Mathf.Clamp(amount,0,1.6f));
        // Where a shot from this eye point leaves the weapon. A shot from elsewhere (the echo of Шквал) keeps its own origin.
        internal Vector3 FirearmMuzzle(Vector3 eye)
        {
            Vector3 muzzle=eye;
            if(bowHolder && bowHolder.gameObject.activeInHierarchy) muzzle=bowArrowRenderer.enabled ? bowArrow.position : bowHolder.position;
            else if(gunHolder && gunHolder.gameObject.activeInHierarchy && gunShown>=0) muzzle=gunHolder.TransformPoint(gunMuzzles[gunShown]);
            return (muzzle-eye).sqrMagnitude>6.5f ? eye : muzzle;
        }
    }
}
