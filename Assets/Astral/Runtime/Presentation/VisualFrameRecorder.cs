#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Astral
{
    // Shared opt-in recorder for visual review scenes, never added in ordinary play.
    public sealed class VisualFrameRecorder : MonoBehaviour
    {
        readonly List<string> rows=new List<string>{"frame,seconds,state"};
        string folder;
        int frame,fps;
        double began,next;
        bool recording,written;
        public Func<string> State;
        public int FrameCount => frame;
        public bool Paused { get; set; }
        public static VisualFrameRecorder Begin(string outputFolder,int framesPerSecond=15,Func<string> state=null)
        {
            Directory.CreateDirectory(outputFolder);
            var recorder=new GameObject("Explicit visual sequence recorder").AddComponent<VisualFrameRecorder>();
            recorder.folder=outputFolder;recorder.fps=Mathf.Clamp(framesPerSecond,1,60);recorder.State=state;
            recorder.began=recorder.next=Time.realtimeSinceStartupAsDouble;recorder.recording=true;return recorder;
        }
        void Update()
        {
            if(!recording || Paused) return;double now=Time.realtimeSinceStartupAsDouble;if(now<next) return;
            ScreenCapture.CaptureScreenshot(Path.Combine(folder,"frame-"+frame.ToString("D4")+".png"));
            string state=State?.Invoke()??"presentation";state=state.Replace(',','_').Replace('\n',' ').Replace('\r',' ');
            rows.Add(frame+","+(now-began).ToString("0.000000",CultureInfo.InvariantCulture)+","+state);
            frame++;next=now+1.0/fps;
        }
        public void Stop()
        {
            recording=false;if(written || string.IsNullOrEmpty(folder)) return;written=true;
            File.WriteAllLines(Path.Combine(folder,"frames.csv"),rows);
        }
        void OnDestroy() { Stop(); }
    }
}
#endif
