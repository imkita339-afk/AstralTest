#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The fight of two heroes in two real game processes: chords of planets, the golden planet, a shadow for each hero,
    // two planets drunk at once, both flanks, a fallen hero and one who leaves. The host moves both heroes; files only
    // ask the client for a picture, everything else travels over the network.
    // Run two Development players with -astral-karax-coop <dir>, the second one also with -karax-client.
    internal sealed partial class KaraxVerification
    {
        bool coop,client;AstralPlayer mate;readonly float[] lostBy=new float[2];
        void HurtA(float a,float b) { if(b<a) lostBy[0]+=a-b; }
        void HurtB(float a,float b) { if(b<a) lostBy[1]+=a-b; }
        void Put(AstralPlayer p,Vector3 at) => p.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(at,.15f));
        void Heal() { foreach(var p in new[]{player,mate}) if(p) p.Health.Value=p.MaxHealth; }
        IEnumerator Both(string name)
        {
            File.WriteAllText(FileAt("shot-"+name+".txt"),"");Overview();yield return Capture("host-"+name+".png");
        }
        // One attack, both heroes held where the caller says; what each lost is in lostBy.
        IEnumerator Together(KaraxAct act,Func<KaraxStrike,double,(Vector3,Vector3)> where,string shot=null,float early=.35f)
        {
            boss.ReviewQuiet(true);Put(player,S.Center+Vector3.right*2);Put(mate,S.Center-Vector3.right*2);yield return Hold(.8f);
            Heal();lostBy[0]=lostBy[1]=0;boss.ReviewStrike(act);yield return Until(()=>Strike(act).Kind==act,act+" begins",4);
            while(boss.ReviewBusy)
            {
                var k=Strike(act);
                if(k.Kind==act)
                {
                    var (a,b)=where(k,Now);Put(player,a);Put(mate,b);
                    if(shot!=null && Now>k.At-early) { string name=shot;shot=null;StartCoroutine(Both(name)); }
                }
                yield return null;
            }
            yield return Hold(.3f);
        }
        IEnumerator Bring(AstralPlayer who,int planet)
        {
            who.KaraxLoad.Value=new KaraxCarry{Rune=S.Song.Rune(planet),Count=5,Activator=true}.Pack();
            for(int i=0;i<5;i++) { Put(who,KaraxArena.Projection(S,planet,Now));yield return Hold(.1f); }
            boss.KaraxDeposit(who,planet);
        }

        IEnumerator Coop()
        {
            var session=AstralSession.Instance;session.Port=7857;session.Address="127.0.0.1:7857";session.RequestedSeed=5151;session.ForcedBiome=(int)BiomeId.StarCemetery;
            if(client) yield return Until(()=>File.Exists(FileAt("ready.txt")),"host readiness");
            int attempts=session.Attempts;
            session.StartSession(!client);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,"network startup");
            player=AstralPlayer.Local;player.enabled=false;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            player.ChooseStartingWeapon(WeaponForm.Heavy);
            yield return Until(()=>player.Evolution.Value>=1,"starting weapon equipped");
            if(client) { yield return Guest();yield break; }
            File.WriteAllText(FileAt("ready.txt"),"");
            yield return Until(()=>RunDirector.Players.Length==2,"the second hero joins");
            mate=RunDirector.Players.First(p=>p!=player);
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            yield return new WaitForSeconds(2);run.JumpToBossFloor(BiomeId.StarCemetery);yield return new WaitForSeconds(3);
            int end=world.Layout.End;center=world.SurfacePoint(world.Position(end));
            Put(player,world.InnerPoint(end,center+Vector3.back*12));Put(mate,world.InnerPoint(end,center+Vector3.back*12+Vector3.right*3));
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsKarax))!=null,"Karax spawns");
            yield return Until(()=>S.Phase==1,"the fight starts");yield return Hold(1);
            player.Health.OnValueChanged+=HurtA;mate.Health.OnValueChanged+=HurtB;
            boss.ReviewKaraxPhase(1);yield return Hold(.3f);
            Check(S.Song.Voices==2 && S.Song.Count==KaraxRules.PlanetsIn(1,2) && S.Song.Count%2==0,"two heroes: the planets come in chords ("+S.Song.Count+")");

            // A chord: one voice waits for the other.
            yield return Bring(player,S.Song.Next());yield return Hold(.2f);
            Check(S.Song.Half!=0 && S.Song.Lit==0 && S.Song.Next(1)<0,"the first planet of a chord waits for the second");
            yield return Both("chord");
            yield return Bring(mate,S.Song.Next());yield return Hold(.3f);
            Check(S.Song.Half==0 && S.Song.Lit==2,"the second hero answers and both are lit");
            boss.ReviewKaraxPhase(2);yield return Hold(.3f);boss.KaraxMotes.Clear();
            yield return Bring(player,S.Song.Next());yield return Hold(.2f);int half=S.Song.Half-1;
            Put(player,S.Center);Put(mate,S.Center);
            yield return Until(()=>S.Song.Half==0,"the chord runs out",14);yield return Hold(.2f);
            Check(S.Song.Lit==0 && half>=0 && Motes().Count(m=>m.Rune==S.Song.Rune(half))==KaraxRules.PerActivator,"an unanswered chord goes out and gives its particles back");
            boss.KaraxMotes.Clear();

            // The golden planet.
            yield return Together(KaraxAct.Planet,(k,now)=>(k.To+Vector3.right,k.To-Vector3.right),"golden",.6f);
            float shared=lostBy[0];
            Check(shared>0 && lostBy[1]>0 && shared<KaraxCombos.SharedWeight*.6f,"caught together, its weight is split ("+lostBy[0]+" / "+lostBy[1]+")");
            yield return Together(KaraxAct.Planet,(k,now)=>(k.To,k.To+Inward*9));
            Check(lostBy[0]>shared*1.7f && lostBy[0]<player.MaxHealth && lostBy[1]==0,"caught alone, it is heavy but not deadly ("+lostBy[0]+")");
            yield return Together(KaraxAct.Planet,(k,now)=>(k.To+Inward*8,k.To+Inward*9));
            Check(lostBy[0]>0 && lostBy[1]>0 && lostBy[0]<player.MaxHealth*.5f,"missed, everybody feels it ("+lostBy[0]+" / "+lostBy[1]+")");

            // A shadow each.
            Vector3 Under(KaraxStrike k,double now,int n) { for(int i=0;i<8;i++) if((k.A&1<<i)!=0 && n--==0) { Vector3 q=KaraxArena.Projection(S,i,now);return q+Flat(q-k.From).normalized*1.2f; }return S.Center; }
            int shades=0;
            yield return Together(KaraxAct.Eclipse,(k,now)=>{ shades=Enumerable.Range(0,8).Count(i=>(k.A&1<<i)!=0);return (Under(k,now,0),Under(k,now,1)); },"eclipse");
            Check(shades>=2 && lostBy[0]==0 && lostBy[1]==0,"an eclipse leaves a shadow for each ("+shades+")");
            yield return Together(KaraxAct.Eclipse,(k,now)=>(Under(k,now,0),Under(k,now,0)));
            Check(lostBy[0]>0 && lostBy[1]>0 && lostBy[0]<KaraxStrikes.EclipseDamage*.6f,"two in one shadow are grazed ("+lostBy[0]+")");

            // Two planets drunk at once: one hero for each.
            var s=S;s.Song.Lit=2;s.Revealed=1;boss.Karax.Value=s;int one=S.Song.Planet(1),two=S.Song.Planet(0);
            boss.ReviewQuiet(true);boss.ReviewStrike(KaraxAct.Devour);yield return Hold(.2f);
            Check(boss.KaraxStrikeList.Count==2,"he drinks from two planets at once");
            Put(player,S.Center);Put(mate,S.Center+Vector3.right);yield return Hold(1);yield return Both("devour");
            for(float t=0;t<5 && boss.KaraxStrikeList.Count>0;t+=.1f) { Put(player,KaraxArena.Projection(S,one,Now));Put(mate,KaraxArena.Projection(S,two,Now));yield return Hold(.1f); }
            Check(S.Song.Lit==2 && S.IsLit(one) && S.IsLit(two),"guarded by one hero each, both stay lit");
            boss.KaraxMotes.Clear();

            // The open core, from one side and from both.
            s=S;s.Mode=KaraxMode.Exposed;s.ModeAt=Now;s.ExposedUntil=Now+14;boss.Karax.Value=s;
            Vector3 l=KaraxArena.Flank(boss.transform,-1),r=KaraxArena.Flank(boss.transform,1);
            for(int i=0;i<8;i++) { Put(player,l-boss.transform.right*2.5f);Put(mate,r+boss.transform.right*2.5f);yield return Hold(.1f); }
            float h=boss.Health.Value;boss.TakeWeaponDamage(5,player);float single=h-boss.Health.Value;
            h=boss.Health.Value;boss.TakeWeaponDamage(5,mate);float both=h-boss.Health.Value;
            Check(single>0 && both>single*1.3f,"torn open from both sides he loses more ("+single.ToString("0.0")+" / "+both.ToString("0.0")+")");
            yield return Both("flanks");

            // A hero falls: what he carries lies there, the chords fall apart; he stands up and they are back.
            boss.ReviewKaraxPhase(2);yield return Hold(.3f);boss.KaraxMotes.Clear();
            var rune=S.Song.Rune(S.Song.Next());mate.KaraxLoad.Value=new KaraxCarry{Rune=rune,Count=5,Activator=true}.Pack();
            Put(player,S.Center+Vector3.right*9);yield return Hold(.3f);
            mate.Health.Value=0;yield return Hold(.4f);
            Check(mate.KaraxHeld.Empty && Motes().Count(m=>m.Rune==rune)==KaraxRules.PerActivator,"a fallen hero leaves what he carried");
            Check(S.Song.Voices==1,"one left standing: the planets come one by one");
            int lit=S.Song.Lit;yield return Bring(player,S.Song.Next());yield return Hold(.2f);
            Check(S.Song.Lit==lit+1 && S.Song.Half==0,"the last hero lights a planet alone");
            mate.Health.Value=mate.MaxHealth;yield return Hold(.4f);
            Check(S.Song.Voices==2,"revived: the chords are back");
            int count=S.Song.Count;
            File.WriteAllText(FileAt("leave.txt"),"");
            yield return Until(()=>RunDirector.Players.Length==1,"the second hero leaves",20);yield return Hold(.5f);
            Check(S.Song.Voices==1 && S.Song.Count==count,"he left: the same melody can be finished alone");
            mate=null;
            while(S.Song.Lit<S.Song.Count && S.Mode==KaraxMode.Gather) { int before=S.Song.Lit;yield return Bring(player,S.Song.Next());yield return Hold(.2f);Check(S.Song.Lit==before+1,"planet "+(before+1)+" lit alone"); }
            yield return Until(()=>S.Mode==KaraxMode.Rally || S.Mode==KaraxMode.Swing,"the window opens",5);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            Log("DONE "+checks+" checks");Application.logMessageReceived-=OnLog;session.Manager.Shutdown();Application.Quit(0);
        }

        IEnumerator Guest()
        {
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsKarax))!=null,"Karax replicates",90);
            yield return Until(()=>S.Phase>0,"his state replicates");
            center=S.Center;var seen=new System.Collections.Generic.HashSet<string>();var kinds=new System.Collections.Generic.HashSet<KaraxAct>();bool chord=false,golden=false;
            float end=Time.realtimeSinceStartup+400;
            while(!File.Exists(FileAt("leave.txt")) && Time.realtimeSinceStartup<end)
            {
                foreach(var k in boss.KaraxStrikeList) { kinds.Add(k.Kind);golden|=k.Kind==KaraxAct.Planet && k.B==1; }
                chord|=S.Song.Half!=0;
                foreach(var f in Directory.GetFiles(output,"shot-*.txt"))
                {
                    string name=Path.GetFileNameWithoutExtension(f).Substring(5);
                    if(seen.Add(name)) { Overview();StartCoroutine(Capture("client-"+name+".png")); }
                }
                yield return null;
            }
            Check(chord,"the client saw a chord open");
            Check(golden && kinds.Contains(KaraxAct.Eclipse) && kinds.Contains(KaraxAct.Devour),"the client saw every attack of the group ("+string.Join(" ",kinds)+")");
            Check(GameObject.Find("Karax arena"),"the arena is drawn on the client");
            Check(errors==0,"no errors or exceptions in the client's log / "+firstError);
            Log("DONE "+checks+" checks");Application.logMessageReceived-=OnLog;
            AstralSession.Instance.Manager.Shutdown();yield return new WaitForSeconds(.5f);Application.Quit(0);
        }
    }
}
#endif
