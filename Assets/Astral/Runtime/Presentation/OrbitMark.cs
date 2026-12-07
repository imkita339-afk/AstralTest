using UnityEngine;
using UnityEngine.UI;

namespace Astral
{
    // The title cursor and the loading astrolabe share the same four-point star.
    sealed class OrbitMark : MaskableGraphic
    {
        internal bool Orbits;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            float star = radius * (Orbits ? .56f : 1);
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(center + axis * (i % 2 == 0 ? star : star * .27f), color, Vector2.zero);
            }
            for (int i = 0; i < 8; i++) mesh.AddTriangle(0, 1 + (i + 1) % 8, 1 + i);
            if (!Orbits) return;
            for (int arc = 0; arc < 2; arc++)
            {
                int first = mesh.currentVertCount;
                for (int step = 0; step <= 28; step++)
                {
                    float angle = (arc * 180 + step * 5 + 15) * Mathf.Deg2Rad;
                    var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    mesh.AddVert(center + axis * radius, color, Vector2.zero);
                    mesh.AddVert(center + axis * (radius - 1.7f), color, Vector2.zero);
                    if (step == 0) continue;
                    int end = first + step * 2;
                    mesh.AddTriangle(end - 2, end, end - 1);
                    mesh.AddTriangle(end, end + 1, end - 1);
                }
            }
        }
    }
}
