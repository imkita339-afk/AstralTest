using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Astral;
using UnityEngine;

static class Numerics
{
    static int assertions,meshes,triangles,maxVertices,maxTriangles;
    static double minimumVolume=1e9,maximumVolume,minimumAgreement=1,ms;
    static void Check(bool pass,string message) {assertions++;if(!pass) throw new Exception(message);}
    static int Root(int[] parents,int a) {while(parents[a]!=a) {parents[a]=parents[parents[a]];a=parents[a];}return a;}
    static void Edge(Dictionary<long,int> edges,Dictionary<long,int> balance,int a,int b)
    {int sign=1;if(a>b) {int t=a;a=b;b=t;sign=-1;}long key=((long)a<<32)|(uint)b;edges.TryGetValue(key,out int count);edges[key]=count+1;balance.TryGetValue(key,out int flux);balance[key]=flux+sign;}
    static void Audit(CohesiveSlimeSurface mesh)
    {
        Check(!mesh.Overflowed,"fixed mesh capacity not exceeded");
        Check(mesh.VertexCount>40 && mesh.VertexCount<CohesiveSlimeSurface.MaximumX*CohesiveSlimeSurface.MaximumY*CohesiveSlimeSurface.MaximumZ,"non-empty bounded mesh");
        var parent=new int[mesh.VertexCount];for(int i=0;i<parent.Length;i++) parent[i]=i;
        var edges=new Dictionary<long,int>();var balance=new Dictionary<long,int>();double volume=0;
        for(int i=0;i<mesh.VertexCount;i++)
        {
            Vector3 v=mesh.Vertices[i];
            Check(!float.IsNaN(v.x+v.y+v.z) && v.x>CohesiveSlimeField.Minimum.x && v.x<CohesiveSlimeField.Maximum.x && v.y>=.005f && v.y<CohesiveSlimeField.Maximum.y && v.z>CohesiveSlimeField.Minimum.z && v.z<CohesiveSlimeField.Maximum.z,"vertex inside envelope");
            Check(Math.Abs(mesh.Normals[i].magnitude-1)<.001f,"finite unit normal");
        }
        for(int i=0;i<mesh.IndexCount;i+=3)
        {
            int a=mesh.Indices[i],b=mesh.Indices[i+1],c=mesh.Indices[i+2];
            Check(a>=0 && b>=0 && c>=0 && a<parent.Length && b<parent.Length && c<parent.Length,"index bounds");
            Vector3 va=mesh.Vertices[a],vb=mesh.Vertices[b],vc=mesh.Vertices[c];
            Vector3 cross=Vector3.Cross(vb-va,vc-va),normal=mesh.Normals[a]+mesh.Normals[b]+mesh.Normals[c];
            float agreement=Vector3.Dot(cross/(float)Math.Sqrt(cross.sqrMagnitude),normal.normalized);
            Check(cross.sqrMagnitude>0 && agreement>0,"outward normal/cross agreement (Unity Cube convention), area2="+F(cross.sqrMagnitude)+" agreement="+F(agreement));
            minimumAgreement=Math.Min(minimumAgreement,agreement);
            volume+=Vector3.Dot(va,Vector3.Cross(vb,vc))/6;
            parent[Root(parent,b)]=Root(parent,a);parent[Root(parent,c)]=Root(parent,a);
            Edge(edges,balance,a,b);Edge(edges,balance,b,c);Edge(edges,balance,c,a);
        }
        foreach(var item in edges)
        {
            int a=(int)(item.Key>>32),b=(int)item.Key;
            Vector3 va=mesh.Vertices[a],vb=mesh.Vertices[b];
            Check(item.Value==2,"manifold edge count="+item.Value+" at ["+F(va.x)+","+F(va.y)+","+F(va.z)+"] to ["+F(vb.x)+","+F(vb.y)+","+F(vb.z)+"]");
            Check(balance[item.Key]==0,"adjacent outward triangles traverse each shared edge in opposite directions");
        }
        int root=Root(parent,0);for(int i=1;i<parent.Length;i++) Check(Root(parent,i)==root,"single connected component");
        Check(volume>.01 && volume<.8,"positive bounded volume");minimumVolume=Math.Min(minimumVolume,volume);maximumVolume=Math.Max(maximumVolume,volume);
        meshes++;triangles+=mesh.IndexCount/3;maxVertices=Math.Max(maxVertices,mesh.VertexCount);maxTriangles=Math.Max(maxTriangles,mesh.IndexCount/3);
    }
    static string F(float value) => value.ToString("R",CultureInfo.InvariantCulture);
    static void Obj(CohesiveSlimeSurface mesh,string path)
    {
        var text=new StringBuilder("# EXACT runtime field/tetrahedral isosurface output, numerical harness, not a Unity GPU capture\n");
        for(int i=0;i<mesh.VertexCount;i++) {var v=mesh.Vertices[i];text.Append("v "+F(v.x)+" "+F(v.y)+" "+F(v.z)+"\n");}
        for(int i=0;i<mesh.VertexCount;i++) {var v=mesh.Normals[i];text.Append("vn "+F(v.x)+" "+F(v.y)+" "+F(v.z)+"\n");}
        for(int i=0;i<mesh.IndexCount;i+=3) text.Append("f "+(mesh.Indices[i]+1)+"//"+(mesh.Indices[i]+1)+" "+(mesh.Indices[i+1]+1)+"//"+(mesh.Indices[i+1]+1)+" "+(mesh.Indices[i+2]+1)+"//"+(mesh.Indices[i+2]+1)+"\n");
        File.WriteAllText(path,text.ToString());
    }
    static void Projectiles()
    {
        Check(CemeteryProjectileMath.VisualDistance(4,10,10,9.9,16)==4,"future sample cannot run a visual backwards");
        Check(Math.Abs(CemeteryProjectileMath.VisualDistance(4,10,10,11,16)-4.8f)<.00001f,"visual extrapolation capped to one network tick");
        Check(CemeteryProjectileMath.VisualDistance(9.8f,10,10,11,16)==10,"visual cannot run past swept endpoint");
        Check(CemeteryProjectileMath.SweepSphere(new Vector3(0,0,-8),new Vector3(0,0,8),1,out float at) && Math.Abs(at-.4375f)<1e-6,"high-dt through target");
        Check(CemeteryProjectileMath.SweepSphere(new Vector3(-4,0,0),new Vector3(4,0,0),1,out at) && Math.Abs(at-.375f)<1e-6,"moving player crossing projectile relative sweep");
        Check(!CemeteryProjectileMath.SweepSphere(new Vector3(2,0,-8),new Vector3(2,0,8),1,out at),"dodge off the locked line");
        Check(CemeteryProjectileMath.SweepSphere(new Vector3(.2f,0,0),new Vector3(2,0,0),1,out at) && at==0,"overlap starts at time zero");
        Check(!CemeteryProjectileMath.SweepSphere(new Vector3(0,0,8),new Vector3(0,0,16),1,out at),"target behind moving ray");
        Check(!CemeteryProjectileMath.SweepSphere(new Vector3(0,2,0),new Vector3(0,2,0),1,out at),"stationary non-overlap");
        var random=new Random(4261);
        for(int i=0;i<2000;i++)
        {
            float distance=2+(float)random.NextDouble()*20,radius=.2f+(float)random.NextDouble(),travel=distance+radius+3;
            bool hit=CemeteryProjectileMath.SweepSphere(new Vector3(0,0,-distance),new Vector3(0,0,travel-distance),radius,out at);
            Check(hit && Math.Abs(at-(distance-radius)/travel)<2e-5,"sweep analytic first contact");
            // A wall before this time must win the earliest-hit selection used in server code.
            float wall=(distance-radius)*.5f/travel;Check(wall<at,"wall ordered before player");
        }
    }
    static void Main(string[] args)
    {
        string output=args[0];Directory.CreateDirectory(output);Directory.CreateDirectory(Path.Combine(output,"surfaces"));
        bool continuation=args.Length>1 && args[1]=="continuation";
        var watch=Stopwatch.StartNew();var field=new CohesiveSlimeField(0);var surface=new CohesiveSlimeSurface();
        var vbuf=surface.Vertices;var ibuf=surface.Indices;var nbuf=surface.Normals;var uvbuf=surface.UV;
        var csv=new StringBuilder("frame,time,quality,vertices,triangles,coreX,coreY,coreZ,charge,impact\n");
        for(int frame=0;frame<(continuation ? 96 : 240);frame++)
        {
            float time=frame/30f,phase=time%3;
            float charge=phase<1 ? phase : 0,impact=phase>=1 && phase<1.3f ? 1-(phase-1)/.3f : 0;
            field.Step(frame%57==0 ? .2f : 1/30f,new Vector3((float)Math.Sin(time*2)*6,0,(float)Math.Cos(time)*5),charge,impact);
            if(frame%(continuation ? 8 : 4)!=0) continue;
            for(int quality=0;quality<3;quality++)
            {
                surface.Build(field,quality);
                try { Audit(surface); } catch {Obj(surface,Path.Combine(output,"failed-surface.obj"));Console.WriteLine("FAILED frame="+frame+" quality="+quality);throw;}
                csv.Append(frame+","+F(time)+","+quality+","+surface.VertexCount+","+surface.IndexCount/3+","+F(field.Core.x)+","+F(field.Core.y)+","+F(field.Core.z)+","+F(charge)+","+F(impact)+"\n");
                if(!continuation && quality==0 && frame<120 && frame%8==0) Obj(surface,Path.Combine(output,"surfaces","slime-"+frame.ToString("D3")+".obj"));
            }
        }
        Check(ReferenceEquals(vbuf,surface.Vertices) && ReferenceEquals(ibuf,surface.Indices) && ReferenceEquals(nbuf,surface.Normals) && ReferenceEquals(uvbuf,surface.UV),"stable reusable mesh buffers");
        for(int seed=1;seed<=(continuation ? 1 : 4);seed++)
        {
            var other=new CohesiveSlimeField(seed*4.731f);
            for(int frame=0;frame<90;frame++)
            {
                float t=frame*.071f+seed;
                other.Step(frame%17==0 ? .22f : .027f,new Vector3((float)Math.Sin(t*3)*12,0,(float)Math.Cos(t*2)*12),Math.Abs((float)Math.Sin(t)),Math.Abs((float)Math.Cos(t))*.7f);
                if(frame%9!=0) continue;
                for(int quality=0;quality<3;quality++) {surface.Build(other,quality);Audit(surface);}
            }
        }
        if(continuation) for(int progress=0;progress<=5;progress++)
        {
            field.SetFusion(new Vector3(-.18f,0,-.06f),new Vector3(.18f,0,-.04f),new Vector3(0,0,.19f),progress/5f);
            for(int quality=0;quality<3;quality++) {surface.Build(field,quality);Audit(surface);}
        }
        field.SetFusion(Vector3.zero,Vector3.zero,Vector3.zero,1);
        ms=watch.Elapsed.TotalMilliseconds;if(!continuation) Projectiles();
        // Warm the JIT before checking managed allocations of exactly the production numeric loop.
        field.Step(.016f,Vector3.zero,0,0);surface.Build(field,1);
        var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread");long allocated=-1;
        if(method!=null)
        {
            var counter=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);long before=counter();
            for(int i=0;i<20;i++) {field.Step(.016f,Vector3.zero,0,0);surface.Build(field,1);}
            allocated=counter()-before;Check(allocated==0,"zero managed allocations in field Step + surface Build");
        }
        File.WriteAllText(Path.Combine(output,"numerics.csv"),csv.ToString());
        File.WriteAllText(Path.Combine(output,"numerics.json"),"{\n  \"result\":\"PASS\",\n  \"assertions\":"+assertions+",\n  \"surface_cases\":"+meshes+",\n  \"triangles_audited\":"+triangles+",\n  \"max_vertices\":"+maxVertices+",\n  \"max_triangles\":"+maxTriangles+",\n  \"minimum_cross_normal_agreement\":"+minimumAgreement.ToString("R",CultureInfo.InvariantCulture)+",\n  \"minimum_volume\":"+minimumVolume.ToString("R",CultureInfo.InvariantCulture)+",\n  \"maximum_volume\":"+maximumVolume.ToString("R",CultureInfo.InvariantCulture)+",\n  \"numeric_allocated_bytes_20_rebuilds\":"+allocated+",\n  \"harness_elapsed_ms\":"+ms.ToString("F2",CultureInfo.InvariantCulture)+",\n  \"unity_gpu_or_physics_exercised\":false\n}\n");
        Console.WriteLine("PASS "+assertions+" assertions, "+meshes+" connected closed surfaces, "+triangles+" outward triangles, numeric allocations="+allocated);
    }
}
