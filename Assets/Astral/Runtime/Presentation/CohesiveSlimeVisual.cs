using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    [DefaultExecutionOrder(50)]
    public sealed class CohesiveSlimeVisual : MonoBehaviour
    {
        static readonly List<CohesiveSlimeVisual> Active=new List<CohesiveSlimeVisual>();
        static int scheduledFrame=-1,cursor;
        static readonly int PhaseId=Shader.PropertyToID("_Phase"),ChargeId=Shader.PropertyToID("_Energy");
        static readonly int EmberId=Shader.PropertyToID("_EmberCenter");
        static readonly int CurrentId=Shader.PropertyToID("_Current");
        Vector2 advection;
        CohesiveSlimeField field;
        CohesiveSlimeSurface surface;
        Mesh mesh;
        MeshRenderer shell;
        MeshRenderer ember;
        Transform core;
        MaterialPropertyBlock properties;
        float nextBuild,clock;
        int quality=1;
        public int SurfaceVertices => surface==null ? 0 : surface.VertexCount;
        public int SurfaceTriangles => surface==null ? 0 : surface.IndexCount/3;
        public int MeshBuilds { get; private set; }
        public int Quality => quality;
        public float LastBuildMilliseconds { get; private set; }
        public static int ActiveCount => Active.Count;
        public static int BuildsThisFrame { get; private set; }
        public CohesiveSlimeField Field => field;
        public Mesh SurfaceMesh => mesh;

        void Awake()
        {
            properties=new MaterialPropertyBlock();
            field=new CohesiveSlimeField((GetInstanceID()&255)*.073f);surface=new CohesiveSlimeSurface();
            mesh=new Mesh{name="Live cohesive slime isosurface",indexFormat=IndexFormat.UInt32};mesh.MarkDynamic();
            shell=CemeteryPolishGeometry.Renderer("Liquid isosurface",transform,mesh,CemeteryPolishGeometry.Material("SlimeLiquid"),out _);
            // The submerged ember adds a feathered glow before the liquid absorbs its light.
            ember=CemeteryPolishGeometry.Renderer("Submerged stellar core",transform,CemeteryPolishGeometry.Sphere,CemeteryPolishGeometry.Material("SlimeCore"),out core);
            core.localPosition=field.Core;core.localScale=new Vector3(.101f,.092f,.113f);
            shell.shadowCastingMode=ShadowCastingMode.Off;ember.receiveShadows=false;
        }
        void OnEnable()
        {
            if(!Active.Contains(this)) Active.Add(this);
            field.ResetMotion();
            advection=Vector2.zero;
            nextBuild=0;
        }
        void OnDisable() { Active.Remove(this);cursor=Active.Count>0 ? cursor%Active.Count : 0; }
        public void SetShown(bool show) {enabled=show;shell.enabled=show;ember.enabled=show;}
        public void SetFusion(Vector3 a,Vector3 b,Vector3 c,float t) {field.SetFusion(a,b,c,t);}
        public void Present(float dt,Vector3 localVelocity,float windup,float contact,bool reduced)
        {
            clock+=dt;field.Step(dt,localVelocity,windup,contact);
            core.localPosition=field.Core+new Vector3(Mathf.Sin(clock*1.4f)*.018f,-.018f,.072f+Mathf.Cos(clock*1.1f)*.012f);
            Vector3 flow=field.Flow;advection+=new Vector2(flow.x,flow.z)*(dt*.58f);
            properties.SetVector(CurrentId,new Vector4(flow.x,flow.z,advection.x,advection.y));
            properties.SetVector(EmberId,core.localPosition);
            properties.SetFloat(PhaseId,clock);properties.SetFloat(ChargeId,windup+contact*.4f);shell.SetPropertyBlock(properties);
            core.localRotation=Quaternion.Euler(24+8*Mathf.Sin(clock*.4f),clock*9,15);
            float distance=Camera.main ? Vector3.Distance(Camera.main.transform.position,transform.position) : 25;
            quality=distance<17 && Active.Count<=5 && !reduced ? 0 : distance<38 && Active.Count<=16 ? 1 : 2;
        }
        void LateUpdate()
        {
            // One fair round-robin scheduler shared by ALL slime instances, never N independent budgets.
            if(scheduledFrame==Time.frameCount) return;scheduledFrame=Time.frameCount;BuildsThisFrame=0;
            int visited=0,cellBudget=16000;
            while(visited<Active.Count && BuildsThisFrame<2 && Active.Count>0)
            {
                cursor%=Active.Count;var item=Active[cursor];cursor=(cursor+1)%Active.Count;visited++;
                if(!item || Time.time<item.nextBuild) continue;
                bool visible=item.shell.isVisible || item.MeshBuilds==0;
                int cost=item.quality==0 ? 9216 : item.quality==1 ? 3888 : 1152;
                if(cost>cellBudget) continue;
                if(!visible && item.MeshBuilds>0) { item.nextBuild=Time.time+.45f;continue; }
                item.Rebuild();cellBudget-=cost;BuildsThisFrame++;
                float hz=item.quality==0 ? 30 : item.quality==1 ? 12 : Active.Count>24 ? 4 : 8;
                item.nextBuild=Time.time+1/hz;
            }
        }
        void Rebuild()
        {
            double began=Time.realtimeSinceStartupAsDouble;
            surface.Build(field,quality);
            if(surface.Overflowed)
            {
                quality=Mathf.Min(2,quality+1);surface.Build(field,quality);
                if(surface.Overflowed) {Debug.LogError("Bounded slime surface buffer overflow",this);return;}
            }
            // Set the index count to zero before a lower vertex count: stale high-LOD triangles
            // must not reference vertices beyond the new low-LOD buffer range.
            mesh.SetIndices(surface.Indices,0,0,MeshTopology.Triangles,0,false);
            mesh.SetVertices(surface.Vertices,0,surface.VertexCount,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetNormals(surface.Normals,0,surface.VertexCount,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetUVs(0,surface.UV,0,surface.VertexCount,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetIndices(surface.Indices,0,surface.IndexCount,MeshTopology.Triangles,0,false);
            mesh.bounds=new Bounds((CohesiveSlimeField.Minimum+CohesiveSlimeField.Maximum)*.5f,CohesiveSlimeField.Maximum-CohesiveSlimeField.Minimum);
            MeshBuilds++;LastBuildMilliseconds=(float)((Time.realtimeSinceStartupAsDouble-began)*1000);
        }
        void OnDestroy() { if(mesh) Destroy(mesh); }
    }
}
