using UnityEngine;

namespace Astral
{
    // Built-in render pipeline: world effects run before IMGUI, so HUD text stays sharp.
    [RequireComponent(typeof(Camera)),DisallowMultipleComponent]
    public sealed class AstralPostProcessing : MonoBehaviour
    {
        [Range(0,.5f)] public float Bloom=.14f;
        [Range(.3f,2)] public float BloomThreshold=.82f;
        [Range(0,.3f)] public float Vignette=.09f;
        Material material;
        void OnEnable()
        {
            var shader=Resources.Load<Shader>("AstralPostProcessing");
            if(shader && shader.isSupported) material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            GetComponent<Camera>().allowHDR=true;
        }
        void OnRenderImage(RenderTexture source,RenderTexture destination)
        {
            if(!material) { Graphics.Blit(source,destination);return; }
            bool reduced=(AstralSession.Instance && AstralSession.Instance.ReducedEffects) || !PerformanceDirector.BloomAllowed;
            RenderTexture a=null,b=null;
            try
            {
                material.SetFloat("_BloomStrength",reduced ? 0 : Bloom);
                material.SetFloat("_Threshold",BloomThreshold);material.SetFloat("_Vignette",Vignette);
                Vector4 edge=Vector4.zero;
                var player=AstralPlayer.Local;
                if(!reduced && player && !AstralHUD.CapturesInput)
                {
                    float impact=player.IncomingDamage.Impact(Time.unscaledTime);
                    if(impact>0)
                    {
                        Vector3 from=player.IncomingDamage.TowardSource;
                        Vector3 forward=Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
                        edge=new Vector4(Vector3.Dot(from,Vector3.Cross(Vector3.up,forward)),Vector3.Dot(from,forward),impact,0);
                    }
                }
                material.SetVector("_DamageEdge",edge);
                if(!reduced && Bloom>0)
                {
                    int w=Mathf.Max(1,source.width/4),h=Mathf.Max(1,source.height/4);
                    a=RenderTexture.GetTemporary(w,h,0,source.format);b=RenderTexture.GetTemporary(w,h,0,source.format);
                    a.filterMode=b.filterMode=FilterMode.Bilinear;
                    a.wrapMode=b.wrapMode=TextureWrapMode.Clamp;
                    Graphics.Blit(source,a,material,0);
                    for(int i=0;i<2;i++)
                    {
                        material.SetVector("_BlurDirection",new Vector4((1+i)/((float)w),0,0,0));Graphics.Blit(a,b,material,1);
                        material.SetVector("_BlurDirection",new Vector4(0,(1+i)/((float)h),0,0));Graphics.Blit(b,a,material,1);
                    }
                    material.SetTexture("_BloomTex",a);
                }
                else material.SetTexture("_BloomTex",Texture2D.blackTexture);
                Graphics.Blit(source,destination,material,2);
            }
            finally
            {
                material.SetTexture("_BloomTex",Texture2D.blackTexture);
                if(a) RenderTexture.ReleaseTemporary(a);if(b) RenderTexture.ReleaseTemporary(b);
            }
        }
        void OnDisable() { if(material) Destroy(material);material=null; }
    }
}
