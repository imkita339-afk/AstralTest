using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // New geometry follows the actual Unity Cube cross·normal convention.
    internal sealed class WorldMeshDraft
    {
        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color ca, Color cb, Color cc)
        {
            if (Vector3.Dot(Vector3.Cross(b-a,c-a),outward)<0) { var v=b;b=c;c=v;var color=cb;cb=cc;cc=color; }
            if (Vector3.Cross(b-a,c-a).sqrMagnitude<1e-14f) return;
            int at=vertices.Count;vertices.Add(a);vertices.Add(b);vertices.Add(c);
            outward.Normalize();normals.Add(outward);normals.Add(outward);normals.Add(outward);
            colors.Add(ca);colors.Add(cb);colors.Add(cc);indices.Add(at);indices.Add(at+1);indices.Add(at+2);
            uv.Add(new Vector2(a.x,a.z));uv.Add(new Vector2(b.x,b.z));uv.Add(new Vector2(c.x,c.z));
        }
        public void Leaf(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color ca, Color cb, Color cc)
        { Triangle(a,b,c,n,ca,cb,cc);Triangle(a,c,b,-n,ca,cc,cb); }
        public Mesh Build(string name)
        {
            var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};
            mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
            var bounds=mesh.bounds;bounds.Expand(.35f);mesh.bounds=bounds;return mesh;
        }
    }
}
