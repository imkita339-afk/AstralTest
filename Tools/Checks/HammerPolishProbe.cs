using System;
using System.Globalization;
using System.IO;
using Astral;
using UnityEngine;

static class HammerPolishProbe
{
    static int checks;
    static void Check(bool pass,string label)
    { if(!pass) throw new Exception(label);checks++; }
    static HammerLightMotion.Sample Sample(double at,double hit,double end,int combo,bool axe) => HammerLightMotion.Evaluate(at,0,hit,end,combo,axe);
    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        string output=args[0];Directory.CreateDirectory(output);
        try
        {
            using(var trace=new StreamWriter(Path.Combine(output,"face-trajectory.csv")))
            {
                trace.WriteLine("axe,reson,combo,seconds,x,y,z,normalX,normalY,normalZ,finiteDerivativeAlignment,bodyYaw,bodyPitch,weight");
                foreach(bool axe in new[]{false,true}) foreach(float reson in new[]{5f,100f,400f}) foreach(int combo in new[]{0,1})
                {
                    double rate=.5*(1+reson/100),tempo=1/(rate*(.42+.63));
                    double hit=.42*tempo*HammerLightMotion.ContactScale,end=tempo*HammerLightMotion.CycleLength(.42f,.63f);
                    double before=hit*HammerLightMotion.DriveShare,after=before*HammerLightMotion.FollowAngle/HammerLightMotion.WindAngle,epsilon=before*.0005;
                    Check(Math.Abs(hit-before-.42*tempo*.68)<.00001,"loaded preparation retains its original duration");
                    Check(Math.Abs(before-.42*tempo*.32*.55)<.00001,"striking phase takes 55% of its former duration");
                    Check(Sample(0,hit,end,combo,axe).Weight==0,"starts continuously at idle");
                    var finished=Sample(end,hit,end,combo,axe);
                    Check(finished.Weight==0 && Math.Abs(finished.BodyYaw)<.0001f,"finishes without accumulated body offset");
                    float contactSpeed=0;
                    for(int i=0;i<=40;i++)
                    {
                        double t=hit-before*.4+(before*.4+after*.4)*i/40;
                        var current=Sample(t,hit,end,combo,axe);
                        Vector3 difference=Sample(t+epsilon,hit,end,combo,axe).FacePosition-Sample(t-epsilon,hit,end,combo,axe).FacePosition;
                        float length=(float)Math.Sqrt(difference.sqrMagnitude);
                        float alignment=Vector3.Dot(difference,current.FaceNormal)/length;
                        Check(length>0 && float.IsFinite(alignment) && alignment>.9999f,"active face follows actual finite displacement through contact");
                        Check(combo==0 ? difference.x>0 : difference.x<0,"character-relative left/right order");
                        Check(Math.Abs(current.FacePosition.y+.015f)<.00001f,"horizontal contact band rather than diagonal overhead slash");
                        Check(current.Weight==1 && current.Driving,"full rigid face pose throughout contact");
                        trace.WriteLine($"{axe},{reson},{combo},{t:F8},{current.FacePosition.x:F7},{current.FacePosition.y:F7},{current.FacePosition.z:F7},{current.FaceNormal.x:F7},{current.FaceNormal.y:F7},{current.FaceNormal.z:F7},{alignment:F7},{current.BodyYaw:F7},{current.BodyPitch:F7},{current.Weight:F7}");
                    }
                    var left=Sample(hit-epsilon,hit,end,combo,axe);var contact=Sample(hit,hit,end,combo,axe);var right=Sample(hit+epsilon,hit,end,combo,axe);
                    contactSpeed=(float)Math.Sqrt(contact.FaceVelocity.sqrMagnitude);
                    Check(contactSpeed>0 && Math.Abs(contact.FacePosition.x)<.0001f,"nonzero contact speed crosses aim centre exactly at HitAt");
                    Check((left.FaceVelocity-right.FaceVelocity).magnitude/contactSpeed<.005f,"velocity remains continuous across hit");
                    Check(Sample(hit-before*.7,hit,end,combo,axe).FaceVelocity.magnitude<contactSpeed*.4f,"visible acceleration before contact");
                    Check(Sample(hit+after*.7,hit,end,combo,axe).FaceVelocity.magnitude<contactSpeed*.4f,"inertia decelerates after contact");
                }
            }
            File.WriteAllText(Path.Combine(output,"verification.txt"),"PASS "+checks+" independent trajectory/face/direction/timing checks. Unity render and actual rig capture remain required.\n");
            Console.WriteLine("PASS "+checks+" independent hammer trajectory checks; no Unity process started.");return 0;
        }
        catch(Exception e) { File.WriteAllText(Path.Combine(output,"verification.txt"),"FAIL "+e);Console.Error.WriteLine(e);return 1; }
    }
}
