using System.Collections.Generic;
using Unity.Netcode.Components;
using UnityEngine;

namespace Astral
{
    // Prototype: owner predicts movement; combat and content remain server authoritative.
    // Replace with input replication + reconciliation before competitive/public matchmaking.
    public sealed class OwnerNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative() => false;

        readonly List<Vector3> pendingBlinks=new List<Vector3>();
        internal void ShowServerBlink(Vector3 destination)
        {
            // Bound the history if the owner stops sending transform updates.
            if(pendingBlinks.Count==32) pendingBlinks.RemoveAt(0);
            pendingBlinks.Add(destination);
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            // In-flight owner movement predates the server's cut. Keep its endpoint until the warp arrives.
            if(pendingBlinks.Count>0) transform.position=pendingBlinks[pendingBlinks.Count-1];
        }
        protected override void OnNetworkTransformStateUpdated(ref NetworkTransformState oldState,ref NetworkTransformState newState)
        {
            base.OnNetworkTransformStateUpdated(ref oldState,ref newState);
            if(!newState.IsTeleportingNextFrame || pendingBlinks.Count==0) return;
            // One owner tick can publish several ordered server warps as a single teleport.
            var position=newState.GetPosition();
            for(int i=pendingBlinks.Count-1;i>=0;i--)
            {
                Vector3 delta=pendingBlinks[i]-position;delta.y=0;
                if(delta.sqrMagnitude>.04f) continue;
                pendingBlinks.RemoveRange(0,i+1);return;
            }
            pendingBlinks.Clear(); // A recall or floor change supersedes the sword series.
        }
        public override void OnNetworkDespawn()
        {
            pendingBlinks.Clear();
            base.OnNetworkDespawn();
        }
    }
}
