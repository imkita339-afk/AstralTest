using UnityEngine;

namespace Astral
{
    public sealed class CemeteryCubeVisual : MonoBehaviour
    {
        const int PlateCount=8;

        readonly Transform[] plates=new Transform[PlateCount];
        readonly Vector3[] seats=new Vector3[PlateCount];
        Transform shell,core;
        Quaternion lastFace=Quaternion.identity;
        Quaternion displayedFace=Quaternion.identity;
        Vector3 hinge=Vector3.right;
        float stride,closure=1;
        bool braced;

        public int CompletedRolls { get; private set; }
        public float Closure => closure;
        public int SegmentCount => plates.Length;

        public void Initialize(GameObject prefab)
        {
            shell=new GameObject("Load-bearing shell"){layer=2}.transform;
            shell.SetParent(transform,false);
            var stone=CemeteryPolishGeometry.Material("FracturedBasalt");
            var properties=new MaterialPropertyBlock();
            for(int i=0;i<PlateCount;i++)
            {
                var original=prefab.transform.Find("Plate_"+i);
                plates[i]=Instantiate(original,shell,false);
                seats[i]=original.localPosition-Vector3.up*.5f;
                plates[i].localPosition=seats[i];
                CubeFurnaceGeometry.DressPlate(plates[i],seats[i],stone,properties);
            }
            core=CubeFurnaceGeometry.Create(shell,prefab.transform.Find("Core"));
            shell.localPosition=Vector3.up*.5f;
        }

        public void Present(float dt,Vector3 localTravel,float charge,float execute,bool executing,float impact,bool winding)
        {
            localTravel.y=0;
            if((winding || executing) && !braced)
            {
                if(stride>=.5f) lastFace=Quaternion.AngleAxis(90,hinge)*lastFace;
                stride=0;
                braced=true;
            }
            if(!winding && !executing && impact<.15f) braced=false;
            bool rolling=!winding && !executing && impact<.15f && localTravel.sqrMagnitude>.000001f;
            if(rolling)
            {
                if(stride<=0) hinge=RollAxis(localTravel);
                stride+=Mathf.Min(localTravel.magnitude,.6f);
            }
            else stride=Mathf.MoveTowards(stride,stride<.5f ? 0 : 1,dt*5);
            if(stride>=1)
            {
                lastFace=Quaternion.AngleAxis(90,hinge)*lastFace;
                stride-=1;
                hinge=RollAxis(localTravel);
                CompletedRolls++;
            }

            Quaternion roll=Quaternion.AngleAxis(stride*90,hinge)*lastFace;
            if(winding || executing || impact>.15f)
            {
                // Seat the plates for launch, then tumble the closed frame through one turn.
                float pitch=executing ? Mathf.Lerp(-13,360,execute*execute*(3-2*execute)) : -13*charge;
                roll=Quaternion.AngleAxis(pitch,Vector3.right)*lastFace;
            }
            displayedFace=Quaternion.Slerp(displayedFace,roll,1-Mathf.Exp(-(executing ? 44 : 26)*dt));
            shell.localRotation=displayedFace;
            // Height of the centre of a rigid box tipping about its supporting edge.
            float support=.5f*(Mathf.Abs((displayedFace*Vector3.right).y)+Mathf.Abs((displayedFace*Vector3.up).y)+Mathf.Abs((displayedFace*Vector3.forward).y));
            shell.localPosition=Vector3.up*(support+charge*.055f);
            float opening=charge;
            if(executing) opening=1-Mathf.SmoothStep(0,1,Mathf.Clamp01(execute*2.4f));
            closure=Mathf.MoveTowards(closure,1-opening,dt*8);
            for(int i=0;i<PlateCount;i++)
            {
                Vector3 seat=seats[i];
                // The corner plates uncage the same ember visible through the authored front slit.
                Vector3 outward=new Vector3(Mathf.Sign(seat.x),Mathf.Sign(seat.y)*.38f,Mathf.Sign(seat.z));
                float brace=rolling ? Mathf.Sin(stride*Mathf.PI)*.022f : 0;
                plates[i].localPosition=seat+outward*((1-closure)*.14f+impact*.035f+brace);
            }
            core.localRotation=Quaternion.Euler(0,0,-Time.time*18);
        }

        static Vector3 RollAxis(Vector3 localTravel)
        {
            if(Mathf.Abs(localTravel.x)>Mathf.Abs(localTravel.z))
                return Vector3.back*Mathf.Sign(localTravel.x);
            return Vector3.right*Mathf.Sign(localTravel.z);
        }
    }
}
