using System;

namespace Astral.Core
{
    public static class BiomeRelief
    {
        static double Smooth(double x) { x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x); }
        public static float Height(BiomeId biome,float x,float z,int seed)
        {
            double phase=((uint)TowerRoute.Seed(seed,0,0,9)%4096)*Math.PI/2048;
            double Sample(double px,double pz)
            {
                if(biome==BiomeId.StarCemetery)
                {
                    // A broad windward face and shorter lee slope follow a bending crest.
                    double crest=px*.125+pz*.067+phase+.73*Math.Sin(pz*.063-phase);
                    return 2.35*Math.Sin(crest)+.48*Math.Sin(2*crest-.48)
                        +.90*Math.Sin(pz*.102-px*.032-phase)+.16*Math.Sin(px*.285+pz*.134+phase);
                }
                if(biome==BiomeId.Mycelium)
                {
                    double wave=.5+.5*Math.Sin(px*.08+phase)*Math.Cos(pz*.065-phase*.4);
                    return 4.5*Smooth((wave-.2)/.6)+.55*Math.Sin(pz*.17+px*.045+phase);
                }
                return 3.6*Smooth((Math.Sin(px*.075+phase)+.65)/1.3)+1.2*Math.Sin(pz*.065-phase);
            }
            return (float)(Sample(x,z)-Sample(0,0));
        }
    }
}
