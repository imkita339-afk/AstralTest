using System;
using UnityEngine;
using UnityEngine.UI;

namespace Astral
{
    // The title illustration is authored in top-left pixel coordinates. The UI above
    // it keeps the normal menu scaler and its own pointer and keyboard hit regions.
    internal sealed class TowerMenuPainting : MonoBehaviour
    {
        const string Folder = "UI/TowerMenu/";
        internal const float ArtWidth = 1672f, ArtHeight = 941f, Overscan = 1.05f;
        static readonly int Clock = Shader.PropertyToID("_Clock");
        static readonly int Pointer = Shader.PropertyToID("_Pointer");
        static readonly int ArtToClip = Shader.PropertyToID("_ArtToClip");
        static readonly int Tint = Shader.PropertyToID("_SceneTint");

        [Serializable] internal struct Box { public float x, y, width, height; }
        [Serializable] internal struct Rgba { public byte r, g, b, a; }
        [Serializable] internal struct Layer
        {
            public Box bounds, uv;
            public int page, plane, effect;
            public Vector4 param;
            public Rgba tint;
        }
        [Serializable] sealed class Painting { public int pageCount; public Layer[] layers; }

        Material paint;
        Vector2 cursor;
        float elapsed;
        RectTransform frame;

        internal static TowerMenuPainting Create(RawImage fallback)
        {
            var manifest = Resources.Load<TextAsset>(Folder + "Scene");
            var shader = Resources.Load<Shader>(Folder + "Painting");
            if (!manifest || !shader || !shader.isSupported) return null;
            var scene = JsonUtility.FromJson<Painting>(manifest.text);
            if (scene == null || scene.layers == null || scene.layers.Length == 0) return null;
            var pages = new Texture2D[scene.pageCount];
            for (int i = 0; i < pages.Length; ++i)
            {
                pages[i] = Resources.Load<Texture2D>(Folder + "Paint" + i);
                if (!pages[i]) return null;
            }
            var group = new GameObject("Живая долина", typeof(RectTransform), typeof(Canvas));
            group.transform.SetParent(fallback.transform, false);
            Fill((RectTransform)group.transform);
            group.GetComponent<Canvas>().additionalShaderChannels =
                AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;
            var view = group.AddComponent<TowerMenuPainting>();
            view.frame = (RectTransform)group.transform;
            view.paint = new Material(shader) {name = "Tower menu painting", hideFlags = HideFlags.HideAndDontSave};
            // Only consecutive layers may share a batch: fog and scenery must keep their occlusion order.
            int begin = 0;
            while (begin < scene.layers.Length)
            {
                int page = scene.layers[begin].page, end = begin + 1;
                while (end < scene.layers.Length && scene.layers[end].page == page) ++end;
                var part = new GameObject("План " + begin, typeof(RectTransform), typeof(CanvasRenderer));
                part.transform.SetParent(group.transform, false);
                Fill((RectTransform)part.transform);
                var batch = part.AddComponent<TowerPaintBatch>();
                batch.Initialize(scene.layers, begin, end, pages[page], view.paint);
                begin = end;
            }
            fallback.enabled = false;
            return view;
        }

        static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static float Cover(Rect rect) => Mathf.Max(rect.width / ArtWidth, rect.height / ArtHeight) * Overscan;
        internal void SetTint(Color color) => paint.SetColor(Tint, color);

        internal void Animate(bool reduced)
        {
            if (!isActiveAndEnabled) return;
            Rect rect = frame.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            Vector2 target = Vector2.zero;
            if (!reduced && Application.isFocused && (Input.mousePresent || Input.touchCount > 0))
            {
                Vector2 point = Input.touchCount > 0 ? Input.GetTouch(0).position : (Vector2)Input.mousePosition;
                if (point.x >= 0 && point.x <= Screen.width && point.y >= 0 && point.y <= Screen.height)
                    target = new Vector2(2f * point.x / Screen.width - 1f, 1f - 2f * point.y / Screen.height);
            }
            float delta = Mathf.Min(.1f, Time.unscaledDeltaTime);
            cursor = reduced ? Vector2.zero : Vector2.Lerp(cursor, target, 1f - Mathf.Exp(-delta * 16.67f));
            if (!reduced) elapsed += delta;
            float scale = Cover(rect);
            paint.SetFloat(Clock, reduced ? 0f : elapsed);
            paint.SetVector(Pointer, cursor);
            paint.SetVector(ArtToClip, new Vector4(2 * scale / rect.width, -2 * scale / rect.height, 0, 0));
        }
        void OnDisable() { cursor = Vector2.zero; }
        void OnDestroy() { if (paint) Destroy(paint); }
    }

    internal sealed class TowerPaintBatch : MaskableGraphic
    {
        TowerMenuPainting.Layer[] layers;
        int start, end;
        Texture texture;
        public override Texture mainTexture => texture ? texture : s_WhiteTexture;

        internal void Initialize(TowerMenuPainting.Layer[] source, int first, int limit, Texture page, Material shader)
        {
            layers = source; start = first; end = limit; texture = page; material = shader;
            raycastTarget = false; maskable = false;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (layers == null) return;
            Rect rect = rectTransform.rect;
            float scale = TowerMenuPainting.Cover(rect);
            float aspect = rect.width / Mathf.Max(1f, rect.height);
            float focusY = .5f + .145f * Mathf.InverseLerp(1.86f, 3.55f, aspect);
            var origin = rect.center + new Vector2(-TowerMenuPainting.ArtWidth * .5f, TowerMenuPainting.ArtHeight * focusY) * scale;
            for (int i = start; i < end; i++)
            {
                var layer = layers[i];
                // Fine skinning across hood, wrists and hem; the transparent gaps remain
                // part of the authored costume. Reeds require only a few vertical strips.
                int cols = layer.effect == 4 ? 29 : 1;
                int rows = layer.effect == 4 ? 34 : layer.effect == 3 ? 6 : 1;
                int first = mesh.currentVertCount;
                for (int y = 0; y <= rows; ++y)
                for (int x = 0; x <= cols; ++x)
                {
                    float u = (float)x / cols, v = (float)y / rows;
                    float px = layer.bounds.x + u * layer.bounds.width, py = layer.bounds.y + v * layer.bounds.height;
                    var vert = UIVertex.simpleVert;
                    vert.position = origin + new Vector2(px, -py) * scale;
                    vert.color = new Color32(layer.tint.r,layer.tint.g,layer.tint.b,layer.tint.a);
                    bool mirror = (layer.effect == 3 || layer.effect == 10) && layer.param.z > .5f;
                    vert.uv0 = new Vector4(layer.uv.x + (mirror ? 1-u : u) * layer.uv.width,
                        layer.uv.y + (1-v) * layer.uv.height,0,0);
                    vert.uv1 = new Vector4(u,v,layer.uv.height,layer.bounds.height);
                    vert.uv2 = new Vector4(px,py,layer.plane,layer.effect);
                    vert.uv3 = layer.param;
                    mesh.AddVert(vert);
                    if (x == cols || y == rows) continue;
                    int a = first + y*(cols+1) + x;
                    mesh.AddTriangle(a,a+1,a+cols+1); mesh.AddTriangle(a+1,a+cols+2,a+cols+1);
                }
            }
        }
    }
}
