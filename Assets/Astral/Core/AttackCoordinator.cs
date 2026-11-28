using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    // FIFO admission per target. Waiting enemies keep maneuvering; cancelled leases cannot block a pack.
    public sealed class AttackCoordinator
    {
        sealed class Request { public ulong Enemy,Target; public double Queued,Until; public bool Active; }
        readonly Dictionary<ulong,Request> requests=new Dictionary<ulong,Request>();
        readonly Dictionary<ulong,double> targetReady=new Dictionary<ulong,double>();
        double nextStart;
        public int MaxConcurrent=2,MaxPerTarget=2;
        public double StartSpacing=.28,TargetBreather=.06;
        public bool TryAcquire(ulong enemy,ulong target,double now,double lease)
        {
            foreach(var stale in requests.Values.Where(r=>r.Until<now).Select(r=>r.Enemy).ToArray()) requests.Remove(stale);
            if(!requests.TryGetValue(enemy,out var request) || request.Target!=target)
            { request=new Request{Enemy=enemy,Target=target,Queued=now};requests[enemy]=request; }
            if(request.Active) return true;
            request.Until=now+.6;
            if(now<nextStart || requests.Values.Count(r=>r.Active)>=MaxConcurrent ||
                requests.Values.Count(r=>r.Active && r.Target==target)>=MaxPerTarget || targetReady.TryGetValue(target,out double ready) && now<ready) return false;
            var first=requests.Values.Where(r=>!r.Active && r.Target==target).OrderBy(r=>r.Queued).ThenBy(r=>r.Enemy).First();
            if(first.Enemy!=enemy) return false;
            request.Active=true;request.Until=now+Math.Max(.1,lease);nextStart=now+StartSpacing;return true;
        }
        public void Release(ulong enemy,double now)
        {
            if(requests.TryGetValue(enemy,out var request) && request.Active) targetReady[request.Target]=now+TargetBreather;
            requests.Remove(enemy);
        }
        public void Clear() { requests.Clear();targetReady.Clear();nextStart=0; }
        public int ActiveCount => requests.Values.Count(r=>r.Active);
    }
}
