using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Astral;

static class MailboxCases
{
    static int checks;
    static void Check(bool value,string label)
    { if(!value) throw new Exception(label);checks++;Console.WriteLine("PASS "+label); }
    static bool Throws<T>(Action action) where T:Exception
    { try { action();return false; } catch(T) { return true; } }
    static bool LockTimeout(Action action)
    {
        try { action();return false; }
        catch(IOException error) { return error.InnerException is IOException inner && (inner.HResult&0xffff)==32 && error.Message.Contains("3s"); }
    }
    static void Main(string[] args)
    {
        string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
        var box=new PlanetReviewMailbox(root);
        Check(!box.TryRead("not-yet-created.txt",0,out _),"missing signal remains pending");
        string endpoint="961e33ebb1ae4827840edeae14c3534f\n127.0.0.1:7876";
        box.Publish("endpoint.txt",endpoint,0);
        Check(!box.HasPendingWrites && box.TryRead("endpoint.txt",0,out string actual) && actual==endpoint,"atomic endpoint exposes the complete payload");
        string ready=Path.Combine(root,"peer-ready.txt");File.WriteAllText(ready,"run-id");
        using(var held=new FileStream(ready,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            Check(!box.TryRead("peer-ready.txt",1,out _),"real Windows sharing violation is a pending read");
            Check(!box.TryRead("peer-ready.txt",1.01,out _),"locked read is rate-limited between retries");
        }
        Check(box.TryRead("peer-ready.txt",1.1,out actual) && actual=="run-id","read resumes with the complete signal after the writer closes");

        var permanent=new PlanetReviewMailbox(root);
        using(var held=new FileStream(ready,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            Check(!permanent.TryRead("peer-ready.txt",10,out _),"first lock starts a bounded retry window");
            Check(LockTimeout(()=>permanent.TryRead("peer-ready.txt",13.01,out _)),"persistent read lock fails after three seconds with the original IO exception");
        }
        Check(permanent.TryRead("peer-ready.txt",13.1,out actual) && actual=="run-id","a released lock clears its retry state");

        string stage=Path.Combine(root,"stage.json"),old="old:"+new string('A',32000),next="new:"+new string('B',64000);
        box.Publish("stage.json",old,20);
        using(var held=new FileStream(stage,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new StreamReader(held,Encoding.UTF8,true))
        {
            box.Publish("stage.json",next,20.1);
            Check(!box.HasPendingWrites && reader.ReadToEnd()==old,"atomic replace preserves the complete old snapshot for an open reader");
            Check(box.TryRead("stage.json",20.2,out actual) && actual==next,"new readers see only the complete replacement");
        }
        using(var held=new FileStream(stage,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            box.Publish("stage.json","after-write-lock",30);
            Check(box.HasPendingWrites && File.ReadAllText(stage)==next,"publish lock defers rename and leaves the old target intact");
        }
        box.Pump(30.1);
        Check(!box.HasPendingWrites && box.TryRead("stage.json",30.2,out actual) && actual=="after-write-lock","publication resumes without truncation after delete lock releases");
        var lockedWriter=new PlanetReviewMailbox(root);
        using(var held=new FileStream(stage,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            lockedWriter.Publish("stage.json","never-partial",40);
            Check(LockTimeout(()=>lockedWriter.Pump(43.01)),"persistent publish lock also fails after three seconds");
        }
        lockedWriter.Pump(43.1);
        Check(!lockedWriter.HasPendingWrites,"pending rename can finish after the timed-out lock is released");
        Check(Throws<DirectoryNotFoundException>(()=>new PlanetReviewMailbox(Path.Combine(root,"absent-directory")).TryRead("signal",0,out _)),"unrelated directory IO error is not hidden by lock retry");

        var abortWriter=new PlanetReviewMailbox(root);
        using(var held=new FileStream(stage,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            abortWriter.Publish("stage.json","blocked-stage",50);abortWriter.Publish("host-failed.txt","aborted-run-id",50.1);
            Check(abortWriter.TryRead("host-failed.txt",50.2,out actual) && actual=="aborted-run-id","abort notification is published even while an unrelated stage rename is blocked");
            Check(!abortWriter.TryRead("complete.txt",50.3,out _),"abort signal does not masquerade as successful completion");
        }
        abortWriter.Pump(50.4);

        var writerBox=new PlanetReviewMailbox(root);var readerBox=new PlanetReviewMailbox(root);
        writerBox.Publish("concurrent.txt","0\n"+new string('x',16000)+"\n0",0);
        var clock=Stopwatch.StartNew();
        var writer=Task.Run(()=>
        {
            for(int i=1;i<=500;i++) { writerBox.Publish("concurrent.txt",i+"\n"+new string('x',16000)+"\n"+i,clock.Elapsed.TotalSeconds);Thread.Yield(); }
            while(writerBox.HasPendingWrites) { writerBox.Pump(clock.Elapsed.TotalSeconds);Thread.Sleep(1); }
        });
        bool allComplete=true;int samples=0;
        do
        {
            if(readerBox.TryRead("concurrent.txt",clock.Elapsed.TotalSeconds,out string payload))
            {
                var parts=payload.Split('\n');allComplete&=parts.Length==3 && parts[0]==parts[2] && parts[1].Length==16000;samples++;
            }
        } while(!writer.IsCompleted);
        writer.GetAwaiter().GetResult();
        Check(samples>0 && allComplete,"500 overlapping publications never expose a partial/mixed snapshot (samples="+samples+")");
        Check(!writerBox.HasPendingWrites,"concurrent writer drained every publication");

        // Read the actual failed Unity run, without rewriting any of its evidence.
        var evidence=new PlanetReviewMailbox(Path.GetFullPath(args[1]));
        Check(evidence.TryRead("endpoint.txt",0,out actual) && actual.Replace("\r","").TrimEnd()==endpoint,"actual Planets1 endpoint is complete");
        string id=endpoint.Split('\n')[0];
        Check(evidence.TryRead("peer-ready.txt",0,out actual) && actual==id,"actual Planets1 peer-ready contains the matching complete run id");
        Check(evidence.TryRead("complete.txt",0,out actual) && actual==id,"actual old Planets1 complete marker was incorrectly present after abort");
        Check(evidence.TryRead("host.txt",0,out actual) && actual.Contains("Sharing violation") && actual.Contains("RESULT 1 / 0 checks"),"actual host failed in handshake before any gameplay check");
        Check(evidence.TryRead("peer.txt",0,out actual) && actual.Contains("NGO peer reconstructs") && actual.Contains("RESULT 1 / 0 checks"),"actual peer result is the abort-marker cascade, not a demonstrated gameplay failure");
        Console.WriteLine("RESULT PASS / "+checks+" checks");
    }
}
