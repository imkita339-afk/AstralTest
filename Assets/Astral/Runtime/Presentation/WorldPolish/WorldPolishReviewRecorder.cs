using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Astral
{
    // Explicit review API only. No file logging in normal gameplay unless the
    // integrator creates this component and calls BeginForReview.
    public sealed class WorldPolishReviewRecorder : MonoBehaviour
    {
        SectorWorld world;StreamWriter writer;int generation;
        CosmicSealAnimator[] seals;
        WorldVegetationPatch[] foliage;
        WorldCrystalHabitat[] habitats;
        public void BeginForReview(SectorWorld target,string path)
        {
            EndForReview();world=target;Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            writer=new StreamWriter(path,false);
            writer.WriteLine("frame,time,dt,biome,generation,gate,logical_closed,collision_enabled,visibility,animating,tufts,active_moths");
            generation=int.MinValue;
        }
        void LateUpdate()
        {
            if(writer==null || !world)return;
            if(generation!=world.WorldGenerationToken)
            {
                generation=world.WorldGenerationToken;seals=world.SealAnimations.ToArray();
                foliage=world.GetComponentsInChildren<WorldVegetationPatch>();habitats=world.GetComponentsInChildren<WorldCrystalHabitat>();
            }
            int tufts=0,moths=0;
            foreach(var p in foliage)if(p)tufts+=p.TuftCount;
            foreach(var p in habitats)if(p)moths+=p.ActiveMoths;
            foreach(var seal in seals)
            {
                if(!seal)continue;
                writer.Write(Time.frameCount);writer.Write(',');writer.Write(Time.unscaledTime.ToString("F5",CultureInfo.InvariantCulture));writer.Write(',');
                writer.Write(Time.unscaledDeltaTime.ToString("F5",CultureInfo.InvariantCulture));writer.Write(',');writer.Write((int)world.CurrentBiome);writer.Write(',');writer.Write(generation);writer.Write(',');
                writer.Write('"');writer.Write(seal.name.Replace("\"","\"\""));writer.Write("\",");
                writer.Write(seal.LogicallyClosed ? 1 : 0);writer.Write(',');writer.Write(seal.CollisionEnabled ? 1 : 0);writer.Write(',');
                writer.Write(seal.Visibility.ToString("F5",CultureInfo.InvariantCulture));writer.Write(',');writer.Write(seal.IsAnimating ? 1 : 0);writer.Write(',');writer.Write(tufts);writer.Write(',');writer.WriteLine(moths);
            }
            if(Time.frameCount%60==0)writer.Flush();
        }
        public void EndForReview() { if(writer!=null) { writer.Flush();writer.Dispose();writer=null; } }
        void OnDestroy()=>EndForReview();
    }
}
