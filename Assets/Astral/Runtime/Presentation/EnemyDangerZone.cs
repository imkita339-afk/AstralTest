using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // The filled danger area under an enemy attack: a translucent glowing floor draped over the
    // terrain, a bright rim, and a fill that sweeps from the source to the rim as the windup runs.
    // When the aim locks, the rim turns white-hot and pulses. Lines remain the crisp outline;
    // this mesh is the readable "do not stand here". Presentation only.
    public sealed class EnemyDangerZone : MonoBehaviour
    {
        Mesh mesh;
        Material material;
        MeshRenderer meshRenderer;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Color> colors=new List<Color>();
        readonly List<Vector2> uvs=new List<Vector2>();
        readonly List<int> indices=new List<int>();
        static readonly Color Hot=new Color(1,.3f,.14f),Locked=new Color(1,.86f,.7f);

        public static EnemyDangerZone Create(Transform owner)
        {
            var go=new GameObject("Danger zone fill"){layer=2};go.transform.SetParent(owner,false);
            var zone=go.AddComponent<EnemyDangerZone>();zone.Initialize();return zone;
        }
        void Initialize()
        {
            mesh=new Mesh{name="Danger zone"};mesh.MarkDynamic();
            material=new Material(CosmicVisuals.Particles){name="Danger zone fill",mainTexture=Texture2D.whiteTexture,renderQueue=3050};
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            meshRenderer=gameObject.AddComponent<MeshRenderer>();meshRenderer.sharedMaterial=material;
            meshRenderer.shadowCastingMode=ShadowCastingMode.Off;meshRenderer.receiveShadows=false;
            meshRenderer.enabled=false;
        }
        public void Hide() { if(meshRenderer) meshRenderer.enabled=false; }

        Color Shade(float radial,float progress,bool locked,float pulse)
        {
            // radial: 0 at the source, 1 at the rim. Fill grows outward with the windup.
            float filled=1-Mathf.SmoothStep(progress-.06f,progress+.02f,radial);
            float rim=Mathf.SmoothStep(.86f,1,radial);
            Color c=Color.Lerp(Hot,Locked,locked ? .55f+.45f*pulse : 0);
            float reduced=PlanetVfxStyle.Reduced ? .8f : 1;
            c.a=(.035f+.1f*filled+.42f*rim*(locked ? .8f+.2f*pulse : .6f))*reduced;
            return c;
        }
        void Begin(Func<Vector3,Vector3> drape)
        {
            vertices.Clear();colors.Clear();uvs.Clear();indices.Clear();
            transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        }
        void Upload()
        {
            mesh.Clear();mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetUVs(0,uvs);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
            meshRenderer.enabled=true;
        }
        float Pulse => PlanetVfxStyle.Reduced ? 1 : .5f+.5f*Mathf.Sin(Time.time*22);

        // A disc or a sector (angle < 360) around center, facing direction.
        public void Area(Vector3 center,Vector3 direction,float radius,float angle,float progress,bool locked,Func<Vector3,Vector3> drape)
        {
            Begin(drape);
            int rings=7,segments=angle>=359 ? 36 : Mathf.Max(8,Mathf.CeilToInt(angle/10));
            float pulse=Pulse;
            Vector3 forward=new Vector3(direction.x,0,direction.z);if(forward.sqrMagnitude<.001f) forward=Vector3.forward;forward.Normalize();
            bool full=angle>=359;
            vertices.Add(drape(center));colors.Add(Shade(0,progress,locked,pulse));uvs.Add(new Vector2(.5f,.5f));
            for(int r=1;r<=rings;r++)
            {
                float radial=r/(float)rings;
                for(int s=0;s<=segments;s++)
                {
                    float a=full ? s*360f/segments : -angle*.5f+angle*s/segments;
                    Vector3 p=center+Quaternion.Euler(0,a,0)*forward*radius*radial;
                    vertices.Add(drape(p));colors.Add(Shade(radial,progress,locked,pulse));uvs.Add(new Vector2(.5f,.5f));
                }
            }
            int row=segments+1;
            for(int s=0;s<segments;s++) indices.AddRange(new[]{0,1+s+1,1+s});
            for(int r=1;r<rings;r++)
            {
                int a0=1+(r-1)*row,b0=1+r*row;
                for(int s=0;s<segments;s++) indices.AddRange(new[]{a0+s,a0+s+1,b0+s+1,a0+s,b0+s+1,b0+s});
            }
            Upload();
        }

        // A lane from a to b: a charge path. The fill runs from the source along the lane.
        public void Lane(Vector3 a,Vector3 b,float halfWidth,float progress,bool locked,Func<Vector3,Vector3> drape)
        {
            Begin(drape);
            Vector3 d=b-a;d.y=0;float length=d.magnitude;if(length<.1f) { Hide();return; }
            Vector3 along=d/length,side=Vector3.Cross(Vector3.up,along);
            int steps=Mathf.Clamp(Mathf.CeilToInt(length/.6f),2,40),across=4;float pulse=Pulse;
            for(int i=0;i<=steps;i++)
            {
                float u=i/(float)steps;
                for(int j=0;j<=across;j++)
                {
                    float v=j/(float)across*2-1;
                    Vector3 p=a+along*length*u+side*halfWidth*v;
                    // Edges and the far end form the rim; the fill sweeps along the lane.
                    float edge=Mathf.Max(Mathf.Abs(v),Mathf.SmoothStep(.9f,1,u));
                    Color c=Shade(Mathf.Lerp(u*.86f,1,Mathf.SmoothStep(.75f,1,edge)),progress,locked,pulse);
                    vertices.Add(drape(p));colors.Add(c);uvs.Add(new Vector2(.5f,.5f));
                }
            }
            int row=across+1;
            for(int i=0;i<steps;i++) for(int j=0;j<across;j++)
            {
                int q=i*row+j;indices.AddRange(new[]{q,q+row,q+row+1,q,q+row+1,q+1});
            }
            Upload();
        }

        void OnDestroy() { if(mesh) Destroy(mesh);if(material) Destroy(material); }
    }
}
