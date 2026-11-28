#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Astral
{
    // File transport for the opt-in review only. A completed same-directory rename
    // publishes each payload; readers never observe an in-place/truncated update.
    internal sealed class PlanetReviewMailbox
    {
        const double RetrySeconds=3,RetryInterval=.05;
        readonly string directory;
        readonly Dictionary<string,Pending> writes=new Dictionary<string,Pending>();
        readonly Dictionary<string,BlockedRead> reads=new Dictionary<string,BlockedRead>();
        sealed class Pending
        {
            public string Path,Temporary,Text;
            public bool Staged;
            public double BlockedSince=double.NaN,Next;
        }
        sealed class BlockedRead { public double Since,Next; }
        public bool HasPendingWrites => writes.Count>0;
        public PlanetReviewMailbox(string directory) { this.directory=directory; }
        public void Publish(string name,string text,double now)
        {
            if(!writes.TryGetValue(name,out var pending))
            {
                string path=Path.Combine(directory,name);
                pending=new Pending{Path=path,Temporary=path+"."+Guid.NewGuid().ToString("N")+".pending"};writes.Add(name,pending);
            }
            pending.Text=text;pending.Staged=false;pending.Next=now;
            if(TryPublish(pending,now)) writes.Remove(name);
        }
        public void Pump(double now)
        {
            foreach(var pair in writes.ToArray())
            {
                var pending=pair.Value;if(now<pending.Next) continue;
                if(TryPublish(pending,now)) writes.Remove(pair.Key);
            }
        }
        static bool TryPublish(Pending pending,double now)
        {
            try
            {
                if(!pending.Staged)
                {
                    File.WriteAllText(pending.Temporary,pending.Text,new UTF8Encoding(false));pending.Staged=true;
                }
                if(File.Exists(pending.Path)) File.Replace(pending.Temporary,pending.Path,null);
                else File.Move(pending.Temporary,pending.Path);
                return true;
            }
            catch(IOException error) when(IsSharingLock(error))
            {
                if(double.IsNaN(pending.BlockedSince)) pending.BlockedSince=now;
                if(now-pending.BlockedSince>=RetrySeconds)
                    throw new IOException("Review mailbox publish stayed locked for 3s: "+pending.Path,error);
                pending.Next=now+RetryInterval;return false;
            }
        }
        public bool TryRead(string name,double now,out string text)
        {
            text=null;
            if(reads.TryGetValue(name,out var blocked) && now<blocked.Next) return false;
            string path=Path.Combine(directory,name);
            try
            {
                // Delete sharing permits an atomic replacement while this handle reads
                // its complete old snapshot. It never blocks the publishing process.
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(file,Encoding.UTF8,true)) text=reader.ReadToEnd();
                reads.Remove(name);return true;
            }
            catch(FileNotFoundException) { reads.Remove(name);return false; }
            catch(IOException error) when(IsSharingLock(error))
            {
                if(blocked==null) { blocked=new BlockedRead{Since=now};reads.Add(name,blocked); }
                if(now-blocked.Since>=RetrySeconds)
                    throw new IOException("Review mailbox read stayed locked for 3s: "+path,error);
                blocked.Next=now+RetryInterval;return false;
            }
        }
        static bool IsSharingLock(IOException error)
        {
            int code=error.HResult&0xffff;return code==32 || code==33;
        }
    }
}
#endif
