using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // A module shares one mesh per finish. Rings follow the bend without twisting at vertical elbows.
    internal sealed class SceneryTubes
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        public bool Empty => vertices.Count == 0;

        public void Add(Vector3[] path, float[] radii, int sides)
        {
            int first = vertices.Count;
            Vector3 tangent = (path[1] - path[0]).normalized;
            Vector3 side = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < .85f ? Vector3.up : Vector3.right).normalized;
            float length = 0;
            for (int i = 0; i < path.Length; i++)
            {
                tangent = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                side = Vector3.ProjectOnPlane(side, tangent).normalized;
                Vector3 across = Vector3.Cross(tangent, side);
                if (i > 0) length += Vector3.Distance(path[i - 1], path[i]);
                for (int k = 0; k <= sides; k++)
                {
                    float a = 2 * Mathf.PI * k / sides;
                    Vector3 n = side * Mathf.Cos(a) + across * Mathf.Sin(a);
                    vertices.Add(path[i] + radii[i] * n);
                    normals.Add(n);
                    uv.Add(new Vector2(k / (float)sides, length * .45f));
                    if (i == 0 || k == sides) continue;
                    int v = first + (i - 1) * (sides + 1) + k;
                    indices.Add(v); indices.Add(v + 1); indices.Add(v + sides + 1);
                    indices.Add(v + 1); indices.Add(v + sides + 2); indices.Add(v + sides + 1);
                }
            }
        }

        public void Collar(Vector3 center, Vector3 axis, float radius, float width)
        {
            Vector3 offset = axis.normalized * width * .5f;
            Add(new[] { center - offset, center - offset * .78f, center + offset * .78f, center + offset },
                new[] { radius, radius * 1.14f, radius * 1.14f, radius }, 16);
        }

        public void Beam(Vector3 a, Vector3 b, float width, float height)
        {
            Vector3 axis = (b-a).normalized;
            Vector3 side = Vector3.Cross(Mathf.Abs(axis.y)<.95f ? Vector3.up : Vector3.forward, axis).normalized;
            Vector3 up = Vector3.Cross(axis,side);
            Vector3 x = side * (width*.5f), y = up * (height*.5f);
            Face(a-x-y,b-x-y,b+x-y,a+x-y,-up);
            Face(a-x+y,a+x+y,b+x+y,b-x+y,up);
            Face(a-x-y,a-x+y,b-x+y,b-x-y,-side);
            Face(a+x-y,b+x-y,b+x+y,a+x+y,side);
            Face(a-x-y,a+x-y,a+x+y,a-x+y,-axis);
            Face(b-x-y,b-x+y,b+x+y,b+x-y,axis);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0) (b,d)=(d,b);
            int at=vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            normals.Add(normal); normals.Add(normal); normals.Add(normal); normals.Add(normal);
            float u=Vector3.Distance(a,b)*.55f, v=Vector3.Distance(a,d)*.55f;
            uv.Add(Vector2.zero); uv.Add(new Vector2(u,0)); uv.Add(new Vector2(u,v)); uv.Add(new Vector2(0,v));
            indices.Add(at); indices.Add(at+1); indices.Add(at+2);
            indices.Add(at); indices.Add(at+2); indices.Add(at+3);
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0); mesh.RecalculateTangents();
            return mesh;
        }
    }
}
