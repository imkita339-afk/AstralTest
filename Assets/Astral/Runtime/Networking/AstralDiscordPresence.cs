using System;
using System.Globalization;
using System.IO;
using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using DiscordRPC;
using Lachee.Discord.Control;
#endif

namespace Astral
{
    sealed class AstralDiscordPresence : MonoBehaviour
    {
        [Serializable]
        sealed class Config
        {
            public string applicationId = "";
            public string largeImageKey = "";
        }

        static readonly DateTime LaunchedAt = DateTime.UtcNow;
        AstralSession session;
        Config config;
        internal bool Configured { get; private set; }
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        DiscordRpcClient client;
        float nextPoll, nextSend, disconnectAt = -1;
        string sentDetails, sentState;
#endif

        void Awake()
        {
            session = GetComponent<AstralSession>();
            config = new Config();
            try
            {
                var path = Path.Combine(Application.streamingAssetsPath, "discord-presence.json");
                if (File.Exists(path)) JsonUtility.FromJsonOverwrite(File.ReadAllText(path), config);
            }
            catch (Exception error) { Debug.LogWarning("Discord configuration: " + error.Message); }
            string id = Environment.GetEnvironmentVariable("ASTRAL_DISCORD_APPLICATION_ID");
            if (!string.IsNullOrWhiteSpace(id)) config.applicationId = id.Trim();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            Configured = ulong.TryParse(config.applicationId, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != 0;
#endif
        }

        internal void SetSharing(bool share)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (!share)
            {
                if (client == null || disconnectAt >= 0) return;
                if (client.CurrentUser == null) { Disconnect(); return; }
                // Clear is queued on the RPC worker. Let it send before closing the pipe.
                client.ClearPresence();
                disconnectAt = Time.unscaledTime + 2;
                return;
            }
            if (client != null)
            {
                if (disconnectAt >= 0)
                {
                    disconnectAt = -1;
                    sentDetails = sentState = null;
                    nextPoll = nextSend = 0;
                }
                return;
            }
            if (!Configured) return;
            try
            {
                int pipe = -1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // A development player can exercise the real transport against an isolated test pipe.
                var args = Environment.GetCommandLineArgs();
                int option = Array.IndexOf(args, "-astralDiscordPipe");
                if (option >= 0 && option + 1 < args.Length && int.TryParse(args[option + 1], out int selected) && selected >= 0 && selected <= 9) pipe = selected;
#endif
                var logger = pipe < 0 ? null : new DiscordRPC.Logging.ConsoleLogger(DiscordRPC.Logging.LogLevel.Trace);
                client = new DiscordRpcClient(config.applicationId, pipe: pipe, logger: logger, autoEvents: false, client: new UnityNamedPipe());
                client.OnReady += (_, __) => { sentDetails = sentState = null; nextPoll = nextSend = 0; };
                client.OnError += (_, error) => Debug.LogWarning("Discord Rich Presence: " + error.Message);
                client.Initialize();
                nextPoll = nextSend = 0;
            }
            catch (Exception error) { Debug.LogWarning("Discord Rich Presence: " + error.Message); Disconnect(); }
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        void Update()
        {
            if (client == null) return;
            client.Invoke();
            float now = Time.unscaledTime;
            if (disconnectAt >= 0)
            {
                if (now >= disconnectAt) Disconnect();
                return;
            }
            if (now < nextPoll || now < nextSend) return;
            nextPoll = now + .5f;
            Describe(out string details, out string state);
            if (details == sentDetails && state == sentState) return;
            var activity = new RichPresence {
                Details = details, State = state, Timestamps = new Timestamps { Start = LaunchedAt }
            };
            if (!string.IsNullOrWhiteSpace(config.largeImageKey))
                activity.Assets = new Assets { LargeImageKey = config.largeImageKey, LargeImageText = "Astral" };
            client.SetPresence(activity);
            sentDetails = details;
            sentState = state;
            nextSend = now + 4.2f;
        }

        void Describe(out string details, out string state)
        {
            var run = RunDirector.Instance;
            if (!session.Connected || !run || !run.IsSpawned || run.Floor.Value.Revision == 0)
            {
                details = session.Connected ? "Подключение к экспедиции" : "Главное меню";
                state = null;
                return;
            }
            var floor = run.Floor.Value;
            var world = SectorWorld.Instance;
            var player = AstralPlayer.Local;
            bool loading = RunDirector.WaitingForFloor || !player;
            var biome = !loading && world && world.MixedBiomes ? world.BiomeAt(player.transform.position) : floor.Biome;
            details = session.Catalog.Biome(biome).DisplayName + " · этаж " + floor.GlobalFloor;
            string activity;
            if (loading) activity = "Переход";
            else if (RunDirector.Ended(run.Phase.Value)) activity = run.Phase.Value == RunPhase.Lost ? "Поражение" : "Экспедиция завершена";
            else if (AstralSession.SimulationPaused) activity = "Пауза";
            else if (run.Phase.Value == RunPhase.Combat) activity = "В бою";
            else activity = floor.Mode == RunMode.Endless ? "Бесконечный забег" : "Исследование";
            int players = Mathf.Clamp(RunDirector.Players.Length, 1, 4);
            state = activity + " · " + (session.SoloRun && players == 1 ? "Соло" : "Кооператив " + players + "/4");
        }

        void Disconnect()
        {
            if (client == null) return;
            client.Dispose();
            client = null;
            disconnectAt = -1;
            sentDetails = sentState = null;
        }
        void OnDestroy() => Disconnect();
#endif
    }
}
