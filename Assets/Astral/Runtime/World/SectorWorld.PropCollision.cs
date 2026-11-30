using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Environment props used to carry one catalogue box each. That box ignored the model:
    // a mushroom cap was a pillar you could not walk under, a rock pile left gaps or invisible
    // walls, and lamp posts could be walked through. Collision is now fitted to the model
    // itself: a stack of height bands, each an oriented box around the vertices of that band.
    public sealed partial class SectorWorld
    {
        struct PropBand
        {
            public Vector3 Center,Size;
            public float Yaw;
        }
        // Keyed by the model asset: bands are in the prop root's unscaled local frame, so every
        // placement of the same family shares them regardless of position, yaw, scale or tilt.
        static readonly Dictionary<GameObject,PropBand[]> propBands=new Dictionary<GameObject,PropBand[]>();

        // Returns false when the model cannot be read; the caller then keeps the catalogue box.
        bool FitPropCollision(Transform root,GameObject model,Transform visual,out Vector3 footprint,out Vector3 offset)
        {
            footprint=offset=Vector3.zero;
            if(!model || !visual) return false;
            if(!propBands.TryGetValue(model,out var bands))
            {
                bands=MeasurePropBands(root,visual);
                propBands[model]=bands;
            }
            if(bands==null || bands.Length==0) return false;
            var holder=new GameObject("Fitted collision").transform;
            holder.SetParent(root,false);
            var bounds=new Bounds();bool any=false;
            for(int i=0;i<bands.Length;i++)
            {
                var band=bands[i];
                var go=new GameObject("Collision band "+i);
                go.transform.SetParent(holder,false);
                go.transform.localPosition=band.Center;go.transform.localRotation=Quaternion.Euler(0,band.Yaw,0);
                go.AddComponent<BoxCollider>().size=band.Size;
                // Footprint in the root frame, used by decoration spacing and vegetation exclusion.
                Quaternion turn=Quaternion.Euler(0,band.Yaw,0);
                for(int x=-1;x<=1;x+=2) for(int z=-1;z<=1;z+=2) for(int y=-1;y<=1;y+=2)
                {
                    Vector3 corner=band.Center+turn*Vector3.Scale(band.Size*.5f,new Vector3(x,y,z));
                    if(!any) { bounds=new Bounds(corner,Vector3.zero);any=true; } else bounds.Encapsulate(corner);
                }
            }
            footprint=bounds.size;offset=bounds.center;
            return any;
        }

        static PropBand[] MeasurePropBands(Transform root,Transform visual)
        {
            var points=new List<Vector3>(4096);
            Matrix4x4 toRoot=root.worldToLocalMatrix;
            foreach(var filter in visual.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;
                if(!mesh || !mesh.isReadable) return null;
                var vertices=mesh.vertices;
                var triangles=mesh.triangles;
                Matrix4x4 m=toRoot*filter.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++) vertices[i]=m.MultiplyPoint3x4(vertices[i]);
                points.AddRange(vertices);
                // Long edges (tank walls, pipe runs) have no vertices in the middle bands:
                // walk every edge so each band sees the surface that actually crosses it.
                int stride=Mathf.Max(1,triangles.Length/3/16000)*3;
                for(int t=0;t+2<triangles.Length;t+=stride)
                    for(int e=0;e<3;e++)
                    {
                        Vector3 a=vertices[triangles[t+e]],b=vertices[triangles[t+(e+1)%3]];
                        int pieces=Mathf.Min(24,Mathf.FloorToInt(Vector3.Distance(a,b)/.3f));
                        for(int k=1;k<pieces;k++) points.Add(Vector3.Lerp(a,b,k/(float)pieces));
                    }
            }
            if(points.Count<8) return null;
            float bottom=float.MaxValue,top=float.MinValue;
            foreach(var p in points) { bottom=Mathf.Min(bottom,p.y);top=Mathf.Max(top,p.y); }
            float height=top-bottom;
            if(height<.05f) return null;
            int count=Mathf.Clamp(Mathf.CeilToInt(height/.55f),2,7);
            float step=height/count,overlap=step*.2f;
            var result=new List<PropBand>(count*2);
            var slice=new List<Vector2>(points.Count);
            PropBand previous=default;bool previousSingle=false;
            for(int k=0;k<count;k++)
            {
                float low=bottom+step*k,high=low+step;
                slice.Clear();
                foreach(var p in points) if(p.y>=low-overlap && p.y<=high+overlap) slice.Add(new Vector2(p.x,p.z));
                if(slice.Count<4) { previousSingle=false;continue; }
                // Separate parts of a cluster (single crystals, mushrooms, scrap) keep their own boxes,
                // so the gaps between them stay as open as they look.
                var parts=SliceParts(slice,.25f,2);
                bool single=parts.Count==1;
                foreach(var part in parts)
                {
                    if(part.Count<4 || !FitSlice(part,out Vector2 center,out Vector2 size,out float yaw)) continue;
                    var band=new PropBand{Center=new Vector3(center.x,(low+high)*.5f,center.y),Size=new Vector3(size.x,step,size.y),Yaw=yaw};
                    // Merge consecutive single-part bands of nearly the same outline into one taller box.
                    if(single && previousSingle && result.Count>0 && Similar(previous,band))
                    {
                        float lastBottom=previous.Center.y-previous.Size.y*.5f,newTop=band.Center.y+band.Size.y*.5f;
                        previous.Center.y=(lastBottom+newTop)*.5f;previous.Size.y=newTop-lastBottom;
                        previous.Size.x=Mathf.Max(previous.Size.x,band.Size.x);previous.Size.z=Mathf.Max(previous.Size.z,band.Size.z);
                        result[result.Count-1]=previous;continue;
                    }
                    result.Add(band);previous=band;
                }
                previousSingle=single;
            }
            return result.ToArray();
        }

        static bool Similar(PropBand a,PropBand b) =>
            Mathf.Abs(Mathf.DeltaAngle(a.Yaw,b.Yaw))<8 && Vector2.Distance(new Vector2(a.Center.x,a.Center.z),new Vector2(b.Center.x,b.Center.z))<.12f &&
            Mathf.Abs(a.Size.x-b.Size.x)<.15f*Mathf.Max(a.Size.x,b.Size.x) && Mathf.Abs(a.Size.z-b.Size.z)<.15f*Mathf.Max(a.Size.z,b.Size.z);

        // Connected groups of slice points on a coarse grid; cells up to `reach` apart join one group.
        // At most six groups are kept per slice: the largest, which carry the actual mass of the prop.
        static List<List<Vector2>> SliceParts(List<Vector2> slice,float cell,int reach)
        {
            var cells=new Dictionary<Vector2Int,List<Vector2>>();
            foreach(var p in slice)
            {
                var key=new Vector2Int(Mathf.FloorToInt(p.x/cell),Mathf.FloorToInt(p.y/cell));
                if(!cells.TryGetValue(key,out var list)) cells[key]=list=new List<Vector2>();
                list.Add(p);
            }
            var parts=new List<List<Vector2>>();
            var seen=new HashSet<Vector2Int>();
            var queue=new Queue<Vector2Int>();
            foreach(var seed in cells.Keys)
            {
                if(!seen.Add(seed)) continue;
                var part=new List<Vector2>();queue.Enqueue(seed);
                while(queue.Count>0)
                {
                    var c=queue.Dequeue();part.AddRange(cells[c]);
                    for(int dx=-reach;dx<=reach;dx++) for(int dy=-reach;dy<=reach;dy++)
                    {
                        var n=new Vector2Int(c.x+dx,c.y+dy);
                        if(cells.ContainsKey(n) && seen.Add(n)) queue.Enqueue(n);
                    }
                }
                parts.Add(part);
            }
            parts.Sort((a,b)=>b.Count.CompareTo(a.Count));
            if(parts.Count>6) parts.RemoveRange(6,parts.Count-6);
            return parts;
        }

        // Oriented rectangle around one slice: principal axes, then a trimmed extent so a single
        // stray vertex (a frond tip or a decal flap) does not inflate the whole band.
        static bool FitSlice(List<Vector2> slice,out Vector2 center,out Vector2 size,out float yaw)
        {
            center=size=Vector2.zero;yaw=0;
            Vector2 mean=Vector2.zero;
            foreach(var p in slice) mean+=p;
            mean/=slice.Count;
            float xx=0,zz=0,xz=0;
            foreach(var p in slice) { Vector2 d=p-mean;xx+=d.x*d.x;zz+=d.y*d.y;xz+=d.x*d.y; }
            float theta=.5f*Mathf.Atan2(2*xz,xx-zz);
            Vector2 u=new Vector2(Mathf.Cos(theta),Mathf.Sin(theta)),v=new Vector2(-u.y,u.x);
            var along=new float[slice.Count];var across=new float[slice.Count];
            for(int i=0;i<slice.Count;i++) { Vector2 d=slice[i]-mean;along[i]=Vector2.Dot(d,u);across[i]=Vector2.Dot(d,v); }
            System.Array.Sort(along);System.Array.Sort(across);
            int trim=slice.Count>=40 ? Mathf.FloorToInt(slice.Count*.015f) : 0;
            float a0=along[trim],a1=along[slice.Count-1-trim],c0=across[trim],c1=across[slice.Count-1-trim];
            // Slight inset: rendered silhouettes are rough, and a hair of overlap reads better than an invisible wall.
            float width=Mathf.Max(.12f,(a1-a0)*.94f),depth=Mathf.Max(.12f,(c1-c0)*.94f);
            center=mean+u*((a0+a1)*.5f)+v*((c0+c1)*.5f);
            size=new Vector2(width,depth);
            // Unity's +X maps to (cos yaw, -sin yaw) in XZ, so the box yaw is the negated angle.
            yaw=-theta*Mathf.Rad2Deg;
            return float.IsFinite(width) && float.IsFinite(depth) && float.IsFinite(center.x) && float.IsFinite(center.y);
        }
    }
}
