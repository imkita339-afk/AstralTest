using UnityEngine;

namespace Astral
{
    // Shared by the inventory and world. These are presentation IDs, never gameplay rules.
    public enum PlanetVfxIdentity : byte { Mercury, Venus, Earth, Moon, Mars, Phobos, Neptune, Pluto, Spatium }

    public static class PlanetVfxStyle
    {
        public static bool Reduced => AstralSession.Instance && AstralSession.Instance.ReducedEffects;
        public static PlanetVfxIdentity Identity(string id)
        {
            switch(id)
            {
                case "mercury": return PlanetVfxIdentity.Mercury;
                case "venus": return PlanetVfxIdentity.Venus;
                case "earth": return PlanetVfxIdentity.Earth;
                case "moon": return PlanetVfxIdentity.Moon;
                case "mars": return PlanetVfxIdentity.Mars;
                case "phobos": return PlanetVfxIdentity.Phobos;
                case "neptune": return PlanetVfxIdentity.Neptune;
                case "pluto": return PlanetVfxIdentity.Pluto;
                default: return PlanetVfxIdentity.Spatium;
            }
        }
        public static Color Color(PlanetVfxIdentity id)
        {
            switch(id)
            {
                case PlanetVfxIdentity.Mercury:return new Color(.76f,.84f,.91f);
                case PlanetVfxIdentity.Venus:return new Color(.94f,.68f,.40f);
                case PlanetVfxIdentity.Earth:return new Color(.43f,.89f,.72f);
                case PlanetVfxIdentity.Moon:return new Color(.73f,.81f,1);
                case PlanetVfxIdentity.Mars:return new Color(.96f,.43f,.27f);
                case PlanetVfxIdentity.Phobos:return new Color(.83f,.51f,.62f);
                case PlanetVfxIdentity.Neptune:return new Color(.36f,.68f,.96f);
                case PlanetVfxIdentity.Pluto:return new Color(.68f,.51f,.85f);
                default:return new Color(.48f,.89f,.96f);
            }
        }
        public static float Opacity(AstralPlayer owner)
        {
            return owner && !owner.IsOwner && AstralSession.Instance && AstralSession.Instance.Catalog
                ? Mathf.Clamp01(AstralSession.Instance.Catalog.FriendlyEffectOpacity) : 1;
        }
        public static LineRenderer Line(string name,Transform parent,Color tint,float width)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(parent,false);
            var line=go.AddComponent<LineRenderer>();
            // Shared alpha material: no material allocation per ring and no squared tint/alpha.
            line.sharedMaterial=CosmicVisuals.Particles;
            line.startColor=line.endColor=tint;line.startWidth=line.endWidth=width;
            line.useWorldSpace=true;line.numCapVertices=2;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;line.textureMode=LineTextureMode.Stretch;
            return line;
        }
        public static Vector3 Surface(Vector3 point,float lift=.08f)
            => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point,lift) : point+Vector3.up*lift;

        public static void Arc(LineRenderer line,Vector3 center,float radius,float phase,float sweep,float lift=.08f,int segments=48)
        {
            line.positionCount=segments+1;
            for(int i=0;i<=segments;i++)
            {
                float a=(phase+sweep*i/segments)*Mathf.Deg2Rad;
                line.SetPosition(i,Surface(center+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius),lift));
            }
        }
        public static void Tint(LineRenderer line,Color color,float alpha)
        {
            color.a*=Mathf.Clamp01(alpha);line.startColor=line.endColor=color;
        }
    }
}
