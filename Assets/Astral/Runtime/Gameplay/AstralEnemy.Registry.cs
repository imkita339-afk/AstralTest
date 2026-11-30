using UnityEngine;

namespace Astral
{
    // Cheap replacement for FindObjectsByType<AstralEnemy>: that call walks every object in the scene
    // and allocates a new array, and AI ran it several times per enemy per frame (O(n²) scene scans).
    // The snapshot is built once per frame from Live and is a stable copy, so callers may despawn or kill
    // enemies while iterating it. Live only holds network-spawned enemies; every caller wants those.
    public sealed partial class AstralEnemy
    {
        static AstralEnemy[] snapshot=System.Array.Empty<AstralEnemy>();
        static int snapshotFrame=-1,snapshotCount=-1;

        public static AstralEnemy[] Snapshot
        {
            get
            {
                int frame=Time.frameCount;
                if(frame!=snapshotFrame || snapshotCount!=Live.Count)
                {
                    int alive=0;
                    for(int i=0;i<Live.Count;i++) if(Live[i]) alive++;
                    // Always a fresh array: a caller may still be iterating the previous one.
                    var fresh=alive==0 ? System.Array.Empty<AstralEnemy>() : new AstralEnemy[alive];
                    int n=0;
                    for(int i=0;i<Live.Count;i++) if(Live[i]) fresh[n++]=Live[i];
                    snapshot=fresh;
                    snapshotFrame=frame;snapshotCount=Live.Count;
                }
                return snapshot;
            }
        }
    }
}
