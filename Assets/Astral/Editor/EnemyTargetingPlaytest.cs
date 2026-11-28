using System;
using System.Collections;
using System.IO;
using Astral.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Astral.Editor
{
    [InitializeOnLoad]
    internal static class EnemyTargetingPlaytest
    {
        const string ActiveKey = "Astral.EnemyTargetingPlaytest";

        static EnemyTargetingPlaytest() => EditorApplication.playModeStateChanged += OnPlay;

        // Unity -batchmode -executeMethod Astral.Editor.EnemyTargetingPlaytest.Run
        public static void Run()
        {
            SessionState.SetBool(ActiveKey, true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying = true;
        }

        static void OnPlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ActiveKey, false)) return;
            SessionState.SetBool(ActiveKey, false);
            var test = Exercise();
            double deadline = EditorApplication.timeSinceStartup + 120;
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                try
                {
                    if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Enemy targeting playtest");
                    if (test.MoveNext()) return;
                    EditorApplication.update -= tick;
                    Debug.Log("ENEMY TARGETING PLAYTEST PASSED");
                    EditorApplication.Exit(0);
                }
                catch (Exception error)
                {
                    EditorApplication.update -= tick;
                    Debug.LogException(error);
                    EditorApplication.Exit(1);
                }
            };
            EditorApplication.update += tick;
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
            Debug.Log("ENEMY TARGETING PASS: " + message);
        }

        static IEnumerator Exercise()
        {
            Application.targetFrameRate = 60;
            var session = AstralSession.Instance;
            if (!SessionEndpoint.TryFindHostPort(7951, out ushort port)) throw new InvalidOperationException("Host port unavailable");
            session.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "127.0.0.1");
            if (!session.Manager.StartHost()) throw new InvalidOperationException("Host could not start");
            while (!AstralPlayer.Local || !RunDirector.Instance.IsSpawned) yield return null;

            var run = RunDirector.Instance;
            var player = AstralPlayer.Local;
            run.BeginRun(71334, 0);
            while (run.Phase.Value != RunPhase.Sanctuary) yield return null;
            run.enabled = false;
            run.Phase.Value = RunPhase.Combat;
            player.enabled = false;
            var world = SectorWorld.Instance;
            var center = world.Position(0);
            var capsule = player.GetComponent<CharacterController>();
            int frame = -1;
            var missedScenarios = new System.Collections.Generic.List<string>();

            AstralEnemy Spawn(EnemyArchetype kind, Vector3 point)
            {
                run.Attacks.Clear();
                var enemy = Object.Instantiate(session.EnemyPrefab, point, Quaternion.identity).GetComponent<AstralEnemy>();
                enemy.RoleIndex = Array.FindIndex(session.Catalog.Enemies, spec => spec.Archetype == kind);
                enemy.GetComponent<NetworkObject>().Spawn();
                return enemy;
            }

            foreach (var kind in new[] { EnemyArchetype.FlyingStar, EnemyArchetype.InfectedBeetle })
            {
                Vector3 lane = center + Vector3.forward * 3;
                float startHealth = player.Health.Value = player.MaxHealth;
                player.TeleportOwnerClientRpc(world.SurfacePoint(lane-Vector3.right*6, .04f));
                var enemy = Spawn(kind, world.SurfacePoint(center-Vector3.forward*5, .04f));
                float direction = 1;
                float distance = 0, elapsed = 0;
                int attacks = 0;
                double last = -1, until = Time.timeAsDouble + 12;
                while (Time.timeAsDouble < until && player.Health.Value == startHealth)
                {
                    if (frame == Time.frameCount) { yield return null; continue; }
                    frame = Time.frameCount;
                    var attack = enemy.Attack.Value;
                    if (attack.Phase == EnemyAttackPhase.Windup && attack.At != last) { last = attack.At; attacks++; }
                    if (player.transform.position.x > lane.x+6) direction = -1;
                    if (player.transform.position.x < lane.x-6) direction = 1;
                    float x = player.transform.position.x;
                    capsule.Move(new Vector3(direction*6, -4, 0)*Time.deltaTime);
                    distance += Mathf.Abs(player.transform.position.x-x);
                    elapsed += Time.deltaTime;
                    yield return null;
                }
                Check(distance/elapsed > 5.5f, $"{kind} sees a moving player averaging {distance/elapsed:F2} m/s");
                string movingResult = $"{kind} deals {startHealth-player.Health.Value:F0} damage to the moving player ({attacks} windups)";
                if (player.Health.Value < startHealth) Check(true, movingResult);
                else { missedScenarios.Add(movingResult); Debug.LogError(movingResult); }
                enemy.GetComponent<NetworkObject>().Despawn();
            }

            Vector3 ledgePosition = world.SurfacePoint(center+Vector3.forward*4);
            var ledge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ledge.transform.position = ledgePosition+Vector3.up*1.3f;
            ledge.transform.localScale = new Vector3(4, 3, 4);
            Physics.SyncTransforms();
            foreach (var kind in new[] { EnemyArchetype.InfectedBeetle, EnemyArchetype.FlyingStar, EnemyArchetype.EnergyCube })
            {
                float startHealth = player.Health.Value = player.MaxHealth;
                player.TeleportOwnerClientRpc(ledgePosition+Vector3.up*2.85f);
                var enemy = Spawn(kind, world.SurfacePoint(center-Vector3.forward*4, .04f));
                double until = Time.timeAsDouble + 12;
                bool windup = false;
                var previousPhase = EnemyAttackPhase.Hunting;
                while (Time.timeAsDouble < until && player.Health.Value == startHealth)
                {
                    if (frame == Time.frameCount) { yield return null; continue; }
                    frame = Time.frameCount;
                    capsule.Move(Vector3.down*4*Time.deltaTime);
                    var attack = enemy.Attack.Value;
                    if (kind == EnemyArchetype.EnergyCube && previousPhase == EnemyAttackPhase.Executing && attack.Phase == EnemyAttackPhase.Recovery)
                        Debug.Log($"Cube landed at {enemy.transform.position:F2}, warning at {attack.Point:F2}, player at {player.transform.position:F2}");
                    windup |= attack.Phase == EnemyAttackPhase.Windup;
                    previousPhase = attack.Phase;
                    yield return null;
                }
                Check(player.transform.position.y > world.HeightAt(ledgePosition)+2.6f, "player remains supported by the elevated collider");
                string ledgeResult = $"{kind} damages the player on a ledge 2.8 m above terrain (windup={windup})";
                if (player.Health.Value < startHealth) Check(true, ledgeResult);
                else { missedScenarios.Add(ledgeResult); Debug.LogError(ledgeResult); }
                enemy.GetComponent<NetworkObject>().Despawn();
            }
            Object.Destroy(ledge);
            yield return null;

            Vector3 aimTestFeet = world.SurfacePoint(center+Vector3.forward*5,.04f);
            player.TeleportOwnerClientRpc(aimTestFeet);
            float beforeDodge = player.Health.Value = player.MaxHealth;
            var shooter = Spawn(EnemyArchetype.InfectedBeetle,world.SurfacePoint(center-Vector3.forward*3,.04f));
            while(shooter.Attack.Value.Phase!=EnemyAttackPhase.Windup) yield return null;
            var initial = shooter.Attack.Value;
            double cutoff = initial.At-AstralEnemy.AimLockLead;
            var manager = session.Manager;
            Check(manager.ServerTime.Time<cutoff,"beetle begins tracking before the cutoff");
            player.TeleportOwnerClientRpc(world.SurfacePoint(aimTestFeet+Vector3.right*3.4f,.04f));
            while(manager.ServerTime.Time<cutoff) yield return null;
            var locked = shooter.Attack.Value;
            Check(locked.At==initial.At && locked.Point.x>initial.Point.x+2,"the warning follows an early dodge and preserves the attack time");
            double remaining = locked.At-manager.ServerTime.Time;
            Check(remaining<=.5 && remaining>=.5-Time.unscaledDeltaTime-.02,$"the retained aim is observed {remaining:F3} s before the attack");
            player.TeleportOwnerClientRpc(world.SurfacePoint(aimTestFeet-Vector3.right*4,.04f));
            while(shooter.Attack.Value.Phase==EnemyAttackPhase.Windup || shooter.Attack.Value.Phase==EnemyAttackPhase.Executing)
            {
                CheckStableAim(shooter.Attack.Value,locked);
                yield return null;
            }
            CheckStableAim(shooter.Attack.Value,locked);
            Check(player.Health.Value==beforeDodge,"a late dodge avoids the attack fired at the fixed warning");
            shooter.GetComponent<NetworkObject>().Despawn();
            if (missedScenarios.Count>0) throw new InvalidDataException(string.Join("\n", missedScenarios));
        }

        static void CheckStableAim(EnemyAttackState current,EnemyAttackState locked)
        {
            if(current.Point!=locked.Point || current.Direction!=locked.Direction || current.Origin!=locked.Origin)
                throw new InvalidDataException("Aim changed after the cutoff");
        }
    }
}
