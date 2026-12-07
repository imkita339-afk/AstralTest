#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Two actual peers. The client owns the rescuer and sends the same RPCs as the E interaction.
    internal sealed class RevivalVerification : MonoBehaviour
    {
        const ushort PreferredPort = 7913;
        const string FenceMessage = "Astral.RevivalReview.Fence";
        const float InitialHealth = 43f;
        static RevivalVerification review;
        string output, sessionId;
        bool client;
        AstralSession session;
        RunDirector run;
        AstralPlayer rescuer, target;
        int checks, starts, payments;
        double startedAt, deadline, paidAt;
        byte receivedFence;
        int paintedFrame = -10, repaintFrame = -10;
        ulong paintedTarget;
        float paintedProgress;
        string Side => client ? "Client" : "Host";
        float Distance => Vector3.Distance(rescuer.transform.position, target.transform.position);
        bool Unpaid => target.Health.Value == 0 && Mathf.Approximately(rescuer.Health.Value, InitialHealth);
        bool Restored => Mathf.Approximately(rescuer.Health.Value, InitialHealth * .5f) &&
            Mathf.Approximately(target.Health.Value, target.MaxHealth * .5f) && !rescuer.Revival.Value.Active;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-astral-revive-review");
            if (flag < 0 || flag + 1 >= args.Length) return;
            review = new GameObject("Cooperative revival review").AddComponent<RevivalVerification>();
            review.output = Path.GetFullPath(args[flag + 1]);
            review.client = args.Contains("-astral-revive-client");
        }

        internal static void ObserveHud(ulong targetId, float progress)
        {
            if (!review) return;
            review.paintedTarget = targetId;
            review.paintedProgress = progress;
            review.paintedFrame = Time.frameCount;
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Repaint) repaintFrame = Time.frameCount;
        }

        string At(string name) => Path.Combine(output, name);
        string Signal(string step) => At(sessionId + "-" + step + ".ready");
        void Publish(string step) => File.WriteAllText(Signal(step), Side);
        IEnumerator AwaitStep(string step) => Until(() => File.Exists(Signal(step)), step);

        void Check(bool success, string message)
        {
            File.AppendAllText(At(Side + ".txt"), (success ? "PASS " : "FAIL ") + message + Environment.NewLine);
            if (success) { checks++; return; }
            if (sessionId != null) Publish(Side + "-failed");
            Application.Quit(1);
            throw new InvalidOperationException(message);
        }

        IEnumerator Until(Func<bool> ready, string condition)
        {
            float timeout = Time.realtimeSinceStartup + 120f;
            while (!ready())
            {
                if (sessionId != null && File.Exists(Signal(client ? "Host-failed" : "Client-failed")))
                    Check(false, "Peer failed while waiting for " + condition);
                if (Time.realtimeSinceStartup >= timeout) Check(false, "Timed out waiting for " + condition);
                yield return null;
            }
        }

        // A reliable fence uses the same delivery channel as an NGO ServerRpc. Rejection checks on
        // the host therefore run after the remote request has actually arrived, even on a slow frame.
        void SendFence(byte stage)
        {
            using var writer = new FastBufferWriter(sizeof(byte), Allocator.Temp);
            writer.WriteValueSafe(stage);
            session.Manager.CustomMessagingManager.SendNamedMessage(FenceMessage, NetworkManager.ServerClientId,
                writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        void ReceiveFence(ulong sender, FastBufferReader reader)
        {
            if (rescuer && sender == rescuer.OwnerClientId) reader.ReadValueSafe(out receivedFence);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(At(Side + ".txt"), "");
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Application.runInBackground = true;
            Screen.SetResolution(1152, 720, FullScreenMode.Windowed);
            session = AstralSession.Instance;
            session.Port = PreferredPort;
            session.RequestedSeed = 71334;
            session.ForcedBiome = 0;
            if (client)
            {
                yield return Until(() => File.Exists(At("HostReady.txt")), "listening host");
                var endpoint = File.ReadAllLines(At("HostReady.txt"));
                sessionId = endpoint[0];
                session.Address = "127.0.0.1:" + endpoint[1];
            }
            else
            {
                sessionId = Guid.NewGuid().ToString("N");
                File.Delete(At("Done.txt"));
            }
            int attempts = session.Attempts;
            session.StartSession(!client);
            PlayerPrefs.SetInt("Astral.Attempts", attempts);
            yield return Until(() => AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned &&
                RunDirector.Instance.Floor.Value.Revision > 0 && SectorWorld.Instance.Layout != null, "local spawn and floor");
            run = RunDirector.Instance;
            if (!client)
            {
                run.enabled = false;
                run.Phase.Value = RunPhase.Sanctuary;
                session.Manager.CustomMessagingManager.RegisterNamedMessageHandler(FenceMessage, ReceiveFence);
                string pending = Signal("endpoint");
                File.WriteAllLines(pending, new[] { sessionId, session.Port.ToString() });
                File.Delete(At("HostReady.txt"));
                File.Move(pending, At("HostReady.txt"));
            }
            var local = AstralPlayer.Local;
            if (local.CanChooseWeaponAtStart) local.ChooseStartingWeapon(WeaponForm.Sword);
            yield return Until(() => local.Evolution.Value > 0 && !AstralHUD.CapturesInput &&
                RunDirector.Players.Length == 2, "starting weapon, closed menus and both peers");
            var remote = RunDirector.Players.First(p => p != local);
            rescuer = client ? local : remote;
            target = client ? remote : local;
            Check(rescuer.IsOwner == client && target.IsOwner != client, "Remote client owns the rescuer");
            if (client) yield return ClientScenario();
            else yield return HostScenario();
            Application.Quit(0);
        }

        IEnumerator HostScenario()
        {
            yield return Until(() => rescuer.Evolution.Value > 0, "client weapon selection");
            var world = SectorWorld.Instance;
            var origin = run.PlayerSpawnPosition(target.OwnerClientId, 2f);
            target.TeleportOwnerClientRpc(origin);
            rescuer.TeleportOwnerClientRpc(world.FindOpenPoint(0, origin + Vector3.right * 12f, .55f));
            yield return Until(() => Distance > 7f, "separate positions on server");
            rescuer.Health.Value = InitialHealth;
            target.Health.Value = 0;
            target.HealLiving(.4f);
            Check(Unpaid, "Ordinary room healing leaves a fallen ally down");
            rescuer.Revival.OnValueChanged += (previous, next) =>
            {
                if (previous.Active || !next.Active) return;
                starts++;
                startedAt = rescuer.CombatTime;
                deadline = next.EndsAt;
            };
            rescuer.Health.OnValueChanged += (previous, next) =>
            {
                if (next < previous) { payments++; paidAt = rescuer.CombatTime; }
            };

            Publish("far");
            yield return Until(() => receivedFence == 1, "distant request delivery");
            Check(starts == 0 && Unpaid, "Server rejects a distant rescue");
            rescuer.TeleportOwnerClientRpc(world.SurfacePoint(origin + Vector3.right * 1.65f, .1f));
            yield return Until(() => Distance < 2.8f, "nearby rescuer on server");
            Publish("near");
            yield return Until(() => receivedFence == 2, "stale request delivery");
            Check(starts == 0 && Unpaid, "Server rejects a request from the previous floor");
            Publish("cancel");
            yield return Until(() => receivedFence == 3, "cancellation delivery");
            Check(starts == 1 && !rescuer.Revival.Value.Active && Unpaid && payments == 0,
                "Cancellation clears the channel and charges no health");

            Publish("finish");
            yield return CaptureMidpoint();
            yield return Until(() => target.Health.Value > 0, "server revival");
            Check(Math.Abs(deadline - startedAt - 3.0) < .02 && paidAt >= deadline &&
                paidAt - deadline <= Math.Max(.25, Time.unscaledDeltaTime + .12),
                "Three-second server channel, actual " + (paidAt - startedAt).ToString("F3") + " s");
            yield return Until(() => receivedFence == 4, "duplicate request delivery");
            Check(starts == 2 && payments == 1 && Restored,
                "Successful rescue charges half the rescuer's current HP once and restores half the target's maximum HP");
            yield return AwaitStep("client-done");
            File.WriteAllText(At("Done.txt"), sessionId + " PASS / host " + checks);
            yield return AwaitStep("client-exit");
        }

        IEnumerator ClientScenario()
        {
            yield return AwaitStep("far");
            yield return Until(() => Distance > 7f && Unpaid, "replicated initial positions and health");
            int floor = run.Floor.Value.Revision;
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor);
            SendFence(1);
            yield return AwaitStep("near");
            yield return Until(() => Distance < 2.8f, "nearby ally on client");
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor - 1);
            SendFence(2);
            yield return AwaitStep("cancel");
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor);
            yield return Until(() => rescuer.Revival.Value.Active &&
                rescuer.Revival.Value.EndsAt - rescuer.CombatTime < 2.45, "first channel on client");
            Check(Unpaid, "A pending rescue has no cost");
            rescuer.CancelReviveServerRpc();
            SendFence(3);
            yield return Until(() => !rescuer.Revival.Value.Active, "replicated cancellation");
            Check(Unpaid, "Canceled rescue preserves both health values on client");

            yield return AwaitStep("finish");
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor);
            yield return CaptureMidpoint();
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor);
            yield return Until(() => Restored, "final health and channel replication");
            Check(Restored, "Both final health values and the completed channel arrive at the rescuer");
            rescuer.BeginReviveServerRpc(target.NetworkObjectId, floor);
            SendFence(4);
            Publish("client-done");
            yield return Until(() => File.Exists(At("Done.txt")), "host completion");
            Publish("client-exit");
        }

        IEnumerator CaptureMidpoint()
        {
            // Schedule the screenshot from game state so a missing HUD still leaves visual evidence.
            yield return Until(() => (rescuer.Revival.Value.Active && rescuer.Revival.Value.EndsAt - rescuer.CombatTime <= 1.65) ||
                target.Health.Value > 0, "channel midpoint");
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            bool captured = image != null;
            if (captured)
            {
                File.WriteAllBytes(At(Side + "-reviving.png"), image.EncodeToPNG());
                Destroy(image);
            }
            var channel = rescuer.Revival.Value;
            var hud = session.GetComponent<AstralHUD>();
            var menu = session.GetComponent<AstralMenu>();
            string diagnostic = $"frame={Time.frameCount} repaint={repaintFrame} ringFrame={paintedFrame} " +
                $"phase={run.Phase.Value} HP={rescuer.Health.Value}/{target.Health.Value} " +
                $"time={rescuer.CombatTime:F3} deadline={channel.EndsAt:F3} target={channel.TargetId} " +
                $"expectedTarget={target.NetworkObjectId} ringTarget={paintedTarget} ring={paintedProgress:P0} " +
                $"inputCaptured={AstralHUD.CapturesInput} hud={(hud && hud.isActiveAndEnabled)} focused={Application.isFocused} " +
                $"menu={(menu && menu.IsOpen ? menu.Page : "closed")} distance={Distance:F2}";
            File.AppendAllText(At(Side + ".txt"), diagnostic + Environment.NewLine);
            bool visible = captured && paintedFrame == Time.frameCount && paintedTarget == target.NetworkObjectId &&
                paintedProgress >= .35f && paintedProgress < .95f && channel.Active && channel.TargetId == target.NetworkObjectId && Unpaid;
            string label = "HUD painted the active target at " + paintedProgress.ToString("P0") + " while the ally was still down";
            Publish(Side + "-captured");
            yield return AwaitStep(client ? "Host-captured" : "Client-captured");
            Check(visible, label);
        }
    }
}
#endif
