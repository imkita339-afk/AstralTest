using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    [InitializeOnLoad]
    public static class SessionStartupVerification
    {
        const string Key="Astral.SessionStartupVerification";
        static Socket occupied;
        static int phase,attempts;
        static bool hadAttempts;
        static double deadline;
        static SessionStartupVerification() { EditorApplication.playModeStateChanged+=OnPlay; }
        static void Check(bool condition,string message)
        {
            if(!condition) throw new Exception("Session startup: "+message);
            Debug.Log("STARTUP PASS: "+message);
        }
        public static void Run()
        {
            Check(SessionEndpoint.TryParse("127.0.0.1",7777,out var address,out var port) && address=="127.0.0.1" && port==7777,"plain IP retains the default port");
            Check(SessionEndpoint.TryParse(" 192.168.0.10:7778 ",7777,out address,out port) && address=="192.168.0.10" && port==7778,"IP:port selects the alternate expedition");
            Check(SessionEndpoint.TryParse("[::1]:7778",7777,out address,out port) && address=="::1" && port==7778,"bracketed IPv6 endpoints parse correctly");
            foreach(var invalid in new[]{"", "bad-ip", "127.0.0.1:", "127.0.0.1:0", "127.0.0.1:65536", "[::1]junk"})
                Check(!SessionEndpoint.TryParse(invalid,7777,out address,out port),"invalid endpoint rejected: "+invalid);
            SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);EditorApplication.isPlaying=true;
        }
        static void OnPlay(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            phase=0;deadline=EditorApplication.timeSinceStartup+30;
            hadAttempts=PlayerPrefs.HasKey("Astral.Attempts");attempts=PlayerPrefs.GetInt("Astral.Attempts",0);
            EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new Exception("Session startup timed out");
                var session=AstralSession.Instance;if(!session) return;
                var hud=session.GetComponent<AstralHUD>();if(hud) hud.enabled=false;
                var camera=Camera.main;if(camera && camera.TryGetComponent<OrbitCamera>(out var orbit)) orbit.enabled=false;
                if(AstralPlayer.Local) AstralPlayer.Local.enabled=false;
                if(phase==0)
                {
                    Check(SessionEndpoint.TryFindHostPort(7798,out var port),"a test port is available");
                    occupied=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
                    occupied.ExclusiveAddressUse=true;occupied.Bind(new IPEndPoint(IPAddress.Any,port));
                    session.Port=port;session.StartSession(true);
                    Check(session.Port!=port && session.Port>port,"host skips an occupied UDP port before starting Netcode");
                    phase=1;
                }
                else if(phase==1 && AstralPlayer.Local && AstralPlayer.Local.IsSpawned && RunDirector.Instance && RunDirector.Instance.IsSpawned)
                {
                    Check(session.Connected && AstralPlayer.Local.IsOwner,"host starts and spawns the local player with the preferred port occupied");
                    Check(session.Status.Contains(session.Port.ToString()),"host status reports the actual port");
                    session.Manager.Shutdown();phase=2;
                }
                else if(phase==2 && !session.Manager.ShutdownInProgress)
                {
                    Check(!session.Connected,"the test session shuts down cleanly");Finish(0);
                }
            }
            catch(Exception error) { Debug.LogException(error);Finish(1); }
        }
        static void Finish(int code)
        {
            occupied?.Dispose();occupied=null;
            if(hadAttempts) PlayerPrefs.SetInt("Astral.Attempts",attempts);else PlayerPrefs.DeleteKey("Astral.Attempts");
            SessionState.SetBool(Key,false);EditorApplication.update-=Tick;
            Directory.CreateDirectory("Logs");File.WriteAllText("Logs/SessionStartupVerification.txt",code==0 ? "PASS: endpoints, occupied-port fallback, real host/player spawn, clean shutdown." : "FAILED: see SessionStartup.log");
            Debug.Log("ASTRAL SESSION STARTUP "+(code==0 ? "PASSED" : "FAILED"));EditorApplication.Exit(code);
        }
    }
}
