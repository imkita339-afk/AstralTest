#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Astral
{
    // Opt-in evidence only. Sample the real transformed face and hands after the hero's LateUpdate.
    [DefaultExecutionOrder(10000)]
    sealed class HammerContactTrace : MonoBehaviour
    {
        public AstralPlayer Player;
        public readonly int[] ContactSamples={0,0};
        public float MinimumAlignment=1,MaximumGripError;
        public bool CorrectOrder=true;
        readonly List<string> rows=new List<string>{"unityFrame,serverSeconds,relativeHit,sequence,combo,faceX,faceY,faceZ,normalX,normalY,normalZ,finiteAlignment,gripError"};
        GravihammerVisual visual;
        Transform mainHand,otherHand;
        int sequence=-1;
        double previousAt;
        Vector3 previousPoint,previousNormal;
        bool previousContact;
        void LateUpdate()
        {
            if(!Player || !Player.IsSpawned) return;
            if(!visual) visual=Player.GetComponentInChildren<GravihammerVisual>();
            if(!visual) return;
            if(!mainHand)
            {
                var parts=Player.GetComponentsInChildren<Transform>();
                mainHand=parts.FirstOrDefault(t=>t.name=="Floating hand 1");otherHand=parts.FirstOrDefault(t=>t.name=="Floating hand 0");
            }
            var state=Player.Hammer.Value;double at=Player.CombatTime;
            if(state.Action!=HammerAction.Light || !visual.LightDrive) { previousContact=false;return; }
            double relative=at-state.HitAt;bool contact=relative>=-.09 && relative<=.08;
            Vector3 point=visual.StrikingPoint,normal=visual.StrikingNormal;
            float alignment=1,gripError=mainHand && otherHand ? Mathf.Max(Vector3.Distance(mainHand.position,visual.MainHand),Vector3.Distance(otherHand.position,visual.OtherHand)) : 100;
            if(contact) MaximumGripError=Mathf.Max(MaximumGripError,gripError);
            if(contact && previousContact && sequence==state.Sequence && at>previousAt && at-previousAt<=.08)
            {
                Vector3 displacement=point-previousPoint,midNormal=normal+previousNormal;
                float denominator=Mathf.Sqrt(displacement.sqrMagnitude*midNormal.sqrMagnitude);
                if(denominator>1e-10f)
                {
                    alignment=Vector3.Dot(displacement,midNormal)/denominator;
                    MinimumAlignment=Mathf.Min(MinimumAlignment,alignment);ContactSamples[state.Combo&1]++;
                    Vector3 aim=state.Aim;aim.y=0;
                    Vector3 local=Quaternion.Inverse(Quaternion.LookRotation(aim.normalized,Vector3.up))*displacement;
                    CorrectOrder&=(state.Combo&1)==0 ? local.x>0 : local.x<0;
                }
            }
            rows.Add(string.Format(CultureInfo.InvariantCulture,"{0},{1:F7},{2:F7},{3},{4},{5:F7},{6:F7},{7:F7},{8:F7},{9:F7},{10:F7},{11:F7},{12:F7}",Time.frameCount,at,relative,state.Sequence,state.Combo,point.x,point.y,point.z,normal.x,normal.y,normal.z,alignment,gripError));
            sequence=state.Sequence;previousAt=at;previousPoint=point;previousNormal=normal;previousContact=contact;
        }
        public void Save(string file) => File.WriteAllLines(file,rows);
    }
}
#endif
