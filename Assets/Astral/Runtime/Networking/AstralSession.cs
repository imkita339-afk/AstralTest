using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace Astral
{
    public sealed class AstralSession : MonoBehaviour
    {
        public static AstralSession Instance { get; private set; }
        public GameCatalog Catalog;
        public GameObject PlayerPrefab, EnemyPrefab;
        public Material ParticleMaterial;
        public string Address="127.0.0.1";
        public ushort Port=7777;
        public string Status="";
        static string returnStatus;
        public bool ReducedEffects { get; private set; }
        public int? RequestedSeed;
        public int ForcedBiome=-1;
        public RunMode RequestedMode { get; private set; }
        bool leaving, soloStarted, pauseMenuOpen, simulationPaused;
        float timeScaleBeforePause;
        public NetworkManager Manager => GetComponent<NetworkManager>();
        public int Victories => PlayerPrefs.GetInt("Astral.Victories",0);
        public int Attempts => PlayerPrefs.GetInt("Astral.Attempts",0);
        public bool Connected => Manager && Manager.IsListening;
        internal static bool SimulationPaused => Instance && Instance.simulationPaused;
        internal bool SoloRun => soloStarted;

        void Awake()
        {
            Instance=this;
            Status=returnStatus ?? "";
            returnStatus=null;
            var args=System.Environment.GetCommandLineArgs();
            for(int i=0;i+1<args.Length;i++)
            {
                if(args[i]=="-astralSeed" && int.TryParse(args[i+1],out int seed)) RequestedSeed=seed;
                if(args[i]=="-astralBiome" && int.TryParse(args[i+1],out int biome)) ForcedBiome=biome;
            }
            // -astralBoss: straight into a solo run on Cibarius's floor, at the door of his arena.
            int bossArg=System.Array.IndexOf(args,"-astralBoss");
            if(bossArg>=0) gameObject.AddComponent<BossQuickStart>().Boss=bossArg+1<args.Length ? args[bossArg+1].ToLowerInvariant() : "";
            ReducedEffects=PlayerPrefs.GetInt("Astral.ReducedEffects",Catalog.ReducedEffects ? 1 : 0)!=0;
            Application.runInBackground=true;
            QualitySettings.vSyncCount=1;
            Manager.NetworkConfig.PlayerPrefab=PlayerPrefab;
            Manager.NetworkConfig.ConnectionApproval=true;
            Manager.NetworkConfig.TickRate=30;
            RegisterPrefab(PlayerPrefab);
            RegisterPrefab(EnemyPrefab);
            Manager.ConnectionApprovalCallback=Approve;
            Manager.OnClientConnectedCallback+=OnConnect;
            Manager.OnClientDisconnectCallback+=OnDisconnect;
            gameObject.AddComponent<GameplayAudio>();
            ExpeditionMusic.Ensure();
            gameObject.AddComponent<AstralDiscordPresence>();
            if (!GetComponent<AstralHUD>()) gameObject.AddComponent<AstralHUD>();
        }
        void RegisterPrefab(GameObject prefab)
        {
            var prefabs=Manager.NetworkConfig.Prefabs;
            if(prefabs.Contains(prefab) || prefabs.NetworkPrefabsLists.Any(list=>list && list.Contains(prefab))) return;
            Manager.AddNetworkPrefab(prefab);
        }
        public void SetReducedEffects(bool value)
        {
            ReducedEffects=value; PlayerPrefs.SetInt("Astral.ReducedEffects",value ? 1 : 0);
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved=Manager.ConnectedClientsIds.Count<4;
            response.CreatePlayerObject=response.Approved;
            var run=RunDirector.Instance;
            // Publish a grounded position even before the joining owner sends its first movement tick.
            response.Position=run && run.IsSpawned && !RunDirector.WaitingForFloor && SectorWorld.Instance && SectorWorld.Instance.Layout!=null
                ? run.PlayerSpawnPosition(request.ClientNetworkId,1.5f)
                : new Vector3((request.ClientNetworkId%4)*2,3,0);
            response.Rotation=Quaternion.identity;
            response.Reason="Экспедиция уже заполнена (4 игрока).";
        }
        public void StartSession(bool host,RunMode mode=RunMode.Standard) => StartSession(host,mode,false);
        internal void StartSolo(RunMode mode=RunMode.Standard) => StartSession(true,mode,true);
        void StartSession(bool host,RunMode mode,bool solo)
        {
            if (Connected || Manager.ShutdownInProgress) return;
            var transport=GetComponent<UnityTransport>();
            try
            {
                string target="127.0.0.1";
                if(host)
                {
                    if(!SessionEndpoint.TryFindHostPort(Port,out ushort freePort))
                    { Status="Нет свободного порта для экспедиции. Закройте лишние окна игры и повторите запуск.";return; }
                    Port=freePort;
                }
                else
                {
                    if(!SessionEndpoint.TryParse(Address,7777,out target,out ushort targetPort))
                    { Status="Введите IP хоста, например 192.168.0.10 или 192.168.0.10:7778.";return; }
                    Port=targetPort;
                }
                transport.SetConnectionData(target,Port,"0.0.0.0");
                if(host) RequestedMode=mode;
                soloStarted=solo;
                bool started=host ? Manager.StartHost() : Manager.StartClient();
                Status=started ? (host ? $"Экспедиция создана. UDP {Port}." : $"Подключение к {target}:{Port}…") : "Не удалось начать. Проверьте IP и порт.";
                if (started) PlayerPrefs.SetInt("Astral.Attempts",Attempts+1);
            }
            catch (System.Exception e) { Status="Ошибка подключения: "+e.Message; }
        }
        internal void SetPauseMenuOpen(bool open)
        {
            pauseMenuOpen=open;
            RefreshSimulationPause();
        }
        void RefreshSimulationPause()
        {
            var manager=Manager;
            bool running=manager && manager.IsListening && !manager.ShutdownInProgress;
            bool pause=pauseMenuOpen && soloStarted && running && !leaving && manager.IsHost && manager.ConnectedClientsIds.Count==1;
            if(pause==simulationPaused) return;

            simulationPaused=pause;
            // NGO advances combat time from unscaled delta in PreUpdate. Keep transport and shutdown updates running.
            if(pause)
            {
                timeScaleBeforePause=Time.timeScale;
                Time.timeScale=0;
                manager.UnregisterNetworkUpdate(NetworkUpdateStage.PreUpdate);
            }
            else
            {
                if(running) manager.RegisterNetworkUpdate(NetworkUpdateStage.PreUpdate);
                Time.timeScale=timeScaleBeforePause;
            }
        }
        public async void Leave()
        {
            if(leaving) return;
            leaving=true;
            SetPauseMenuOpen(false);
            int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex;
            var manager=Manager;
            manager.Shutdown();
            while(manager && manager.ShutdownInProgress) await System.Threading.Tasks.Task.Yield();
            // NGO persists its root across scene loads. Remove it before the replacement scene creates a manager.
            if(manager)
            {
                manager.OnClientConnectedCallback-=OnConnect;
                manager.OnClientDisconnectCallback-=OnDisconnect;
            }
            Destroy(gameObject);
            await System.Threading.Tasks.Task.Yield();
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
        }
        internal void LeaveWithStatus(string message)
        {
            returnStatus=message;
            Leave();
        }
        void OnConnect(ulong id) => RefreshSimulationPause();
        void OnDisconnect(ulong id)
        {
            if(id==Manager.LocalClientId) Status="Соединение завершено. "+Manager.DisconnectReason;
            RefreshSimulationPause();
        }
        void OnDisable() => SetPauseMenuOpen(false);
        void OnDestroy()
        {
            if (Instance==this) Instance=null;
            if (Manager)
            {
                Manager.OnClientConnectedCallback-=OnConnect;
                Manager.OnClientDisconnectCallback-=OnDisconnect;
            }
            Cursor.lockState=CursorLockMode.None; Cursor.visible=true;
        }
    }

    public static class SessionEndpoint
    {
        public static bool TryFindHostPort(ushort preferred,out ushort available)
        {
            available=0;
            for(int port=System.Math.Max(1,(int)preferred);port<=ushort.MaxValue && port<(int)preferred+32;port++)
            {
                try
                {
                    // Probe before Netcode starts: its failed-host cleanup must not run merely
                    // because another game window already owns the default port.
                    using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
                    { socket.ExclusiveAddressUse=true;socket.Bind(new IPEndPoint(IPAddress.Any,port)); }
                    available=(ushort)port;return true;
                }
                catch(SocketException error) when(error.SocketErrorCode==SocketError.AddressAlreadyInUse || error.SocketErrorCode==SocketError.AccessDenied) { }
            }
            return false;
        }
        public static bool TryParse(string value,ushort defaultPort,out string address,out ushort port)
        {
            address="";port=defaultPort;value=(value ?? "").Trim();
            string host=value,suffix="";
            if(value.StartsWith("["))
            {
                int end=value.IndexOf(']');if(end<0) return false;
                host=value.Substring(1,end-1);suffix=value.Substring(end+1);
            }
            else
            {
                int colon=value.IndexOf(':');
                if(colon>=0 && colon==value.LastIndexOf(':')) { host=value.Substring(0,colon);suffix=value.Substring(colon); }
            }
            if(suffix.Length>0 && (suffix[0]!=':' || !ushort.TryParse(suffix.Substring(1),out port) || port==0)) return false;
            if(port==0 || !IPAddress.TryParse(host,out var ip)) return false;
            address=ip.ToString();return true;
        }
    }
}
