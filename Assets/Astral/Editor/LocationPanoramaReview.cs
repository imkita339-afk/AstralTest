using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    // -batchmode -executeMethod Astral.Editor.LocationPanoramaReview.Run -locationFrames <directory>
    [InitializeOnLoad]
    public static class LocationPanoramaReview
    {
        const string Key = "Astral.LocationPanoramaReview";
        static IEnumerator exercise;
        static double timeout;
        static string output;
        static readonly FieldInfo Yaw = typeof(OrbitCamera).GetField("yaw", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo Pitch = typeof(OrbitCamera).GetField("pitch", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly string[] Names = { "01-star-graveyard", "02-mycelium", "03-waste-chute" };

        static LocationPanoramaReview() => EditorApplication.playModeStateChanged += OnPlay;

        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-locationFrames");
            if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("Supply -locationFrames and a directory");
            SessionState.SetString(Key, Path.GetFullPath(args[index + 1]));
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes.First(s => s.enabled).path);
            EditorApplication.isPlaying = true;
        }

        static void OnPlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            output = SessionState.GetString(Key, "");
            if (output.Length == 0) return;
            SessionState.EraseString(Key);
            Directory.CreateDirectory(output);
            timeout = EditorApplication.timeSinceStartup + 420;
            exercise = Capture();
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > timeout) throw new TimeoutException("Location capture timed out");
                if (exercise.MoveNext()) return;
                EditorApplication.update -= Tick;
                Debug.Log("LOCATION REVIEW PASS");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= Tick;
                EditorApplication.Exit(1);
            }
        }

        static void Aim(OrbitCamera orbit, Vector3 heading, float pitch)
        {
            Yaw.SetValue(orbit, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg);
            Pitch.SetValue(orbit, pitch);
        }

        static IEnumerator Capture()
        {
            const int seed = 71334;
            var session = AstralSession.Instance;
            session.RequestedSeed = seed;
            session.ForcedBiome = 0;
            session.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 27186, "127.0.0.1");
            if (!session.Manager.StartHost()) throw new Exception("Local review host failed");
            while (!AstralPlayer.Local || !RunDirector.Instance.IsSpawned) yield return null;
            var player = AstralPlayer.Local;
            var run = RunDirector.Instance;
            var world = SectorWorld.Instance;
            var camera = Camera.main;
            var orbit = camera.GetComponent<OrbitCamera>();
            player.AdminInvulnerable.Value = true;
            var obstructed = new List<string>();
            for (int biome = 0; biome < Names.Length; biome++)
            {
                if (biome > 0) run.BeginRun(seed, biome);
                while (run.Phase.Value != RunPhase.Sanctuary) yield return null;
                CheckOpenLanes(world, Names[biome], obstructed);
                var path = world.LandscapePaths.First(p => Vector3.Distance(p[0], world.Position(0)) < 0.1f);
                Vector3 heading = path[5] - path[0];
                heading.y = 0;
                player.TeleportOwnerClientRpc(world.SurfacePoint(path[0] - heading.normalized * 3, .08f));
                Aim(orbit, heading, 22);
                int frame = Time.frameCount + 40;
                while (Time.frameCount < frame) yield return null;
                Save(camera, Names[biome] + "-route");

                // A second player position on the same traversable path, with a moderately raised gaze.
                int mid = path.Length / 2;
                player.TeleportOwnerClientRpc(world.SurfacePoint(path[mid], .08f));
                Aim(orbit, path[mid + 4] - path[mid], 12);
                frame = Time.frameCount + 40;
                while (Time.frameCount < frame) yield return null;
                Save(camera, Names[biome] + "-approach");

                int site = world.Layout.Rooms[0].Neighbors.First(i => world.Layout.Rooms[i].Kind != RoomKind.Treasure);
                var center = world.Position(site);
                Vector3 entry = world.Position(0) - center;
                entry.y = 0;
                var position = world.FindOpenPoint(site, center + entry.normalized * 7, .55f);
                player.TeleportOwnerClientRpc(world.SurfacePoint(position, .08f));
                Aim(orbit, center - position, 22);
                frame = Time.frameCount + 12;
                while (Time.frameCount < frame) yield return null;
                double until = EditorApplication.timeSinceStartup + 30;
                while (true)
                {
                    var enemies = UnityEngine.Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None);
                    var attacker = enemies.FirstOrDefault(e => e.IsSpawned && e.Attack.Value.Phase == EnemyAttackPhase.Windup && OnScreen(camera, e.CombatCenter) && VisibleOutline(camera,e));
                    if (attacker)
                    {
                        Debug.Log("LOCATION WINDUP " + Names[biome] + " " + attacker.Spec.Archetype);
                        Save(camera, Names[biome] + "-combat");
                        break;
                    }
                    if (EditorApplication.timeSinceStartup > until) throw new Exception("No visible windup in " + Names[biome]);
                    yield return null;
                }
            }
            if (Environment.GetCommandLineArgs().Contains("-locationExtraSeeds"))
            {
                run.enabled = false;
                run.ActiveEncounters.Value = 0;
                foreach (int extraSeed in new[] { 19382, -1 })
                for (int biome = 0; biome < Names.Length; biome++)
                {
                    int local = extraSeed == 19382 ? 2 : 1;
                    world.Generate(new RunFloorState { RunSeed=extraSeed, LocalFloor=local, Biome=(BiomeId)biome });
                    CheckOpenLanes(world, $"{Names[biome]} seed={extraSeed} floor={local}", obstructed);
                    yield return null;
                }
            }
            session.Manager.Shutdown();
            if (obstructed.Count > 0 && !Environment.GetCommandLineArgs().Contains("-locationBaseline"))
                throw new Exception("Blocked route segments: " + obstructed.Count + ". See LOCATION BLOCKED in the log.");
        }

        static void CheckOpenLanes(SectorWorld world, string label, List<string> obstructed)
        {
            // A distant module normally wakes when the player approaches. Include its props here.
            foreach (Transform child in world.WorldGenerationRoot)
                if (child.name.StartsWith("Biome module ", StringComparison.Ordinal)) child.gameObject.SetActive(true);
            Physics.SyncTransforms();
            int segments = 0;
            foreach (var lane in world.LandscapePaths)
            for (int j = 1; j < lane.Length; j++)
            {
                segments++;
                if (world.CanTraverse(lane[j-1], lane[j], .55f)) continue;
                Vector3 a = world.SurfacePoint(lane[j-1], 1.6f), b = world.SurfacePoint(lane[j], 1.6f);
                var hits = Physics.SphereCastAll(a, .55f, (b-a).normalized, Vector3.Distance(a,b), ~(1<<2), QueryTriggerInteraction.Ignore);
                string sides = string.Join(", ", hits.Select(h => h.collider.name));
                float minNormal = Enumerable.Range(0,9).Min(k => world.SurfaceNormal(Vector3.Lerp(a,b,k/8f)).y);
                string reason = $"{label} {a:F2} to {b:F2}, normalY={minNormal:F3}, colliders=[{sides}]";
                obstructed.Add(reason);
                Debug.LogWarning("LOCATION BLOCKED " + reason);
            }
            Debug.Log($"LOCATION CHECKED {label} {segments} lane segments, capsule radius 0.55m");
        }

        static bool VisibleOutline(Camera camera, AstralEnemy enemy)
        {
            var marker = enemy.transform.Find("Authoritative danger outline");
            if (!marker || !marker.TryGetComponent<LineRenderer>(out var line) || !line.enabled || line.positionCount < 3) return false;
            for (int i=0; i<line.positionCount; i++)
            {
                Vector3 point=line.GetPosition(i);
                if (OnScreen(camera,line.useWorldSpace ? point : line.transform.TransformPoint(point))) return true;
            }
            return false;
        }

        static bool OnScreen(Camera camera, Vector3 point)
        {
            Vector3 p = camera.WorldToViewportPoint(point);
            return p.z > 0 && p.x > .08f && p.x < .92f && p.y > .1f && p.y < .9f;
        }

        static void Save(Camera camera, string name)
        {
            const int w = 1280, h = 720;
            var target = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.DefaultHDR);
            var previous = RenderTexture.active;
            var original = camera.targetTexture;
            float aspect = camera.aspect;
            var image = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = w / (float)h;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
                Debug.Log($"LOCATION FRAME {name} camera={camera.transform.position:F2} rotation={camera.transform.eulerAngles:F2} fov={camera.fieldOfView:F1}");
            }
            finally
            {
                camera.targetTexture = original;
                camera.aspect = aspect;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}
